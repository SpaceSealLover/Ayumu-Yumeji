using System.Collections.Concurrent;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.Yume2kki;

public sealed record ScanOptions(int DebugSwitch, int DebugItem, IReadOnlySet<int> SkipMaps, IReadOnlySet<int> SkipCommonEvents,
                                 IReadOnlyList<string> SkipEventNames, string VisitActor, string ScratchVariable, string ScratchSwitch)
{
    public static ScanOptions Yume2kki { get; } = new(Yume2kkiGame.Profile.DebugSwitch, Yume2kkiGame.Profile.DebugItem,
        new HashSet<int> { 1, 191 }, new HashSet<int> { 62, 63 }, ["EDIT INFO", "◆説明", "後方互換"], "マップ到達", "便利変数", "便利スイッチ");
}

public sealed record FlagFinding(int Id, string Name, CommandPlace First, bool InPlay, bool AskedElsewhere);

public sealed record ItemFinding(int Id, string Name, CommandPlace First, bool InPlay);

public sealed record EffectFinding(int Item, int AwakeItem, int Switch, int Actor, string Name, CommandPlace First);

public enum VisitKind { Record, Counter }

public sealed record VisitFinding(VisitKind Kind, int Id, int Map, bool InPlay);

public sealed class ProgressScan
{
    public List<FlagFinding> Flags { get; } = [];
    public List<ItemFinding> Items { get; } = [];
    public List<EffectFinding> Effects { get; } = [];
    public List<VisitFinding> Visits { get; } = [];
    public int Recorder { get; private set; }
    public Dictionary<int, CommandPlace> FirstOn { get; } = [];
    public Dictionary<int, CommandPlace> Learned { get; } = [];
    public Dictionary<int, CommandPlace> FirstWrite { get; } = [];
    public HashSet<int> Temporary { get; } = [];
    public HashSet<int> Replays { get; } = [];
    public Dictionary<(int Map, int Event), (int X, int Y)> Squares { get; } = [];

    private const int WidestReset = 400;
    private const int ThisEvent = 10005;

    private enum Kind : byte { SwitchOn, SwitchOff, SwitchAsked, ItemAdd, ItemRemove, Learn, Forget, Teleport, Call }

    private readonly record struct Fact(Kind Kind, int A, int B, int[] Guard, CommandPlace At);

    private readonly record struct Pickup(int Item, int Switch, int Actor, int[] Guard, CommandPlace At);

    private struct Frame
    {
        public int Indent, Then, Else, Var, Value;
        public bool ThenDead, ElseDead, InElse;
    }

    private sealed record PageTravel(int Event, int Page, List<(int Line, int Variable, int Value)> Sets,
                                     List<(int Line, int Variable, int[] Guard, bool FromCaller)> Uses, List<(int Line, int Event, int[] Guard)> Calls,
                                     HashSet<int> Written);

    private sealed class Part(ScanOptions options, IReadOnlySet<int> mapIds, Dictionary<int, HashSet<int>> travelsBy, bool[] scratch)
    {
        public readonly List<Fact> Facts = [];
        public readonly List<Pickup> Pickups = [];
        public readonly int[] Writes = new int[scratch.Length], TravelUses = new int[scratch.Length];
        public readonly Dictionary<int, Dictionary<int, HashSet<int>>> Named = [], Stepped = [];
        public readonly Dictionary<int, int> EventCounts = [];
        public readonly List<(int Map, int Event, int X, int Y)> Squares = [];
        public readonly Dictionary<int, CommandPlace> FirstWrite = [];
        public readonly HashSet<int> Replays = [];

        private static readonly int[] NoGuard = [];
        private readonly List<Frame> _stack = [];
        private int[] _pageGuard = NoGuard;
        private int[]? _guard;
        private readonly List<PageTravel> _pages = [];
        private readonly HashSet<int> _asked = [];
        private int _events;
        public void CountEvent() => _events++;

        private int[] Guard()
        {
            if (_guard != null) return _guard;
            List<int>? atoms = null;
            foreach (var frame in _stack)
            {
                int atom = frame.InElse ? frame.Else : frame.Then;
                if (atom == 0 || Array.IndexOf(_pageGuard, atom) >= 0 || atoms?.Contains(atom) == true) continue;
                (atoms ??= [.. _pageGuard]).Add(atom);
            }
            return _guard = atoms == null ? _pageGuard : [.. atoms];
        }

