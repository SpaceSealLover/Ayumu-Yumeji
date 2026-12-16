namespace Ayumu_Yumeji.Lcf;

public readonly record struct LinkState(int A, int B, WayKind Kind, bool Forth, bool Back);

public sealed class GraphDiff
{
    public required LinkState[] Added { get; init; }
    public required LinkState[] Removed { get; init; }
    public required LinkState[] Changed { get; init; }
    public required int[] OnlyHere { get; init; }
    public required (int Map, string Label)[] OnlyThere { get; init; }
}

public static class GraphCompare
{
    private static LinkState StateOf(MapGraph graph, MapPair pair) =>
        new(graph.Ids[pair.A], graph.Ids[pair.B], KindOf(pair), pair.Forth.Any, pair.Back.Any);

    public static WayKind KindOf(MapPair pair) =>
        !pair.Forth.Any ? pair.Back.Kind : !pair.Back.Any ? pair.Forth.Kind : pair.Forth.Kind < pair.Back.Kind ? pair.Forth.Kind : pair.Back.Kind;

    private static bool Same(Guard a, Guard b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a.Odds != b.Odds || !a.Needs.AsSpan().SequenceEqual(b.Needs) || a.Unless.Length != b.Unless.Length) return false;
        for (int i = 0; i < a.Unless.Length; i++)
            if (!a.Unless[i].AsSpan().SequenceEqual(b.Unless[i])) return false;
        return true;
    }

    private static bool SameWay(MapGraph here, MapWay a, MapGraph there, MapWay b)
    {
        if (a.Any != b.Any) return false;
        if (!a.Any) return true;
        return a.Kind == b.Kind && a.Count == b.Count && Same(here.Guards[a.First.Guard], there.Guards[b.First.Guard]);
    }

    public static GraphDiff Compare(MapGraph here, MapGraph there, CancellationToken cancel = default)
    {
        var thereOf = new Dictionary<(int, int), MapPair>(there.Pairs.Length);
        foreach (var pair in there.Pairs) thereOf[(there.Ids[pair.A], there.Ids[pair.B])] = pair;
        var added = new List<LinkState>();
        var changed = new List<LinkState>();
        var seen = new HashSet<(int, int)>();
        foreach (var pair in here.Pairs)
        {
            var key = (here.Ids[pair.A], here.Ids[pair.B]);
            if (!thereOf.TryGetValue(key, out var other)) added.Add(StateOf(here, pair));
            else
            {
                seen.Add(key);
                if (!SameWay(here, pair.Forth, there, other.Forth) || !SameWay(here, pair.Back, there, other.Back)) changed.Add(StateOf(here, pair));
            }
            cancel.ThrowIfCancellationRequested();
        }
        var removed = new List<LinkState>();
        foreach (var (key, pair) in thereOf)
            if (!seen.Contains(key)) removed.Add(StateOf(there, pair));
        removed.Sort((x, y) => (x.A, x.B).CompareTo((y.A, y.B)));
        var onlyHere = here.Ids.Where(id => there.NodeOf(id) < 0).ToArray();
        var onlyThere = there.Ids.Where(id => here.NodeOf(id) < 0).Select(id => (id, there.Label(there.NodeOf(id)))).ToArray();
        return new GraphDiff { Added = [.. added], Removed = [.. removed], Changed = [.. changed], OnlyHere = onlyHere, OnlyThere = onlyThere };
    }
}
