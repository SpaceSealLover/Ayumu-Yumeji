using System.Collections.Concurrent;

namespace Ayumu_Yumeji.Lcf;

public readonly record struct LoopBreak(CommandPlace At, LoopExit Exit);

public readonly record struct CommandPlace(int Map, int Event, int Page, int Line)
{
    public bool InCommonEvent => Map == 0;
    public bool InBattle => Map < 0;
    public int Part => Math.Max(Map, 0);
}

public enum UseKind : byte { Read, Write, PageCondition, Pointer }

public readonly record struct Use(CommandPlace At, UseKind Kind, byte Op = 0, int Value = int.MinValue);

public readonly record struct Assignment(CommandPlace At, int First, int Last, bool ByPointer, byte Op, byte Operand, int X, int Y)
{
    public const byte Here = 100, Unknown = 255;
}

public readonly record struct VariableTeleport(CommandPlace At, int Variable, Numbers? Maps, int X = -1, int Y = -1, int Guard = 0);

public readonly record struct CalledTeleport(CommandPlace At, CommandPlace Call, int Variable, Numbers? Maps, int X, int Y, int Guard);

public readonly record struct RangeUse(CommandPlace At, int First, int Last, UseKind Kind, byte Op = 0, int Value = int.MinValue);

public readonly record struct MapLink(int FromMap, int Event, int Page, int Line, int X, int Y, int ToMap, int ToX, int ToY, int Guard = 0);

public readonly record struct TextEntry(CommandPlace At, int Code, int Offset, int Length);

public sealed record TextPart(byte[] Bytes, TextEntry[] Entries)
{
    public ReadOnlySpan<byte> Of(TextEntry entry) => Bytes.AsSpan(entry.Offset, entry.Length);
}

public sealed partial class GameIndex
{
    public int MapCount { get; private set; }
    public bool ManiacLoops => _kept?.ManiacLoops == true;
    public int EventCount { get; private set; }
    public int CommandCount { get; private set; }
    public List<int> Failed { get; } = [];

    public Dictionary<int, List<Use>> Switches { get; } = [];
    public Dictionary<int, List<Use>> Variables { get; } = [];
    public Dictionary<int, List<Use>> Strings { get; } = [];
    public Dictionary<int, List<Use>> Items { get; } = [];
    public Dictionary<int, List<Use>> Actors { get; } = [];
    public Dictionary<int, List<Use>> Skills { get; } = [];
    public Dictionary<int, List<Use>> States { get; } = [];
    public Dictionary<int, List<Use>> CommonEventCalls { get; } = [];
    public List<RangeUse> SwitchRanges { get; } = [];
    public List<RangeUse> VariableRanges { get; } = [];
    public List<RangeUse> StringRanges { get; } = [];
    public List<MapLink> Links { get; } = [];
    public List<CommandPlace> VariableLinks { get; } = [];
    public List<LoopBreak> LoopBreaks { get; } = [];
    public List<VariableTeleport> VariableTeleports { get; } = [];
    public List<CalledTeleport> CalledTeleports { get; } = [];
    public Guard[] Guards { get; private set; } = [Guard.None];
    public List<Assignment> Assignments { get; } = [];
    public HashSet<int> BattleCalls { get; } = [];
    public HashSet<int> PointMaps { get; } = [];
    public Dictionary<int, (int Events, int Width, int Height)> MapSizes { get; } = [];
    public Dictionary<int, int> MapChipsets { get; } = [];

    public const int EventName = -1;

    public TextPart[] TextParts { get; private set; } = [];
    public int CommandTexts { get; private set; }

    private sealed record Shared(Dictionary<int, CommandWrites> Commons, CommandWrites Parallel, List<(int Switch, CommandWrites Writes)> Switched,
                                 HashSet<int> CallSelf, CommandWrites Every, IReadOnlyDictionary<int, CommonEvent> Events, Func<int, Map?> Arrive,
                                 AnalysisLimits Limits, bool ManiacLoops)
    {
        public static Shared Of(IReadOnlyDictionary<int, CommonEvent> events, AnalysisLimits limits, Func<int, Map?>? arrive = null, bool maniacLoops = false)
        {
            var (commons, parallel, switched) = CommandWrites.Summaries(events);
            var callSelf = commons.Where(c => c.Value.MapCalls.Any(call => call.Event == CommandWrites.ThisEvent)).Select(c => c.Key).ToHashSet();
            var every = new CommandWrites();
            every.Add(parallel);
            foreach (var (_, writes) in switched) every.Add(writes);
            return new Shared(commons, parallel, switched, callSelf, every, events, arrive ?? (_ => null), limits, maniacLoops);
        }

        public readonly ConcurrentDictionary<int, CommandWrites?> Arrivals = new();

        public bool Transfers(int common) => Commons.TryGetValue(common, out var writes) && writes.Transfers;
        public bool ByVariables(int common) => Commons.TryGetValue(common, out var writes) && writes.ByVariables;
    }

    private sealed partial class Part(System.Text.Encoding encoding, bool is2003, Shared shared)
    {
        public readonly Dictionary<int, List<Use>> Switches = [], Variables = [], Strings = [], Items = [], Actors = [], Skills = [], States = [], Calls = [];
        public readonly List<RangeUse> SwitchRanges = [], VariableRanges = [], StringRanges = [];
        public readonly List<MapLink> Links = [];
        public readonly List<CommandPlace> VariableLinks = [];
        public readonly List<LoopBreak> LoopBreaks = [];
        public readonly List<VariableTeleport> VariableTeleports = [];
        public readonly List<CalledTeleport> Called = [];
        public readonly GuardTable Guards = new();
        public readonly List<Assignment> Assignments = [];
        public readonly List<int> BattleCalls = [];
        public readonly List<int> PointMaps = [];
        public readonly MemoryStream Text = new();
        public readonly List<TextEntry> Texts = [];
        public readonly List<(int Map, int Events, int Width, int Height)> Sizes = [];
        public readonly List<(int Map, int Chipset)> Chipsets = [];
        public int Events, Commands;
        public bool Failed;
        public HashSet<int>? ArrivedIds;

        public void Finish()
        {
            foreach (var table in Tables)
                foreach (var list in table.Values) InOrder(list, ByPlace);
            InOrder(SwitchRanges, (a, b) => Compare(a.At, b.At));
            InOrder(VariableRanges, (a, b) => Compare(a.At, b.At));
            InOrder(StringRanges, (a, b) => Compare(a.At, b.At));
            InOrder(Links, (a, b) => (a.FromMap, a.Event, a.Page, a.Line).CompareTo((b.FromMap, b.Event, b.Page, b.Line)));
            InOrder(VariableLinks, Compare);
            InOrder(LoopBreaks, (a, b) => Compare(a.At, b.At));
            InOrder(Texts, (a, b) => Compare(a.At, b.At));
        }

