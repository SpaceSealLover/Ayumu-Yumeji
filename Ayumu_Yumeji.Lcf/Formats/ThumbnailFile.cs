using System.Buffers.Binary;
using System.IO.Compression;
using Microsoft.Win32.SafeHandles;

namespace Ayumu_Yumeji.Lcf;

public readonly record struct ThumbnailKey(long Length, long Time, int X, int Y, long Tileset);

public sealed class ThumbnailFile : IDisposable
{
    private const uint Magic = 0x48545941, Mark = 0x424D4854;
    private const ushort Version = 3;
    private const int HeaderBytes = 12, EntryBytes = 52;

    private readonly record struct Entry(ThumbnailKey Key, long At, int Bytes, int Width, int Height);

    private readonly record struct Stored(int Id, ThumbnailKey Key, int Width, int Height, int SmallWidth, int SmallHeight, int SmallBytes, int LargeBytes)
    {
        public int Bytes => EntryBytes + SmallBytes + LargeBytes;
    }

    private readonly SafeFileHandle _handle;
    private readonly Dictionary<int, Entry> _entries = [];
    private readonly Lock _lock = new();
    private long _end;
    private long _stale;

    public string Path { get; }

    private ThumbnailFile(string path, SafeFileHandle handle) => (Path, _handle) = (path, handle);

    public static ThumbnailFile Open(string path, Action<int, ThumbnailKey, Picture> found)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        var handle = File.OpenHandle(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
        var file = new ThumbnailFile(path, handle);
        long length = RandomAccess.GetLength(handle);
        if (!Known(handle, length))
        {
            Span<byte> header = stackalloc byte[HeaderBytes];
            BinaryPrimitives.WriteUInt32LittleEndian(header, Magic);
            BinaryPrimitives.WriteUInt16LittleEndian(header[4..], Version);
            BinaryPrimitives.WriteUInt16LittleEndian(header[6..], MapThumbnails.Width);
            BinaryPrimitives.WriteUInt16LittleEndian(header[8..], MapThumbnails.Height);
            RandomAccess.SetLength(handle, 0);
            RandomAccess.Write(handle, header, 0);
            file._end = HeaderBytes;
            return file;
        }

        var small = new Dictionary<int, (ThumbnailKey Key, Picture Picture)>();
        long at = HeaderBytes;
        byte[] entry = new byte[EntryBytes], packed = new byte[4096];
        while (Next(handle, at, length, entry) is { } stored && stored.Width is > 0 and <= MapThumbnails.Width && stored.Height is > 0 and <= MapThumbnails.Height)
        {
            if (packed.Length < stored.SmallBytes) packed = new byte[stored.SmallBytes];
            RandomAccess.Read(handle, packed.AsSpan(0, stored.SmallBytes), at + EntryBytes);
            if (Unpack(packed.AsSpan(0, stored.SmallBytes), stored.SmallWidth, stored.SmallHeight) is { } picture)
            {
                if (file._entries.TryGetValue(stored.Id, out var before)) file._stale += before.Bytes;
                small[stored.Id] = (stored.Key, picture);
                file._entries[stored.Id] = new Entry(stored.Key, at, stored.Bytes, stored.Width, stored.Height);
            }
            else file._stale += stored.Bytes;
            at += stored.Bytes;
        }
        file._end = at;
        if (at < length) RandomAccess.SetLength(handle, at);
        foreach (var (id, (key, picture)) in small) found(id, key, picture);
        return file;
    }

    public static Dictionary<int, Picture> Small(string path, IReadOnlyDictionary<int, ThumbnailKey> keys)
    {
        var found = new Dictionary<int, Picture>();
        try
        {
            if (!File.Exists(path)) return found;
            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long length = RandomAccess.GetLength(handle);
            if (!Known(handle, length)) return found;
            var latest = new Dictionary<int, (Stored Stored, long At)>();
            long at = HeaderBytes;
            byte[] entry = new byte[EntryBytes];
            while (Next(handle, at, length, entry) is { } stored)
            {
                latest[stored.Id] = (stored, at);
                at += stored.Bytes;
            }

            foreach (var (id, key) in keys)
            {
                if (!latest.TryGetValue(id, out var kept) || kept.Stored.Key != key) continue;
                byte[] packed = new byte[kept.Stored.SmallBytes];
                if (RandomAccess.Read(handle, packed, kept.At + EntryBytes) != packed.Length) continue;
                if (Unpack(packed, kept.Stored.SmallWidth, kept.Stored.SmallHeight) is { } picture) found[id] = picture;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return found;
    }

    private static bool Known(SafeFileHandle handle, long length)
    {
        Span<byte> header = stackalloc byte[HeaderBytes];
        return length >= HeaderBytes && RandomAccess.Read(handle, header, 0) == HeaderBytes &&
               BinaryPrimitives.ReadUInt32LittleEndian(header) == Magic && BinaryPrimitives.ReadUInt16LittleEndian(header[4..]) == Version &&
               BinaryPrimitives.ReadUInt16LittleEndian(header[6..]) == MapThumbnails.Width && BinaryPrimitives.ReadUInt16LittleEndian(header[8..]) == MapThumbnails.Height;
    }

    private static Stored? Next(SafeFileHandle handle, long at, long length, byte[] entry)
    {
        if (at + EntryBytes > length || RandomAccess.Read(handle, entry, at) != EntryBytes || BinaryPrimitives.ReadUInt32LittleEndian(entry) != Mark) return null;
        var stored = new Stored(BinaryPrimitives.ReadInt32LittleEndian(entry.AsSpan(4)),
            new ThumbnailKey(BinaryPrimitives.ReadInt64LittleEndian(entry.AsSpan(8)), BinaryPrimitives.ReadInt64LittleEndian(entry.AsSpan(16)),
                             BinaryPrimitives.ReadInt16LittleEndian(entry.AsSpan(24)), BinaryPrimitives.ReadInt16LittleEndian(entry.AsSpan(26)),
                             BinaryPrimitives.ReadInt64LittleEndian(entry.AsSpan(44))),
            BinaryPrimitives.ReadUInt16LittleEndian(entry.AsSpan(28)), BinaryPrimitives.ReadUInt16LittleEndian(entry.AsSpan(30)),
            BinaryPrimitives.ReadUInt16LittleEndian(entry.AsSpan(32)), BinaryPrimitives.ReadUInt16LittleEndian(entry.AsSpan(34)),
            BinaryPrimitives.ReadInt32LittleEndian(entry.AsSpan(36)), BinaryPrimitives.ReadInt32LittleEndian(entry.AsSpan(40)));
        return stored.SmallBytes < 0 || stored.LargeBytes < 0 || at + EntryBytes + stored.SmallBytes + stored.LargeBytes > length ||
               stored.SmallWidth is 0 or > MapThumbnails.SmallWidth || stored.SmallHeight is 0 or > MapThumbnails.SmallHeight ? null : stored;
    }

    public Picture? Large(int id)
    {
        Entry entry;
        byte[] bytes;
        lock (_lock)
        {
            if (_closed || !_entries.TryGetValue(id, out entry)) return null;
            bytes = new byte[entry.Bytes];
            try
            {
                if (RandomAccess.Read(_handle, bytes, entry.At) != bytes.Length) return null;
            }
            catch (IOException) { return null; }
        }
        int smallBytes = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(36)), largeBytes = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(40));
        if (smallBytes < 0 || largeBytes < 0 || EntryBytes + (long)smallBytes + largeBytes != bytes.Length) return null;
        return Unpack(bytes.AsSpan(EntryBytes + smallBytes, largeBytes), entry.Width, entry.Height);
    }

