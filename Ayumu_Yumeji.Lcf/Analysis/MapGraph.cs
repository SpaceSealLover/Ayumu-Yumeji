using System.Diagnostics;

namespace Ayumu_Yumeji.Lcf;

public enum WayKind : byte { Free, Chance, Conditional, Uncertain }

public readonly record struct WayTeleport(CommandPlace At, int X, int Y, int Through, int Guard, bool Several, int Times = 1)
{
    public WayKind Kind(Guard[] guards) => KindOf(guards, Guard, Several);

    public static WayKind KindOf(Guard[] guards, int guard, bool several) =>
        guards[guard].Odds.Chance ? WayKind.Chance
        : several || !guards[guard].Checkable ? WayKind.Uncertain : guards[guard].Any ? WayKind.Conditional : WayKind.Free;
}

public readonly record struct MapWay(int Count, WayKind Kind, WayTeleport[] Teleports)
{
    public bool Any => Count > 0;
    public WayTeleport First => Teleports[0];
}

public readonly record struct MapPair(int A, int B, MapWay Forth, MapWay Back)
{
    public bool Any => Forth.Any || Back.Any;
    public bool TwoWay => Forth.Any && Back.Any;

    public int Other(int node) => node == A ? B : A;

    public MapWay From(int node) => node == A ? Forth : Back;
    public MapWay To(int node) => node == A ? Back : Forth;
}

public sealed partial class MapGraph
{
    public Guard[] Guards { get; private init; } = [Guard.None];
    private Lead[][] _leadsFrom = [], _leadsInto = [];
    public int[] Ids { get; private init; } = [];
    public string[] Names { get; private init; } = [];
    private string[] _labels = [];
    private bool[] _debugRooms = [];
    public (int Events, int Width, int Height)[] Sizes { get; private init; } = [];
    public int[] Chipsets { get; private init; } = [];
    public int[] Folders { get; private init; } = [];
    public int[] TreeOrder { get; private init; } = [];
    public int[] TreeDepth { get; private init; } = [];
    public (int X, int Y)[] Arrivals { get; private init; } = [];
    public int[] VariableTeleports { get; private init; } = [];
    public MapPair[] Pairs { get; private set; } = [];
    public int[] Distances { get; private set; } = [];
    public int[] Before { get; private set; } = [];
    public int[] Groups { get; private init; } = [];
    public int[] GroupSizes { get; private set; } = [];
    public int Start { get; private init; } = -1;
    public int Center { get; private set; } = -1;
    public int Farthest { get; private set; }
    public int Reached { get; private set; }
    public int Unlinked { get; private set; }

    private static Lead[][] Sorted(List<Lead>?[] lists) => [.. lists.Select(list => MapLeads.Sorted(list ?? []))];

    private Dictionary<int, int> _nodes = [];
    private int[] _first = [], _near = [];

    public int Count => Ids.Length;

    public int NodeOf(int map) => _nodes.GetValueOrDefault(map, -1);

    public ReadOnlySpan<int> PairsOf(int node) => _near.AsSpan(_first[node], _first[node + 1] - _first[node]);

    public int Degree(int node) => _first[node + 1] - _first[node];

    public bool Linked(int node)
    {
        foreach (int p in PairsOf(node))
            if (Pairs[p].Any) return true;
        return false;
    }

    public string Label(int node) => _labels[node];

    public string Caption(int node) => Names[node].Length > 0 ? Names[node] : _labels[node];

    private static MapWay Grouped(WayTeleport[] teleports, Guard[] guards) =>
        teleports.Length == 0 ? default : new MapWay(teleports.Sum(t => t.Times), teleports.Min(t => t.Kind(guards)), teleports);

    public MapGraph Keeping(Func<WayTeleport, bool> keep)
    {
        MapWay Kept(MapWay way) => way.Any ? Grouped([.. way.Teleports.Where(keep)], Guards) : way;
        var kept = (MapGraph)MemberwiseClone();
        kept.Pairs = [.. Pairs.Select(pair => pair with { Forth = Kept(pair.Forth), Back = Kept(pair.Back) })];
        kept.SetCenter(Center);
        return kept;
    }