        private Frame Open(EventCommand c)
        {
            var frame = new Frame { Indent = c.Indent };
            bool first = c.Arg(2) == 0;
            switch (c.Arg(0))
            {
                case 0 when c.Arg(1) == options.DebugSwitch:
                case 4 when c.Arg(1) == options.DebugItem:
                    if (first) frame.ThenDead = true;
                    else frame.ElseDead = true;
                    break;
                case 0:
                    if (first) frame.Then = c.Arg(1);
                    else frame.Else = c.Arg(1);
                    break;
                case 4:
                    if (first) frame.Then = -c.Arg(1);
                    else frame.Else = -c.Arg(1);
                    break;
                case 1 when c.Arg(2) == 0 && c.Arg(4) == 0:
                    (frame.Var, frame.Value) = (c.Arg(1), c.Arg(3));
                    break;
            }
            return frame;
        }

        private int Known(int variable)
        {
            for (int i = _stack.Count - 1; i >= 0; i--)
                if (!_stack[i].InElse && _stack[i].Var == variable) return _stack[i].Value;
            return 0;
        }

        public void Scan(EventCommand[] commands, int map, int ev, int page, int[] pageGuard)
        {
            _stack.Clear();
            _pageGuard = pageGuard;
            _guard = null;
            _asked.Clear();
            foreach (int atom in pageGuard)
                if (atom > 0 && _asked.Add(atom)) Facts.Add(new Fact(Kind.SwitchAsked, atom, 0, NoGuard, new CommandPlace(map, ev, page, -1)));
            PageTravel? travel = null;
            PageTravel Travel() => travel ??= new PageTravel(ev, page, [], [], [], []);
            List<(int Line, int Variable, int Value)>? sets = null;
            HashSet<int>? written = null;
            void Use(int line, int variable)
            {
                if (variable < TravelUses.Length) TravelUses[variable]++;
                Travel().Uses.Add((line, variable, Guard(), written?.Contains(variable) != true));
            }

            for (int line = 0; line < commands.Length; line++)
            {
                var c = commands[line];
                while (_stack.Count > 0)
                {
                    var top = _stack[^1];
                    if (c.Indent > top.Indent) break;
                    _guard = null;
                    if (c.Code == Cmd.Else && c.Indent == top.Indent && !top.InElse)
                    {
                        top.InElse = true;
                        _stack[^1] = top;
                        break;
                    }
                    _stack.RemoveAt(_stack.Count - 1);
                }
                if (c.Code is Cmd.Else or Cmd.EndBranch) continue;
                bool dead = false;
                foreach (var frame in _stack) dead |= frame.InElse ? frame.ElseDead : frame.ThenDead;
                if (c.Code == Cmd.Branch)
                {
                    if (!dead && c.Arg(0) == 0 && c.Arg(1) != options.DebugSwitch && _asked.Add(c.Arg(1)))
                        Facts.Add(new Fact(Kind.SwitchAsked, c.Arg(1), 0, Guard(), new CommandPlace(map, ev, page, line)));
                    _stack.Add(dead ? new Frame { Indent = c.Indent, ThenDead = true, ElseDead = true } : Open(c));
                    _guard = null;
                    continue;
                }
                if (dead) continue;

                var at = new CommandPlace(map, ev, page, line);
                if (c.PartyTarget is { } to) Facts.Add(new Fact(Kind.Teleport, to.Map, 0, Guard(), at));
                else if (c.PartyMapVariable is > 0 and int by) Use(line, by);
                switch (c.Code)
                {
                    case Cmd.Switch when c.Arg(0) <= 1 && c.Arg(1) > 0:
                        int last = c.Arg(0) == 1 ? c.Arg(2) : c.Arg(1);
                        if (c.Arg(3) != 1) Facts.Add(new Fact(Kind.SwitchOn, c.Arg(1), last, Guard(), at));
                        if (c.Arg(3) != 0) Facts.Add(new Fact(Kind.SwitchOff, c.Arg(1), last, Guard(), at));
                        break;
                    case Cmd.Item when c.Arg(1) == 0 && c.Arg(2) != options.DebugItem:
                        Facts.Add(new Fact(c.Arg(0) == 0 ? Kind.ItemAdd : Kind.ItemRemove, c.Arg(2), 0, Guard(), at));
                        if (c.Arg(0) == 0) FindPickup(commands, line, at);
                        break;
                    case Cmd.Skills when c.Arg(0) != 2:
                        int skill = c.Arg(3) == 0 ? c.Arg(4) : Known(c.Arg(4));
                        if (skill > 0)
                            Facts.Add(new Fact(c.Arg(2) == 0 ? Kind.Learn : Kind.Forget, c.Arg(0) == 1 ? c.Arg(1) : 0, skill, Guard(), at));
                        break;
                    case Cmd.CallEvent when c.Arg(0) == 0:
                        Facts.Add(new Fact(Kind.Call, c.Arg(1), 0, Guard(), at));
                        if (travelsBy.TryGetValue(c.Arg(1), out var variables))
                            foreach (int variable in variables) Use(line, variable);
                        break;
                    case Cmd.CallEvent when c.Arg(0) == 1 && map != 0:
                        Travel().Calls.Add((line, c.Arg(1) == ThisEvent ? ev : c.Arg(1), Guard()));
                        break;
                    case Cmd.Variable when c.Arg(0) == 0:
                        int target = c.Arg(1);
                        if (target <= 0 || target >= Writes.Length) break;
                        Writes[target]++;
                        if (map != 0) FirstWrite[target] = FirstWrite.TryGetValue(target, out var known) ? Earlier(known, at) : at;
                        (written ??= []).Add(target);
                        if (c.Arg(4) != 0) break;
                        if (c.Arg(3) == 0 && mapIds.Contains(c.Arg(5)))
                        {
                            (sets ??= []).Add((line, target, c.Arg(5)));
                            if (map != 0 && !scratch[target]) Note(Named, map, target, c.Arg(5));
                        }
                        else if (map != 0 && !scratch[target] && c.Arg(3) is 1 or 2 && c.Arg(5) is >= 1 and <= 20)
                            Note(Stepped, map, target, c.Arg(3) == 1 ? c.Arg(5) : -c.Arg(5));
                        break;
                }
            }
            if (travel == null) return;
            if (sets != null) travel.Sets.AddRange(sets);
            if (written != null) travel.Written.UnionWith(written);
            _pages.Add(travel);
        }

