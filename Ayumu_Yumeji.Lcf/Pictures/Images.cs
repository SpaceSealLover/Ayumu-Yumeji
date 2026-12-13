using System.Buffers.Binary;
using System.IO.Compression;

namespace Ayumu_Yumeji.Lcf;

public sealed class Picture(int width, int height, uint[] pixels)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public uint[] Pixels { get; } = pixels;

    public static uint Rgba(byte r, byte g, byte b, byte a = 255) => (uint)(r | g << 8 | b << 16 | a << 24);

    public static uint Over(uint top, uint under, uint alpha)
    {
        if (under >> 24 == 0) return top & 0xFFFFFFu | alpha << 24;
        uint rest = 255 - alpha;
        return ((top & 0xFF) * alpha + (under & 0xFF) * rest) / 255 | ((top >> 8 & 0xFF) * alpha + (under >> 8 & 0xFF) * rest) / 255 << 8 |
               ((top >> 16 & 0xFF) * alpha + (under >> 16 & 0xFF) * rest) / 255 << 16 | 0xFF000000u;
    }

    public Picture HueShifted(int degrees)
    {
        degrees = (degrees % 360 + 360) % 360;
        if (degrees == 0) return this;
        var shifted = new uint[Pixels.Length];
        for (int i = 0; i < Pixels.Length; i++)
        {
            uint pixel = Pixels[i];
            int r = (int)(pixel & 0xFF), g = (int)(pixel >> 8 & 0xFF), b = (int)(pixel >> 16 & 0xFF);
            int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), chroma = max - min;
            if (chroma == 0)
            {
                shifted[i] = pixel;
                continue;
            }
            float hue = max == r ? (g - b) / (float)chroma % 6f : max == g ? (b - r) / (float)chroma + 2f : (r - g) / (float)chroma + 4f;
            hue = ((hue * 60f + degrees) % 360f + 360f) % 360f / 60f;
            float c = chroma, x = c * (1f - MathF.Abs(hue % 2f - 1f));
            (float tr, float tg, float tb) = (int)hue switch
            {
                0 => (c, x, 0f), 1 => (x, c, 0f), 2 => (0f, c, x), 3 => (0f, x, c), 4 => (x, 0f, c), _ => (c, 0f, x),
            };
            shifted[i] = Rgba((byte)MathF.Round(tr + min), (byte)MathF.Round(tg + min), (byte)MathF.Round(tb + min), (byte)(pixel >> 24));
        }
        return new Picture(Width, Height, shifted);
    }

    public Picture Scaled(int num, int den)
    {
        int width = Width * num / den, height = Height * num / den;
        var scaled = new uint[width * height];
        uint samples = (uint)(den * den);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                uint r = 0, g = 0, b = 0, a = 0;
                for (int v = y * den; v < (y + 1) * den; v++)
                    for (int u = x * den; u < (x + 1) * den; u++)
                    {
                        uint pixel = Pixels[v / num * Width + u / num], alpha = pixel >> 24;
                        r += (pixel & 0xFF) * alpha;
                        g += (pixel >> 8 & 0xFF) * alpha;
                        b += (pixel >> 16 & 0xFF) * alpha;
                        a += alpha;
                    }
                if (a > 0) scaled[y * width + x] = r / a | g / a << 8 | b / a << 16 | a / samples << 24;
            }
        return new Picture(width, height, scaled);
    }
}

public static class PictureFile
{
    // keyed makes palette entry 0 transparent, as the engine does for chipsets, charsets and keyed pictures.
    public static Picture? Load(string path, bool keyed)
    {
        byte[] data;
        try { data = File.ReadAllBytes(path); }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        return Decode(data, keyed);
    }

    public static Picture? Decode(byte[] data, bool keyed)
    {
        try
        {
            if (data.Length > 8 && data[0] == 0x89 && data[1] == 'P' && data[2] == 'N' && data[3] == 'G') return Png(data, keyed);
            if (data.Length > 8 && data[0] == 'X' && data[1] == 'Y' && data[2] == 'Z' && data[3] == '1') return Xyz(data, keyed);
            if (data.Length > 26 && data[0] == 'B' && data[1] == 'M') return Bmp(data, keyed);
        }
        catch (Exception ex) when (ex is InvalidDataException or IndexOutOfRangeException or ArgumentException or OverflowException)
        {
        }
        return null;
    }

