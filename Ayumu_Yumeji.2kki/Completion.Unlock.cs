using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.Yume2kki;

public sealed partial class Completion
{
    private sealed record Way(List<(EventCommand Branch, bool Want)> Atoms);

    private static List<Way> Paths(EventCommand[] commands, Func<EventCommand, bool> target, bool skipFirst = true)
    {
        var found = new List<Way>();
        var stack = new List<(EventCommand Branch, bool Want)>();
        foreach (var c in commands)
        {
            while (stack.Count > 0 && c.Indent <= stack[^1].Branch.Indent &&
                   !(c.Code == Cmd.Else && c.Indent == stack[^1].Branch.Indent && stack[^1].Want))
                stack.RemoveAt(stack.Count - 1);
            if (c.Code == Cmd.Else && stack.Count > 0 && c.Indent == stack[^1].Branch.Indent)
            {
                stack[^1] = (stack[^1].Branch, false);
                continue;
            }
            if (c.Code == Cmd.Branch)
            {
                stack.Add((c, true));
                continue;
            }
            if (target(c)) found.Add(new Way([.. stack.Skip(skipFirst ? 1 : 0)]));
        }
        return found;
    }

    private readonly Dictionary<string, (List<Way> Ways, bool Locks)> _ways = [];

    private (List<Way> Ways, bool Locks) Ways(Entry entry)
    {
        lock (_ways)
        {
            if (_ways.TryGetValue(entry.Key, out var known)) return known;
            var s = _scheme;
            (List<Way>, bool) found = entry.Group switch
            {
                GroupKind.Wallpapers when s.Walls.TryGetValue(entry.Number, out var block) =>
                    (Paths(block.Commands, c => Sets(c, s.V.WallOwned, 1))
                        .Select(w => new Way([.. w.Atoms.Where(a => !(a.Branch.Arg(0) == 5 && a.Branch.Arg(1) == s.NewActor && s.NewActor > 0))])).ToList(), false),
                GroupKind.SoundRoom when s.Tracks.TryGetValue(entry.Number, out var track) && track.Variants.Find(v => v.Number == entry.Variant) is { } variant =>
                    (Paths(track.Commands[variant.Start..variant.End],
                        c => c.Code == Cmd.Variable && c.Arg(0) == 0 && c.Arg(1) == s.V.VariantLocked && c.Arg(3) == 1), true),
                GroupKind.Puzzles when s.Designs.Find(d => d.Number == entry.Number) is { } design &&
                                       _code.Db.CommonEvents.TryGetValue(s.PuzzleEvent, out var puzzles) =>
                    (Paths(puzzles.Commands[design.Start..design.End],
                        c => c.Code == Cmd.Variable && c.Arg(0) == 0 && c.Arg(1) == s.V.PuzzleGot && c.Arg(3) == 1, skipFirst: false), false),
                GroupKind.Worlds when s.MapEntries.Values.FirstOrDefault(m => m.Key == entry.Key) is { Branch: { } branch } => ([new Way([(branch, true)])], false),
                _ when s.Lists.Find(l => l.Kind == entry.Group && Id(l.Kind, entry.Number, l.Key) == entry.Key) is { } list =>
                    (list.Blocks.TryGetValue(entry.Number, out var item)
                        ? Paths(list.Commands[item.Start..item.End], c => c.Code == Cmd.Switch && c.Arg(0) == 0 && c.Arg(1) == list.Lock && c.Arg(3) == 0)
                        : [], true),
                _ => ([], false),
            };
            return _ways[entry.Key] = found;
        }
    }

    private static bool Sets(EventCommand c, int variable, int value) =>
        c.Code == Cmd.Variable && c.Arg(0) == 0 && c.Arg(1) == variable && c.Arg(3) == 0 && c.Arg(4) == 0 && c.Arg(5) == value;

    private int VisitMap(int variable) =>
        Scan.Visits.FirstOrDefault(v => v.Kind == VisitKind.Counter && v.Id == variable && v.Map > 0)?.Map ?? 0;