        public PartInfo Info(int map) =>
            new(map, Failed, VariableTeleports.Count, Called.Count, Assignments.Count, Texts.Count(t => t.Code != EventName),
                Texts.Count == 0 ? null : new TextPart(Text.ToArray(), [.. Texts]), Events, Commands,
                Guards.ToArray(), ArrivedIds == null ? [] : [.. ArrivedIds.Order()], [.. PointMaps.Distinct()], [.. BattleCalls.Distinct()]);

        public void Name(int map, int ev, string name)
        {
            if (name.Length == 0) return;
            byte[] bytes = encoding.GetBytes(name);
            Texts.Add(new TextEntry(new CommandPlace(map, ev, 0, -1), EventName, (int)Text.Length, bytes.Length));
            Text.Write(bytes);
        }

        private Dictionary<int, List<Use>>[] Tables => [Switches, Variables, Strings, Items, Actors, Skills, States, Calls];

        public void Take(Part from)
        {
            foreach (var (held, into) in from.Tables.Zip(Tables))
                foreach (var (id, uses) in held)
                {
                    if (!into.TryGetValue(id, out var list)) into[id] = list = [];
                    list.AddRange(uses);
                }
            SwitchRanges.AddRange(from.SwitchRanges);
            VariableRanges.AddRange(from.VariableRanges);
            StringRanges.AddRange(from.StringRanges);
            LoopBreaks.AddRange(from.LoopBreaks);
            int offset = (int)Text.Length;
            from.Text.WriteTo(Text);
            Texts.AddRange(from.Texts.Select(entry => entry with { Offset = entry.Offset + offset }));
        }

        public void Add(Dictionary<int, List<Use>> to, int id, CommandPlace at, UseKind kind, int op = 0, int value = int.MinValue)
        {
            if (id <= 0) return;
            if (!to.TryGetValue(id, out var list)) to[id] = list = [];
            list.Add(new Use(at, kind, (byte)op, value));
        }

        private EventCommand Entered(EventCommand[] commands, int line)
        {
            var c = commands[line];
            Land(line);
            if (_branches.Count > 0 || c.Code == Cmd.Branch) Nest(c);
            return c;
        }

        public void Scan(EventCommand[] commands, int map, int ev, int page, int x, int y, bool root)
        {
            Commands += commands.Length;
            Begin(commands);
            _branches.Clear();
            _guardIds.Clear();
            _version++;
            (_moved, _away) = (false, 0);
            _followed = 0;
            for (int line = 0; line < commands.Length; line++)
            {
                var at = new CommandPlace(map, ev, page, line);
                var c = Entered(commands, line);
                if (c.RawText.Length > 0)
                {
                    Texts.Add(new TextEntry(at, c.Code, (int)Text.Length, c.RawText.Length));
                    Text.Write(c.RawText);
                }
                switch (c.Code)
                {
                    case Cmd.Switch:
                        if (c.Arg(0) == 0) Add(Switches, c.Arg(1), at, UseKind.Write, c.Arg(3));
                        else if (c.Arg(0) == 1) SwitchRanges.Add(new RangeUse(at, c.Arg(1), c.Arg(2), UseKind.Write, (byte)c.Arg(3)));
                        else Add(Variables, c.Arg(1), at, UseKind.Pointer);
                        break;
                    case Cmd.Variable:
                        if (c.Arg(0) == 0) Add(Variables, c.Arg(1), at, UseKind.Write, c.Arg(3), c.Arg(4) == 0 ? c.Arg(5) : int.MinValue);
                        else if (c.Arg(0) == 1)
                            VariableRanges.Add(new RangeUse(at, c.Arg(1), c.Arg(2), UseKind.Write, (byte)c.Arg(3), c.Arg(4) == 0 ? c.Arg(5) : int.MinValue));
                        else if (c.Arg(0) == 3)
                        {
                            Add(Variables, c.Arg(1), at, UseKind.Pointer);
                            Add(Variables, c.Arg(2), at, UseKind.Pointer);
                        }
                        else if (c.Arg(0) == 2) Add(Variables, c.Arg(1), at, UseKind.Pointer);
                        VariableOperand(c, at);
                        break;
                    case Cmd.Branch:
                        switch (c.Arg(0))
                        {
                            case 0: Add(Switches, c.Arg(1), at, UseKind.Read, c.Arg(2)); break;
                            case 1:
                                Add(Variables, c.Arg(1), at, UseKind.Read, c.Arg(4), c.Arg(2) == 0 ? c.Arg(3) : int.MinValue);
                                ValueRead(c.Arg(2), c.Arg(3), at);
                                break;
                            case 4:
                                if (c.Arg(3) == 0) Add(Items, c.Arg(1), at, UseKind.Read);
                                else ValueRead(c.Arg(3), c.Arg(1), at);
                                break;
                            case 5:
                                if (c.Arg(4) == 0) Add(Actors, c.Arg(1), at, UseKind.Read);
                                else ValueRead(c.Arg(4), c.Arg(1), at);
                                if (c.Arg(2) == 5) Add(Items, c.Arg(3), at, UseKind.Read);
                                else if (c.Arg(2) == 4) Add(Skills, c.Arg(3), at, UseKind.Read);
                                else if (c.Arg(2) == 6) Add(States, c.Arg(3), at, UseKind.Read);
                                break;
                            case 6: ValueRead(c.Arg(3), c.Arg(1), at); break;
                            case 13: Add(Variables, c.Arg(1), at, UseKind.Pointer); break;
                            case 14:
                                Add(Variables, c.Arg(1), at, UseKind.Pointer);
                                ValueRead(c.Arg(2), c.Arg(3), at);
                                break;
                            case 15:
                                if ((c.Arg(1) & 15) == 0) Add(Strings, c.Arg(2), at, UseKind.Read);
                                else Add(Variables, c.Arg(2), at, UseKind.Pointer);
                                if ((c.Arg(1) >> 4 & 15) == 1) Add(Strings, c.Arg(3), at, UseKind.Read);
                                else if ((c.Arg(1) >> 4 & 15) == 2) Add(Variables, c.Arg(3), at, UseKind.Pointer);
                                break;
                        }
                        break;
                    case Cmd.Item:
                        if (c.Arg(1) == 0) Add(Items, c.Arg(2), at, UseKind.Write, c.Arg(0));
                        else Add(Variables, c.Arg(2), at, UseKind.Pointer);
                        if (c.Arg(3) == 1) Add(Variables, c.Arg(4), at, UseKind.Read);
                        break;
                    case Cmd.Skills:
                        if (c.Arg(3) == 0) Add(Skills, c.Arg(4), at, UseKind.Write, c.Arg(2));
                        else Add(Variables, c.Arg(4), at, UseKind.Pointer);
                        break;
                    case Cmd.Condition: Add(States, c.Arg(3), at, UseKind.Write, c.Arg(2)); break;
                    case Cmd.InputNumber: Add(Variables, c.Arg(1), at, UseKind.Write); break;
                    case Cmd.KeyInput: Add(Variables, c.Arg(0), at, UseKind.Write); break;
                    case Cmd.MemorizeLocation:
                        for (int i = 0; i < 3; i++) Add(Variables, c.Arg(i), at, UseKind.Write);
                        break;
                    case Cmd.TeleportTargets when c.Arg(0) == 0: PointMaps.Add(c.Arg(1)); break;
                    case Cmd.EscapeTarget: PointMaps.Add(c.Arg(0)); break;
                    case Cmd.RecallLocation:
                        for (int i = 0; i < 3; i++) Add(Variables, c.Arg(i), at, UseKind.Read);
                        break;
                    case Cmd.StoreTerrainId or Cmd.StoreEventId:
                        Add(Variables, c.Arg(3), at, UseKind.Write);
                        break;
                    case Cmd.BattleCallCommonEvent: Add(Calls, c.Arg(0), at, UseKind.Read); break;
                    case Cmd.CallEvent:
                        if (c.Arg(0) == 0) Add(Calls, c.Arg(1), at, UseKind.Read, 0, !at.InBattle && shared.Transfers(c.Arg(1)) ? GuardId(-c.Arg(1)) : int.MinValue);
                        else if (c.Arg(0) == 2)
                        {
                            Add(Variables, c.Arg(1), at, UseKind.Pointer);
                            Add(Variables, c.Arg(2), at, UseKind.Pointer);
                        }
                        break;
                    case Cmd.ShowPicture or Cmd.MovePicture or Cmd.ErasePicture: PictureReads(c, at); break;
                    case Cmd.SetVehicleLocation when c.Arg(1) != 0:
                        for (int i = 2; i < 5; i++) Add(Variables, c.Arg(i), at, UseKind.Read);
                        break;
                    case var code when CommandEdit.Extended(code):
                        FormUses(c, at);
                        break;
                }
                if (c.Code is not (Cmd.Branch or Cmd.Variable)) ActorUses(c, at);
                if (c.PartyTarget is { } to) Links.Add(new MapLink(map, ev, page, line, x, y, to.Map, to.X, to.Y, GuardId(to.Map)));
                else if (c.PartyMapVariable > 0)
                {
                    VariableLinks.Add(at);
                    var (variable, maps, toX, toY) = Destination(c);
                    VariableTeleports.Add(new VariableTeleport(at, variable, maps, toX, toY, GuardId(maps != null && maps.Single(out int one) ? one : 0, Picks(c.PartyMapVariable))));
                }
                else if (root && c.Code == Cmd.CallEvent) Call(c, at, 1);
                if (c.Code == Cmd.BreakLoop && CommandRules.BreakExit(commands, line) is var exit && exit.Misses(false)) LoopBreaks.Add(new LoopBreak(at, exit));
                foreach (var uses in CommandExpressions.Of(c)) Expression(uses, at);
                Track(c, at);
            }
        }