    public static MapGraph Build(GameSnapshot game, GameIndex index, CancellationToken cancel = default)
    {
        var limits = AnalysisLimits.Current;
        var tree = game.Tree;
        int[] ids = [.. game.MapFiles.Keys.Order()];
        int count = ids.Length;
        var nodes = new Dictionary<int, int>(count);
        for (int i = 0; i < count; i++) nodes[ids[i]] = i;

        var guards = new GuardTable();
        foreach (var guard in index.Guards.AsSpan(1)) guards.Id(guard);
        var joined = new Dictionary<(int, int), int>();
        int Join(int a, int b) =>
            a == 0 ? b : b == 0 || a == b ? a
            : joined.TryGetValue((a, b), out int id) ? id : joined[(a, b)] = guards.Id(Guard.Both(guards[a], guards[b]));

        var rolls = new Dictionary<(int Map, int Variable), (int Low, int High)?>();
        int Visit(int guard, int map)
        {
            var found = guards[guard];
            foreach (int variable in found.Needs.Where(need => need.Kind == NeedKind.Variable).Select(need => need.Id).Distinct())
            {
                if (!rolls.TryGetValue((map, variable), out var roll)) rolls[(map, variable)] = roll = index.VisitRoll(game, map, variable);
                if (roll is var (low, high) && found.PerVisit(variable, low, high) is { } rolled) found = rolled;
            }
            return found == guards[guard] ? guard : guards.Id(found);
        }

        var callers = new Dictionary<int, List<(CommandPlace Call, int Guard)>>();
        var everyCall = new Dictionary<int, List<(CommandPlace Call, int Guard)>>();
        List<(CommandPlace Call, int Guard)> Callers(int commonEvent)
        {
            if (callers.TryGetValue(commonEvent, out var known)) return known;
            var found = new List<(CommandPlace Call, int Guard)>();
            var every = everyCall[commonEvent] = [];
            var seen = new HashSet<(int Map, int Guard)>();
            var reached = new HashSet<int> { commonEvent };
            var queue = new Queue<(int Common, int Guard)>();
            queue.Enqueue((commonEvent, 0));
            while (queue.TryDequeue(out var next))
            {
                if (!index.CommonEventCalls.TryGetValue(next.Common, out var uses)) continue;
                foreach (var use in uses)
                {
                    int guard = Join(Math.Max(0, use.Value), next.Guard);
                    if (use.At.InCommonEvent)
                    {
                        if (reached.Add(use.At.Event)) queue.Enqueue((use.At.Event, guard));
                    }
                    else if (nodes.ContainsKey(use.At.Map))
                    {
                        every.Add((use.At, guard));
                        if (seen.Add((use.At.Map, guard))) found.Add((use.At, guard));
                    }
                }
            }
            found.Sort((a, b) => (a.Call.Map, a.Call.Event, a.Call.Page, a.Call.Line).CompareTo((b.Call.Map, b.Call.Event, b.Call.Page, b.Call.Line)));
            return callers[commonEvent] = found;
        }

        var ways = new Dictionary<(int From, int To), List<WayTeleport>>();
        var landings = new Dictionary<(int Node, int X, int Y), int>();
        var (leadsFrom, leadsInto) = (new List<Lead>?[count], new List<Lead>?[count]);
        void Lead(int to, Lead lead)
        {
            if (nodes.TryGetValue(lead.At.Map, out int from)) (leadsFrom[from] ??= []).Add(lead);
            if (to >= 0) (leadsInto[to] ??= []).Add(lead);
        }
        void Add(int from, int to, WayTeleport teleport, int toX, int toY)
        {
            if (toX >= 0 && toY >= 0) landings[(to, toX, toY)] = landings.GetValueOrDefault((to, toX, toY)) + 1;
            if (!ways.TryGetValue((from, to), out var way)) ways[(from, to)] = way = [];
            int same = way.FindIndex(t => t.Guard == teleport.Guard && t.Several == teleport.Several);
            if (same < 0) way.Add(teleport);
            else way[same] = way[same] with { Times = way[same].Times + 1 };
        }
        IEnumerable<int> Targets(Numbers? maps, int own)
        {
            if (maps is not { Anything: false } || maps.Size > limits.Targets) yield break;
            foreach (var (first, last) in maps.Runs)
                for (int map = first; map <= last; map++)
                    if (map != own && nodes.TryGetValue(map, out int node)) yield return node;
        }
        bool Drawn(Numbers? maps) => maps is { Anything: false } && maps.Size <= limits.Targets;
        static bool Several(Numbers maps, int own) => maps.Size - (maps.Contains(own) ? 1 : 0) > 1;
        foreach (var link in index.Links)
            if (link.FromMap > 0 && nodes.TryGetValue(link.FromMap, out int from))
            {
                var at = new CommandPlace(link.FromMap, link.Event, link.Page, link.Line);
                int to = nodes.GetValueOrDefault(link.ToMap, -1);
                int guard = Visit(link.Guard, link.FromMap);
                Lead(to, new Lead(at, 0, link.ToMap, link.ToX, link.ToY, guard, false, link.X, link.Y));
                if (link.FromMap != link.ToMap && to >= 0) Add(from, to, new WayTeleport(at, link.X, link.Y, 0, guard, false), link.ToX, link.ToY);
            }
        foreach (var teleport in index.VariableTeleports)
            if (!teleport.At.InCommonEvent && Drawn(teleport.Maps) && nodes.TryGetValue(teleport.At.Map, out int from))
            {
                int guard = Visit(teleport.Guard, teleport.At.Map);
                bool several = Several(teleport.Maps!, teleport.At.Map) && !guards[guard].Odds.Chance;
                foreach (int to in Targets(teleport.Maps, teleport.At.Map))
                {
                    Add(from, to, new WayTeleport(teleport.At, -1, -1, 0, guard, several), teleport.X, teleport.Y);
                    Lead(to, new Lead(teleport.At, 0, ids[to], teleport.X, teleport.Y, guard, several));
                }
            }
        foreach (var link in index.Links)
            if (link.FromMap == 0 && nodes.TryGetValue(link.ToMap, out int to))
            {
                foreach (var (call, guard) in Callers(link.Event))
                    if (call.Map != link.ToMap) Add(nodes[call.Map], to, new WayTeleport(call, -1, -1, link.Event, Visit(Join(guard, link.Guard), call.Map), false), link.ToX, link.ToY);
                foreach (var (call, guard) in everyCall[link.Event])
                    Lead(to, new Lead(call, link.Event, link.ToMap, link.ToX, link.ToY, Visit(Join(guard, link.Guard), call.Map), false));
            }
        foreach (var called in index.CalledTeleports)
            if (called.Call.Map > 0 && Drawn(called.Maps) && nodes.TryGetValue(called.Call.Map, out int from))
            {
                int guard = Visit(called.Guard, called.Call.Map);
                bool several = Several(called.Maps!, called.Call.Map) && !guards[guard].Odds.Chance;
                foreach (int to in Targets(called.Maps, called.Call.Map))
                {
                    int through = called.At.InCommonEvent ? called.At.Event : 0;
                    Add(from, to, new WayTeleport(called.Call, -1, -1, through, guard, several), called.X, called.Y);
                    Lead(to, new Lead(called.Call, through, ids[to], called.X, called.Y, guard, several));
                }
            }

        var variable = new int[count];
        foreach (var teleport in index.VariableTeleports)
            if (!teleport.At.InCommonEvent && !Drawn(teleport.Maps) && nodes.TryGetValue(teleport.At.Map, out int node)) variable[node]++;
        foreach (var called in index.CalledTeleports)
            if (called.Call.Map > 0 && !Drawn(called.Maps) && nodes.TryGetValue(called.Call.Map, out int node)) variable[node]++;

        var allGuards = guards.ToArray();
        var pairs = new Dictionary<(int A, int B), MapPair>();
        foreach (var ((from, to), teleports) in ways)
        {
            var way = Grouped([.. teleports], allGuards);
            var key = from < to ? (from, to) : (to, from);
            var pair = pairs.GetValueOrDefault(key, new MapPair(key.Item1, key.Item2, default, default));
            pairs[key] = from < to ? pair with { Forth = way } : pair with { Back = way };
        }
        MapPair[] all = [.. pairs.Values.OrderBy(p => p.A).ThenBy(p => p.B)];

        var first = new int[count + 1];
        foreach (var pair in all)
        {
            first[pair.A + 1]++;
            first[pair.B + 1]++;
        }
        for (int i = 0; i < count; i++) first[i + 1] += first[i];
        var near = new int[all.Length * 2];
        var fill = first.AsSpan(0, count).ToArray();
        for (int i = 0; i < all.Length; i++)
        {
            near[fill[all[i].A]++] = i;
            near[fill[all[i].B]++] = i;
        }

        int start = nodes.GetValueOrDefault(tree.StartMap, -1);
        var arrivals = new (int X, int Y)[count];
        Array.Fill(arrivals, (-1, -1));
        var most = new int[count];
        foreach (var ((node, x, y), landed) in landings.OrderBy(l => l.Key))
            if (landed > most[node]) (most[node], arrivals[node]) = (landed, (x, y));
        var own = new Dictionary<(int Node, int X, int Y), int>();
        foreach (var link in index.Links)
            if (link.FromMap == link.ToMap && nodes.TryGetValue(link.ToMap, out int node) && most[node] == 0)
                own[(node, link.ToX, link.ToY)] = own.GetValueOrDefault((node, link.ToX, link.ToY)) + 1;
        var mostOwn = new int[count];
        foreach (var ((node, x, y), landed) in own.OrderBy(l => l.Key))
            if (landed > mostOwn[node]) (mostOwn[node], arrivals[node]) = (landed, (x, y));
        if (start >= 0) arrivals[start] = (tree.StartX, tree.StartY);

        var under = new Dictionary<int, int>();
        foreach (int id in ids)
            for (int at = id, guard = 0; guard < 256 && tree.Maps.TryGetValue(at, out var info); guard++, at = info.Parent)
            {
                under[at] = under.GetValueOrDefault(at) + 1;
                if (at == 0 || info.Parent == at) break;
            }
        var trunk = new HashSet<int> { 0 };
        for (int at = 0, guard = 0; guard < 256 && tree.Maps.TryGetValue(at, out var info); guard++)
        {
            int next = info.Children.FirstOrDefault(child => under.GetValueOrDefault(child) * 5 >= count * 4 && tree.Maps[child].Children.Count > 0, -1);
            if (next < 0 || !trunk.Add(next)) break;
            at = next;
        }

        var names = new string[count];
        var labels = new string[count];
        var sizes = new (int Events, int Width, int Height)[count];
        var chipsets = new int[count];
        var folders = new int[count];
        var (treeOrder, treeDepth) = (new int[count], new int[count]);
        var listed = new Dictionary<int, int>();
        for (int i = 0; i < tree.Order.Count; i++) listed.TryAdd(tree.Order[i], i);
        for (int i = 0; i < count; i++)
        {
            treeOrder[i] = listed.GetValueOrDefault(ids[i], int.MaxValue);
            for (int at = ids[i], guard = 0; guard < 256 && tree.Maps.TryGetValue(at, out var info) && info.Type != 0; guard++, at = info.Parent)
                if (at != ids[i]) treeDepth[i]++;
            names[i] = tree.Name(ids[i]);
            labels[i] = names[i].Length == 0 ? ids[i].ToString("0000") : $"{ids[i]:0000} {names[i]}";
            sizes[i] = index.MapSizes.GetValueOrDefault(ids[i]);
            chipsets[i] = index.MapChipsets.GetValueOrDefault(ids[i]);
            if (!tree.Maps.ContainsKey(ids[i])) continue;
            folders[i] = ids[i];
            for (int at = ids[i], guard = 0; guard < 256 && tree.Maps.TryGetValue(at, out var info) && !trunk.Contains(at); guard++, at = info.Parent) folders[i] = at;
        }

        var graph = new MapGraph
        {
            Ids = ids, Names = names, Sizes = sizes, Chipsets = chipsets, Folders = folders, TreeOrder = treeOrder, TreeDepth = treeDepth, Arrivals = arrivals, VariableTeleports = variable, Pairs = all, Start = start,
            Guards = allGuards, Groups = new int[count], _leadsFrom = Sorted(leadsFrom), _leadsInto = Sorted(leadsInto),
            _nodes = nodes, _first = first, _near = near, _labels = labels, _debugRooms = new bool[count],
        };
        cancel.ThrowIfCancellationRequested();
        graph.SetCenter(start);
        graph.Group();
        graph.FindNoWayIn(game, index, limits, cancel);
        return graph;
    }

