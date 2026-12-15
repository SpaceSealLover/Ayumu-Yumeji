namespace Ayumu_Yumeji.Lcf;

internal sealed class WayBack
{
    private readonly record struct Strand(int Map, bool Variables, int Others);

    private readonly MapGraph _graph;
    private readonly Func<int, Map?> _load;
    private readonly CommonEffects _endings;
    private readonly bool[] _debug;
    private readonly bool?[] _ends;
    private readonly string?[] _cause;
    private readonly int[] _outFirst, _out, _anywhere, _component, _mark, _first, _queue;
    private readonly int _hub;
    private readonly Dictionary<int, Strand> _stranded = [];
    private readonly Dictionary<int, int> _reachable = [];
    private int _stamp;

    public WayBack(GameSnapshot game, GameIndex index, MapGraph graph, IEnumerable<int> debugRooms, Func<int, Map?> load)
    {
        (_graph, _load) = (graph, load);
        int count = graph.Count;
        _hub = count;
        _debug = new bool[count];
        foreach (int map in debugRooms)
            if (graph.NodeOf(map) is >= 0 and int node) _debug[node] = true;
        _ends = new bool?[count];
        (_mark, _first, _queue) = (new int[count], new int[count], new int[count]);
        _endings = new CommonEffects(game.Database.CommonEvents, static command => command.Code is Cmd.GameOver or Cmd.ReturnToTitle or Cmd.ExitGame ? 1 : 0);

        _outFirst = new int[count + 1];
        var to = new List<int>();
        for (int node = 0; node < count; node++)
        {
            _outFirst[node] = to.Count;
            foreach (int p in graph.PairsOf(node))
            {
                var pair = graph.Pairs[p];
                if (pair.From(node).Any && !_debug[pair.Other(node)]) to.Add(pair.Other(node));
            }
        }
        _outFirst[count] = to.Count;
        _out = [.. to];

        _cause = new string?[count];
        var anywhere = new List<int>();
        void Anywhere(int map, string how)
        {
            if (graph.NodeOf(map) is not (>= 0 and int node) || _debug[node] || _cause[node] != null) return;
            _cause[node] = how;
            anywhere.Add(node);
        }
        var running = RunningAnywhere(game.Database, index);
        foreach (var link in index.Links)
            if (link.FromMap == 0 && running.Contains(link.Event)) Anywhere(link.ToMap, CommonEffects.Label(game.Database.CommonEvents, link.Event));
        foreach (int map in index.PointMaps) Anywhere(map, "Teleport or Escape");
        _anywhere = [.. anywhere];
        _component = Components();
    }

    private static HashSet<int> RunningAnywhere(DatabaseView database, GameIndex index)
    {
        var running = new HashSet<int>(database.CommonEvents.Values.Where(e => e.Trigger is 3 or 4).Select(e => e.Id));
        running.UnionWith(index.BattleCalls);
        var pending = new Stack<int>(running);
        while (pending.TryPop(out int id))
            if (database.CommonEvents.TryGetValue(id, out var common))
                foreach (var command in common.Commands)
                    if (CommonEffects.Called(command) is int callee && running.Add(callee)) pending.Push(callee);
        return running;
    }

    private int Degree(int node) => node == _hub ? _anywhere.Length : _outFirst[node + 1] - _outFirst[node] + 1;

    private int Neighbor(int node, int at) =>
        node == _hub ? _anywhere[at] : at < _outFirst[node + 1] - _outFirst[node] ? _out[_outFirst[node] + at] : _hub;

    private int[] Components()
    {
        int total = _hub + 1, counter = 0, made = 0;
        var (order, low, component, next) = (new int[total], new int[total], new int[total], new int[total]);
        Array.Fill(order, -1);
        Array.Fill(component, -1);
        var (open, calls) = (new Stack<int>(), new Stack<int>());
        for (int root = 0; root < total; root++)
        {
            if (order[root] >= 0) continue;
            order[root] = low[root] = counter++;
            open.Push(root);
            calls.Push(root);
            while (calls.Count > 0)
            {
                int node = calls.Peek();
                if (next[node] < Degree(node))
                {
                    int other = Neighbor(node, next[node]++);
                    if (order[other] < 0)
                    {
                        order[other] = low[other] = counter++;
                        open.Push(other);
                        calls.Push(other);
                    }
                    else if (component[other] < 0) low[node] = Math.Min(low[node], order[other]);
                    continue;
                }
                calls.Pop();
                if (calls.Count > 0) low[calls.Peek()] = Math.Min(low[calls.Peek()], low[node]);
                if (low[node] != order[node]) continue;
                for (int member = -1; member != node; )
                {
                    member = open.Pop();
                    component[member] = made;
                }
                made++;
            }
        }
        return component;
    }