    private Need Describe(EventCommand b, bool want)
    {
        var s = _scheme;
        int op = want ? b.Arg(4) : Negated(b.Arg(4));
        switch (b.Arg(0))
        {
            case 0: return new Need { Kind = NeedKind.Switch, Id = b.Arg(1), On = (b.Arg(2) == 0) == want, Branch = b, Want = want };
            case 1 when b.Arg(2) == 0:
                int variable = b.Arg(1), value = b.Arg(3);
                var kind = variable == s.V.PuzzleGot ? NeedKind.Puzzles
                    : s.EffectFlags.Contains(variable) ? NeedKind.AllEffects
                    : variable == Yume2kkiGame.Profile.NightsVariable ? NeedKind.Nights
                    : VisitMap(variable) > 0 && (op is 1 or 3 || (op == 5 && value == 0)) ? NeedKind.Visit
                    : NeedKind.Variable;
                int needed = op switch { 3 => value + 1, 4 => value - 1, 5 => value == 0 ? 1 : value + 1, _ => value };
                return new Need { Kind = kind, Id = kind == NeedKind.Visit ? VisitMap(variable) : variable, Value = needed, Op = op, Branch = b, Want = want };
            case 4: return new Need { Kind = NeedKind.Item, Id = b.Arg(1), On = (b.Arg(2) == 0) == want, Branch = b, Want = want };
            case 5 when b.Arg(2) == 2 && want && b.Arg(1) == s.EffectActor:
                return new Need { Kind = NeedKind.Effects, Id = b.Arg(1), Value = b.Arg(3) - 1, Branch = b, Want = want };
            case 5 when b.Arg(2) == 3 && want: return new Need { Kind = NeedKind.Hp, Id = b.Arg(1), Value = b.Arg(3), Branch = b, Want = want };
            case 5 when b.Arg(2) == 4 && b.Arg(1) == Scan.Recorder && want:
                return new Need { Kind = NeedKind.Visit, Id = b.Arg(3), Value = 1, Branch = b, Want = want };
            case 5 when b.Arg(2) == 4: return new Need { Kind = NeedKind.Skill, Id = b.Arg(1), Value = b.Arg(3), On = want, Branch = b, Want = want };
            default: return new Need { Kind = NeedKind.Other, Id = b.Arg(1), Branch = b, Want = want };
        }
    }

    private static int Negated(int op) => op switch { 0 => 5, 1 => 4, 2 => 3, 3 => 2, 4 => 1, _ => 0 };

    private bool Makeable(Need need, RunState state, Tally tally, bool all)
    {
        var s = _scheme;
        switch (need.Kind)
        {
            case NeedKind.Switch:
                if (!need.On) return !state.Switch(need.Id);
                return Effect(need.Id) || (need.Id != Yume2kkiGame.Profile.DebugSwitch && !tally.CountedSwitches.Contains(need.Id) &&
                       !Scan.Temporary.Contains(need.Id) && (all || Scan.FirstOn.ContainsKey(need.Id)));
            case NeedKind.Visit when need.Branch?.Arg(0) == 5:
                return true;
            case NeedKind.Variable or NeedKind.Visit or NeedKind.Nights:
                int variable = need.Branch?.Arg(1) ?? need.Id, now = state.Variable(variable);
                if (need.Branch != null && EventRun.Compare(now, need.Op, need.Branch.Arg(3))) return true;
                if (tally.Counted.Contains(variable) || s.Options.Contains(variable) || need.Op is not (0 or 1 or 3 or 5)) return false;
                return need.Value > now || (need.Op == 0 && need.Value < 0 && now >= 0 && s.Constants.TryGetValue(variable, out var values) && values.Contains(need.Value));
            case NeedKind.Skill: return need.On && need.Id != s.NewActor;
            case NeedKind.Item: return need.On && need.Id != Yume2kkiGame.Profile.DebugItem;
            case NeedKind.Effects: return need.Value <= s.EffectSwitches.Count(e => e.Amount > 0);
            case NeedKind.AllEffects or NeedKind.Hp: return true;
            case NeedKind.Puzzles: return need.Op is 1 or 3 && need.Value <= s.Designs.Count;
            default: return false;
        }
    }

    private bool Effect(int id) => _scheme.EffectSwitches.Exists(e => e.Switch == id);

    private bool Natural(Need need)
    {
        int variable = need.Branch?.Arg(1) ?? need.Id;
        return need.Kind switch
        {
            NeedKind.Switch => !need.On || Scan.FirstOn.ContainsKey(need.Id),
            NeedKind.Variable when need.Op == 0 => _scheme.Constants.TryGetValue(variable, out var values) && values.Contains(need.Value),
            NeedKind.Variable => Scan.FirstWrite.ContainsKey(variable),
            NeedKind.Skill => Scan.Learned.ContainsKey(need.Value),
            _ => true,
        };
    }

    private bool Holds(Need need, RunState state) => new EventRun(_code, state).Holds(need.Branch!) == need.Want;

    private void Locate(Group group, RunState state, Tally tally)
    {
        if (group.Kind == GroupKind.Other || group.Broken) return;
        foreach (var entry in group.Entries)
        {
            if (entry.Done)
            {
                entry.Lockable = Lockable(entry, state, tally);
                entry.Needs = Met(entry, state);
            }
            else
            {
                var needs = Chosen(entry, state, tally, all: false);
                entry.Unlockable = needs.Count > 0;
                entry.Needs = needs.Count > 0 ? needs : Chosen(entry, state, tally, all: true);
            }
            entry.Place = PlaceOf(entry, state) ?? Anywhere(entry, state);
        }
    }

    private Place? Anywhere(Entry entry, RunState state)
    {
        var (ways, locks) = Ways(entry);
        return ways.SelectMany(w => w.Atoms).Select(a => PlaceOf(Describe(a.Branch, a.Want != locks), state)).FirstOrDefault(place => place != null);
    }

