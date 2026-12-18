namespace Ayumu_Yumeji.Lcf;

public static class Words
{
    public static bool SaysPatch { get; set; } = true;

    public static string Delta => SaysPatch ? "patch" : "delta";

    public static string TheDelta => SaysPatch ? "the patch" : "the delta";

    public static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    public static string Named(string[] names, int at) => at >= 0 && at < names.Length ? names[at] : at.ToString();

    public static readonly char[] Blanks = [' ', (char)0x3000];

    public static (string First, string After) Broken(string text, int fits)
    {
        if (fits > 1 && char.IsHighSurrogate(text[fits - 1])) fits--;
        int blank = text.LastIndexOfAny(Blanks, fits - 1);
        if (blank >= fits / 2 && blank > 0) fits = blank;
        return (text[..fits].TrimEnd(Blanks), text[fits..].TrimStart(Blanks));
    }

    public static string Listed(IEnumerable<string> names, int most = 8)
    {
        string[] all = [.. names];
        return all.Length <= most ? string.Join(", ", all) : $"{string.Join(", ", all.Take(most))} and {all.Length - most} more";
    }

    public static string Counted(int count, string one) =>
        count == 1 ? "1 " + one : one.EndsWith("ch", StringComparison.Ordinal) || one.EndsWith("sh", StringComparison.Ordinal) ||
                                  one.EndsWith('s') || one.EndsWith('x') ? $"{count} {one}es" : $"{count} {one}s";
}
