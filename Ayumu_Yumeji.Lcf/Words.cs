namespace Ayumu_Yumeji.Lcf;

public static class Words
{
    public static string Counted(int count, string one) =>
        count == 1 ? "1 " + one : one.EndsWith("ch", StringComparison.Ordinal) || one.EndsWith("sh", StringComparison.Ordinal) ||
                                  one.EndsWith('s') || one.EndsWith('x') ? $"{count} {one}es" : $"{count} {one}s";
}