        private void ValueRead(int mode, int id, CommandPlace at)
        {
            if (mode == 1) Add(Variables, id, at, UseKind.Read);
            else if (mode == 2) Add(Variables, id, at, UseKind.Pointer);
        }

        private void Expression(ExpressionUses uses, CommandPlace at)
        {
            foreach (int id in uses.ReadVariables) Add(Variables, id, at, UseKind.Read);
            foreach (int id in uses.WriteVariables) Add(Variables, id, at, UseKind.Write);
            foreach (int id in uses.ReadSwitches) Add(Switches, id, at, UseKind.Read);
            foreach (int id in uses.ReadItems) Add(Items, id, at, UseKind.Read);
            foreach (int id in uses.ReadActors) Add(Actors, id, at, UseKind.Read);
            foreach (int id in uses.WriteSwitches) Add(Switches, id, at, UseKind.Write);
        }

        private void VariableOperand(EventCommand c, CommandPlace at)
        {
            int A(int i) => c.Arg(i);
            void Nibbles(int word, params int[] ids)
            {
                for (int i = 0; i < ids.Length; i++) ValueRead(A(word) >> i * 4 & 15, A(ids[i]), at);
            }
            switch (A(4))
            {
                case 1: Add(Variables, A(5), at, UseKind.Read); break;
                case 2: Add(Variables, A(5), at, UseKind.Pointer); break;
                case 3: Nibbles(7, 5, 6); break;
                case 4:
                    if (A(7) == 0) Add(Items, A(5), at, UseKind.Read);
                    else ValueRead(A(7), A(5), at);
                    break;
                case 5:
                    if ((A(7) & 15) == 0) Add(Actors, A(5), at, UseKind.Read);
                    else Nibbles(7, 5);
                    break;
                case 6 or 8 or 9 or 12: Nibbles(7, 5); break;
                case 10:
                    if (A(6) == 0) Add(Switches, A(5), at, UseKind.Read);
                    else Add(Variables, A(5), at, UseKind.Pointer);
                    break;
                case 11 or 16 or 17: Nibbles(7, 5, 6); break;
                case 13 or 14: Nibbles(7, 5, 8); break;
                case 15: Nibbles(8, 5, 6); break;
                case 18: Nibbles(6, 5); break;
                case 19: Nibbles(8, 6, 7); break;
                case 20: Nibbles(10, 6, 7, 8, 9); break;
                case 22: Nibbles(5, 6, 7, 8, 9); break;
                case 23 or 24 or 25: Nibbles(5, 6, 7); break;
            }
        }

        private void ActorUses(EventCommand c, CommandPlace at)
        {
            if (CommandForms.Of(c.Code, is2003) is not { } def) return;
            var kind = c.Code is Cmd.GetBattleInfo or Cmd.GetGameInfo ? UseKind.Read : UseKind.Write;
            int op = c.Code == Cmd.Party && kind == UseKind.Write ? c.Arg(0) + 1 : 0, last = -1;
            foreach (var param in def.Params)
            {
                if (param.Kind != ParamKind.Actor || param.Index == last || (param.Only2003 && !is2003) || !param.Used(c.Args)) continue;
                last = param.Index;
                Add(Actors, param.Read(c.Args), at, kind, op);
            }
        }