    private List<Need> Met(Entry entry, RunState state)
    {
        if (entry.Group == GroupKind.Effects)
            return [new Need { Kind = NeedKind.Switch, Id = entry.Number }];
        var (ways, locks) = Ways(entry);
        var run = new EventRun(_code, state);
        var met = new List<Need>();
        if (!locks)
        {
            var held = ways.Where(w => w.Atoms.All(a => run.Holds(a.Branch) == a.Want))
                .Select(w => w.Atoms.Select(a => Describe(a.Branch, a.Want)).ToList())
                .OrderBy(needs => needs.Any(n => PlaceOf(n, state) != null) ? 0 : 1).FirstOrDefault();
            if (held == null) return met;
            met.AddRange(held);
        }
        else
            foreach (var way in ways)
            {
                int open = way.Atoms.FindIndex(a => run.Holds(a.Branch) != a.Want);
                if (open < 0) return [];
                var (branch, want) = way.Atoms[open];
                if (!met.Any(n => n.Branch == branch)) met.Add(Describe(branch, !want));
            }
        return met.Count > 0 ? met : [new Need { Kind = NeedKind.Nothing }];
    }

    private List<Need> Chosen(Entry entry, RunState state, Tally tally, bool all)
    {
        if (entry.Group == GroupKind.Effects)
            return [new Need { Kind = NeedKind.Switch, Id = entry.Number }];
        var (ways, locks) = Ways(entry);
        if (!locks)
        {
            List<Need>? best = null;
            var least = (Unnatural: 0, Count: 0, Negative: 0);
            foreach (var way in ways)
            {
                var needs = way.Atoms.Select(a => Describe(a.Branch, a.Want)).Where(n => !Holds(n, state)).ToList();
                if (!needs.All(n => Makeable(n, state, tally, all))) continue;
                var score = (needs.Count(n => !Natural(n)), needs.Count, way.Atoms.Count(a => !a.Want));
                if (best == null || score.CompareTo(least) < 0) (best, least) = (needs, score);
            }
            return best ?? [];
        }
        var flips = new List<Need>();
        foreach (var way in ways)
        {
            var atoms = way.Atoms.Select(a => Describe(a.Branch, a.Want)).ToList();
            if (!atoms.All(n => Holds(n, state))) continue;
            var flip = way.Atoms.Select(a => Describe(a.Branch, !a.Want)).Where(n => Makeable(n, state, tally, all)).OrderBy(n => Natural(n) ? 0 : 1).FirstOrDefault();
            if (flip == null) return [];
            if (!flips.Any(f => f.Branch == flip.Branch)) flips.Add(flip);
        }
        return flips;
    }

    private bool Lockable(Entry entry, RunState state, Tally tally)
    {
        if (entry.Group == GroupKind.Effects) return true;
        var (ways, locks) = Ways(entry);
        var run = new EventRun(_code, state);
        if (locks) return ways.Any(w => w.Atoms.All(a => run.Holds(a.Branch) == a.Want || Lowered(a.Branch, a.Want, state, tally) != null));
        var holding = ways.Where(w => w.Atoms.All(a => run.Holds(a.Branch) == a.Want)).ToList();
        return holding.Count > 0 && holding.All(w => w.Atoms.Any(a => Lowered(a.Branch, !a.Want, state, tally) != null));
    }

    private int? Lowered(EventCommand b, bool result, RunState state, Tally tally)
    {
        var s = _scheme;
        switch (b.Arg(0))
        {
            case 0:
                int id = b.Arg(1);
                bool on = (b.Arg(2) == 0) == result;
                if (on) return null;
                return Effect(id) || (id != Yume2kkiGame.Profile.DebugSwitch && !tally.CountedSwitches.Contains(id) && !s.RoutineSwitches.Contains(id) && !Scan.Replays.Contains(id)) ? 0 : null;
            case 1 when b.Arg(2) == 0:
                int variable = b.Arg(1), value = b.Arg(3), op = b.Arg(4), now = state.Variable(variable);
                if (tally.Counted.Contains(variable) || s.Options.Contains(variable) || s.EffectFlags.Contains(variable)) return null;
                int? to = (op, result) switch
                {
                    (0, true) or (5, false) or (2, true) or (3, false) => value,
                    (4, true) or (1, false) => value - 1,
                    (0, false) or (5, true) when value > 0 => 0,
                    _ => null,
                };
                return to is { } lower && lower < now && lower >= Math.Min(0, value) && EventRun.Compare(lower, op, value) == result ? lower : null;
            case 4:
                bool held = (b.Arg(2) == 0) == result;
                return !held && b.Arg(1) != Yume2kkiGame.Profile.DebugItem ? 0 : null;
            case 5 when b.Arg(2) == 4:
                return !result && b.Arg(1) != s.NewActor ? 0 : null;
            default:
                return null;
        }
    }

    private static (int, int, int) Condition(EventCommand b) => (b.Arg(0), b.Arg(1), b.Arg(0) == 5 ? b.Arg(3) : 0);

    private Dictionary<(int, int, int), int> Usage(Tally tally)
    {
        var usage = new Dictionary<(int, int, int), int>();
        void Note((int, int, int) condition) => usage[condition] = usage.GetValueOrDefault(condition) + 1;
        foreach (var group in tally.Groups)
            foreach (var entry in group.Entries.Where(e => e.Done))
            {
                if (group.Kind != GroupKind.Other)
                    foreach (var condition in Ways(entry).Ways.SelectMany(w => w.Atoms).Select(a => Condition(a.Branch)).Distinct()) Note(condition);
                else if (entry.Needs is [var need])
                    Note(need.Kind switch
                    {
                        NeedKind.Switch => (0, need.Id, 0),
                        NeedKind.Item => (4, need.Id, 0),
                        NeedKind.Skill => (5, need.Id, need.Value),
                        _ => (1, need.Id, 0),
                    });
            }
        return usage;
    }

