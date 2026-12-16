namespace Ayumu_Yumeji.Lcf;

public sealed class NumberAllocator
{
    private readonly HashSet<int> _variables = [];

    public int Variable(Database db, GameIndex? index, IEnumerable<Map> unsaved, NumberRange? range = null)
    {
        var taken = Taken(db, index, unsaved, switches: false);
        if (range is { VariableTo: > 0 })
            for (int id = Math.Max(1, range.VariableFrom); id <= range.VariableTo; id++)
                if ((id >= db.VariableNames.Length || db.VariableNames[id].Length == 0) && !taken.Contains(id) && !_variables.Contains(id)) return id;
        return Pick(db.VariableNames, taken, _variables);
    }

    public void UseVariable(int id) => _variables.Add(id);

    private static int Pick(IReadOnlyList<string> names, HashSet<int> taken, HashSet<int> given)
    {
        for (int id = 1; id < names.Count; id++)
            if (names[id].Length == 0 && !taken.Contains(id) && !given.Contains(id)) return id;
        int next = Math.Max(1, names.Count);
        while (taken.Contains(next) || given.Contains(next)) next++;
        return next;
    }

    private static HashSet<int> Taken(Database db, GameIndex? index, IEnumerable<Map> unsaved, bool switches)
    {
        var taken = new HashSet<int>();
        var live = GameIndex.Of(unsaved, db.CommonEvents, db.Encoding);
        int count = switches ? db.SwitchCount : db.VariableCount;
        foreach (var of in (ReadOnlySpan<GameIndex?>)[index, live])
            if (of != null) taken.UnionWith(Used(of, switches, count));
        return taken;
    }

    internal static HashSet<int> Used(GameIndex index, bool switches, int count)
    {
        var taken = new HashSet<int>(switches ? index.Switches.Keys : index.Variables.Keys);
        foreach (var range in switches ? index.SwitchRanges : index.VariableRanges) AddRange(taken, range.First, range.Last);
        Pointed(index, taken, Math.Max(count, taken.Count > 0 ? taken.Max() : 0));
        return taken;
    }

    private static void Pointed(GameIndex index, HashSet<int> taken, int reach)
    {
        var pointers = new HashSet<int>();
        foreach (var (variable, uses) in index.Variables)
            if (uses.Exists(use => use.Kind == UseKind.Pointer)) pointers.Add(variable);
        if (pointers.Count == 0) return;
        foreach (var a in index.Assignments)
        {
            if (a.ByPointer || a.Op != 0 || a.Operand is not (0 or 3)) continue;
            int first = Math.Min(a.First, a.Last), last = Math.Max(a.First, a.Last);
            bool points = false;
            if ((long)last - first < 1000)
                for (int variable = first; !points && variable <= last; variable++) points = pointers.Contains(variable);
            else points = pointers.Any(p => first <= p && p <= last);
            if (!points) continue;
            int low = Math.Min(a.X, a.Operand == 3 ? a.Y : a.X), high = Math.Max(a.X, a.Operand == 3 ? a.Y : a.X);
            if (low <= reach) AddRange(taken, low, Math.Min(high, reach));
        }
    }

    private static void AddRange(HashSet<int> taken, int from, int to)
    {
        if (from > to) (from, to) = (to, from);
        from = Math.Max(from, 1);
        to = Math.Min(to, from + 100_000);
        for (int id = from; id <= to; id++) taken.Add(id);
    }
}