    private static void CheckSize(int width, int height)
    {
        if (width <= 0 || height <= 0 || width > FileLimits.PictureSide || height > FileLimits.PictureSide)
            throw new InvalidDataException("The picture's size is out of range.");
    }

    private static Picture Xyz(byte[] data, bool keyed)
    {
        int width = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(4));
        int height = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(6));
        CheckSize(width, height);
        byte[] raw = Inflate(data.AsSpan(8), 768 + width * height);
        var palette = new uint[256];
        for (int i = 0; i < 256; i++) palette[i] = Picture.Rgba(raw[i * 3], raw[i * 3 + 1], raw[i * 3 + 2]);
        if (keyed) palette[0] &= 0x00FFFFFF;
        var pixels = new uint[width * height];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = palette[raw[768 + i]];
        return new Picture(width, height, pixels);
    }

    // Keeps the XYZ palette order, since the engine treats the first colour as transparent.
    public static byte[]? XyzToPng(byte[] data)
    {
        if (data.Length <= 8 || data[0] != 'X' || data[1] != 'Y' || data[2] != 'Z' || data[3] != '1') return null;
        try
        {
            int width = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(4));
            int height = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(6));
            CheckSize(width, height);
            byte[] raw = Inflate(data.AsSpan(8), 768 + width * height);
            return PngWriter.EncodeIndexed(raw.AsSpan(768), raw.AsSpan(0, 768), width, height);
        }
        catch (Exception ex) when (ex is InvalidDataException or IndexOutOfRangeException or ArgumentException or OverflowException)
        {
            return null;
        }
    }

    public static byte[] EncodeXyz(ReadOnlySpan<byte> indices, ReadOnlySpan<byte> palette, int width, int height)
    {
        using var file = new MemoryStream();
        file.Write("XYZ1"u8);
        Span<byte> size = stackalloc byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(size, (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(size[2..], (ushort)height);
        file.Write(size);
        using (var deflate = new ZLibStream(file, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(palette);
            deflate.Write(indices);
        }
        return file.ToArray();
    }

    private static byte[] Inflate(ReadOnlySpan<byte> zlib, int expected)
    {
        using var source = new MemoryStream(zlib.ToArray());
        using var inflate = new ZLibStream(source, CompressionMode.Decompress);
        var raw = new byte[expected];
        int read = 0;
        while (read < expected)
        {
            int n = inflate.Read(raw, read, expected - read);
            if (n == 0) break;
            read += n;
        }
        if (read < expected) throw new InvalidDataException("The picture file is incomplete.");
        return raw;
    }

    private static Picture Bmp(byte[] data, bool keyed)
    {
        int offset = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(10));
        int header = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(14));
        int width, height, bits, compression = 0, used = 0;
        if (header == 12)
        {
            width = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(18));
            height = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(20));
            bits = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(24));
        }
        else
        {
            width = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(18));
            height = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(22));
            bits = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(28));
            compression = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(30));
            used = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(46));
        }
        bool topDown = height < 0;
        height = Math.Abs(height);
        CheckSize(width, height);
        if (compression != 0 || bits is not (1 or 4 or 8 or 24 or 32)) throw new InvalidDataException("Unsupported bitmap.");

        var palette = new uint[256];
        if (bits <= 8)
        {
            int entry = header == 12 ? 3 : 4, count = used > 0 ? Math.Min(used, 256) : 1 << bits, at = 14 + header;
            for (int i = 0; i < count && at + i * entry + 2 < data.Length; i++)
                palette[i] = Picture.Rgba(data[at + i * entry + 2], data[at + i * entry + 1], data[at + i * entry]);
            if (keyed) palette[0] &= 0x00FFFFFF;
        }

        int stride = (width * bits + 31) / 32 * 4;
        var pixels = new uint[width * height];
        for (int y = 0; y < height; y++)
        {
            int row = offset + (topDown ? y : height - 1 - y) * stride;
            for (int x = 0; x < width; x++)
                pixels[y * width + x] = bits switch
                {
                    1 => palette[data[row + x / 8] >> (7 - x % 8) & 1],
                    4 => palette[data[row + x / 2] >> (x % 2 == 0 ? 4 : 0) & 15],
                    8 => palette[data[row + x]],
                    24 => Picture.Rgba(data[row + x * 3 + 2], data[row + x * 3 + 1], data[row + x * 3]),
                    _ => Picture.Rgba(data[row + x * 4 + 2], data[row + x * 4 + 1], data[row + x * 4]),
                };
        }
        return new Picture(width, height, pixels);
    }

    private static Picture Png(byte[] data, bool keyed)
    {
        int width = 0, height = 0, depth = 0, colorType = 0, interlace = 0;
        var palette = new uint[256];
        byte[]? alpha = null;
        using var idat = new MemoryStream();
        int pos = 8;
        while (pos + 8 <= data.Length)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(pos));
            string type = System.Text.Encoding.ASCII.GetString(data, pos + 4, 4);
            int body = pos + 8;
            if (length < 0 || body + length > data.Length) break;
            switch (type)
            {
                case "IHDR":
                    width = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(body));
                    height = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(body + 4));
                    (depth, colorType, interlace) = (data[body + 8], data[body + 9], data[body + 12]);
                    break;
                case "PLTE":
                    for (int i = 0; i < length / 3 && i < 256; i++)
                        palette[i] = Picture.Rgba(data[body + i * 3], data[body + i * 3 + 1], data[body + i * 3 + 2]);
                    break;
                case "tRNS":
                    alpha = data.AsSpan(body, length).ToArray();
                    break;
                case "IDAT":
                    idat.Write(data, body, length);
                    break;
            }
            if (type == "IEND") break;
            pos = body + length + 4;
        }
        CheckSize(width, height);
        int channels = colorType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => throw new InvalidDataException("Unknown PNG colour type.") };
        if (depth is not (1 or 2 or 4 or 8 or 16)) throw new InvalidDataException("Unknown PNG bit depth.");

        if (colorType == 3)
        {
            if (alpha != null && !keyed)
                for (int i = 0; i < alpha.Length && i < 256; i++) palette[i] = palette[i] & 0x00FFFFFF | (uint)alpha[i] << 24;
            if (keyed) palette[0] &= 0x00FFFFFF;
        }

        int bitsPerPixel = channels * depth, bytesPerPixel = Math.Max(1, bitsPerPixel / 8);
        var pixels = new uint[width * height];
        using var source = new MemoryStream(idat.GetBuffer(), 0, (int)idat.Length);
        using var inflate = new ZLibStream(source, CompressionMode.Decompress);

        if (interlace == 0)
        {
            ReadPass(inflate, width, height, bitsPerPixel, bytesPerPixel,
                     (x, y, row) => pixels[y * width + x] = Pixel(row, x, depth, colorType, palette, alpha));
        }
        else
        {
            ReadOnlySpan<int> startX = [0, 4, 0, 2, 0, 1, 0], startY = [0, 0, 4, 0, 2, 0, 1],
                              stepX = [8, 8, 4, 4, 2, 2, 1], stepY = [8, 8, 8, 4, 4, 2, 2];
            for (int pass = 0; pass < 7; pass++)
            {
                int sx = startX[pass], sy = startY[pass], dx = stepX[pass], dy = stepY[pass];
                int w = (width - sx + dx - 1) / dx, h = (height - sy + dy - 1) / dy;
                if (w <= 0 || h <= 0) continue;
                ReadPass(inflate, w, h, bitsPerPixel, bytesPerPixel,
                         (x, y, row) => pixels[(sy + y * dy) * width + sx + x * dx] = Pixel(row, x, depth, colorType, palette, alpha));
            }
        }
        return new Picture(width, height, pixels);
    }

    private delegate void PutPixel(int x, int y, byte[] row);

    private static void ReadPass(Stream inflate, int width, int height, int bitsPerPixel, int bytesPerPixel, PutPixel put)
    {
        int stride = (width * bitsPerPixel + 7) / 8;
        byte[] row = new byte[stride], prev = new byte[stride];
        for (int y = 0; y < height; y++)
        {
            int filter = inflate.ReadByte();
            if (filter < 0) throw new InvalidDataException("The PNG file is incomplete.");
            int read = 0;
            while (read < stride)
            {
                int n = inflate.Read(row, read, stride - read);
                if (n == 0) throw new InvalidDataException("The PNG file is incomplete.");
                read += n;
            }
            for (int i = 0; i < stride; i++)
            {
                int a = i >= bytesPerPixel ? row[i - bytesPerPixel] : 0, b = prev[i], c = i >= bytesPerPixel ? prev[i - bytesPerPixel] : 0;
                row[i] = (byte)(row[i] + filter switch
                {
                    1 => a,
                    2 => b,
                    3 => (a + b) / 2,
                    4 => Paeth(a, b, c),
                    _ => 0,
                });
            }
            for (int x = 0; x < width; x++) put(x, y, row);
            (row, prev) = (prev, row);
        }
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static uint Pixel(byte[] row, int x, int depth, int colorType, uint[] palette, byte[]? alpha)
    {
        int Sample(int index)
        {
            if (depth == 8) return row[index];
            if (depth == 16) return row[index * 2];
            int shift = 8 - depth - index * depth % 8;
            int value = row[index * depth / 8] >> shift & (1 << depth) - 1;
            return colorType == 3 ? value : value * 255 / ((1 << depth) - 1);
        }
        switch (colorType)
        {
            case 3:
                return palette[Sample(x)];
            case 0:
            {
                int g = Sample(x);
                bool clear = alpha is { Length: >= 2 } && depth <= 8 && (alpha[1] * 255 / Math.Max(1, (1 << depth) - 1)) == g;
                return Picture.Rgba((byte)g, (byte)g, (byte)g, clear ? (byte)0 : (byte)255);
            }
            case 2:
            {
                byte r = (byte)Sample(x * 3), g = (byte)Sample(x * 3 + 1), b = (byte)Sample(x * 3 + 2);
                bool clear = alpha is { Length: >= 6 } && depth == 8 && alpha[1] == r && alpha[3] == g && alpha[5] == b;
                return Picture.Rgba(r, g, b, clear ? (byte)0 : (byte)255);
            }
            case 4:
            {
                int g = Sample(x * 2);
                return Picture.Rgba((byte)g, (byte)g, (byte)g, (byte)Sample(x * 2 + 1));
            }
            default:
                return Picture.Rgba((byte)Sample(x * 4), (byte)Sample(x * 4 + 1), (byte)Sample(x * 4 + 2), (byte)Sample(x * 4 + 3));
        }
    }
}