    private bool Unlocked(Entry entry, RunState state)
    {
        var s = _scheme;
        int mark = state.Mark;
        try
        {
            switch (entry.Group)
            {
                case GroupKind.Effects:
                    return state.Switch(entry.Number);
                case GroupKind.Other:
                    return entry.Needs is [var need] && need.Kind switch
                    {
                        NeedKind.Switch => state.Switch(need.Id),
                        NeedKind.Item => state.Item(need.Id) > 0,
                        NeedKind.Skill => state.Hero(need.Id).Skills.Contains(need.Value),
                        _ => state.Variable(need.Id) >= 1,
                    };
                case GroupKind.Wallpapers when s.Walls.TryGetValue(entry.Number, out var block):
                    new EventRun(_code, state).Common(s.PuzzleEvent);
                    return Owned(state, block, entry.Number);
                case GroupKind.SoundRoom when s.Tracks.TryGetValue(entry.Number, out var track):
                    new EventRun(_code, state).Common(s.PuzzleEvent);
                    return !Locked(state, track, entry.Number, entry.Variant);
                case GroupKind.Puzzles:
                    var puzzles = new Group { Kind = GroupKind.Puzzles };
                    Puzzles(state, puzzles);
                    return puzzles.Entries.Any(e => e.Number == entry.Number && e.Done);
                case GroupKind.Worlds:
                    return Ways(entry).Ways.FirstOrDefault()?.Atoms is [var atom] && new EventRun(_code, state).Holds(atom.Branch) == atom.Want;
                default:
                    return s.Lists.Find(l => Id(l.Kind, entry.Number, l.Key) == entry.Key) is { } list &&
                           (!list.Blocks.TryGetValue(entry.Number, out var item) || !Closed(state, list, entry.Number, item));
            }
        }
        finally { state.Undo(mark); }
    }

    private Place? PlaceOf(Entry entry, RunState state)
    {
        if (entry.Group == GroupKind.Worlds && entry.Number > 0)
        {
            var visit = entry.Needs.FirstOrDefault(n => n.Kind == NeedKind.Visit && n.Branch?.Arg(0) == 5);
            if (visit != null && At(Scan.Learned.GetValueOrDefault(visit.Id)) is { } learned && learned.Map == entry.Number) return learned;
            return _code.Game.MapFiles.ContainsKey(entry.Number) ? new Place(entry.Number, -1, -1, 0) : null;
        }
        if (entry.Group == GroupKind.Effects)
            return _scheme.Pickups.TryGetValue(entry.Number, out var pickup) ? At(pickup.Effect.First) : null;
        foreach (var need in entry.Needs)
            if (PlaceOf(need, state) is { } place) return place;
        return null;
    }

    private Place? PlaceOf(Need need, RunState state) => need.Kind switch
    {
        NeedKind.Switch when need.On => At(Scan.FirstOn.GetValueOrDefault(need.Id)),
        NeedKind.Visit when need.Branch?.Arg(0) == 5 => At(Scan.Learned.GetValueOrDefault(need.Id)) is { } learned && learned.Map == need.Id
            ? learned : _code.Game.MapFiles.ContainsKey(need.Id) ? new Place(need.Id, -1, -1, 0) : null,
        NeedKind.Visit => _code.Game.MapFiles.ContainsKey(need.Id) ? new Place(need.Id, -1, -1, 0) : null,
        NeedKind.Item when need.On => Scan.Items.FirstOrDefault(i => i.Id == need.Id) is { } item ? At(item.First)
            : Scan.Effects.FirstOrDefault(e => e.Item == need.Id) is { } effect ? At(effect.First) : null,
        NeedKind.Effects or NeedKind.AllEffects => _scheme.EffectSwitches.FirstOrDefault(e => !state.Switch(e.Switch) && _scheme.Pickups.ContainsKey(e.Switch)) is ({ } id, _) &&
                                                   _scheme.Pickups.TryGetValue(id, out var pickup) ? At(pickup.Effect.First) : null,
        NeedKind.Variable or NeedKind.Nights when need.Branch != null => At(Scan.FirstWrite.GetValueOrDefault(need.Branch.Arg(1))),
        _ => null,
    };

    private Place? At(CommandPlace at)
    {
        if (at.Map <= 0) return null;
        var (x, y) = Scan.Squares.TryGetValue((at.Map, at.Event), out var square) ? square : (-1, -1);
        return new Place(at.Map, x, y, at.Event);
    }

