using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed class TextSearch
{
    private readonly bool[] _lead = new bool[256];
    private readonly byte[]? _needle;

    public TextSearch(string query, Encoding encoding)
    {
        if (!encoding.IsSingleByte && encoding.CodePage != Encoding.UTF8.CodePage)
        {
            var decoder = encoding.GetDecoder();
            for (int b = 0x80; b < 0x100; b++)
            {
                decoder.Reset();
                _lead[b] = decoder.GetCharCount([(byte)b], flush: false) == 0;
            }
        }
        if (Transcode.Fits(query, encoding)) _needle = Folded(encoding.GetBytes(query));
    }

    public bool In(ReadOnlySpan<byte> text)
    {
        for (int at = 0; _needle != null && at <= text.Length - _needle.Length; at += _lead[text[at]] ? 2 : 1)
            if (StartsWith(text[at..], _needle)) return true;
        return false;
    }

    private bool StartsWith(ReadOnlySpan<byte> text, byte[] needle)
    {
        bool trail = false;
        for (int i = 0; i < needle.Length; i++)
        {
            if ((trail ? text[i] : Fold(text[i])) != needle[i]) return false;
            trail = !trail && _lead[text[i]];
        }
        return true;
    }

    private byte[] Folded(byte[] bytes)
    {
        bool trail = false;
        for (int i = 0; i < bytes.Length; i++)
        {
            bool lead = !trail && _lead[bytes[i]];
            if (!trail) bytes[i] = Fold(bytes[i]);
            trail = lead;
        }
        return bytes;
    }

    private static byte Fold(byte b) => b is >= (byte)'A' and <= (byte)'Z' ? (byte)(b + 32) : b;
}
