using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Ayumu_Yumeji.GUI;

internal static class WaveUnpacker
{
    private const int FormatSuggestTag = 0x00010000, StreamNonRealtime = 0x4, ConvertStart = 0x10, ConvertEnd = 0x20;
    private const int HeaderSize = 128;

    [DllImport("msacm32.dll")]
    private static extern int acmFormatSuggest(nint driver, nint source, nint destination, int destinationSize, int flags);
    [DllImport("msacm32.dll")]
    private static extern int acmStreamOpen(out nint stream, nint driver, nint source, nint destination, nint filter, nint callback, nint instance, int flags);
    [DllImport("msacm32.dll")]
    private static extern int acmStreamSize(nint stream, int input, out int output, int flags);
    [DllImport("msacm32.dll")]
    private static extern int acmStreamPrepareHeader(nint stream, nint header, int flags);
    [DllImport("msacm32.dll")]
    private static extern int acmStreamConvert(nint stream, nint header, int flags);
    [DllImport("msacm32.dll")]
    private static extern int acmStreamUnprepareHeader(nint stream, nint header, int flags);
    [DllImport("msacm32.dll")]
    private static extern int acmStreamClose(nint stream, int flags);

    public static unsafe byte[]? Unpack(string path)
    {
        if (!OperatingSystem.IsWindows()) return null;
        byte[] file;
        try { file = File.ReadAllBytes(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        if (Chunks(file) is not ({ } format, { } data) || BinaryPrimitives.ReadUInt16LittleEndian(format) == 1) return null;
        // WAVEFORMATEX is 18 bytes, followed by as many extra bytes as cbSize says.
        byte[] source = new byte[Math.Max(18, format.Length)];
        format.CopyTo(source);
        byte[] plain = new byte[18];
        BinaryPrimitives.WriteUInt16LittleEndian(plain, 1);
        nint stream = 0, header = 0, output = 0, input = 0;
        try
        {
            fixed (byte* from = source, to = plain)
            {
                if (acmFormatSuggest(0, (nint)from, (nint)to, plain.Length, FormatSuggestTag) != 0 ||
                    acmStreamOpen(out stream, 0, (nint)from, (nint)to, 0, 0, 0, StreamNonRealtime) != 0) return null;
            }
            if (acmStreamSize(stream, data.Length, out int room, 0) != 0 || room <= 0) return null;
            input = Marshal.AllocHGlobal(data.Length);
            output = Marshal.AllocHGlobal(room);
            header = Marshal.AllocHGlobal(HeaderSize);
            data.CopyTo(new Span<byte>((void*)input, data.Length));
            new Span<byte>((void*)header, HeaderSize).Clear();
            *(int*)header = HeaderSize;
            *(nint*)(header + 16) = input;
            *(int*)(header + 24) = data.Length;
            *(nint*)(header + 40) = output;
            *(int*)(header + 48) = room;
            if (acmStreamPrepareHeader(stream, header, 0) != 0) return null;
            int converted = acmStreamConvert(stream, header, ConvertStart | ConvertEnd);
            int made = *(int*)(header + 52);
            acmStreamUnprepareHeader(stream, header, 0);
            if (converted != 0 || made <= 0) return null;
            return Wave(plain, new ReadOnlySpan<byte>((void*)output, made));
        }
        finally
        {
            if (stream != 0) acmStreamClose(stream, 0);
            Marshal.FreeHGlobal(header);
            Marshal.FreeHGlobal(output);
            Marshal.FreeHGlobal(input);
        }
    }

    public static byte[]? Retimed(byte[] file, int tempo)
    {
        if (Chunks(file) is not ({ } format, { } data)) return null;
        int tag = BinaryPrimitives.ReadUInt16LittleEndian(format);
        if (tag == 0xFFFE && format.Length >= 26) tag = BinaryPrimitives.ReadUInt16LittleEndian(format.AsSpan(24));
        if (tag is not (1 or 3)) return null;
        byte[] wave = Wave(format, data);
        int rate = (int)Math.Max(1, Math.Round(BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(24)) * tempo / 100.0));
        BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(20), (ushort)tag);
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(24), rate);
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(28), rate * BinaryPrimitives.ReadUInt16LittleEndian(wave.AsSpan(32)));
        return wave;
    }

    private static (byte[]? Format, byte[]? Data) Chunks(byte[] file)
    {
        if (file.Length < 12 || !file.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !file.AsSpan(8, 4).SequenceEqual("WAVE"u8)) return (null, null);
        byte[]? format = null, data = null;
        for (int at = 12; at + 8 <= file.Length;)
        {
            int size = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(at + 4)), (uint)(file.Length - at - 8));
            if (file.AsSpan(at, 4).SequenceEqual("fmt "u8)) format = file.AsSpan(at + 8, size).ToArray();
            else if (file.AsSpan(at, 4).SequenceEqual("data"u8)) data = file.AsSpan(at + 8, size).ToArray();
            at += 8 + size + (size & 1);
        }
        return format is { Length: >= 16 } && data is { Length: > 0 } ? (format, data) : (null, null);
    }

    private static byte[] Wave(byte[] format, ReadOnlySpan<byte> sound)
    {
        var wave = new byte[44 + sound.Length];
        "RIFF"u8.CopyTo(wave);
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(4), 36 + sound.Length);
        "WAVEfmt "u8.CopyTo(wave.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(16), 16);
        format.AsSpan(0, 16).CopyTo(wave.AsSpan(20));
        "data"u8.CopyTo(wave.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(40), sound.Length);
        sound.CopyTo(wave.AsSpan(44));
        return wave;
    }
}