    private void CountOther(RunState state, Tally tally, Group group)
    {
        var s = _scheme;
        var counted = new HashSet<int>(s.EffectSwitches.Select(e => e.Switch));
        counted.UnionWith(s.RoutineSwitches);
        foreach (var other in tally.Groups.Where(g => g.Kind != GroupKind.Other))
            foreach (var entry in other.Entries)
                foreach (var way in Ways(entry).Ways)
                    foreach (var (branch, _) in way.Atoms)
                        if (branch.Arg(0) == 0) counted.Add(branch.Arg(1));
        var worldSkills = new HashSet<int>();
        var worldCounters = new HashSet<int>();
        foreach (var entry in s.MapEntries.Values)
            if (entry.Branch is { } branch)
            {
                if (branch.Arg(0) == 5 && branch.Arg(2) == 4) worldSkills.Add(branch.Arg(3));
                else if (branch.Arg(0) == 1) worldCounters.Add(branch.Arg(1));
            }
        foreach (var flag in Scan.Flags)
        {
            if (counted.Contains(flag.Id)) continue;
            bool hostile = Yume2kkiRules.Hostile_(flag.Name) && !flag.AskedElsewhere;
            var kind = !flag.InPlay ? OtherKind.OutOfReach : hostile ? OtherKind.Hostile
                : flag.Name.Contains("到達", StringComparison.Ordinal) ? OtherKind.PlaceReached : OtherKind.Event;
            group.Entries.Add(new Entry
            {
                Group = GroupKind.Other, Other = kind, Number = flag.Id, Name = flag.Name, Done = state.Switch(flag.Id), Wanted = flag.InPlay && !hostile,
                Needs = [new Need { Kind = NeedKind.Switch, Id = flag.Id }], Key = $"Other:switch:{flag.Id}", Place = At(flag.First),
                Unlockable = true, Lockable = true,
            });
        }
        foreach (var visit in Scan.Visits)
        {
            bool record = visit.Kind == VisitKind.Record;
            if (record ? worldSkills.Contains(visit.Id) : worldCounters.Contains(visit.Id)) continue;
            group.Entries.Add(new Entry
            {
                Group = GroupKind.Other, Other = !visit.InPlay ? OtherKind.MapOutOfReach : record ? OtherKind.MapRecorded : OtherKind.MapVisited,
                Number = visit.Map, Variant = visit.Id, Name = record ? _code.Db.Skills.GetValueOrDefault(visit.Id, "") : _code.Db.VariableName(visit.Id),
                Done = record ? state.Hero(Scan.Recorder).Skills.Contains(visit.Id) : state.Variable(visit.Id) >= 1, Wanted = visit.InPlay,
                Needs = [record ? new Need { Kind = NeedKind.Skill, Id = Scan.Recorder, Value = visit.Id } : new Need { Kind = NeedKind.Variable, Id = visit.Id, Value = 1, Op = 1 }],
                Key = $"Other:{(record ? "record" : "counter")}:{visit.Id}",
                Place = visit.Map > 0 ? new Place(visit.Map, -1, -1, 0) : null,
                Unlockable = true, Lockable = true,
            });
        }
        foreach (var item in Scan.Items)
            group.Entries.Add(new Entry
            {
                Group = GroupKind.Other, Other = item.InPlay ? OtherKind.Item : OtherKind.OutOfReach, Number = item.Id, Name = item.Name,
                Done = state.Item(item.Id) > 0, Wanted = item.InPlay, Needs = [new Need { Kind = NeedKind.Item, Id = item.Id }],
                Key = $"Other:item:{item.Id}", Place = At(item.First), Unlockable = true, Lockable = true,
            });
        (group.Got, group.Total) = (group.Entries.Count(e => e.Done), group.Entries.Count);
    }

    private static readonly GroupKind[] UnlockOrder =
        [GroupKind.Effects, GroupKind.Puzzles, GroupKind.Worlds, GroupKind.Wallpapers, GroupKind.SoundRoom, GroupKind.MenuTypes, GroupKind.SoundEffects,
         GroupKind.ScreenBgm, GroupKind.Endings, GroupKind.Masks, GroupKind.List, GroupKind.Other];

    private static readonly GroupKind[] LockOrder =
        [GroupKind.Effects, GroupKind.Worlds, GroupKind.Puzzles, GroupKind.Wallpapers, GroupKind.SoundRoom, GroupKind.MenuTypes, GroupKind.SoundEffects,
         GroupKind.ScreenBgm, GroupKind.Endings, GroupKind.Masks, GroupKind.List, GroupKind.Other];

    private static List<Entry> Targets(Tally tally, GroupKind[] order, IReadOnlySet<string>? keys, bool done) =>
        [.. order.SelectMany(kind => tally.Groups.Where(g => g.Kind == kind && !g.Broken)).SelectMany(g => g.Entries)
            .Where(e => e.Done == done && (keys == null ? e.Wanted && e.Group != GroupKind.Other : keys.Contains(e.Key)))];