    public bool[] NoWayIn { get; private set; } = [];
    public List<CommandPlace> Unsure { get; private set; } = [];
    private IReadOnlyDictionary<int, Numbers> _holdings = new Dictionary<int, Numbers>();

    private void FindNoWayIn(GameSnapshot game, GameIndex index, AnalysisLimits limits, CancellationToken cancel)
    {
        int count = Count;
        var reached = new bool[count];
        var queue = new Queue<int>();
        int found = 0;
        void Reach(int map)
        {
            if (NodeOf(map) is not (>= 0 and int node) || reached[node]) return;
            (reached[node], found) = (true, found + 1);
            queue.Enqueue(node);
        }
        var running = new HashSet<int>(game.Database.CommonEvents.Values.Where(e => e.Trigger is 3 or 4).Select(e => e.Id));
        var free = new HashSet<int>(running);
        var callees = new Dictionary<int, List<int>>();
        foreach (var (common, calls) in index.CommonEventCalls)
            foreach (var call in calls)
                if (call.At.InCommonEvent)
                {
                    if (!callees.TryGetValue(call.At.Event, out var list)) callees[call.At.Event] = list = [];
                    list.Add(common);
                }
        var battle = new Stack<int>(index.BattleCalls);
        while (battle.TryPop(out int common))
            if (free.Add(common) && callees.TryGetValue(common, out var called))
                foreach (int next in called) battle.Push(next);
        running.UnionWith(index.BattleCalls);
        bool Runs(CommandPlace at) => at.Map switch
        {
            < 0 => true,
            0 => running.Contains(at.Event),
            int map => NodeOf(map) is >= 0 and int node && reached[node],
        };
        var holdings = new Holdings(index, Runs, limits.PointerReads);
        foreach (var teleport in index.VariableTeleports)
            if (teleport.Maps == null) holdings.Of(teleport.Variable);
        foreach (var called in index.CalledTeleports)
            if (called.Maps == null) holdings.Of(called.Variable);
        var unsure = new List<CommandPlace>();
        void ByVariable(CommandPlace at, Numbers? fixedMaps, int variable)
        {
            var maps = fixedMaps ?? holdings.Of(variable);
            if (maps.Anything)
            {
                unsure.Add(at);
                return;
            }
            foreach (var (from, to) in maps.Runs)
                if ((long)to - from < count)
                    for (int map = Math.Max(from, 1); map <= to; map++) Reach(map);
                else
                    for (int node = 0; node < count; node++)
                        if (from <= Ids[node] && Ids[node] <= to) Reach(Ids[node]);
        }
        var byMap = index.VariableTeleports.Where(t => t.At.Map > 0).GroupBy(t => t.At.Map).ToDictionary(g => g.Key, g => g.ToList());
        var commonTeleports = index.VariableTeleports.Where(t => t.At.Map == 0 && free.Contains(t.At.Event)).ToList();
        var commonLinks = index.Links.Where(l => l.FromMap == 0).ToList();
        if (Start >= 0) Reach(Ids[Start]);
        foreach (int map in index.PointMaps) Reach(map);
        for (int before = -1; before != found + running.Count; )
        {
            cancel.ThrowIfCancellationRequested();
            before = found + running.Count;
            for (bool more = true; more; )
            {
                more = false;
                foreach (var (common, calls) in index.CommonEventCalls)
                    if (!running.Contains(common) && calls.Exists(call => Runs(call.At))) more |= running.Add(common);
            }
            holdings.Settle();
            unsure.Clear();
            foreach (var link in commonLinks)
                if (running.Contains(link.Event)) Reach(link.ToMap);
            foreach (var teleport in commonTeleports) ByVariable(teleport.At, teleport.Maps, teleport.Variable);
            foreach (var called in index.CalledTeleports)
                if (Runs(called.Call)) ByVariable(called.At, called.Maps, called.Variable);
            for (int node = 0; node < count; node++)
                if (reached[node]) queue.Enqueue(node);
            while (queue.Count > 0)
            {
                int node = queue.Dequeue();
                foreach (int p in PairsOf(node))
                    if (Pairs[p].From(node).Any) Reach(Ids[Pairs[p].Other(node)]);
                if (byMap.TryGetValue(Ids[node], out var teleports))
                    foreach (var teleport in teleports) ByVariable(teleport.At, teleport.Maps, teleport.Variable);
            }
        }
        Unsure = [.. unsure.Distinct().OrderBy(at => (at.Map, at.Event, at.Page, at.Line))];
        NoWayIn = [.. reached.Select(r => !r)];
        _holdings = holdings.Settled;
    }

