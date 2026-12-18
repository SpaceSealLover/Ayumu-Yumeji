using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public readonly record struct Chunk(int Id, ReadOnlyMemory<byte> Data);

public sealed class ChunkList : List<Chunk>
{
    public ChunkList() { }
    public ChunkList(int capacity) : base(capacity) { }
    public ChunkList(IEnumerable<Chunk> chunks) : base(chunks) { }

    public ReadOnlyMemory<byte>? Get(int id)
    {
        for (int i = Count - 1; i >= 0; i--)
            if (this[i].Id == id) return this[i].Data;
        return null;
    }

    public bool Has(int id) => Get(id) != null;

    public int Int(int id, int fallback = 0) => Get(id) is { Length: > 0 } d ? Ber.ReadInt(d.Span) : fallback;

    public bool Flag(int id, bool fallback = false) => Int(id, fallback ? 1 : 0) != 0;

    public string Str(int id, Encoding encoding) => Get(id) is { } d ? encoding.GetString(d.Span) : "";

    public void Set(int id, ReadOnlyMemory<byte> data)
    {
        for (int i = Count - 1; i >= 0; i--)
            if (this[i].Id == id)
            {
                this[i] = new Chunk(id, data);
                return;
            }
        int at = Count;
        for (int i = 0; i < Count; i++)
            if (this[i].Id > id)
            {
                at = i;
                break;
            }
        Insert(at, new Chunk(id, data));
    }

    public void Set(int id, byte[] data) => Set(id, (ReadOnlyMemory<byte>)data);

    public void SetInt(int id, int value) => Set(id, Ber.Bytes(value));

    public void Drop(int id) => RemoveAll(c => c.Id == id);

    public ChunkList Except(int[] ids) => [.. this.Where(c => Array.IndexOf(ids, c.Id) < 0)];

    public bool Same(ChunkList other)
    {
        if (Count != other.Count) return false;
        for (int i = 0; i < Count; i++)
        {
            var (a, b) = (this[i], other[i]);
            if (a.Id != b.Id || (!a.Data.Equals(b.Data) && !a.Data.Span.SequenceEqual(b.Data.Span))) return false;
        }
        return true;
    }
}

// LCF's variable-length integers: 7 bits per byte, most significant first, high bit set on every byte but the last.
// Values are 32-bit, and negative numbers are stored as their unsigned form.
public static class Ber
{
    public static int Read(ReadOnlySpan<byte> data, ref int pos)
    {
        if (TryRead(data, ref pos, out int value)) return value;
        bool cut = true;
        for (int i = Math.Max(pos, 0); cut && i < data.Length; i++) cut = data[i] >= 0x80;
        throw new InvalidDataException(cut ? "The file ends in the middle of a number." : "The file holds a number longer than 32 bits.");
    }

    public static bool TryRead(ReadOnlySpan<byte> data, ref int pos, out int value)
    {
        if ((uint)pos < (uint)data.Length && data[pos] < 0x80)
        {
            value = data[pos++];
            return true;
        }
        uint bits = 0;
        for (int i = pos; (uint)i < (uint)data.Length; i++)
        {
            byte b = data[i];
            if ((bits & 0xFE000000) != 0) break;
            bits = (bits << 7) | (uint)(b & 0x7F);
            if ((b & 0x80) != 0) continue;
            (pos, value) = (i + 1, unchecked((int)bits));
            return true;
        }
        value = 0;
        return false;
    }

    public static int ReadInt(ReadOnlySpan<byte> data)
    {
        int pos = 0;
        return Read(data, ref pos);
    }

    public static void Write(Stream to, int value)
    {
        uint v = unchecked((uint)value);
        Span<byte> buf = stackalloc byte[5];
        int n = 0;
        buf[n++] = (byte)(v & 0x7F);
        v >>= 7;
        while (v != 0)
        {
            buf[n++] = (byte)((v & 0x7F) | 0x80);
            v >>= 7;
        }
        for (int i = n - 1; i >= 0; i--) to.WriteByte(buf[i]);
    }

    public static byte[] Bytes(int value)
    {
        using var ms = new MemoryStream(5);
        Write(ms, value);
        return ms.ToArray();
    }

    public static int Size(int value)
    {
        uint v = unchecked((uint)value);
        int n = 1;
        while ((v >>= 7) != 0) n++;
        return n;
    }
}

public static class LcfIO
{
    public static string ReadHeader(ReadOnlySpan<byte> data, ref int pos)
    {
        int length = Ber.Read(data, ref pos);
        if ((uint)length > (uint)(data.Length - pos)) throw new InvalidDataException("The file has no LCF header.");
        string name = Encoding.ASCII.GetString(data.Slice(pos, length));
        pos += length;
        return name;
    }

    public static ChunkList ReadStruct(ReadOnlyMemory<byte> data, ref int pos)
    {
        var span = data.Span;
        var list = new ChunkList(Fields(span, pos));
        while (pos < span.Length)
        {
            int id = Ber.Read(span, ref pos);
            if (id == 0) break;
            int length = Ber.Read(span, ref pos);
            if ((uint)length > (uint)(span.Length - pos))
                throw new InvalidDataException($"Field {id} runs past the end of its struct.");
            list.Add(new Chunk(id, data.Slice(pos, length)));
            pos += length;
        }
        return list;
    }

    private static int Fields(ReadOnlySpan<byte> data, int pos)
    {
        int count = 0;
        while (pos < data.Length && Ber.TryRead(data, ref pos, out int id) && id != 0
               && Ber.TryRead(data, ref pos, out int length) && (uint)length <= (uint)(data.Length - pos))
        {
            pos += length;
            count++;
        }
        return count;
    }