    public Changes Unlock(SaveCopy copy, IReadOnlySet<string>? keys, IReadOnlyDictionary<int, int>? prefer = null, CancellationToken cancel = default)
    {
        var state = copy.State;
        var before = state.Clone();
        var maker = new Maker(this, state, prefer ?? new Dictionary<int, int>(), all: keys == null);
        int made = 0;
        for (int pass = 0; pass < 3; pass++)
        {
            maker.Tally = Count(state, cancel);
            int was = made;
            foreach (var entry in Targets(maker.Tally, UnlockOrder, keys, done: false))
            {
                cancel.ThrowIfCancellationRequested();
                if (maker.Make(entry)) made++;
            }
            if (made == was || keys != null) break;
        }
        int missed = Targets(Count(state, cancel), UnlockOrder, keys, done: false).Count;
        return new Changes(_code.Db, before, state, made, missed, []);
    }

    public Changes Lock(SaveCopy copy, IReadOnlySet<string>? keys, CancellationToken cancel = default)
    {
        var state = copy.State;
        var before = state.Clone();
        var first = Count(state, cancel);
        var targets = Targets(first, LockOrder, keys, done: true);
        var maker = new Maker(this, state, new Dictionary<int, int>(), all: false) { Tally = first, Usage = Usage(first) };
        foreach (var entry in targets)
        {
            cancel.ThrowIfCancellationRequested();
            maker.Break(entry);
        }
        var now = new Dictionary<string, bool>();
        foreach (var entry in Count(state, cancel).Groups.Where(g => !g.Broken).SelectMany(g => g.Entries)) now.TryAdd(entry.Key, entry.Done);
        bool Locked(Entry entry) => now.TryGetValue(entry.Key, out bool done) && !done;
        var asked = targets.Select(e => e.Key).ToHashSet();
        int made = targets.Count(Locked);
        var also = first.Groups.SelectMany(g => g.Entries).Where(e => e.Done && !asked.Contains(e.Key) && Locked(e)).Select(e => e.Key).ToList();
        return new Changes(_code.Db, before, state, made, targets.Count - made, also);
    }

    private sealed class Maker(Completion owner, RunState state, IReadOnlyDictionary<int, int> prefer, bool all)
    {
        private const int HpGain = 180;

        public Tally Tally = new();
        public Dictionary<(int, int, int), int> Usage = [];
        private readonly Scheme _s = owner._scheme;
        private readonly bool _dreaming = owner.Scan.Effects.Any(e => state.Item(e.Item) > 0);
        private int _depth;

        private int Top => owner._code.Db.Is2003 ? 99 : 50;

        private bool Holds(EventCommand branch, bool want) => new EventRun(owner._code, state).Holds(branch) == want;

        public bool Make(Entry entry)
        {
            int mark = state.Mark;
            bool made = entry.Group switch
            {
                GroupKind.Effects => Effect(entry.Number),
                GroupKind.Other => entry.Needs.All(Need),
                _ => Ways(entry),
            };
            if (!made) state.Undo(mark);
            return made;
        }

        public void Break(Entry entry)
        {
            if (!Open(entry)) return;
            int mark = state.Mark;
            bool broke = entry.Group switch
            {
                GroupKind.Effects => Unpick(entry.Number),
                GroupKind.Other => Unearn(entry),
                _ => Unmake(entry),
            };
            if (!broke || Open(entry)) state.Undo(mark);
        }

        private bool Ways(Entry entry)
        {
            var (ways, locks) = owner.Ways(entry);
            if (!locks)
            {
                foreach (var way in ways.OrderBy(w => w.Atoms.Count(a => !Holds(a.Branch, a.Want) && !owner.Natural(owner.Describe(a.Branch, a.Want))))
                                        .ThenBy(w => w.Atoms.Count(a => !a.Want && !Holds(a.Branch, a.Want)))
                                        .ThenBy(w => w.Atoms.Count(a => !Holds(a.Branch, a.Want))))
                {
                    int mark = state.Mark;
                    if (way.Atoms.All(a => Holds(a.Branch, a.Want) || Need(owner.Describe(a.Branch, a.Want))) && Verify(entry)) return true;
                    state.Undo(mark);
                }
                return false;
            }
            for (int round = 0; round < 4; round++)
            {
                if (Verify(entry)) return true;
                var holding = ways.Where(w => w.Atoms.All(a => Holds(a.Branch, a.Want))).ToList();
                if (holding.Count == 0) return false;
                foreach (var way in holding)
                    if (!way.Atoms.OrderBy(a => owner.Natural(owner.Describe(a.Branch, !a.Want)) ? 0 : 1).Any(a => Flip(a.Branch, a.Want))) return false;
            }
            return Verify(entry);
        }

        private bool Flip(EventCommand branch, bool want)
        {
            int mark = state.Mark;
            if (Need(owner.Describe(branch, !want)) && !Holds(branch, want)) return true;
            state.Undo(mark);
            return false;
        }

        private bool Verify(Entry entry)
        {
            try
            {
                return owner.Unlocked(entry, state);
            }
            catch (CountLimitException)
            {
                return false;
            }
        }

        private bool Open(Entry entry)
        {
            try
            {
                return owner.Unlocked(entry, state);
            }
            catch (CountLimitException)
            {
                return true;
            }
        }

        private int Raised(int variable, int value) => prefer.TryGetValue(variable, out int wanted) && wanted > value ? wanted : value;