    public List<CommandPlace> LeadsIn(GameIndex index, int node)
    {
        var places = new SortedSet<CommandPlace>(Comparer<CommandPlace>.Create((a, b) => (a.Map, a.Event, a.Page, a.Line).CompareTo((b.Map, b.Event, b.Page, b.Line))));
        if (node < 0 || node >= Count) return [.. places];
        int map = Ids[node];
        bool Leads(Numbers? maps, int variable) =>
            (maps ?? _holdings.GetValueOrDefault(variable)) is { Anything: false } numbers && numbers.Contains(map);
        foreach (var link in index.Links)
            if (link.ToMap == map && link.FromMap != map) places.Add(new CommandPlace(link.FromMap, link.Event, link.Page, link.Line));
        foreach (var teleport in index.VariableTeleports)
            if (teleport.At.Map != map && Leads(teleport.Maps, teleport.Variable)) places.Add(teleport.At);
        foreach (var called in index.CalledTeleports)
            if (called.Call.Map != map && Leads(called.Maps, called.Variable)) places.Add(called.Call);
        foreach (int p in PairsOf(node))
            if (Pairs[p].To(node) is { Any: true } way)
                foreach (var teleport in way.Teleports) places.Add(teleport.At);
        return [.. places];
    }

    private sealed class Holdings
    {
        private readonly Dictionary<int, List<Assignment>> _single = [];
        private readonly List<Assignment> _runs = [], _pointed = [];
        private readonly Dictionary<int, Numbers> _held = [];
        private readonly Func<CommandPlace, bool> _counts;
        private readonly int _mostPointed;