        private static void Note(Dictionary<int, Dictionary<int, HashSet<int>>> into, int map, int variable, int value)
        {
            if (!into.TryGetValue(map, out var byVariable)) into[map] = byVariable = [];
            if (!byVariable.TryGetValue(variable, out var values)) byVariable[variable] = values = [];
            values.Add(value);
        }

        public void NoteReplays(MapEvent ev)
        {
            static IEnumerable<int> Asked(PageCondition cond)
            {
                if ((cond.Flags & PageCondition.UsesSwitchA) != 0) yield return cond.SwitchA;
                if ((cond.Flags & PageCondition.UsesSwitchB) != 0) yield return cond.SwitchB;
            }
            var pages = ev.Pages.OrderBy(p => p.Number).ToList();
            for (int i = 1; i < pages.Count; i++)
                foreach (int id in Asked(pages[i].Condition))
                    if (pages.Take(i).Any(p => p.Trigger == 3 && !Asked(p.Condition).Contains(id))) Replays.Add(id);
        }

        private void FindPickup(EventCommand[] commands, int line, CommandPlace at)
        {
            int found = 0, distance = int.MaxValue, actor = 0, indent = commands[line].Indent;
            for (int i = Math.Max(0, line - 3); i < Math.Min(commands.Length, line + 5); i++)
            {
                var c = commands[i];
                if (c.Indent != indent || i == line) continue;
                if (c.Code == Cmd.Switch && c.Arg(0) == 0 && c.Arg(3) == 0 && Math.Abs(i - line) < distance)
                    (found, distance) = (c.Arg(1), Math.Abs(i - line));
                else if (c.Code == Cmd.Level && c.Arg(0) == 1 && c.Arg(2) == 0 && c.Arg(3) == 0 && c.Arg(4) == 1) actor = c.Arg(1);
            }
            if (found > 0 && actor > 0) Pickups.Add(new Pickup(commands[line].Arg(2), found, actor, Guard(), at));
        }

        public void End(int map, int commonEvent)
        {
            if (map != 0) EventCounts[map] = _events;
            _events = 0;
            if (_pages.Count == 0) return;
            var byEvent = new Dictionary<int, HashSet<int>>();
            void Note(int ev, int variable)
            {
                if (!byEvent.TryGetValue(ev, out var set)) byEvent[ev] = set = [];
                set.Add(variable);
            }
            foreach (var page in _pages)
                foreach (var use in page.Uses)
                    if (use.FromCaller) Note(page.Event, use.Variable);
            for (int round = 0; round < 3; round++)
                foreach (var page in _pages)
                    foreach (var call in page.Calls)
                    {
                        if (!byEvent.TryGetValue(call.Event, out var theirs)) continue;
                        foreach (int variable in theirs.ToArray())
                        {
                            if (page.Uses.Any(u => u.Line == call.Line && u.Variable == variable)) continue;
                            bool fromCaller = !page.Written.Contains(variable);
                            page.Uses.Add((call.Line, variable, call.Guard, fromCaller));
                            if (fromCaller) Note(page.Event, variable);
                        }
                    }
            foreach (var page in _pages)
                foreach (var use in page.Uses)
                    foreach (var set in page.Sets)
                        if (set.Variable == use.Variable && set.Line < use.Line && set.Value != map)
                            Facts.Add(new Fact(Kind.Teleport, set.Value, 0, use.Guard, new CommandPlace(map, map == 0 ? commonEvent : page.Event, page.Page, use.Line)));
            _pages.Clear();
        }
    }