        private void FormUses(EventCommand c, CommandPlace at)
        {
            if (CommandForms.Of(c.Code, is2003) is not { } def) return;
            foreach (var param in def.Params)
            {
                if (param.Kind is not (ParamKind.Variable or ParamKind.StringVariable or ParamKind.Switch) || param.Ends || (param.Only2003 && !is2003) ||
                    !param.Used(c.Args))
                    continue;
                var (table, ranges) = param.Kind switch
                {
                    ParamKind.Variable => (Variables, VariableRanges),
                    ParamKind.Switch => (Switches, SwitchRanges),
                    _ => (Strings, StringRanges),
                };
                int id = param.Read(c.Args);
                if (param.Points || param.Through) Add(table, id, at, UseKind.Pointer);
                else if (!param.Writes) Add(table, id, at, UseKind.Read);
                else if (param.Until >= 0 && id > 0) ranges.Add(new RangeUse(at, Math.Min(id, c.Arg(param.Until)), Math.Max(id, c.Arg(param.Until)), UseKind.Write));
                else if (param.Run > 1 && id > 0) ranges.Add(new RangeUse(at, id, id + param.Run - 1, UseKind.Write));
                else Add(table, id, at, UseKind.Write);
            }
            if (c.Code == Cmd.ShowStringPicture) StringPictureUses(c, at);
            if (c.Code == Cmd.Script) ScriptResultUses(c, at);
        }

        private void ScriptResultUses(EventCommand c, CommandPlace at)
        {
            foreach (var (type, id) in CommandWrites.ScriptResults(c))
                switch (type)
                {
                    case 0: Add(Switches, id, at, UseKind.Write); break;
                    case 2: Add(Variables, id, at, UseKind.Write); break;
                    case 4: Add(Strings, id, at, UseKind.Write); break;
                    default: Add(Variables, id, at, UseKind.Pointer); break;
                }
        }

        private void StringPictureUses(EventCommand c, CommandPlace at)
        {
            var (modes, texts) = TextPieces.Split(encoding.GetString(c.RawText));
            foreach (var (_, mode, id) in TextPieces.References(modes, texts, c.Arg(TextPieces.FirstReference)))
            {
                if (mode == 1) Add(Strings, id, at, UseKind.Read);
                else Add(Variables, id, at, UseKind.Pointer);
            }
        }

        private void PictureReads(EventCommand c, CommandPlace at)
        {
            void Read(bool variable, int id)
            {
                if (variable) Add(Variables, id, at, UseKind.Read);
            }
            if (c.Code == Cmd.ErasePicture)
            {
                Read(c.Arg(1) == 1, c.Arg(0));
                return;
            }
            Read(c.Arg(17) == 1, c.Arg(0));
            Read(c.Arg(1) == 1, c.Arg(2));
            Read(c.Arg(1) == 1, c.Arg(3));
            Read(c.Arg(20) == 1, c.Arg(5));
            Read(c.Arg(21) == 1, c.Arg(6));
            if (c.Code != Cmd.ShowPicture) return;
            Read(c.Arg(18) > 0, c.Arg(19));
            Read(c.Arg(22) > 0 && c.Arg(24) == 1, c.Arg(25));
        }

        private (int Variable, Numbers? Maps, int X, int Y) Destination(EventCommand c)
        {
            var (maps, variable) = Held(c.PartyMapVariable);
            bool recall = c.Code == Cmd.RecallLocation;
            int Fixed(int held) => held > 0 && Held(held).Maps is { } numbers && numbers.Single(out int number) ? number : -1;
            return (variable, maps?.Copy(), Fixed(recall ? c.Arg(1) : c.Arg(3)), Fixed(recall ? c.Arg(2) : c.Arg(4)));
        }

        private PageCondition _condition = PageCondition.None;
        private Need[]? _pageNeeds;
        internal readonly record struct Draw(CommandPlace At, int Variable, int Low, int High, byte Op, int Value);

        private readonly List<(int Indent, Need[] Needs, bool Unless, Draw? Draw)> _branches = [];
        private int _version;
        private IReadOnlyList<EventPage>? _pages;
        private int _page;
        private (Need[]? Needs, int[] Leads)[]? _eventPages;
        private Guard _outer = Guard.None;
        private readonly Dictionary<(int Version, int Target, Odds Extra), int> _guardIds = [];

        private void Page(IReadOnlyList<EventPage>? pages, int page)
        {
            (_pages, _page, _condition, _pageNeeds) = (pages, page, pages?[page].Condition ?? PageCondition.None, null);
            _guardIds.Clear();
            _version++;
        }

        private void Nest(EventCommand c)
        {
            while (_branches.Count > 0)
            {
                var (indent, needs, _, draw) = _branches[^1];
                if (c.Indent > indent) break;
                _version++;
                if (c.Indent == indent && c.Code == Cmd.Else)
                {
                    _branches[^1] = (indent, needs.Length > 1 ? needs : [.. needs.Select(need => need.Not())], needs.Length > 1,
                                     draw is { } d ? d with { Op = Need.Opposite(d.Op) } : null);
                    return;
                }
                _branches.RemoveAt(_branches.Count - 1);
                if (c.Indent == indent && c.Code == Cmd.EndBranch) return;
            }
            if (c.Code != Cmd.Branch) return;
            var drawn = c.Arg(0) == 1 && c.Arg(2) == 0 && Drawn(c.Arg(1)) is { } roll
                ? roll with { Op = (byte)Math.Clamp(c.Arg(4), 0, 5), Value = c.Arg(3) } : (Draw?)null;
            _branches.Add((c.Indent, Need.Of(c), false, drawn));
            _version++;
        }

        private int GuardId(int target, Odds extra = default)
        {
            bool later = _pages != null && _page < _pages.Count - 1;
            if (!_outer.Any && !_outer.Odds.Chance && !extra.Chance && !_condition.Any && _branches.Count == 0 && !later) return 0;
            if (_guardIds.TryGetValue((_version, target, extra), out int id)) return id;
            var odds = _outer.Odds.And(extra);
            var chanced = new HashSet<(CommandPlace, int)>();
            foreach (var roll in _branches.Select(b => b.Draw).OfType<Draw>().GroupBy(d => (d.At, d.Variable)))
                if (Hits(roll) is > 0 and long hits)
                {
                    chanced.Add(roll.Key);
                    odds = odds.And(Odds.Reduced(hits, (long)roll.First().High - roll.First().Low + 1));
                }
            var needs = new List<Need>(_outer.Needs);
            foreach (var need in _pageNeeds ??= Need.Of(_condition, is2003))
                if (!needs.Contains(need)) needs.Add(need);
            var unless = new List<Need[]>(_outer.Unless);
            foreach (var (_, branch, negated, draw) in _branches)
                if (draw is { } drawn && chanced.Contains((drawn.At, drawn.Variable))) continue;
                else if (negated)
                {
                    if (!unless.Exists(known => known.AsSpan().SequenceEqual(branch))) unless.Add(branch);
                }
                else
                    foreach (var need in branch)
                        if (!needs.Contains(need)) needs.Add(need);
            if (later)
            {
                var pages = _eventPages ??= EventPages(_pages!);
                for (int i = _page + 1; i < pages.Length; i++)
                    if (pages[i].Needs is { Length: > 0 } shows && (target == 0 || Array.IndexOf(pages[i].Leads, target) < 0)) unless.Add(shows);
            }
            id = Guards.Id(new Guard([.. needs], [.. unless], odds));
            _guardIds[(_version, target, extra)] = id;
            return id;
        }