        private bool Need(Need need)
        {
            if (need.Branch != null && Holds(need.Branch, need.Want)) return true;
            switch (need.Kind)
            {
                case NeedKind.Visit when need.Branch?.Arg(0) == 5:
                    state.SetSkill(need.Branch.Arg(1), need.Id, true);
                    return true;
                case NeedKind.Skill when need.On && need.Id != _s.NewActor:
                    state.SetSkill(need.Id, need.Value, true);
                    return true;
                case NeedKind.Switch when need.On && owner.Effect(need.Id):
                    return Effect(need.Id);
                case NeedKind.Effects:
                    if (!Effects(need.Value)) return false;
                    if (need.Branch != null && !Holds(need.Branch, need.Want)) Level(need.Id, need.Branch.Arg(3));
                    return true;
                case NeedKind.AllEffects:
                    if (!Effects(_s.EffectSwitches.Sum(e => e.Amount))) return false;
                    state.SetVariable(need.Branch!.Arg(1), need.Value);
                    return true;
                case NeedKind.Hp:
                    return Hp(need.Id, need.Value);
                case NeedKind.Puzzles:
                    return Puzzles(need.Value);
            }
            if (!owner.Makeable(need, state, Tally, all)) return false;
            switch (need.Kind)
            {
                case NeedKind.Switch:
                    state.SetSwitch(need.Id, true);
                    return true;
                case NeedKind.Item:
                    state.SetItem(need.Id, Math.Max(1, state.Item(need.Id)));
                    return true;
                case NeedKind.Skill:
                    state.SetSkill(need.Id, need.Value, true);
                    return true;
                case NeedKind.Nights:
                    foreach (var (variable, value) in Yume2kkiRules.Nights(owner._code.Db.VariableName, Raised(need.Branch!.Arg(1), need.Value)))
                        state.SetVariable(variable, value);
                    return true;
                case NeedKind.Variable or NeedKind.Visit:
                    int id = need.Branch?.Arg(1) ?? need.Id;
                    state.SetVariable(id, Raised(id, need.Value));
                    return true;
                default:
                    return false;
            }
        }

        private bool Take(EventCommand branch, bool result)
        {
            if (Holds(branch, result)) return true;
            if (owner.Lowered(branch, result, state, Tally) is not { } value) return false;
            int mark = state.Mark;
            switch (branch.Arg(0))
            {
                case 0 when owner.Effect(branch.Arg(1)):
                    Unpick(branch.Arg(1));
                    break;
                case 0:
                    state.SetSwitch(branch.Arg(1), false);
                    break;
                case 1 when branch.Arg(1) == Yume2kkiGame.Profile.NightsVariable:
                    foreach (var (variable, set) in Yume2kkiRules.Nights(owner._code.Db.VariableName, value)) state.SetVariable(variable, set);
                    break;
                case 1:
                    state.SetVariable(branch.Arg(1), value);
                    break;
                case 4:
                    state.SetItem(branch.Arg(1), 0);
                    break;
                default:
                    state.SetSkill(branch.Arg(1), branch.Arg(3), false);
                    break;
            }
            if (Holds(branch, result)) return true;
            state.Undo(mark);
            return false;
        }

        private int Used((EventCommand Branch, bool Want) atom) => Usage.GetValueOrDefault(Condition(atom.Branch));

        private bool Unmake(Entry entry)
        {
            var (ways, locks) = owner.Ways(entry);
            if (locks)
            {
                foreach (var way in ways.OrderBy(w => w.Atoms.Count(a => !Holds(a.Branch, a.Want))).ThenBy(w => w.Atoms.Where(a => !Holds(a.Branch, a.Want)).Sum(Used)))
                {
                    int mark = state.Mark;
                    if (way.Atoms.All(a => Take(a.Branch, a.Want)) && !Open(entry)) return true;
                    state.Undo(mark);
                }
                return false;
            }
            for (int round = 0; round < 8 && Open(entry); round++)
            {
                var holding = ways.Where(w => w.Atoms.All(a => Holds(a.Branch, a.Want))).ToList();
                if (holding.Count == 0) return false;
                foreach (var way in holding)
                    if (way.Atoms.All(a => Holds(a.Branch, a.Want)) && !way.Atoms.OrderBy(Used).Any(a => Take(a.Branch, !a.Want)))
                        return false;
            }
            return !Open(entry);
        }

        private bool Unearn(Entry entry)
        {
            if (entry.Needs is not [var need]) return false;
            switch (need.Kind)
            {
                case NeedKind.Switch:
                    state.SetSwitch(need.Id, false);
                    return true;
                case NeedKind.Item:
                    state.SetItem(need.Id, 0);
                    return true;
                case NeedKind.Skill:
                    state.SetSkill(need.Id, need.Value, false);
                    return true;
                case NeedKind.Variable:
                    state.SetVariable(need.Id, 0);
                    return true;
                default:
                    return false;
            }
        }

        private int Effects() => _s.EffectSwitches.Where(e => state.Switch(e.Switch)).Sum(e => e.Amount);

        private bool Effects(int count)
        {
            foreach (var (id, amount) in _s.EffectSwitches)
            {
                if (Effects() >= count) break;
                if (amount > 0 && !state.Switch(id)) Effect(id);
            }
            return Effects() >= count;
        }