    public static ChunkList ReadStruct(ReadOnlyMemory<byte>? data)
    {
        if (data is not { } bytes) return [];
        int pos = 0;
        return ReadStruct(bytes, ref pos);
    }

    public static SortedDictionary<int, ChunkList> ReadArray(ReadOnlyMemory<byte> data, ref int pos)
    {
        var items = new SortedDictionary<int, ChunkList>();
        int count = Ber.Read(data.Span, ref pos);
        for (int i = 0; i < count && pos < data.Length; i++)
        {
            int index = Ber.Read(data.Span, ref pos);
            items[index] = ReadStruct(data, ref pos);
        }
        return items;
    }

    public static SortedDictionary<int, ChunkList> ReadArray(ReadOnlyMemory<byte>? data)
    {
        if (data is not { Length: > 0 } bytes) return [];
        int pos = 0;
        return ReadArray(bytes, ref pos);
    }

    public static List<KeyValuePair<int, ChunkList>> ReadItems(ReadOnlyMemory<byte>? data)
    {
        if (data is not { Length: > 0 } bytes) return [];
        int pos = 0;
        int count = Ber.Read(bytes.Span, ref pos);
        var items = new List<KeyValuePair<int, ChunkList>>(Math.Clamp(count, 0, bytes.Length - pos));
        bool ordered = true;
        for (int i = 0; i < count && pos < bytes.Length; i++)
        {
            int index = Ber.Read(bytes.Span, ref pos);
            if (items.Count > 0 && index <= items[^1].Key) ordered = false;
            items.Add(new(index, ReadStruct(bytes, ref pos)));
        }
        if (ordered) return items;
        var sorted = new List<KeyValuePair<int, ChunkList>>(items.Count);
        foreach (var item in items.OrderBy(item => item.Key))
        {
            if (sorted.Count > 0 && sorted[^1].Key == item.Key) sorted[^1] = item;
            else sorted.Add(item);
        }
        return sorted;
    }

    public static void WriteStruct(Stream to, ChunkList chunks, bool terminate = true)
    {
        foreach (var chunk in chunks)
        {
            Ber.Write(to, chunk.Id);
            Ber.Write(to, chunk.Data.Length);
            to.Write(chunk.Data.Span);
        }
        if (terminate) to.WriteByte(0);
    }

    public static int StructSize(ChunkList chunks)
    {
        int size = 0;
        foreach (var chunk in chunks) size += Ber.Size(chunk.Id) + Ber.Size(chunk.Data.Length) + chunk.Data.Length;
        return size;
    }

    public static byte[] StructBytes(ChunkList chunks, bool terminate = true)
    {
        using var ms = new MemoryStream();
        WriteStruct(ms, chunks, terminate);
        return ms.ToArray();
    }

    public static byte[] ArrayBytes(IReadOnlyList<ChunkList> items)
    {
        var numbered = new SortedDictionary<int, ChunkList>();
        for (int i = 0; i < items.Count; i++) numbered[i + 1] = items[i];
        return ArrayBytes(numbered);
    }

    public static byte[] ArrayBytes(SortedDictionary<int, ChunkList> items)
    {
        using var ms = new MemoryStream();
        Ber.Write(ms, items.Count);
        foreach (var (index, chunks) in items)
        {
            Ber.Write(ms, index);
            WriteStruct(ms, chunks);
        }
        return ms.ToArray();
    }

    public static void WriteHeader(Stream to, string name)
    {
        Ber.Write(to, name.Length);
        to.Write(Encoding.ASCII.GetBytes(name));
    }

    public static T[] Numbers<T>(ReadOnlyMemory<byte>? data) where T : unmanaged, IBinaryInteger<T>
    {
        if (data is not { } bytes) return [];
        var values = MemoryMarshal.Cast<byte, T>(bytes.Span).ToArray();
        LittleEndian(MemoryMarshal.AsBytes(values.AsSpan()), Unsafe.SizeOf<T>());
        return values;
    }

    public static byte[] NumberBytes<T>(ReadOnlySpan<T> values) where T : unmanaged, IBinaryInteger<T>
    {
        var data = MemoryMarshal.AsBytes(values).ToArray();
        LittleEndian(data, Unsafe.SizeOf<T>());
        return data;
    }

    private static void LittleEndian(Span<byte> data, int size)
    {
        if (BitConverter.IsLittleEndian) return;
        for (int at = 0; at < data.Length; at += size) data.Slice(at, size).Reverse();
    }
}

public sealed class LcfFile
{
    public string Header { get; private init; } = "";
    public ChunkList Top { get; private init; } = [];
    private bool _terminated;
    private byte[] _tail = [];

    public static LcfFile Read(byte[] data, string expected, string fileName)
    {
        int pos = 0;
        string header = LcfIO.ReadHeader(data, ref pos);
        if (header != expected) throw new InvalidDataException($"{fileName} does not start with {expected}.");
        int bodyStart = pos;
        var top = LcfIO.ReadStruct(data, ref pos);
        int written = LcfIO.StructSize(top);
        return new LcfFile
        {
            Header = header,
            Top = top,
            _terminated = pos - bodyStart == written + 1,
            _tail = data.AsSpan(Math.Min(pos, data.Length)).ToArray(),
        };
    }

    public byte[] ToBytes()
    {
        using var ms = new MemoryStream();
        LcfIO.WriteHeader(ms, Header);
        LcfIO.WriteStruct(ms, Top, _terminated);
        ms.Write(_tail);
        return ms.ToArray();
    }
}