        private (Need[]? Needs, int[] Leads)[] EventPages(IReadOnlyList<EventPage> pages)
        {
            var found = new (Need[]?, int[])[pages.Count];
            var leads = new List<int>();
            for (int i = 0; i < found.Length; i++)
            {
                leads.Clear();
                foreach (var c in pages[i].Commands)
                    if (c.PartyTarget is { } to) leads.Add(to.Map);
                    else if (c.Code == Cmd.CallEvent && c.Arg(0) == 0) leads.Add(-c.Arg(1));
                var needs = Need.Of(pages[i].Condition, is2003);
                found[i] = (Array.TrueForAll(needs, need => need.Checkable) ? needs : null, [.. leads]);
            }
            return found;
        }

        private bool _quiet;
        private int _followed;
        private readonly HashSet<(int Map, int Event, int Page)> _chain = [];

        private void Call(EventCommand c, CommandPlace call, int depth)
        {
            var limits = shared.Limits;
            if (c.Arg(0) == 0)
            {
                int common = c.Arg(1);
                if (!shared.ByVariables(common) || !shared.Events.TryGetValue(common, out var ce)) return;
                int guard = GuardId(-common);
                if (depth <= limits.CallDepth && (long)_followed + ce.Commands.Length <= limits.CallCommands && !_chain.Contains((0, common, 0)))
                    Follow(ce.Commands, 0, common, 0, call, Guards[guard], depth);
                else Past(common, call, guard, []);
            }
            else if (c.Arg(0) == 1 && depth <= limits.CallDepth && (_held.Count > 0 || _runs.Count > 0) && CallWrites(c) is { ByVariables: true })
            {
                int ev = c.Arg(1) == 10005 ? _event : c.Arg(1);
                if (_map!.Events.TryGetValue(ev, out var target) && PageOf(target, c.Arg(2)) is { } page
                    && page.Commands.Length <= limits.CalledPage && (long)_followed + page.Commands.Length <= limits.CallCommands
                    && !_chain.Contains((_map.Id, ev, page.Number)))
                    Follow(page.Commands, _map.Id, ev, page.Number, call, Guards[GuardId(0)], depth);
            }
        }

        private static EventPage? PageOf(MapEvent ev, int number)
        {
            foreach (var page in ev.Pages)
                if (page.Number == number) return page;
            return null;
        }

        private void Follow(EventCommand[] commands, int map, int ev, int page, CommandPlace call, Guard outer, int depth)
        {
            _followed += commands.Length;
            _chain.Add((map, ev, page));
            var held = new Dictionary<int, (Numbers? Maps, int Variable)>(_held);
            var runs = _runs.ToList();
            var branches = _branches.ToList();
            var (forks, stopped, undone) = (_forks.ToList(), _stopped, _undo.Count);
            _forks.Clear();
            _stopped = false;
            var (pages, pageAt, condition, pageNeeds, eventPages, outerBefore, quiet, moved) = (_pages, _page, _condition, _pageNeeds, _eventPages, _outer, _quiet, _moved);
            var (list, flow, self, away) = (_list, _flow, _event, _away);
            (_pages, _condition, _pageNeeds, _outer, _quiet, _list, _flow) = (null, PageCondition.None, null, outer, true, commands, null);
            if (map > 0) _event = ev;
            _branches.Clear();
            _version++;
            for (int line = 0; line < commands.Length; line++)
            {
                var at = new CommandPlace(map, ev, page, line);
                var c = Entered(commands, line);
                if (c.PartyMapVariable > 0)
                {
                    var (variable, maps, toX, toY) = Destination(c);
                    if (map == 0 || maps != null || variable != c.PartyMapVariable)
                        Called.Add(new CalledTeleport(at, call, variable, maps, toX, toY, GuardId(maps != null && maps.Single(out int one) ? one : 0, Picks(c.PartyMapVariable))));
                }
                else if (c.Code == Cmd.CallEvent) Call(c, call, depth + 1);
                Track(c, at);
            }
            _held.Clear();
            foreach (var (variable, holds) in held) _held[variable] = holds;
            _runs.Clear();
            _runs.AddRange(runs);
            _forks.Clear();
            _forks.AddRange(forks);
            _stopped = stopped;
            _undo.RemoveRange(undone, _undo.Count - undone);
            _branches.Clear();
            _branches.AddRange(branches);
            (_pages, _page, _condition, _pageNeeds, _eventPages, _outer, _quiet, _moved) = (pages, pageAt, condition, pageNeeds, eventPages, outerBefore, quiet, moved);
            (_list, _flow, _event, _away) = (list, flow, self, away);
            _chain.Remove((map, ev, page));
            _version++;
        }

        private void Past(int common, CommandPlace call, int guard, HashSet<int> seen)
        {
            if (!seen.Add(common) || !shared.Events.TryGetValue(common, out var ce)) return;
            var commands = ce.Commands;
            for (int line = 0; line < commands.Length; line++)
            {
                var c = commands[line];
                if (c.PartyMapVariable > 0) Called.Add(new CalledTeleport(new CommandPlace(0, common, 0, line), call, c.PartyMapVariable, null, -1, -1, guard));
                else if (c.Code == Cmd.CallEvent && c.Arg(0) == 0 && shared.ByVariables(c.Arg(1))) Past(c.Arg(1), call, guard, seen);
            }
        }

        public void Scan(Map map)
        {
            Sizes.Add((map.Id, map.Events.Count, map.Width, map.Height));
            Chipsets.Add((map.Id, map.ChipsetId));
            Events += map.Events.Count;
            Alongside(map);
            _map = map;
            _callWrites.Clear();
            foreach (var ev in map.Events.Values)
            {
                Name(map.Id, ev.Id, ev.Name);
                (_event, _eventPages) = (ev.Id, null);
                for (int i = 0; i < ev.Pages.Count; i++)
                {
                    var page = ev.Pages[i];
                    var at = new CommandPlace(map.Id, ev.Id, page.Number, -1);
                    var cond = page.Condition;
                    if ((cond.Flags & PageCondition.UsesSwitchA) != 0) Add(Switches, cond.SwitchA, at, UseKind.PageCondition);
                    if ((cond.Flags & PageCondition.UsesSwitchB) != 0) Add(Switches, cond.SwitchB, at, UseKind.PageCondition);
                    if ((cond.Flags & PageCondition.UsesVariable) != 0) Add(Variables, cond.Variable, at, UseKind.PageCondition, 1, cond.Value);
                    if ((cond.Flags & PageCondition.UsesItem) != 0) Add(Items, cond.Item, at, UseKind.PageCondition);
                    if ((cond.Flags & PageCondition.UsesActor) != 0) Add(Actors, cond.Actor, at, UseKind.PageCondition);
                    _along = page.Trigger != 4;
                    Array.Clear(_on);
                    Page(ev.Pages, i);
                    Scan(page.Commands, map.Id, ev.Id, page.Number, ev.X, ev.Y, root: true);
                }
            }
            (_along, _map) = (false, null);
            _switched.Clear();
            _always.Clear();
            _starts.Clear();
            _startsBy.Clear();
            _callWrites.Clear();
            Page(null, 0);
        }
    }