    public static ProgressScan Run(GameSnapshot game, ScanOptions options, Action<int, int>? progress = null, CancellationToken cancel = default,
                                   Action<Map>? each = null)
    {
        var db = game.Database;
        var scan = new ProgressScan();
        scan.Recorder = db.Actors.Values.FirstOrDefault(a => a.Name.Contains(options.VisitActor, StringComparison.Ordinal))?.Id ?? 0;
        var mapIds = game.MapFiles.Keys.ToHashSet();
        var table = scan.ReadTable(db, options);

        bool Skipped(CommonEvent ce) => options.SkipCommonEvents.Contains(ce.Id) || (ce.UsesSwitch && ce.Trigger != 5 && ce.SwitchId == options.DebugSwitch);

        var travelsBy = new Dictionary<int, HashSet<int>>();
        for (bool grew = true; grew;)
        {
            grew = false;
            foreach (var ce in db.CommonEvents.Values)
            {
                var written = new HashSet<int>();
                void Takes(int variable)
                {
                    if (written.Contains(variable)) return;
                    if (!travelsBy.TryGetValue(ce.Id, out var set)) travelsBy[ce.Id] = set = [];
                    grew |= set.Add(variable);
                }
                foreach (var c in ce.Commands)
                {
                    if (c.PartyMapVariable is > 0 and int by) Takes(by);
                    else if (c.Code == Cmd.Variable && c.Arg(0) == 0) written.Add(c.Arg(1));
                    else if (c.Code == Cmd.CallEvent && c.Arg(0) == 0 && c.Arg(1) != ce.Id && travelsBy.TryGetValue(c.Arg(1), out var theirs))
                        foreach (int variable in theirs.ToArray()) Takes(variable);
                }
            }
        }
        bool[] scratch = new bool[db.VariableCount + 2];
        for (int id = 1; id <= db.VariableCount; id++) scratch[id] = db.VariableName(id).Contains(options.ScratchVariable, StringComparison.Ordinal);

        var parts = new ConcurrentBag<Part>();
        var common = new Part(options, mapIds, travelsBy, scratch);
        foreach (var ce in db.CommonEvents.Values)
        {
            if (Skipped(ce)) continue;
            common.Scan(ce.Commands, 0, ce.Id, 0, ce.UsesSwitch && ce.Trigger != 5 ? [ce.SwitchId] : []);
            common.End(0, ce.Id);
        }
        parts.Add(common);

        var files = game.MapFiles.Keys.Where(id => !options.SkipMaps.Contains(id)).Order().ToArray();
        int done = 0;
        Parallel.ForEach(files, Workers.Options(cancel),
            () => new Part(options, mapIds, travelsBy, scratch),
            (id, _, part) =>
            {
                Workers.Enter(cancel);
                try
                {
                    try
                    {
                        var map = game.LoadMap(id);
                        each?.Invoke(map);
                        foreach (var ev in map.Events.Values)
                        {
                            part.CountEvent();
                            if (options.SkipEventNames.Any(name => ev.Name.Contains(name, StringComparison.Ordinal))) continue;
                            foreach (var page in ev.Pages)
                            {
                                var cond = page.Condition;
                                bool a = (cond.Flags & PageCondition.UsesSwitchA) != 0, b = (cond.Flags & PageCondition.UsesSwitchB) != 0,
                                     item = (cond.Flags & PageCondition.UsesItem) != 0;
                                if ((a && cond.SwitchA == options.DebugSwitch) || (b && cond.SwitchB == options.DebugSwitch) ||
                                    (item && cond.Item == options.DebugItem)) continue;
                                int[] guard = !a && !b && !item ? [] : [.. new[] { a ? cond.SwitchA : 0, b ? cond.SwitchB : 0, item ? -cond.Item : 0 }.Where(atom => atom != 0).Distinct()];
                                part.Scan(page.Commands, id, ev.Id, page.Number, guard);
                            }
                            part.Squares.Add((id, ev.Id, ev.X, ev.Y));
                            part.NoteReplays(ev);
                        }
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException) { }
                    part.End(id, 0);
                    int n = Interlocked.Increment(ref done);
                    if (n % 64 == 0 || n == files.Length) progress?.Invoke(n, files.Length);
                    return part;
                }
                finally { Workers.Leave(); }
            },
            parts.Add);

        var byMap = new Dictionary<int, List<Fact>>();
        var byCommon = new Dictionary<int, List<Fact>>();
        var pickups = new List<Pickup>();
        int[] writes = new int[scratch.Length], travelUses = new int[scratch.Length];
        var eventCounts = new Dictionary<int, int>();
        void Keep(Fact fact)
        {
            var to = fact.At.Map == 0 ? byCommon : byMap;
            int key = fact.At.Map == 0 ? fact.At.Event : fact.At.Map;
            if (!to.TryGetValue(key, out var list)) to[key] = list = [];
            list.Add(fact);
        }
        foreach (var part in parts)
        {
            foreach (var fact in part.Facts) Keep(fact);
            pickups.AddRange(part.Pickups);
            for (int id = 0; id < writes.Length; id++)
            {
                writes[id] += part.Writes[id];
                travelUses[id] += part.TravelUses[id];
            }
            foreach (var (map, count) in part.EventCounts) eventCounts[map] = count;
            foreach (var (map, ev, x, y) in part.Squares) scan.Squares[(map, ev)] = (x, y);
            scan.Replays.UnionWith(part.Replays);
            foreach (var (variable, at) in part.FirstWrite)
                scan.FirstWrite[variable] = scan.FirstWrite.TryGetValue(variable, out var known) ? Earlier(known, at) : at;
        }
        bool Holds_(int variable) => variable < scratch.Length && !scratch[variable] && travelUses[variable] >= 2 && travelUses[variable] * 20 >= writes[variable];
        foreach (var part in parts)
        {
            foreach (var (map, byVariable) in part.Named)
                foreach (var (variable, targets) in byVariable)
                    if (Holds_(variable))
                        foreach (int target in targets)
                            if (target != map && eventCounts.GetValueOrDefault(target) > 0) Keep(new Fact(Kind.Teleport, target, 0, [], new CommandPlace(map, 0, 0, -1)));
            foreach (var (map, byVariable) in part.Stepped)
                foreach (var (variable, steps) in byVariable)
                    if (Holds_(variable))
                        foreach (int step in steps)
                            if (eventCounts.GetValueOrDefault(map + step) > 0) Keep(new Fact(Kind.Teleport, map + step, 0, [], new CommandPlace(map, 0, 0, -1)));
        }

        var called = db.CommonEvents.Values.Where(ce => ce.Trigger != 5).Select(ce => ce.Id).ToHashSet();
        var queue = new Queue<int>(called);
        void Calls(List<Fact> facts)
        {
            foreach (var fact in facts)
                if (fact.Kind == Kind.Call && called.Add(fact.A)) queue.Enqueue(fact.A);
        }
        foreach (var facts in byMap.Values) Calls(facts);
        while (queue.Count > 0)
            if (byCommon.TryGetValue(queue.Dequeue(), out var facts)) Calls(facts);
        foreach (int orphan in byCommon.Keys.Where(id => !called.Contains(id)).ToArray()) byCommon.Remove(orphan);
        pickups.RemoveAll(p => p.At.Map == 0 && !called.Contains(p.At.Event));

        bool[] settable = new bool[db.SwitchCount + 2], asked = new bool[db.SwitchCount + 2],
               obtainable = new bool[db.Items.Keys.DefaultIfEmpty(0).Max() + 2];
        var reach = new HashSet<int> { game.Tree.StartMap };
        var reachedBy = new HashSet<int>();
        foreach (int map in table.Seeds)
            if (mapIds.Contains(map) && !options.SkipMaps.Contains(map) && reach.Add(map)) reachedBy.Add(map);
        var live = db.CommonEvents.Values.Where(ce => ce.Trigger != 5 && !Skipped(ce)).Select(ce => ce.Id).ToHashSet();
        var askers = new Dictionary<int, HashSet<int>>();
        bool Holds(int[] guard)
        {
            foreach (int atom in guard)
                if (atom > 0 ? atom >= settable.Length || !settable[atom] : -atom >= obtainable.Length || !obtainable[-atom]) return false;
            return true;
        }
        bool changed = true;
        void Apply(List<Fact> facts)
        {
            foreach (var fact in facts)
            {
                if (fact.Kind is not (Kind.SwitchOn or Kind.SwitchAsked or Kind.ItemAdd or Kind.Teleport or Kind.Call) || !Holds(fact.Guard)) continue;
                switch (fact.Kind)
                {
                    case Kind.SwitchOn:
                        for (int id = fact.A; id <= fact.B && id < settable.Length; id++)
                            if (!settable[id]) settable[id] = changed = true;
                        break;
                    case Kind.SwitchAsked:
                        if (fact.A <= 0 || fact.A >= asked.Length) break;
                        asked[fact.A] = true;
                        if (!askers.TryGetValue(fact.A, out var maps)) askers[fact.A] = maps = [];
                        if (maps.Count < 8) maps.Add(fact.At.Map);
                        break;
                    case Kind.ItemAdd:
                        if (fact.A > 0 && fact.A < obtainable.Length && !obtainable[fact.A]) obtainable[fact.A] = changed = true;
                        break;
                    case Kind.Teleport:
                        if (!mapIds.Contains(fact.A) || options.SkipMaps.Contains(fact.A)) break;
                        if (fact.At.Line >= 0 || fact.At.Map == 0) reachedBy.Add(fact.A);
                        if (reach.Add(fact.A)) changed = true;
                        break;
                    case Kind.Call:
                        if (db.CommonEvents.TryGetValue(fact.A, out var callee) && !Skipped(callee) && live.Add(fact.A)) changed = true;
                        break;
                }
            }
        }
        while (changed)
        {
            changed = false;
            foreach (int map in reach.ToArray())
                if (byMap.TryGetValue(map, out var facts)) Apply(facts);
            foreach (int ce in live.ToArray())
                if (byCommon.TryGetValue(ce, out var facts)) Apply(facts);
        }
        bool Live(CommandPlace at, int[] guard) => (at.Map == 0 ? live.Contains(at.Event) : reach.Contains(at.Map)) && Holds(guard);

        var switches = new Dictionary<int, (int On, int Off, CommandPlace First)>();
        var setters = new Dictionary<int, HashSet<int>>();
        var rangesOff = new List<(int First, int Last)>();
        var items = new Dictionary<int, (int Add, int Remove, CommandPlace First)>();
        var learned = new Dictionary<int, (CommandPlace First, bool Live)>();
        var forgotten = new HashSet<int>();
        foreach (var fact in byMap.Values.Concat(byCommon.Values).SelectMany(list => list))
            switch (fact.Kind)
            {
                case Kind.SwitchOn:
                    for (int id = fact.A; id <= fact.B && id - fact.A < 64; id++)
                    {
                        var seen = switches.GetValueOrDefault(id, (0, 0, fact.At));
                        switches[id] = (seen.Item1 + 1, seen.Item2, seen.Item1 == 0 ? fact.At : Earlier(seen.Item3, fact.At));
                        if (!setters.TryGetValue(id, out var where)) setters[id] = where = [];
                        where.Add(fact.At.Map);
                    }
                    break;
                case Kind.SwitchOff when fact.A == fact.B:
                    var off = switches.GetValueOrDefault(fact.A, (0, 0, fact.At));
                    switches[fact.A] = (off.Item1, off.Item2 + 1, off.Item3);
                    break;
                case Kind.SwitchOff when fact.B - fact.A < WidestReset:
                    rangesOff.Add((fact.A, fact.B));
                    break;
                case Kind.ItemAdd or Kind.ItemRemove:
                    var had = items.GetValueOrDefault(fact.A, (0, 0, fact.At));
                    items[fact.A] = fact.Kind == Kind.ItemAdd ? (had.Item1 + 1, had.Item2, had.Item1 == 0 ? fact.At : Earlier(had.Item3, fact.At))
                                                              : (had.Item1, had.Item2 + 1, had.Item3);
                    break;
                case Kind.Learn when fact.A == scan.Recorder && scan.Recorder > 0:
                    bool alive = Live(fact.At, fact.Guard);
                    learned[fact.B] = learned.TryGetValue(fact.B, out var known) ? (Earlier(known.First, fact.At), known.Live || alive) : (fact.At, alive);
                    break;
                case Kind.Forget when fact.A == scan.Recorder || fact.A == 0:
                    forgotten.Add(fact.B);
                    break;
            }
        foreach (var (id, seen) in switches)
            if (seen.On > 0) scan.FirstOn[id] = seen.First;
        scan.FindTemporary(byMap.Values.Concat(byCommon.Values));
        for (int id = 1; id <= db.SwitchCount; id++)
            if (db.SwitchName(id).Contains(options.ScratchSwitch, StringComparison.Ordinal)) scan.Temporary.Add(id);
        foreach (var (skill, seen) in learned) scan.Learned[skill] = seen.First;
        foreach (var (id, seen) in switches.OrderBy(s => s.Key))
            if (seen.On > 0 && seen.Off == 0 && id != options.DebugSwitch && !rangesOff.Any(r => id >= r.First && id <= r.Last))
                scan.Flags.Add(new FlagFinding(id, db.SwitchName(id), seen.First, id < settable.Length && (settable[id] || asked[id]),
                                               askers.TryGetValue(id, out var asking) && asking.Any(map => !setters[id].Contains(map))));
        foreach (var (id, seen) in items.OrderBy(i => i.Key))
            if (seen.Add > 0 && seen.Remove == 0 && db.Items.ContainsKey(id))
                scan.Items.Add(new ItemFinding(id, db.ItemName(id), seen.First, id < obtainable.Length && obtainable[id]));

        scan.FindEffects(db, pickups);
        scan.FindVisits(game, table, reach, reachedBy, learned, forgotten);
        return scan;
    }

