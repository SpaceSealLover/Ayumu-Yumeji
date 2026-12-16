namespace Ayumu_Yumeji.Lcf;

public sealed partial class GameIndex
{
    public static long Hits(int low, int high, IEnumerable<Need> needs) =>
        Part.Hits(needs.Select(need => new Part.Draw(default, need.Id, low, high, need.Op, need.Value)));

    public (int Low, int High)? VisitRoll(GameSnapshot game, int map, int variable)
    {
        static bool Reset(byte op, int value) => op == 0 && value == 0;
        if (!Variables.TryGetValue(variable, out var uses) || uses.FindAll(use => use.Kind == UseKind.Write && !Reset(use.Op, use.Value)) is not [var write] || write.At.Map != map
            || VariableRanges.Exists(range => range.Kind == UseKind.Write && range.First <= variable && variable <= range.Last && !Reset(range.Op, range.Value)))
            return null;
        return game.LoadMap(map).Events.GetValueOrDefault(write.At.Event) is { Pages: [{ Trigger: 4, Condition.Flags: 0 } page] }
               && page.Commands is [{ Code: Cmd.Variable } roll, { Code: Cmd.EraseEvent }, ..]
               && roll.Arg(0) == 0 && roll.Arg(1) == variable && roll.Arg(3) == 0 && roll.Arg(4) == 3 && roll.Arg(6) > roll.Arg(5)
            ? (roll.Arg(5), roll.Arg(6)) : null;
    }

    private sealed partial class Part
    {
        private readonly Dictionary<int, (Numbers? Maps, int Variable)> _held = [];
        private readonly List<(int First, int Last, (Numbers? Maps, int Variable) Held)> _runs = [];
        private bool _along;
        private readonly Dictionary<Numbers, CommandPlace> _rolls = new(ReferenceEqualityComparer.Instance);

        private void Forget()
        {
            if (_forks.Count > 0)
                foreach (var (variable, was) in _held) _undo.Add((variable, true, was));
            _held.Clear();
            _runs.Clear();
        }

        public void Begin(EventCommand[] list)
        {
            Forget();
            _rolls.Clear();
            _forks.Clear();
            _undo.Clear();
            _stopped = false;
            (_list, _flow) = (list, null);
        }

        private EventCommand[] _list = [];
        private Flow? _flow;

        private Flow Flows() => _flow ??= new Flow(_list);

        private sealed class Flow
        {
            public readonly Dictionary<int, int> Labels = [], LoopEnds = [], LoopStarts = [];
            public readonly HashSet<int> Back = [];
            public readonly Dictionary<int, Snapshot> Ahead = [];
            private readonly int[] _ends;

            public Flow(EventCommand[] list)
            {
                _ends = new int[list.Length + 1];
                _ends[list.Length] = -1;
                for (int i = list.Length - 1; i >= 0; i--) _ends[i] = list[i].Code == Cmd.EndLoop ? i : _ends[i + 1];
                for (int i = 0; i < list.Length; i++)
                    if (list[i].Code == Cmd.Label) Labels.TryAdd(list[i].Arg(0), i);
                    else if (list[i].Code == Cmd.EndLoop)
                        for (int j = i - 1; j >= 0 && list[j].Indent >= list[i].Indent; j--)
                            if (list[j].Indent == list[i].Indent && list[j].Code == Cmd.Loop)
                            {
                                LoopStarts[i] = j;
                                LoopEnds[j] = Math.Max(LoopEnds.GetValueOrDefault(j), i);
                                break;
                            }
                for (int i = 0; i < list.Length; i++)
                    if (list[i].Code == Cmd.JumpToLabel && Labels.TryGetValue(list[i].Arg(0), out int label) && label <= i) Back.Add(label);
            }

            // Break Loop continues after the next Repeat Above, whichever loop that is. -1 means the event ends there.
            public int AfterBreak(int line) => _ends[Math.Min(line + 1, _ends.Length - 1)] is int end and >= 0 ? end + 1 : -1;
        }