    public static GameIndex Build(GameSnapshot game, Action<int, int>? progress = null, CancellationToken cancel = default)
    {
        var limits = AnalysisLimits.Current;
        var shared = Shared.Of(game.Database.CommonEvents, limits, id => Small(game, id, limits.ArrivalBytes), game.ManiacLoops);
        var common = Common(game.Database.CommonEvents, game.Database.Troops, game.Encoding, game.Is2003, shared);
        int[] ids = [.. game.MapFiles.Keys.Order()];
        var parts = Read(game, ids, shared, progress, cancel);
        var slots = new Slot[ids.Length + 1];
        slots[0] = new Slot(0, common, -1);
        for (int i = 0; i < ids.Length; i++) slots[i + 1] = new Slot(ids[i], parts[i], -1);
        return Assemble(slots, null, Basis(game, limits));
    }

    public static GameIndex Update(GameSnapshot game, GameIndex? before, IEnumerable<int> changed, Action<int, int>? progress = null, CancellationToken cancel = default)
    {
        var limits = AnalysisLimits.Current;
        var was = before?._kept;
        if (was == null || !ReferenceEquals(game.Database.CommonEvents, was.Events) || !SameBytes(game.Database.Troops, was.Troops)
            || !game.Encoding.Equals(was.Encoding) || game.Is2003 != was.Is2003 || !limits.Equals(was.Limits) || game.ManiacLoops != was.ManiacLoops)
            return Build(game, progress, cancel);
        var touched = new HashSet<int>(changed);
        foreach (var (id, path) in game.MapFiles)
            if (!was.Files.TryGetValue(id, out string? there) || there != path) touched.Add(id);
        foreach (int id in was.Files.Keys)
            if (!game.MapFiles.ContainsKey(id)) touched.Add(id);
        var again = new HashSet<int>();
        foreach (int id in touched)
            if (game.MapFiles.ContainsKey(id)) again.Add(id);
        foreach (var info in was.Parts)
            if (info.Arrived.Length > 0 && game.MapFiles.ContainsKey(info.Map) && info.Arrived.Any(touched.Contains)) again.Add(info.Map);
        if (again.Count * 4 > game.MapFiles.Count) return Build(game, progress, cancel);

        var shared = Shared.Of(game.Database.CommonEvents, limits, id => Small(game, id, limits.ArrivalBytes), game.ManiacLoops);
        var position = new Dictionary<int, int>();
        for (int i = 1; i < was.Parts.Length; i++) position[was.Parts[i].Map] = i;
        int[] ids = [.. game.MapFiles.Keys.Order()];
        var parts = Read(game, [.. ids.Where(again.Contains)], shared, again.Count > 64 ? progress : null, cancel);
        var slots = new Slot[ids.Length + 1];
        slots[0] = new Slot(0, null, 0);
        for (int i = 0, next = 0; i < ids.Length; i++)
            slots[i + 1] = again.Contains(ids[i]) ? new Slot(ids[i], parts[next++], -1) : new Slot(ids[i], null, position[ids[i]]);
        return Assemble(slots, before, Basis(game, limits));
    }

    private static Kept Basis(GameSnapshot game, AnalysisLimits limits) =>
        new(game.MapFiles, game.Database.CommonEvents, game.Database.Troops, game.Encoding, game.Is2003, limits, game.ManiacLoops, []);

    private static bool SameBytes(ReadOnlyMemory<byte>? a, ReadOnlyMemory<byte>? b) => a.HasValue == b.HasValue && (!a.HasValue || a.Value.Equals(b!.Value));