    private void FindTemporary(IEnumerable<List<Fact>> lists)
    {
        var kept = new HashSet<int>();
        foreach (var page in lists.SelectMany(list => list).Where(f => f.Kind is Kind.SwitchOn or Kind.SwitchOff).GroupBy(f => (f.At.Map, f.At.Event, f.At.Page)))
        {
            var facts = page.ToList();
            foreach (var on in facts.Where(f => f.Kind == Kind.SwitchOn && f.A == f.B))
            {
                if (facts.Any(f => f.Kind == Kind.SwitchOff && f.A <= on.A && on.A <= f.B && f.At.Line > on.At.Line)) Temporary.Add(on.A);
                else kept.Add(on.A);
            }
        }
        Temporary.ExceptWith(kept);
    }

    private static Dictionary<int, int> AwakeForms(DatabaseView db, IReadOnlySet<int> handedOut)
    {
        var swaps = new List<Dictionary<int, int>>();
        foreach (var ce in db.CommonEvents.Values)
        {
            var pairs = new Dictionary<int, int>();
            var commands = ce.Commands;
            for (int i = 0; i < commands.Length; i++)
            {
                var c = commands[i];
                if (c.Code != Cmd.Branch || c.Arg(0) != 4 || c.Arg(2) != 0) continue;
                for (int j = i + 1; j < commands.Length && commands[j].Indent > c.Indent; j++)
                    if (commands[j].Code == Cmd.Item && commands[j].Arg(0) == 0 && commands[j].Arg(1) == 0 && commands[j].Arg(2) != c.Arg(1))
                        pairs[c.Arg(1)] = commands[j].Arg(2);
            }
            if (pairs.Count >= 5) swaps.Add(pairs);
        }
        var awake = new Dictionary<int, int>();
        foreach (var one in swaps)
            foreach (var (from, to) in one)
                if (handedOut.Contains(from) && swaps.Any(other => other != one && other.GetValueOrDefault(to) == from)) awake[from] = to;
        return awake;
    }