    public void Add(int id, ThumbnailKey key, Picture large, Picture small)
    {
        byte[] smallBytes = Pack(small), largeBytes = Pack(large);
        byte[] bytes = new byte[EntryBytes + smallBytes.Length + largeBytes.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, Mark);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), id);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(8), key.Length);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(16), key.Time);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(24), (short)key.X);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(26), (short)key.Y);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(28), (ushort)large.Width);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(30), (ushort)large.Height);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(32), (ushort)small.Width);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(34), (ushort)small.Height);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(36), smallBytes.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(40), largeBytes.Length);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(44), key.Tileset);
        smallBytes.CopyTo(bytes, EntryBytes);
        largeBytes.CopyTo(bytes, EntryBytes + smallBytes.Length);
        lock (_lock)
        {
            if (_closed) return;
            RandomAccess.Write(_handle, bytes, _end);
            if (_entries.TryGetValue(id, out var before)) _stale += before.Bytes;
            _entries[id] = new Entry(key, _end, bytes.Length, large.Width, large.Height);
            _end += bytes.Length;
        }
    }

    public bool Tidy(Func<int, ThumbnailKey, bool> wanted)
    {
        lock (_lock)
        {
            if (_closed) return false;
            long unwanted = _stale;
            foreach (var (id, entry) in _entries)
                if (!wanted(id, entry.Key)) unwanted += entry.Bytes;
            if (unwanted < 1 << 20 || unwanted * 3 < _end) return false;
            long to = HeaderBytes;
            byte[] bytes = [];
            foreach (var (id, entry) in _entries.OrderBy(e => e.Value.At).ToList())
            {
                if (!wanted(id, entry.Key))
                {
                    _entries.Remove(id);
                    continue;
                }
                if (bytes.Length < entry.Bytes) bytes = new byte[entry.Bytes];
                RandomAccess.Read(_handle, bytes.AsSpan(0, entry.Bytes), entry.At);
                RandomAccess.Write(_handle, bytes.AsSpan(0, entry.Bytes), to);
                _entries[id] = entry with { At = to };
                to += entry.Bytes;
            }
            RandomAccess.SetLength(_handle, to);
            (_end, _stale) = (to, 0);
            return true;
        }
    }

    private static byte[] Pack(Picture picture)
    {
        byte[] raw = new byte[picture.Pixels.Length * 3];
        for (int i = 0; i < picture.Pixels.Length; i++)
        {
            uint pixel = picture.Pixels[i];
            (raw[i * 3], raw[i * 3 + 1], raw[i * 3 + 2]) = ((byte)pixel, (byte)(pixel >> 8), (byte)(pixel >> 16));
        }
        using var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.Optimal, leaveOpen: true)) deflate.Write(raw);
        return packed.ToArray();
    }

    private static Picture? Unpack(ReadOnlySpan<byte> packed, int width, int height)
    {
        byte[] raw = new byte[width * height * 3];
        try
        {
            using var deflate = new DeflateStream(new MemoryStream(packed.ToArray()), CompressionMode.Decompress);
            deflate.ReadExactly(raw);
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException) { return null; }
        var pixels = new uint[width * height];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = (uint)(raw[i * 3] | raw[i * 3 + 1] << 8 | raw[i * 3 + 2] << 16) | 0xFF000000;
        return new Picture(width, height, pixels);
    }

    private bool _closed;

    public void Dispose()
    {
        lock (_lock)
        {
            if (_closed) return;
            _closed = true;
            _handle.Dispose();
        }
    }
}