        private sealed record Snapshot(Dictionary<int, (Numbers? Maps, int Variable)> Held, Run[] Runs);

        private void Hold(int line)
        {
            if (_stopped) return;
            var flow = Flows();
            var here = _held.Count <= shared.Limits.HeldAtJump ? new Snapshot(new Dictionary<int, (Numbers? Maps, int Variable)>(_held), Runs()) : new Snapshot([], []);
            if (flow.Ahead.TryGetValue(line, out var before))
            {
                var held = new Dictionary<int, (Numbers? Maps, int Variable)>();
                foreach (var (variable, was) in before.Held)
                    if (here.Held.TryGetValue(variable, out var now) && Meet(was, now) is { } both) held[variable] = both;
                var runs = new List<(int First, int Last, (Numbers? Maps, int Variable) Held)>();
                MeetRuns([before.Runs, here.Runs], runs);
                Bound(runs, shared.Limits.Runs);
                here = new Snapshot(held, ToRuns(runs));
            }
            flow.Ahead[line] = here;
        }

        public void Land(int line)
        {
            if (_flow is not { Ahead.Count: > 0 } flow || !flow.Ahead.Remove(line, out var arrived)) return;
            if (_stopped)
            {
                Forget();
                foreach (var (variable, held) in arrived.Held) SetHeld(variable, held);
                foreach (var run in arrived.Runs) _runs.Add((run.First, run.Last, run.Held));
                _stopped = false;
                return;
            }
            foreach (var (variable, held) in _held.ToList())
                if (!arrived.Held.TryGetValue(variable, out var other) || Meet(held, other) is not { } both) RemoveHeld(variable);
                else if (!both.Equals(held)) SetHeld(variable, both);
            MeetRuns([Runs(), arrived.Runs], _runs);
            Bound();
        }

        private static (Numbers? Maps, int Variable)? Meet((Numbers? Maps, int Variable) a, (Numbers? Maps, int Variable) b)
        {
            if (a.Maps is { } x && b.Maps is { } y)
            {
                if (ReferenceEquals(x, y)) return a;
                var both = x.Copy();
                both.Add(y);
                return (both, 0);
            }
            return a.Maps == null && b.Maps == null && a.Variable == b.Variable ? a : null;
        }

        private void SetHeld(int variable, (Numbers? Maps, int Variable) held)
        {
            if (_forks.Count > 0) _undo.Add((variable, _held.TryGetValue(variable, out var was), was));
            _held[variable] = held;
        }

        private void RemoveHeld(int variable)
        {
            if (_held.Remove(variable, out var was) && _forks.Count > 0) _undo.Add((variable, true, was));
        }

        private readonly record struct Run(int First, int Last, (Numbers? Maps, int Variable) Held);

        private sealed class Fork(int indent, bool choice, int mark, Run[] runs)
        {
            public readonly int Indent = indent;
            public readonly bool Choice = choice;
            public readonly int Mark = mark;
            public readonly Run[] Runs = runs;
            public readonly List<Arm> Ends = [];
            public bool Split;
        }

        private sealed record Arm(Dictionary<int, (bool Has, (Numbers? Maps, int Variable) Held)> Changed, Run[] Runs);

        private static readonly Dictionary<int, (bool Has, (Numbers? Maps, int Variable) Held)> Unchanged = [];

        private readonly List<Fork> _forks = [];
        private readonly List<(int Variable, bool Had, (Numbers? Maps, int Variable) Was)> _undo = [];
        private bool _stopped;

        private Run[] Runs() => ToRuns(_runs);

        private static Run[] ToRuns(List<(int First, int Last, (Numbers? Maps, int Variable) Held)> runs)
        {
            if (runs.Count == 0) return [];
            var copy = new Run[runs.Count];
            for (int i = 0; i < copy.Length; i++) copy[i] = new Run(runs[i].First, runs[i].Last, runs[i].Held);
            return copy;
        }