        public Holdings(GameIndex index, Func<CommandPlace, bool> counts, int mostPointed)
        {
            (_counts, _mostPointed) = (counts, mostPointed);
            foreach (var a in index.Assignments)
                if (a.ByPointer) _pointed.Add(a);
                else if (a.First != a.Last) _runs.Add(a);
                else if (_single.TryGetValue(a.First, out var writes)) writes.Add(a);
                else _single[a.First] = [a];
        }

        public Numbers Of(int variable)
        {
            if (!_held.TryGetValue(variable, out var numbers)) _held[variable] = numbers = new Numbers();
            return numbers;
        }

        public IReadOnlyDictionary<int, Numbers> Settled => _held;

        private Numbers Written(Assignment a)
        {
            if (a.Op != 0) return Numbers.Any();
            switch (a.Operand)
            {
                case 0: return Numbers.Of(a.X, a.X);
                case 3: return Numbers.Of(a.X, a.Y);
                case 1: return Of(a.X);
                case 2:
                    var pointer = Of(a.X);
                    if (pointer.Anything || pointer.Size > _mostPointed) return Numbers.Any();
                    var all = new Numbers();
                    foreach (var (from, to) in pointer.Runs.ToArray())
                        for (int variable = from; variable <= to; variable++) all.Add(Of(variable));
                    return all;
                case Assignment.Here: return new Numbers();
                default: return Numbers.Any();
            }
        }

