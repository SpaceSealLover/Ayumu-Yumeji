namespace Ayumu_Yumeji.Lcf;

internal static class CommandExpressions
{
    private readonly record struct Place(int At, int Length, bool Many, bool Counted = false, int Anchor = -1);

    public static IEnumerable<ExpressionUses> Of(EventCommand c) =>
        Locate(c).Select(place => ManiacExpression.Uses(c.Args.AsSpan(place.At, place.Length), place.Many));

    public static int[]? Renumbered(EventCommand c, Func<ExpressionKind, int, int> number)
    {
        var result = new List<int>();
        bool changed = false;
        int from = 0;
        foreach (var place in Locate(c).OrderBy(place => place.At))
        {
            if (place.At < from) return null;
            var moved = ManiacExpression.Renumber(c.Args.AsSpan(place.At, place.Length), place.Many, number);
            changed |= moved != null;
            result.AddRange(c.Args.AsSpan(from, place.At - from));
            int start = result.Count;
            result.AddRange(moved ?? c.Args[place.At..(place.At + place.Length)]);
            from = place.At + place.Length;
            if (!place.Counted) continue;
            int count = start - 1;
            result[count] = result.Count - start;
            if (place.Anchor >= 0) result[place.Anchor] = count;
        }
        result.AddRange(c.Args.AsSpan(from));
        return changed ? [.. result] : null;
    }

    private static IEnumerable<Place> Locate(EventCommand c)
    {
        var args = c.Args;
        switch (c.Code)
        {
            case Cmd.Variable:
                if (c.Arg(4) == 21 && Fits(args, 6, c.Arg(5))) yield return new Place(6, c.Arg(5), false, true);
                if (c.Arg(0) == 4 && c.Arg(1) is >= 0 and var held && Fits(args, held + 1, c.Arg(held))) yield return new Place(held + 1, c.Arg(held), false, true, 1);
                break;
            case Cmd.Branch when c.Arg(0) == 16 && Fits(args, 6, args.Length - 6):
                yield return new Place(6, args.Length - 6, false);
                break;
            case Cmd.CallCommand when (c.Arg(0) >> 4 & 15) == 4 && Fits(args, 5, args.Length - 5):
                yield return new Place(5, args.Length - 5, true);
                break;
        }
    }

    private static bool Fits(int[] args, int at, int length) => at >= 1 && length >= 0 && at + length <= args.Length;
}
