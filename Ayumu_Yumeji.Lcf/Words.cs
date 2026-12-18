namespace Ayumu_Yumeji.Lcf;

public static class Words
{
    public static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    public static string Listed(IEnumerable<string> names, int most = 8)
    {
        string[] all = [.. names];
        return all.Length <= most ? string.Join(", ", all) : $"{string.Join(", ", all.Take(most))} and {all.Length - most} more";
    }

    public static string Counted(int count, string one) =>
        count == 1 ? "1 " + one : one.EndsWith("ch", StringComparison.Ordinal) || one.EndsWith("sh", StringComparison.Ordinal) ||
                                  one.EndsWith('s') || one.EndsWith('x') ? $"{count} {one}es" : $"{count} {one}s";
}