        public void Settle()
        {
            for (int round = 0; ; round++)
            {
                if (round == 100)
                {
                    foreach (var numbers in _held.Values) numbers.Add(Numbers.Any());
                    return;
                }
                bool changed = false;
                int known = _held.Count;
                foreach (var (variable, numbers) in _held.ToArray())
                {
                    if (numbers.Anything) continue;
                    if (_single.TryGetValue(variable, out var writes))
                        foreach (var a in writes)
                            if (_counts(a.At)) changed |= numbers.Add(Written(a));
                    foreach (var a in _runs)
                        if (Math.Min(a.First, a.Last) <= variable && variable <= Math.Max(a.First, a.Last) && _counts(a.At)) changed |= numbers.Add(Written(a));
                    foreach (var a in _pointed)
                        if ((a.First < 0 || Of(a.First).Contains(variable)) && _counts(a.At)) changed |= numbers.Add(Written(a));
                }
                if (!changed && _held.Count == known) return;
            }
        }
    }

    public void SetCenter(int node)
    {
        if (node >= Count) node = -1;
        var (distances, before) = (new int[Count], new int[Count]);
        (Farthest, Reached) = Walk(node, distances, before);
        (Distances, Before, Center) = (distances, before, node);
    }

    public void SetDebugRooms(IEnumerable<int> maps)
    {
        var rooms = new bool[Count];
        foreach (int map in maps)
            if (NodeOf(map) is >= 0 and int node) rooms[node] = true;
        _debugRooms = rooms;
        SetCenter(Center);
    }