        private void Open(EventCommand c, bool choice) => _forks.Add(new Fork(c.Indent, choice, _undo.Count, Runs()));

        private Fork? ForkOf(EventCommand c, bool choice)
        {
            if (_forks.Count > 0 && _forks[^1].Indent == c.Indent && _forks[^1].Choice == choice) return _forks[^1];
            Forget();
            _forks.Clear();
            _undo.Clear();
            return null;
        }

        private void EndArm(Fork fork)
        {
            if (!_stopped && fork.Mark == _undo.Count) fork.Ends.Add(new Arm(Unchanged, Runs()));
            else if (!_stopped)
            {
                var changed = new Dictionary<int, (bool, (Numbers?, int))>();
                for (int i = fork.Mark; i < _undo.Count; i++)
                {
                    int variable = _undo[i].Variable;
                    if (!changed.ContainsKey(variable)) changed[variable] = _held.TryGetValue(variable, out var now) ? (true, now) : (false, default);
                }
                fork.Ends.Add(new Arm(changed, Runs()));
            }
            _stopped = false;
            for (int i = _undo.Count - 1; i >= fork.Mark; i--)
            {
                var (variable, had, was) = _undo[i];
                if (had) _held[variable] = was;
                else _held.Remove(variable);
            }
            _undo.RemoveRange(fork.Mark, _undo.Count - fork.Mark);
            _runs.Clear();
            foreach (var run in fork.Runs) _runs.Add((run.First, run.Last, run.Held));
        }

        private void Join(Fork fork)
        {
            _forks.RemoveAt(_forks.Count - 1);
            var ends = fork.Ends;
            if (ends.Count == 0)
            {
                Forget();
                _stopped = true;
                return;
            }
            var variables = new HashSet<int>();
            foreach (var arm in ends) variables.UnionWith(arm.Changed.Keys);
            var joins = new List<(int Variable, (Numbers? Maps, int Variable) Held)>(variables.Count);
            foreach (int variable in variables)
            {
                (Numbers? Maps, int Variable)? joined = null;
                foreach (var arm in ends)
                {
                    var held = arm.Changed.TryGetValue(variable, out var change) ? change.Has ? change.Held : InRuns(arm.Runs, variable)
                             : _held.TryGetValue(variable, out var before) ? before : InRuns(arm.Runs, variable);
                    if (joined is not { } so)
                    {
                        joined = held;
                        continue;
                    }
                    if (so.Maps is { } maps && held.Maps is { } more)
                    {
                        if (ReferenceEquals(maps, more)) continue;
                        var both = maps.Copy();
                        both.Add(more);
                        joined = (both, 0);
                    }
                    else if (so.Maps != null || held.Maps != null || so.Variable != held.Variable)
                    {
                        joined = (null, variable);
                        break;
                    }
                }
                joins.Add((variable, joined!.Value));
            }
            var ways = new Run[ends.Count][];
            for (int i = 0; i < ways.Length; i++) ways[i] = ends[i].Runs;
            MeetRuns(ways, _runs);
            Bound();
            foreach (var (variable, held) in joins) SetHeld(variable, held);
        }

        private static void MeetRuns(ReadOnlySpan<Run[]> ways, List<(int First, int Last, (Numbers? Maps, int Variable) Held)> into)
        {
            into.Clear();
            if (ways.IsEmpty) return;
            int prefix = int.MaxValue;
            foreach (var runs in ways) prefix = Math.Min(prefix, runs.Length);
            for (int i = 0; i < prefix; i++)
            {
                bool same = true;
                foreach (var runs in ways) same = same && Same(runs[i], ways[0][i]);
                if (same) continue;
                prefix = i;
                break;
            }
            for (int i = 0; i < prefix; i++) into.Add((ways[0][i].First, ways[0][i].Last, ways[0][i].Held));
            List<(int First, int Last)>? extra = null;
            foreach (var runs in ways)
                for (int i = prefix; i < runs.Length; i++) (extra ??= []).Add((Math.Min(runs[i].First, runs[i].Last), Math.Max(runs[i].First, runs[i].Last)));
            if (extra == null) return;
            extra.Sort();
            for (int i = 0; i < extra.Count; i++)
            {
                var (first, last) = extra[i];
                while (i + 1 < extra.Count && (long)extra[i + 1].First <= (long)last + 1) last = Math.Max(last, extra[++i].Last);
                into.Add((first, last, (Numbers.Any(), 0)));
            }
        }