    private void FindEffects(DatabaseView db, List<Pickup> pickups)
    {
        var awake = AwakeForms(db, pickups.Select(p => p.Item).ToHashSet());
        foreach (var group in pickups.GroupBy(p => p.Item).OrderBy(g => g.Key))
        {
            var first = group.MinBy(p => (p.At.Map, p.At.Event, p.At.Page, p.At.Line));
            int flag = group.GroupBy(p => p.Switch).MaxBy(g => g.Count())!.Key;
            Effects.Add(new EffectFinding(group.Key, awake.GetValueOrDefault(group.Key), flag, first.Actor, db.ItemName(group.Key), first.At));
        }
    }

    private readonly record struct CountBlock(bool Skill, int Id, int Add);

    private sealed record Table(List<CountBlock> Blocks, Dictionary<int, int> CounterMap, List<int> Seeds);

    private int _reachedVariable, _mapVariable;

    private Table ReadTable(DatabaseView db, ScanOptions options)
    {
        var table = new Table([], [], []);
        if (Recorder == 0) return table;
        static bool Adds(EventCommand c) => c.Code == Cmd.Variable && c.Arg(0) == 0 && c.Arg(3) == 1 && c.Arg(4) == 0;
        bool AsksRecord(EventCommand c) => c.Code == Cmd.Branch && c.Arg(0) == 5 && c.Arg(1) == Recorder && c.Arg(2) == 4;

        _mapVariable = db.CommonEvents.Values.SelectMany(ce => ce.Commands)
            .Where(c => c.Code == Cmd.Skills && c.Arg(0) == 1 && c.Arg(1) == Recorder && c.Arg(2) == 0 && c.Arg(3) == 1)
            .GroupBy(c => c.Arg(4)).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();

        var bare = db.CommonEvents.Values.Where(ce => !options.SkipCommonEvents.Contains(ce.Id))
            .Select(ce => (Event: ce, Lines: ce.Commands.Select((c, line) => (Command: c, Line: line))
                                                        .Where(l => l.Command.Code is not (Cmd.Comment or Cmd.CommentLine)).ToArray())).ToArray();
        var reachedVotes = new Dictionary<int, int>();
        foreach (var (_, lines) in bare)
            for (int i = 1; i + 1 < lines.Length; i++)
            {
                if (!AsksRecord(lines[i].Command) || !Adds(lines[i + 1].Command)) continue;
                reachedVotes[lines[i + 1].Command.Arg(1)] = reachedVotes.GetValueOrDefault(lines[i + 1].Command.Arg(1)) + 1;
            }
        if (reachedVotes.Count == 0) return table;
        _reachedVariable = reachedVotes.MaxBy(v => v.Value).Key;

        foreach (var (ce, lines) in bare)
        {
            int sample = -1;
            for (int i = 0; i + 1 < lines.Length; i++)
            {
                var (branch, next) = (lines[i].Command, lines[i + 1].Command);
                if (sample >= 0 && branch.Indent <= sample && branch.Code != Cmd.Else) sample = -1;
                if (sample < 0 && branch.Code == Cmd.Branch && branch.Arg(0) == 5 && branch.Arg(2) == 1) sample = branch.Indent;
                if (sample >= 0 || branch.Code != Cmd.Branch || !Adds(next) || next.Indent != branch.Indent + 1) continue;
                if (next.Arg(1) == _reachedVariable)
                {
                    if (AsksRecord(branch)) table.Blocks.Add(new CountBlock(true, branch.Arg(3), next.Arg(5)));
                    else if (branch.Arg(0) == 1 && branch.Arg(2) == 0 && branch.Arg(3) == 1 && branch.Arg(4) == 1)
                        table.Blocks.Add(new CountBlock(false, branch.Arg(1), next.Arg(5)));
                }
                else if (next.Arg(5) == 1 && branch.Arg(0) == 1 && branch.Arg(1) == _mapVariable && branch.Arg(2) == 0 && branch.Arg(4) == 0)
                    table.CounterMap[next.Arg(1)] = branch.Arg(3);
            }
        }
        foreach (var block in table.Blocks)
            if (block.Add > 0 && (block.Skill ? block.Id : table.CounterMap.GetValueOrDefault(block.Id)) is > 0 and int map)
                table.Seeds.Add(map);
        return table;
    }

