using System.Text;

namespace Ayumu_Yumeji.Lcf;

public static class TextPieces
{
    public const int Segments = 3;
    public const int FirstReference = 22;
    private const char FirstMark = '\u0001', LastMark = '\u0003';

    public static (int[] Modes, string[] Texts) Split(string text)
    {
        var modes = new int[Segments];
        var texts = new StringBuilder[Segments];
        for (int i = 0; i < Segments; i++) texts[i] = new StringBuilder();
        int at = -1;
        foreach (char c in text)
            if (c is >= FirstMark and <= LastMark)
            {
                if (++at < Segments) modes[at] = c - FirstMark;
            }
            else if (at is >= 0 and < Segments) texts[at].Append(c);
        return (modes, [.. texts.Select(t => t.ToString())]);
    }

    public static string Join(IReadOnlyList<int> modes, IReadOnlyList<string> texts) =>
        string.Concat(Enumerable.Range(0, Segments).Select(i => (char)(FirstMark + modes[i]) + texts[i]));

    public static string Reference(int id)
    {
        var text = new StringBuilder().Append((char)('@' + (id & 31)));
        for (id >>= 5; id > 0; id >>= 5) text.Insert(0, (char)('`' + (id & 31)));
        return text.ToString();
    }

    public static IEnumerable<(int Segment, int Mode, int Id)> References(int[] modes, string[] texts, int first)
    {
        for (int i = 0; i < Segments; i++)
            if (modes[i] != 0) yield return (i, modes[i], i == 0 ? first : Referred(texts[i]) ?? 0);
    }

    public static int? Referred(string text)
    {
        if (text.Length is 0 or > 6 || text[^1] is < '@' or > '_') return null;
        int id = text[^1] - '@';
        for (int i = 0; i < text.Length - 1; i++)
        {
            if (text[i] is < '`' or > '\u007f') return null;
            id += (text[i] - '`') << (text.Length - 1 - i) * 5;
        }
        return id;
    }

    public static int Length(string text) => text.EnumerateRunes().Count();

    public static string[] Cut(string text, IReadOnlyList<int> lengths)
    {
        var pieces = new string[lengths.Count];
        int at = 0;
        for (int i = 0; i < pieces.Length; i++)
        {
            int start = at;
            for (int left = Math.Max(0, lengths[i]); left > 0 && at < text.Length; left--) at += char.IsSurrogatePair(text, at) ? 2 : 1;
            pieces[i] = text[start..(i == pieces.Length - 1 ? text.Length : at)];
        }
        return pieces;
    }
}