        private static bool Same(Run a, Run b) =>
            a.First == b.First && a.Last == b.Last && (a.Held.Maps, b.Held.Maps) switch
            {
                (null, null) => a.Held.Variable == b.Held.Variable,
                ({ } x, { } y) => ReferenceEquals(x, y) || (x.Anything && y.Anything),
                _ => false,
            };

        private void Bound() => Bound(_runs, shared.Limits.Runs);

        private static void Bound(List<(int First, int Last, (Numbers? Maps, int Variable) Held)> runs, int most)
        {
            if (runs.Count <= most) return;
            int first = int.MaxValue, last = int.MinValue;
            foreach (var run in runs) (first, last) = (Math.Min(first, Math.Min(run.First, run.Last)), Math.Max(last, Math.Max(run.First, run.Last)));
            runs.Clear();
            runs.Add((first, last, (Numbers.Any(), 0)));
        }

        private static (Numbers? Maps, int Variable) InRuns(Run[] runs, int variable)
        {
            for (int i = runs.Length - 1; i >= 0; i--)
                if (runs[i].First <= variable && variable <= runs[i].Last) return runs[i].Held;
            return (null, variable);
        }

        private (Numbers? Maps, int Variable) Held(int variable)
        {
            if (_held.TryGetValue(variable, out var held)) return held;
            for (int i = _runs.Count - 1; i >= 0; i--)
                if (_runs[i].First <= variable && variable <= _runs[i].Last) return _runs[i].Held;
            return (null, variable);
        }