    private void FindVisits(GameSnapshot game, Table table, HashSet<int> reach, HashSet<int> reachedBy,
                            Dictionary<int, (CommandPlace First, bool Live)> learned, HashSet<int> forgotten)
    {
        var db = game.Database;
        if (Recorder == 0) return;
        var listed = new HashSet<int>();
        foreach (var group in table.Blocks.GroupBy(b => (b.Skill, b.Id)))
        {
            var block = group.MaxBy(b => b.Add);
            if (block.Skill)
            {
                listed.Add(block.Id);
                Visits.Add(new VisitFinding(VisitKind.Record, block.Id, game.MapFiles.ContainsKey(block.Id) ? block.Id : 0, reach.Contains(block.Id)));
            }
            else
            {
                int map = table.CounterMap.GetValueOrDefault(block.Id);
                Visits.Add(new VisitFinding(VisitKind.Counter, block.Id, map, map == 0 || reach.Contains(map)));
            }
        }
        foreach (int map in reach.Order())
            if (!listed.Contains(map) && db.Skills.ContainsKey(map) && reachedBy.Contains(map) && listed.Add(map))
                Visits.Add(new VisitFinding(VisitKind.Record, map, map, true));
        foreach (var (skill, seen) in learned.OrderBy(l => l.Key))
            if (!forgotten.Contains(skill) && listed.Add(skill))
                Visits.Add(new VisitFinding(VisitKind.Record, skill, game.MapFiles.ContainsKey(skill) ? skill : 0, seen.Live));
    }