    public (ProblemKind Kind, Func<Func<int, string>, string> What)? Judge(int fromMap, int toMap)
    {
        int from = _graph.NodeOf(fromMap), to = _graph.NodeOf(toMap);
        if (from < 0 || to < 0 || _debug[from] || _debug[to] || _graph.Way(to, from).Any) return null;
        return _component[from] == _component[to] ? Another(from, to) : Stranded(from, to);
    }

    private (ProblemKind, Func<Func<int, string>, string>)? Another(int from, int to)
    {
        int step = Find(to, from, false);
        bool anywhere = step < 0;
        if (anywhere) step = Find(to, from, true);
        if (step < 0) return null;
        var (a, b, via) = (_graph.Ids[from], _graph.Ids[to], _graph.Ids[step]);
        string cause = _cause[step] ?? "";
        return (ProblemKind.OneWay, label => $"Leads to {label(b)}, which has no teleport back to {label(a)}, but the player can " +
            (anywhere ? $"get from anywhere to {label(via)} with {cause}." : $"return through {label(via)}."));
    }

    private int Find(int start, int goal, bool anywhere)
    {
        _stamp++;
        int head = 0, tail = 0;
        void Seed(int node, int first)
        {
            if (_mark[node] == _stamp) return;
            (_mark[node], _first[node], _queue[tail++]) = (_stamp, first, node);
        }
        if (anywhere)
            foreach (int node in _anywhere) Seed(node, node);
        else
        {
            _mark[start] = _stamp;
            for (int at = _outFirst[start]; at < _outFirst[start + 1]; at++) Seed(_out[at], _out[at]);
        }
        while (head < tail)
        {
            int node = _queue[head++];
            if (node == goal) return _first[node];
            for (int at = _outFirst[node]; at < _outFirst[node + 1]; at++) Seed(_out[at], _first[node]);
        }
        return -1;
    }

    private List<int> Reach(int start)
    {
        _stamp++;
        var order = new List<int>();
        void Visit(int node)
        {
            if (_mark[node] == _stamp) return;
            _mark[node] = _stamp;
            order.Add(node);
        }
        Visit(start);
        foreach (int node in _anywhere) Visit(node);
        for (int i = 0; i < order.Count; i++)
            for (int at = _outFirst[order[i]]; at < _outFirst[order[i] + 1]; at++) Visit(_out[at]);
        return order;
    }

    private bool EndsGame(int node)
    {
        if (_ends[node] is { } known) return known;
        bool ends = _load(_graph.Ids[node]) is { } map && map.Events.Values.Any(ev => ev.Pages.Any(page => _endings.Any(page.Commands)));
        _ends[node] = ends;
        return ends;
    }

    private Strand Stranding(int start)
    {
        var reached = Reach(start);
        foreach (int node in reached)
            if (_graph.VariableTeleports[node] > 0) return new Strand(node, true, 0);
        foreach (int node in reached)
            if (EndsGame(node)) return new Strand(node, false, 0);
        return new Strand(-1, false, reached.Count - 1);
    }

    private int Reachable(int node)
    {
        if (!_reachable.TryGetValue(node, out int count)) _reachable[node] = count = Reach(node).Count;
        return count;
    }

    private (ProblemKind, Func<Func<int, string>, string>)? Stranded(int from, int to)
    {
        if (!_stranded.TryGetValue(to, out var strand)) _stranded[to] = strand = Stranding(to);
        var (a, b) = (_graph.Ids[from], _graph.Ids[to]);
        if (strand.Map < 0 && strand.Others > 0 && (strand.Others + 1) * 2 >= Reachable(from))
            return (ProblemKind.OneWay, label => $"Leads to {label(b)}, which has no way back to {label(a)}, but from there the player can still reach " +
                $"{Words.Counted(strand.Others, "other map")}.");
        if (strand.Map < 0)
            return (ProblemKind.DeadEnd, label => $"Leads to {label(b)}, and from there no way leads back to {label(a)} or ends the game" +
                (strand.Others > 0 ? $"; the player can only reach {Words.Counted(strand.Others, "other map")} from there." : "."));
        int where = _graph.Ids[strand.Map];
        return (ProblemKind.OneWay, label => $"Leads to {label(b)}, which has no way back to {label(a)}, but " +
            (strand.Variables ? $"{label(where)} has a teleport to a place held in variables." : $"the game ends on {label(where)}."));
    }
}