        public void Track(EventCommand c, CommandPlace at)
        {
            const byte Unknown = Assignment.Unknown;
            switch (c.Code)
            {
                case Cmd.Variable:
                    int target = c.Arg(0), operand = c.Arg(4);
                    byte kind = operand switch
                    {
                        >= 0 and <= 3 => (byte)operand,
                        6 when c.Arg(6) == 0 && c.Arg(5) is not (>= 10002 and <= 10004) => Assignment.Here,
                        _ => Unknown,
                    };
                    Put(new Assignment(at, target > 2 ? -1 : c.Arg(1), target == 1 ? c.Arg(2) : c.Arg(1), target >= 2, (byte)c.Arg(3), kind, c.Arg(5), c.Arg(6)));
                    return;
                case Cmd.MemorizeLocation:
                    Put(new Assignment(at, c.Arg(0), c.Arg(0), false, 0, Assignment.Here, 0, 0));
                    Put(new Assignment(at, c.Arg(1), c.Arg(1), false, 0, Unknown, 0, 0));
                    Put(new Assignment(at, c.Arg(2), c.Arg(2), false, 0, Unknown, 0, 0));
                    return;
                case Cmd.StoreTerrainId or Cmd.StoreEventId:
                    Put(new Assignment(at, c.Arg(3), c.Arg(3), false, 0, Unknown, 0, 0));
                    return;
                case Cmd.InputNumber:
                    Put(new Assignment(at, c.Arg(1), c.Arg(1), false, 0, Unknown, 0, 0));
                    break;
                case Cmd.KeyInput:
                    Put(new Assignment(at, c.Arg(0), c.Arg(0), false, 0, Unknown, 0, 0));
                    if (CommandWrites.KeepsTime(c)) Put(new Assignment(at, c.Arg(7), c.Arg(7), false, 0, Unknown, 0, 0));
                    break;
                case Cmd.Switch:
                    Start(c);
                    return;
                case Cmd.Comment or Cmd.CommentLine or Cmd.EmptyLine or Cmd.End or Cmd.PlaySound or Cmd.PlayBgm or Cmd.MessageLine:
                    return;
                case Cmd.Branch:
                    Open(c, choice: false);
                    return;
                case Cmd.Else:
                    if (ForkOf(c, choice: false) is { } elseOf)
                    {
                        EndArm(elseOf);
                        elseOf.Split = true;
                    }
                    return;
                case Cmd.EndBranch:
                    if (ForkOf(c, choice: false) is { } branch)
                    {
                        bool split = branch.Split;
                        EndArm(branch);
                        if (!split) branch.Ends.Add(new Arm(Unchanged, branch.Runs));
                        Join(branch);
                    }
                    return;
                case Cmd.ShowChoice:
                    Waited();
                    Open(c, choice: true);
                    return;
                case Cmd.ChoiceCase:
                    if (ForkOf(c, choice: true) is { } choice)
                    {
                        if (choice.Split) EndArm(choice);
                        choice.Split = true;
                    }
                    return;
                case Cmd.ChoiceEnd:
                    if (ForkOf(c, choice: true) is { } choices)
                    {
                        if (choices.Split) EndArm(choices);
                        choices.Ends.Add(new Arm(Unchanged, choices.Runs));
                        Join(choices);
                    }
                    return;
                case Cmd.EndEvent:
                    Forget();
                    _stopped = true;
                    return;
                case Cmd.JumpToLabel:
                    if (!Flows().Labels.TryGetValue(c.Arg(0), out int label)) return;
                    if (label > at.Line) Hold(label);
                    Forget();
                    _stopped = true;
                    return;
                case Cmd.BreakLoop:
                    if (Flows().AfterBreak(at.Line) is int after and >= 0) Hold(after);
                    Forget();
                    _stopped = true;
                    return;
                case Cmd.EndLoop:
                    if (!Flows().LoopStarts.ContainsKey(at.Line)) return;
                    Forget();
                    _stopped = true;
                    return;
                case Cmd.Loop:
                    if (Flows().LoopEnds.TryGetValue(at.Line, out int repeat))
                    {
                        var body = Writes(at.Line + 1, repeat - 1);
                        Drop(body);
                        if (body.Yields) Waited();
                    }
                    else Forget();
                    return;
                case Cmd.Label:
                    if (!Flows().Back.Contains(at.Line)) return;
                    Forget();
                    _stopped = false;
                    return;
                case Cmd.CallEvent:
                    var calls = c.Arg(0) is 0 or 1 ? CallWrites(c) : null;
                    Start(calls ?? AnySwitch);
                    if (calls is { Any: false, Transfers: false } called)
                    {
                        Drop(called);
                        if (called.Yields) Waited();
                        return;
                    }
                    break;
            }
            if (c.PartyTarget is { } to && _along)
            {
                Waited();
                (_moved, _away) = (true, to.Map);
                Waited();
                return;
            }
            if (c.PartyTarget != null || c.PartyMapVariable > 0) (_moved, _away) = (true, 0);
            if (CommandWrites.Unknown(c.Code) || c.PartyTarget != null || c.PartyMapVariable > 0 || c.Code >= 20000
                || c.Code is Cmd.CallEvent or Cmd.EnemyEncounter or Cmd.EraseEvent)
                Forget();
            else Waited();
        }

        private void Put(Assignment a)
        {
            if (!a.ByPointer)
            {
                if (!_quiet) Assignments.Add(a);
                Wrote(a.First, a.Last, a);
                return;
            }
            if (a.First > 0 && Held(a.First).Maps is { Anything: false, Runs.Count: > 0 } targets && targets.Size <= shared.Limits.PointerWrites)
            {
                if (!_quiet)
                    foreach (var (from, to) in targets.Runs) Assignments.Add(a with { First = from, Last = to, ByPointer = false });
                if (targets.Single(out int variable)) Wrote(variable, variable, a with { First = variable, Last = variable, ByPointer = false });
                else Forget();
                return;
            }
            if (!_quiet) Assignments.Add(a);
            Forget();
        }