    public (int Farthest, int Reached) Walk(int from, int[] distances, int[] before, bool[]? open = null)
    {
        Array.Fill(distances, -1);
        Array.Fill(before, -1);
        if (from < 0) return (0, 0);
        var queue = new Queue<int>();
        queue.Enqueue(from);
        distances[from] = 0;
        int farthest = 0, reached = 1;
        while (queue.Count > 0)
        {
            int node = queue.Dequeue();
            foreach (int p in PairsOf(node))
            {
                int other = Pairs[p].Other(node);
                if (distances[other] >= 0 || !Leads(p, node, open)) continue;
                distances[other] = distances[node] + 1;
                before[other] = node;
                farthest = distances[other];
                reached++;
                queue.Enqueue(other);
            }
        }
        return (farthest, reached);
    }

    public bool Leads(int pair, int node, bool[]? open) =>
        !_debugRooms[Pairs[pair].Other(node)] && (open == null ? Pairs[pair].From(node).Any : open[2 * pair + (node == Pairs[pair].A ? 0 : 1)]);

    public int[]? Route(int from, int to, bool[]? open = null)
    {
        if (from < 0 || to < 0 || from >= Count || to >= Count) return null;
        int[] distances = Distances, before = Before;
        if (from != Center || open != null)
        {
            (distances, before) = (new int[Count], new int[Count]);
            Walk(from, distances, before, open);
        }
        if (distances[to] < 0) return null;
        var route = new int[distances[to] + 1];
        for (int node = to, i = route.Length - 1; i >= 0; node = before[node], i--) route[i] = node;
        return route;
    }

    public MapWay Way(int from, int to)
    {
        foreach (int p in PairsOf(from))
            if (Pairs[p].Other(from) == to) return Pairs[p].From(from);
        return default;
    }

    public bool Holds(WayTeleport teleport, IPageState state) =>
        !teleport.Several && (teleport.Guard == 0 || Guards[teleport.Guard].Checkable && Guards[teleport.Guard].Holds(state));

    public bool[] Open(IPageState state)
    {
        var open = new bool[Pairs.Length * 2];
        var holds = new Dictionary<int, bool>();
        bool Known(WayTeleport teleport)
        {
            if (teleport.Several) return false;
            if (!holds.TryGetValue(teleport.Guard, out bool known))
                holds[teleport.Guard] = known = Holds(teleport, state);
            return known;
        }
        for (int p = 0; p < Pairs.Length; p++)
        {
            if (Pairs[p].Forth.Any) open[2 * p] = Array.Exists(Pairs[p].Forth.Teleports, Known);
            if (Pairs[p].Back.Any) open[2 * p + 1] = Array.Exists(Pairs[p].Back.Teleports, Known);
        }
        return open;
    }

    public WayTeleport Easiest(MapWay way, IPageState? state) => Ranked(way, state).First();

    public IEnumerable<WayTeleport> Ranked(MapWay way, IPageState? state) => way.Teleports.OrderBy(teleport => Cost(Guards, teleport.Guard, teleport.Several, state));

    internal static long Cost(Guard[] guards, int guardNumber, bool several, IPageState? state)
    {
        var guard = guards[guardNumber];
        return guard.Size + (guard.Checkable ? 0 : 1L << 20) + (several ? 1L << 30 : 0)
             + (state != null && (several || !guard.Checkable || !guard.Holds(state)) ? 1L << 40 : 0);
    }