    private static Part[] Read(GameSnapshot game, int[] ids, Shared shared, Action<int, int>? progress, CancellationToken cancel)
    {
        var parts = new Part[ids.Length];
        int done = 0;
        Parallel.For(0, ids.Length, Workers.Options(cancel),
            i =>
            {
                Workers.Enter(cancel);
                var part = new Part(game.Encoding, game.Is2003, shared);
                try { part.Scan(game.LoadMap(ids[i])); }
                catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException)
                {
                    part.Failed = true;
                }
                finally { Workers.Leave(); }
                part.Finish();
                parts[i] = part;
                int n = Interlocked.Increment(ref done);
                if (n % 64 == 0 || n == ids.Length) progress?.Invoke(n, ids.Length);
            });
        return parts;
    }

    private static Map? Small(GameSnapshot game, int id, int most)
    {
        try
        {
            return game.MapFiles.TryGetValue(id, out var path) && new FileInfo(path).Length <= most ? game.LoadMap(id) : null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static GameIndex Of(IEnumerable<Map> maps, IReadOnlyDictionary<int, CommonEvent> commonEvents, System.Text.Encoding encoding, bool is2003 = false)
    {
        var shared = Shared.Of(commonEvents, AnalysisLimits.Current);
        var slots = new List<Slot> { new(0, Common(commonEvents, null, encoding, is2003, shared), -1) };
        foreach (var map in maps.OrderBy(m => m.Id))
        {
            var part = new Part(encoding, is2003, shared);
            part.Scan(map);
            part.Finish();
            slots.Add(new Slot(map.Id, part, -1));
        }
        return Assemble([.. slots], null, null);
    }

    private static Part Common(IReadOnlyDictionary<int, CommonEvent> commonEvents, ReadOnlyMemory<byte>? troops, System.Text.Encoding encoding, bool is2003, Shared shared)
    {
        var common = new Part(encoding, is2003, shared);
        foreach (var ce in commonEvents.Values)
        {
            common.Name(0, ce.Id, ce.Name);
            if (ce.UsesSwitch) common.Add(common.Switches, ce.SwitchId, new CommandPlace(0, ce.Id, 0, -1), UseKind.PageCondition);
            common.Scan(ce.Commands, 0, ce.Id, 0, 0, 0, root: ce.Trigger is 3 or 4);
        }
        var battle = new Part(encoding, is2003, shared);
        foreach (var (troop, fields) in LcfIO.ReadItems(troops))
            foreach (var (page, chunks) in LcfIO.ReadItems(fields.Get(0x0B)))
            {
                var commands = EventCommand.ReadList(chunks.Get(0x0C));
                foreach (var (table, id, op, value) in TroopUses(common, chunks.Get(2), is2003)) common.Add(table, id, new CommandPlace(-1, troop, page, -1), UseKind.PageCondition, op, value);
                battle.Scan(commands, -1, troop, page, 0, 0, root: false);
                common.Begin(commands);
                for (int line = 0; line < commands.Length; line++)
                {
                    common.Land(line);
                    common.Track(commands[line], new CommandPlace(-1, troop, page, line));
                }
            }
        common.BattleCalls.AddRange(battle.Calls.Keys);
        common.Take(battle);
        common.Finish();
        return common;
    }

    private static readonly (string Field, int Bit, Func<Part, Dictionary<int, List<Use>>> Table, string? Value)[] TroopConditions =
    [
        .. new (string Field, string Flag, Func<Part, Dictionary<int, List<Use>>> Table, string? Value)[]
            {
                ("switch_a_id", "Switch a", part => part.Switches, null), ("switch_b_id", "Switch b", part => part.Switches, null),
                ("variable_id", "Variable", part => part.Variables, "variable_value"), ("actor_id", "Actor HP", part => part.Actors, null),
                ("turn_actor_id", "Turn actor", part => part.Actors, null), ("command_actor_id", "Command actor", part => part.Actors, null),
            }
            .Select(c => (c.Field, LcfSchema.Flags("TroopPageCondition_Flags").Select(flag => flag.Label).ToList().IndexOf(c.Flag), c.Table, c.Value)),
    ];

    private static IEnumerable<(Dictionary<int, List<Use>> Table, int Id, int Op, int Value)> TroopUses(Part part, ReadOnlyMemory<byte>? held, bool is2003)
    {
        if (held is not { } data) yield break;
        var condition = LcfIO.ReadStruct(data);
        var def = LcfSchema.Struct("TroopPageCondition");
        int on = LcfValue.Int(condition, def.Field("flags")!, is2003);
        foreach (var (field, bit, table, value) in TroopConditions)
            if ((on >> bit & 1) != 0)
                yield return (table(part), LcfValue.Int(condition, def.Field(field)!, is2003), value == null ? 0 : 1,
                              value == null ? int.MinValue : LcfValue.Int(condition, def.Field(value)!, is2003));
    }

    private sealed record PartInfo(int Map, bool Failed, int Teleports, int Called, int Assignments, int CommandTexts, TextPart? Text,
                                   int Events, int Commands, Guard[] Guards, int[] Arrived, int[] PointMaps, int[] BattleCalls);

    private sealed record Kept(Dictionary<int, string> Files, IReadOnlyDictionary<int, CommonEvent> Events, ReadOnlyMemory<byte>? Troops,
                               System.Text.Encoding Encoding, bool Is2003, AnalysisLimits Limits, bool ManiacLoops, PartInfo[] Parts);

    private readonly record struct Slot(int Map, Part? Fresh, int Old);

    private Kept? _kept;

    private static int[] Starts(PartInfo[] parts, Func<PartInfo, int> count)
    {
        var start = new int[parts.Length + 1];
        for (int i = 0; i < parts.Length; i++) start[i + 1] = start[i] + count(parts[i]);
        return start;
    }

    private static GameIndex Assemble(Slot[] slots, GameIndex? before, Kept? basis)
    {
        var index = new GameIndex();
        var old = before?._kept;
        int n = slots.Length;
        var infos = new PartInfo[n];
        for (int i = 0; i < n; i++) infos[i] = slots[i].Fresh is { } part ? part.Info(slots[i].Map) : old!.Parts[slots[i].Old];

        bool[] gone = [];
        if (old != null)
        {
            gone = new bool[Math.Max(old.Parts[^1].Map, slots[^1].Map) + 1];
            foreach (var info in old.Parts) gone[info.Map] = true;
            foreach (var slot in slots)
                if (slot.Fresh == null) gone[slot.Map] = false;
        }

        var guards = new GuardTable();
        var local = new int[n][];
        int[]? remap = null;
        GuardTable? used = null;
        if (old != null)
        {
            used = new GuardTable();
            foreach (var guard in before!.Guards) used.Id(guard);
            remap = new int[before.Guards.Length];
            Array.Fill(remap, -1);
        }
        for (int i = 0; i < n; i++)
        {
            var table = infos[i].Guards;
            var ids = new int[table.Length];
            for (int k = 0; k < ids.Length; k++) ids[k] = guards.Id(table[k]);
            if (slots[i].Fresh == null)
                for (int k = 1; k < ids.Length; k++)
                    remap![used!.Id(table[k])] = ids[k];
            local[i] = ids;
        }
        if (remap != null)
        {
            bool same = true;
            for (int g = 0; g < remap.Length && same; g++) same = remap[g] < 0 || remap[g] == g;
            if (same) remap = null;
        }

        Dictionary<int, List<Use>> Gather(Func<Part, Dictionary<int, List<Use>>> table, bool calls = false)
        {
            var all = new Dictionary<int, List<Use>>();
            for (int i = 0; i < n; i++)
                if (slots[i].Fresh is { } part)
                    foreach (var (id, uses) in table(part))
                    {
                        if (calls)
                            for (int k = 0; k < uses.Count; k++)
                                if (uses[k].Value > 0) uses[k] = uses[k] with { Value = local[i][uses[k].Value] };
                        if (!all.TryGetValue(id, out var list)) all[id] = uses;
                        else list.AddRange(uses);
                    }
            return all;
        }
        JoinUses(index.Switches, before?.Switches, Gather(p => p.Switches), gone, null);
        JoinUses(index.Variables, before?.Variables, Gather(p => p.Variables), gone, null);
        JoinUses(index.Strings, before?.Strings, Gather(p => p.Strings), gone, null);
        JoinUses(index.Items, before?.Items, Gather(p => p.Items), gone, null);
        JoinUses(index.Actors, before?.Actors, Gather(p => p.Actors), gone, null);
        JoinUses(index.Skills, before?.Skills, Gather(p => p.Skills), gone, null);
        JoinUses(index.States, before?.States, Gather(p => p.States), gone, null);
        JoinUses(index.CommonEventCalls, before?.CommonEventCalls, Gather(p => p.Calls, calls: true), gone, remap);

        List<T> Cat<T>(Func<Part, List<T>> pick, Func<T, int[], T>? fix = null)
        {
            var all = new List<T>();
            for (int i = 0; i < n; i++)
                if (slots[i].Fresh is { } part)
                    foreach (var item in pick(part)) all.Add(fix == null ? item : fix(item, local[i]));
            return all;
        }
        index.SwitchRanges.AddRange(JoinSorted(before?.SwitchRanges, r => r.At.Part, gone, Cat(p => p.SwitchRanges), (a, b) => Compare(a.At, b.At), null));
        index.VariableRanges.AddRange(JoinSorted(before?.VariableRanges, r => r.At.Part, gone, Cat(p => p.VariableRanges), (a, b) => Compare(a.At, b.At), null));
        index.StringRanges.AddRange(JoinSorted(before?.StringRanges, r => r.At.Part, gone, Cat(p => p.StringRanges), (a, b) => Compare(a.At, b.At), null));
        index.Links.AddRange(JoinSorted(before?.Links, l => l.FromMap, gone, Cat(p => p.Links, FixGuard),
                                        (a, b) => (a.FromMap, a.Event, a.Page, a.Line).CompareTo((b.FromMap, b.Event, b.Page, b.Line)),
                                        remap == null ? null : l => FixGuard(l, remap)));
        index.VariableLinks.AddRange(JoinSorted(before?.VariableLinks, l => l.Map, gone, Cat(p => p.VariableLinks), Compare, null));
        index.LoopBreaks.AddRange(JoinSorted(before?.LoopBreaks, b => b.At.Part, gone, Cat(p => p.LoopBreaks), (a, b) => Compare(a.At, b.At), null));

        void Chain<T>(List<T> to, Func<Part, List<T>> pick, List<T>? was, int[] start, Func<PartInfo, int> count, Func<T, int[], T>? fix)
        {
            to.EnsureCapacity(infos.Sum(count));
            for (int i = 0; i < n; i++)
                if (slots[i].Fresh is { } part)
                    foreach (var item in pick(part)) to.Add(fix == null ? item : fix(item, local[i]));
                else
                    foreach (var item in System.Runtime.InteropServices.CollectionsMarshal.AsSpan(was).Slice(start[slots[i].Old], count(infos[i])))
                        to.Add(fix == null || remap == null ? item : fix(item, remap));
        }
        Chain(index.VariableTeleports, p => p.VariableTeleports, before?.VariableTeleports, old == null ? [] : Starts(old.Parts, p => p.Teleports), p => p.Teleports,
              (t, ids) => t.Guard == 0 ? t : t with { Guard = Number(ids, t.Guard) });
        Chain(index.CalledTeleports, p => p.Called, before?.CalledTeleports, old == null ? [] : Starts(old.Parts, p => p.Called), p => p.Called,
              (t, ids) => t.Guard == 0 ? t : t with { Guard = Number(ids, t.Guard) });
        Chain(index.Assignments, p => p.Assignments, before?.Assignments, old == null ? [] : Starts(old.Parts, p => p.Assignments), p => p.Assignments, null);

        foreach (var info in infos)
        {
            index.BattleCalls.UnionWith(info.BattleCalls);
            index.PointMaps.UnionWith(info.PointMaps);
            index.EventCount += info.Events;
            index.CommandCount += info.Commands;
            index.CommandTexts += info.CommandTexts;
            if (info.Failed) index.Failed.Add(info.Map);
        }
        for (int i = 0; i < n; i++)
        {
            if (slots[i].Fresh is { } part)
            {
                foreach (var (map, events, width, height) in part.Sizes) index.MapSizes[map] = (events, width, height);
                foreach (var (map, chipset) in part.Chipsets) index.MapChipsets[map] = chipset;
            }
            else
            {
                if (before!.MapSizes.TryGetValue(slots[i].Map, out var size)) index.MapSizes[slots[i].Map] = size;
                if (before.MapChipsets.TryGetValue(slots[i].Map, out int chipset)) index.MapChipsets[slots[i].Map] = chipset;
            }
        }
        index.MapCount = n - 1 - index.Failed.Count;
        index.Guards = guards.ToArray();
        index.TextParts = [.. infos.Select(info => info.Text).OfType<TextPart>()];
        if (basis != null) index._kept = basis with { Parts = infos };
        return index;
    }

    private static int Number(int[] ids, int guard) => ids[guard] >= 0 ? ids[guard] : throw new InvalidOperationException("A guard of a part that is gone.");

    private static MapLink FixGuard(MapLink link, int[] ids) => link.Guard == 0 ? link : link with { Guard = Number(ids, link.Guard) };

    private static void JoinUses(Dictionary<int, List<Use>> into, Dictionary<int, List<Use>>? before, Dictionary<int, List<Use>> fresh, bool[] gone, int[]? remap)
    {
        var keys = new List<int>(fresh.Keys);
        if (before != null)
            foreach (int id in before.Keys)
                if (!fresh.ContainsKey(id)) keys.Add(id);
        keys.Sort();
        Func<Use, Use>? mend = remap == null ? null : use => use.Value > 0 ? use with { Value = Number(remap, use.Value) } : use;
        foreach (int id in keys)
        {
            fresh.TryGetValue(id, out var add);
            if (before == null || !before.TryGetValue(id, out var was))
            {
                into[id] = add!;
                continue;
            }
            bool changes = add != null;
            for (int i = 0; i < was.Count && !changes; i++)
                changes = gone[was[i].At.Part] || (remap != null && was[i].Value > 0 && remap[was[i].Value] != was[i].Value);
            if (!changes)
            {
                into[id] = was;
                continue;
            }
            var joined = JoinSorted(was, use => use.At.Part, gone, add ?? [], ByPlace, mend);
            if (joined.Count > 0) into[id] = joined;
        }
    }

    private static List<T> JoinSorted<T>(List<T>? before, Func<T, int> mapOf, bool[] gone, List<T> fresh, Comparison<T> by, Func<T, T>? mend)
    {
        if (before == null) return fresh;
        var joined = new List<T>(before.Count + fresh.Count);
        int next = 0;
        foreach (var item in before)
        {
            if (gone[mapOf(item)]) continue;
            var kept = mend == null ? item : mend(item);
            while (next < fresh.Count && by(fresh[next], kept) < 0) joined.Add(fresh[next++]);
            joined.Add(kept);
        }
        while (next < fresh.Count) joined.Add(fresh[next++]);
        return joined;
    }

    private static void InOrder<T>(List<T> list, Comparison<T> by)
    {
        bool ordered = true;
        for (int i = 1; i < list.Count && ordered; i++) ordered = by(list[i - 1], list[i]) <= 0;
        if (ordered) return;
        var sorted = list.OrderBy(item => item, Comparer<T>.Create(by)).ToList();
        list.Clear();
        list.AddRange(sorted);
    }

    private static int ByPlace(Use a, Use b) => Compare(a.At, b.At);

    private static int Compare(CommandPlace a, CommandPlace b) =>
        (a.Map, a.Event, a.Page, a.Line).CompareTo((b.Map, b.Event, b.Page, b.Line));

    public IEnumerable<Use> SwitchUses(int id) => Uses(Switches, SwitchRanges, id);

    public IEnumerable<Use> VariableUses(int id) => Uses(Variables, VariableRanges, id);

    public IEnumerable<Use> StringUses(int id) => Uses(Strings, StringRanges, id);

    private static IEnumerable<Use> Uses(Dictionary<int, List<Use>> single, List<RangeUse> ranges, int id)
    {
        if (single.TryGetValue(id, out var list))
            foreach (var use in list) yield return use;
        foreach (var range in ranges)
            if (id >= range.First && id <= range.Last) yield return new Use(range.At, range.Kind, range.Op, range.Value);
    }
}