        private void Wrote(int first, int last, Assignment a)
        {
            if (first == last)
            {
                SetHeld(first, Result(first, a));
                return;
            }
            if (first > last) (first, last) = (last, first);
            foreach (int variable in _held.Keys)
                if (first <= variable && variable <= last) _dropped.Add(variable);
            foreach (int variable in _dropped) RemoveHeld(variable);
            _dropped.Clear();
            _runs.Add((first, last, a.Op == 0 ? Result(first, a) : (Numbers.Any(), 0)));
            Bound();
        }

        private int? Here() => _map == null ? null : !_moved ? _map.Id : _away > 0 ? _away : null;

        private (Numbers? Maps, int Variable) Result(int variable, Assignment a)
        {
            (Numbers? Maps, int Variable) written = a.Operand switch
            {
                0 => (Numbers.Of(a.X, a.X), 0),
                3 => (Rolled(Numbers.Of(a.X, a.Y), a.At), 0),
                1 => Held(a.X),
                2 => Held(a.X).Maps is { } pointer && pointer.Single(out int from) ? Held(from) : (Numbers.Any(), 0),
                Assignment.Here => (Here() is int here ? Numbers.Of(here, here) : new Numbers(), 0),
                _ => (Numbers.Any(), 0),
            };
            if (a.Op == 0) return written;
            if (Held(variable).Maps is { } was && was.Single(out int left) && written.Maps is { } by && by.Single(out int right)
                && Arithmetic(a.Op, left, right) is int result)
                return (Numbers.Of(result, result), 0);
            return (Numbers.Any(), 0);
        }

        private Numbers Rolled(Numbers values, CommandPlace at)
        {
            _rolls[values] = at;
            return values;
        }

        private Draw? Drawn(int variable) =>
            Held(variable).Maps is { Anything: false, Runs: [var (low, high)] } values && _rolls.TryGetValue(values, out var at)
                ? new Draw(at, variable, low, high, 0, 0)
                : null;

        private Odds Picks(int variable) =>
            Drawn(variable) is { } draw && draw.High > draw.Low && !_branches.Exists(b => b.Draw is { } other && other.At == draw.At && other.Variable == variable)
                ? new Odds(1, (long)draw.High - draw.Low + 1)
                : default;

        internal static long Hits(IEnumerable<Draw> roll)
        {
            long from = long.MinValue, to = long.MaxValue;
            var skipped = new HashSet<long>();
            foreach (var draw in roll)
            {
                (from, to) = (Math.Max(from, draw.Low), Math.Min(to, draw.High));
                switch (draw.Op)
                {
                    case 0: (from, to) = (Math.Max(from, draw.Value), Math.Min(to, draw.Value)); break;
                    case 1: from = Math.Max(from, draw.Value); break;
                    case 2: to = Math.Min(to, draw.Value); break;
                    case 3: from = Math.Max(from, draw.Value + 1L); break;
                    case 4: to = Math.Min(to, draw.Value - 1L); break;
                    default: skipped.Add(draw.Value); break;
                }
            }
            return Math.Max(0, to - from + 1 - skipped.Count(value => value >= from && value <= to));
        }

        private static int? Arithmetic(byte op, int left, int right) => op switch
        {
            1 => (int)Math.Clamp((long)left + right, -9999999, 9999999),
            2 => (int)Math.Clamp((long)left - right, -9999999, 9999999),
            3 => (int)Math.Clamp((long)left * right, -9999999, 9999999),
            4 when right != 0 => left / right,
            5 when right != 0 => left % right,
            _ => null,
        };
    }
}