    private static CommandPlace Earlier(CommandPlace a, CommandPlace b) =>
        (a.Map, a.Event, a.Page, a.Line).CompareTo((b.Map, b.Event, b.Page, b.Line)) <= 0 ? a : b;
}

public static class Yume2kkiRules
{
    private static readonly string[] Hostile =
        ["呪", "祟", "怒り", "怒る", "敵解放", "プンスカ", "閉じ込め", "死亡", "閉店", "sisterchainsawed", "夢よ調和を"];
    private static readonly string[] Collected = ["壁紙", "初取", "到達", "SR", "ｼｽｸﾞﾗ", "パズル", "絵柄"];
    private static readonly string[] Undone = ["抑制", "解除", "防止"];

    public static bool Hostile_(string name) =>
        !Collected.Any(mark => name.Contains(mark, StringComparison.Ordinal)) &&
        !Undone.Any(mark => name.Contains(mark, StringComparison.Ordinal)) &&
        Hostile.Any(mark => name.Contains(mark, StringComparison.OrdinalIgnoreCase));

    public static int Season(int nights) => (nights % RotationLength + 4) / 3 % 4;

    public static IEnumerable<(int Variable, int Value)> Nights(Func<int, string> name, int nights)
    {
        yield return (Yume2kkiGame.Profile.NightsVariable, nights);
        if (name(55).Contains("入眠回数", StringComparison.Ordinal)) yield return (55, nights % RotationLength);
        if (name(94).Contains("季節", StringComparison.Ordinal)) yield return (94, Season(nights));
    }

    public const int RotationLength = 554400;
}