        private List<int> Twins(int actor)
        {
            var hero = state.Hero(actor);
            return [.. state.Party.Where(p => p != actor && state.Hero(p) is var twin && (twin.Level, twin.HpBonus, twin.Hp) == (hero.Level, hero.HpBonus, hero.Hp))];
        }

        private void Level(int actor, int level)
        {
            foreach (int id in Twins(actor).Append(actor)) state.SetLevel(id, Math.Clamp(level, 1, Top));
        }

        private bool Effect(int id)
        {
            if (!_s.Pickups.TryGetValue(id, out var found) || state.Item(found.Effect.Item) > 0 || state.Item(found.Effect.AwakeItem) > 0)
            {
                state.SetSwitch(id, true);
                return true;
            }
            var (effect, pickup) = found;
            foreach (var c in pickup)
                if (owner._flags.Contains(c.Arg(1))) state.SetSwitch(c.Arg(1), true);
            state.SetItem(effect.Item, 1);
            state.SetSwitch(id, true);
            Level(effect.Actor, state.Hero(effect.Actor).Level + 1);
            Name();
            if (!_dreaming && effect.AwakeItem != 0)
            {
                state.SetItem(effect.Item, 0);
                state.SetItem(effect.AwakeItem, 1);
            }
            return true;
        }

        private bool Unpick(int id)
        {
            if (_s.Pickups.TryGetValue(id, out var found) && (state.Item(found.Effect.Item) > 0 || state.Item(found.Effect.AwakeItem) > 0))
            {
                var (effect, pickup) = found;
                foreach (var c in pickup)
                    if (owner._flags.Contains(c.Arg(1)) && !_s.EffectSwitches.Exists(e => e.Switch == c.Arg(1) && e.Switch != id)) state.SetSwitch(c.Arg(1), false);
                state.SetItem(effect.Item, 0);
                if (effect.AwakeItem != 0) state.SetItem(effect.AwakeItem, 0);
                Level(effect.Actor, state.Hero(effect.Actor).Level - 1);
            }
            state.SetSwitch(id, false);
            if (Effects() == 0) Unname();
            return true;
        }

        private IEnumerable<int> Named() =>
            owner._code.Db.CommonEvents.TryGetValue(_s.NamingEvent, out var naming) ? naming.Commands.Where(c => c.Code == Cmd.HeroName).Select(c => c.Arg(0)).Distinct() : [];

        private void Name()
        {
            if (!owner._code.Db.CommonEvents.TryGetValue(_s.NamingEvent, out var naming)) return;
            var names = Named().ToDictionary(id => id, id => state.Hero(id).Name);
            int mark = state.Mark;
            try
            {
                new EventRun(owner._code, state).Run(naming.Commands, 0);
            }
            catch (CountLimitException) { }
            var changed = names.Keys.Where(id => state.Hero(id).Name != names[id]).Select(id => (id, state.Hero(id).Name)).ToList();
            state.Undo(mark);
            foreach (var (id, name) in changed) state.SetName(id, name);
        }

        private void Unname()
        {
            foreach (int id in Named().ToArray())
                if (owner._code.Db.Actors.TryGetValue(id, out var actor)) state.SetName(id, actor.Name);
        }

        private bool Hp(int actor, int least)
        {
            var hero = state.Hero(actor);
            int top = owner._code.Db.Is2003 ? 9999 : 999, bottom = owner.BaseHp(actor, hero.Level);
            int bonus = Math.Max(hero.HpBonus, Math.Max(least - bottom, all ? HpGain : 0)), most = Math.Clamp(bottom + bonus, 1, top);
            if (most < least) return false;
            foreach (int id in Twins(actor).Append(actor)) state.SetHp(id, bonus, most);
            return true;
        }

        private int PuzzleCount()
        {
            var puzzles = new Group { Kind = GroupKind.Puzzles };
            int mark = state.Mark;
            try
            {
                owner.Puzzles(state, puzzles);
            }
            finally { state.Undo(mark); }
            return puzzles.Entries.Count(e => e.Done);
        }

        private bool Puzzles(int count)
        {
            if (_depth > 0) return false;
            _depth++;
            try
            {
                foreach (var entry in Tally.Groups.Where(g => g.Kind == GroupKind.Puzzles).SelectMany(g => g.Entries).Where(e => !e.Done))
                {
                    if (PuzzleCount() >= count) break;
                    Make(entry);
                }
                return PuzzleCount() >= count;
            }
            finally { _depth--; }
        }
    }

    private readonly Dictionary<int, short[]> _parameters = [];

    private int BaseHp(int actor, int level)
    {
        lock (_parameters)
        {
            if (!_parameters.TryGetValue(actor, out var curve))
            {
                var actors = LcfIO.ReadArray(_code.Db.Parts.GetValueOrDefault(DbSections.Actors.Chunk));
                _parameters[actor] = curve = actors.TryGetValue(actor, out var record) ? LcfIO.Numbers<short>(record.Get(0x1F)) : [];
            }
            int levels = curve.Length / 6;
            return levels == 0 ? 1 : curve[Math.Clamp(level, 1, levels) - 1];
        }
    }
}
