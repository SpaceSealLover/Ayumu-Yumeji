namespace Ayumu_Yumeji.Core;

internal static class Flags
{
    public static int Mask(IEnumerable<string>? names, Func<string, int> bit)
    {
        int mask = 0;
        foreach (string name in names ?? [])
            mask |= bit(name.Trim().ToLowerInvariant());
        return mask;
    }

    public static List<string> Values(string[] all, int mask, Func<string, int> bit) => [.. all.Where(name => (mask & bit(name)) != 0)];
}