public static class PngWriter
{
    public static void Save(string path, uint[] pixels, int width, int height) => File.WriteAllBytes(path, Encode(pixels, width, height));

    public static byte[] Encode(uint[] pixels, int width, int height)
    {
        using var raw = new MemoryStream();
        using (var deflate = new ZLibStream(raw, CompressionLevel.Fastest, leaveOpen: true))
        {
            var row = new byte[width * 4 + 1];
            for (int y = 0; y < height; y++)
            {
                Buffer.BlockCopy(pixels, y * width * 4, row, 1, width * 4);
                deflate.Write(row);
            }
        }
        using var png = new MemoryStream();
        png.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9]) = (8, 6);
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", raw.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    public static byte[] EncodeIndexed(ReadOnlySpan<byte> indices, ReadOnlySpan<byte> palette, int width, int height)
    {
        using var raw = new MemoryStream();
        using (var deflate = new ZLibStream(raw, CompressionLevel.Fastest, leaveOpen: true))
        {
            for (int y = 0; y < height; y++)
            {
                deflate.WriteByte(0);
                deflate.Write(indices.Slice(y * width, width));
            }
        }
        using var png = new MemoryStream();
        png.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9]) = (8, 3);
        Chunk(png, "IHDR", header);
        Chunk(png, "PLTE", palette.ToArray());
        Chunk(png, "IDAT", raw.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void Chunk(Stream to, string type, byte[] data)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
        to.Write(word);
        byte[] name = System.Text.Encoding.ASCII.GetBytes(type);
        to.Write(name);
        to.Write(data);
        uint crc = Crc(Crc(0xFFFFFFFF, name), data) ^ 0xFFFFFFFF;
        BinaryPrimitives.WriteUInt32BigEndian(word, crc);
        to.Write(word);
    }

    private static readonly uint[] CrcTable = MakeCrcTable();

    private static uint[] MakeCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ c >> 1 : c >> 1;
            table[n] = c;
        }
        return table;
    }

    private static uint Crc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (byte b in data) crc = CrcTable[(crc ^ b) & 0xFF] ^ crc >> 8;
        return crc;
    }
}