    private void Group()
    {
        int count = Count;
        var group = new int[count];
        Array.Fill(group, -1);
        var members = new List<List<int>>();
        var stack = new Stack<int>();
        int unlinked = 0;
        for (int seed = 0; seed < count; seed++)
        {
            if (group[seed] >= 0) continue;
            if (Degree(seed) == 0)
            {
                unlinked++;
                continue;
            }
            var found = new List<int>();
            group[seed] = members.Count;
            stack.Push(seed);
            while (stack.Count > 0)
            {
                int node = stack.Pop();
                found.Add(node);
                foreach (int p in PairsOf(node))
                {
                    int other = Pairs[p].Other(node);
                    if (group[other] >= 0) continue;
                    group[other] = members.Count;
                    stack.Push(other);
                }
            }
            members.Add(found);
        }
        int[] order = [.. Enumerable.Range(0, members.Count).OrderByDescending(g => members[g].Count).ThenBy(g => members[g].Min())];
        var sizes = new int[order.Length];
        for (int rank = 0; rank < order.Length; rank++)
        {
            sizes[rank] = members[order[rank]].Count;
            foreach (int node in members[order[rank]]) Groups[node] = rank;
        }
        for (int node = 0; node < count; node++)
            if (group[node] < 0) Groups[node] = -1;
        (GroupSizes, Unlinked) = (sizes, unlinked);
    }
}

public sealed class RouteSearch
{
    public const int DryRounds = 100, MostEver = 10000;

    private readonly MapGraph _graph;
    private readonly int _from, _to;
    private readonly bool[]? _open;
    private readonly int[] _used, _cost, _before;
    private readonly PriorityQueue<int, long> _queue = new();
    private int _dry;

    public List<int[]> Found { get; } = [];
    public int Wanted { get; set; }
    public bool Dry { get; private set; }
    public bool Done => Dry || Found.Count >= (Wanted > 0 ? Math.Min(Wanted, MostEver) : MostEver);

    public RouteSearch(MapGraph graph, int from, int to, int wanted, bool[]? open = null)
    {
        (_graph, _from, _to, Wanted, _open) = (graph, from, to, wanted, open);
        (_used, _cost, _before) = (new int[graph.Count], new int[graph.Count], new int[graph.Count]);
        if (from != to && graph.Route(from, to, open) is { } shortest)
        {
            Found.Add(shortest);
            Use(shortest);
        }
        else Dry = true;
    }

    public bool Step(TimeSpan time)
    {
        int had = Found.Count;
        long end = Stopwatch.GetTimestamp() + (long)(time.TotalSeconds * Stopwatch.Frequency);
        while (!Done && Stopwatch.GetTimestamp() < end) Round();
        return Found.Count > had;
    }

    private void Use(int[] route)
    {
        for (int i = 1; i + 1 < route.Length; i++) _used[route[i]]++;
    }

    private void Round()
    {
        int count = _graph.Count;
        Array.Fill(_cost, int.MaxValue);
        _cost[_from] = 0;
        _queue.Clear();
        _queue.Enqueue(_from, _from);
        while (_queue.TryDequeue(out int node, out long key))
        {
            if (key != (long)_cost[node] * count + node) continue;
            if (node == _to) break;
            foreach (int p in _graph.PairsOf(node))
            {
                int other = _graph.Pairs[p].Other(node);
                if (!_graph.Leads(p, node, _open)) continue;
                int reach = _cost[node] + 1 + (other == _to ? 0 : _used[other]);
                if (reach >= _cost[other]) continue;
                _cost[other] = reach;
                _before[other] = node;
                _queue.Enqueue(other, (long)reach * count + other);
            }
        }
        if (_cost[_to] == int.MaxValue)
        {
            Dry = true;
            return;
        }
        int length = 1;
        for (int node = _to; node != _from; node = _before[node]) length++;
        var route = new int[length];
        for (int node = _to, i = length - 1; i >= 0; i--)
        {
            route[i] = node;
            if (i > 0) node = _before[node];
        }
        Use(route);
        if (Found.Exists(known => Within(known, route)))
        {
            if (++_dry >= DryRounds) Dry = true;
            return;
        }
        Found.Add(route);
        _dry = 0;
    }

    private static bool Within(int[] known, int[] route)
    {
        int at = 0;
        foreach (int node in route)
            if (at < known.Length && known[at] == node) at++;
        return at == known.Length;
    }
}
