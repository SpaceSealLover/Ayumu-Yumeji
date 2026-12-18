namespace Ayumu_Yumeji.Lcf;

public enum DiffKind { Same, Changed, Apart }

public readonly record struct DiffRow(int Left, int Right, DiffKind Kind);

public static class LineDiff
{
    private sealed class SameLine : IEqualityComparer<EventCommand>
    {
        public bool Equals(EventCommand? a, EventCommand? b) => a != null && b != null && a.Same(b);

        public int GetHashCode(EventCommand c)
        {
            var hash = new HashCode();
            hash.Add(c.Code);
            hash.Add(c.Indent);
            hash.AddBytes(c.RawText);
            foreach (int arg in c.Args) hash.Add(arg);
            return hash.ToHashCode();
        }
    }

    private static readonly SameLine Lines = new();

    public static List<DiffRow> Commands(EventCommand[] left, EventCommand[] right) => Rows(left, right, Lines, c => (c.Code, c.Indent));

    public static List<DiffRow> Pages(IReadOnlyList<EventPage> left, IReadOnlyList<EventPage> right) =>
        Rows([.. left.Select(page => Convert.ToBase64String(page.Contents()))], [.. right.Select(page => Convert.ToBase64String(page.Contents()))], StringComparer.Ordinal, _ => 0);

    public static bool[] Holds(EventCommand[] lines, EventCommand[] other) => [.. Pairs(lines, other, Lines).Select(pair => pair >= 0)];

    private static List<DiffRow> Rows<T, TKind>(T[] left, T[] right, IEqualityComparer<T> same, Func<T, TKind> kind) where T : notnull where TKind : notnull
    {
        var rows = new List<DiffRow>();
        foreach (var (l, at, r, to, paired) in Stretches(left, right, same))
        {
            Between(rows, l, r, [.. left[l..at].Select(kind)], [.. right[r..to].Select(kind)]);
            if (paired) rows.Add(new(at, to, DiffKind.Same));
        }
        return rows;
    }

    private static void Between<TKind>(List<DiffRow> rows, int leftFrom, int rightFrom, TKind[] left, TKind[] right) where TKind : notnull
    {
        foreach (var (l, at, r, to, paired) in Stretches(left, right, EqualityComparer<TKind>.Default))
        {
            for (int k = 0; k < Math.Max(at - l, to - r); k++)
                rows.Add(new(l + k < at ? leftFrom + l + k : -1, r + k < to ? rightFrom + r + k : -1, DiffKind.Apart));
            if (paired) rows.Add(new(leftFrom + at, rightFrom + to, DiffKind.Changed));
        }
    }

    private static IEnumerable<(int Left, int LeftEnd, int Right, int RightEnd, bool Paired)> Stretches<T>(T[] left, T[] right, IEqualityComparer<T> same) where T : notnull
    {
        int l = 0, r = 0;
        int[] pairs = Pairs(left, right, same);
        for (int at = 0; at <= left.Length; at++)
        {
            bool paired = at < left.Length;
            if (paired && pairs[at] < 0) continue;
            int to = paired ? pairs[at] : right.Length;
            yield return (l, at, r, to, paired);
            (l, r) = (at + 1, to + 1);
        }
    }

    private static int[] Pairs<T>(T[] left, T[] right, IEqualityComparer<T> same) where T : notnull
    {
        var ids = new Dictionary<T, int>(same);
        int Id(T line) => ids.TryGetValue(line, out int id) ? id : ids[line] = ids.Count;
        int[] a = [.. left.Select(Id)], b = [.. right.Select(Id)];
        var (inLeft, inRight) = (a.ToHashSet(), b.ToHashSet());
        int[] fromLeft = [.. Enumerable.Range(0, a.Length).Where(at => inRight.Contains(a[at]))], fromRight = [.. Enumerable.Range(0, b.Length).Where(at => inLeft.Contains(b[at]))];
        var pairs = new int[a.Length];
        Array.Fill(pairs, -1);
        Match([.. fromLeft.Select(at => a[at])], 0, [.. fromRight.Select(at => b[at])], 0, (l, r) => pairs[fromLeft[l]] = fromRight[r]);
        return pairs;
    }

    private static void Match(ReadOnlySpan<int> a, int from, ReadOnlySpan<int> b, int to, Action<int, int> pair)
    {
        while (a.Length > 0 && b.Length > 0 && a[0] == b[0])
        {
            pair(from++, to++);
            a = a[1..];
            b = b[1..];
        }
        while (a.Length > 0 && b.Length > 0 && a[^1] == b[^1])
        {
            pair(from + a.Length - 1, to + b.Length - 1);
            a = a[..^1];
            b = b[..^1];
        }
        if (a.Length == 0 || b.Length == 0) return;
        var (x, y) = MyersMiddle(a, b);
        Match(a[..x], from, b[..y], to, pair);
        Match(a[x..], from + x, b[y..], to + y, pair);
    }

    private static (int X, int Y) MyersMiddle(ReadOnlySpan<int> a, ReadOnlySpan<int> b)
    {
        int n = a.Length, m = b.Length, skew = n - m, most = (n + m + 1) / 2;
        bool odd = (skew & 1) != 0;
        int[] forth = new int[2 * most + 2], back = new int[2 * most + 2];
        for (int d = 0; ; d++)
        {
            for (int k = -d; k <= d; k += 2)
            {
                int x = Step(forth, most, d, k), y = x - k;
                while (x < n && y < m && a[x] == b[y]) (x, y) = (x + 1, y + 1);
                forth[most + k] = x;
                if (odd && Math.Abs(skew - k) < d && x + back[most + skew - k] >= n) return (x, y);
            }
            for (int k = -d; k <= d; k += 2)
            {
                int x = Step(back, most, d, k), y = x - k;
                while (x < n && y < m && a[n - 1 - x] == b[m - 1 - y]) (x, y) = (x + 1, y + 1);
                back[most + k] = x;
                if (!odd && Math.Abs(skew - k) <= d && x + forth[most + skew - k] >= n) return (n - x, m - y);
            }
        }
    }

    private static int Step(int[] furthest, int middle, int d, int k) =>
        k == -d || k != d && furthest[middle + k - 1] < furthest[middle + k + 1] ? d == 0 ? 0 : furthest[middle + k + 1] : furthest[middle + k - 1] + 1;
}
