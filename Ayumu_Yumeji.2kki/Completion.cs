using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.Yume2kki;

public enum GroupKind { Wallpapers, SoundRoom, Puzzles, Worlds, Effects, MenuTypes, SoundEffects, ScreenBgm, Endings, Masks, List, Other }

public enum OtherKind { None, Event, PlaceReached, Item, MapRecorded, MapVisited, Hostile, OutOfReach, MapOutOfReach }

public enum NeedKind { Switch, Variable, Visit, Nights, Skill, Item, Hp, Effects, AllEffects, Puzzles, Nothing, Other }

public enum Stat { PlayTime, FirstClear, Slept, Steps, Kills }

public sealed class Need
{
    public NeedKind Kind { get; init; }
    public int Id { get; init; }
    public int Value { get; init; }
    public int Op { get; init; } = 1;
    public bool On { get; init; } = true;
    internal EventCommand? Branch { get; init; }
    internal bool Want { get; init; } = true;
}

public sealed record Place(int Map, int X, int Y, int Event);

public sealed record Art(string Folder, string Name, bool Keyed);

public sealed record Tune(string Folder, string Name, int Volume, int Tempo, int Balance);

public sealed class Entry
{
    public GroupKind Group { get; init; }
    public OtherKind Other { get; init; }
    public int Number { get; init; }
    public int Variant { get; init; }
    public int Weight { get; init; } = 1;
    public string Name { get; init; } = "";
    public string Detail { get; init; } = "";
    public bool Done { get; init; }
    public bool Wanted { get; init; } = true;
    public IReadOnlyList<Need> Needs { get; internal set; } = [];
    public bool Unlockable { get; internal set; }
    public bool Lockable { get; internal set; }
    public Place? Place { get; internal set; }
    public IReadOnlyList<Art> Pictures { get; init; } = [];
    public Tune? Tune { get; init; }
    public string Key { get; init; } = "";
}

public sealed class Group
{
    public GroupKind Kind { get; init; }
    public int Got { get; internal set; }
    public int Total { get; internal set; }
    public int TracksGot { get; internal set; }
    public int Tracks { get; internal set; }
    public string Where { get; init; } = "";
    public int TextMap { get; init; }
    public bool Broken { get; internal set; }
    public List<Entry> Entries { get; } = [];
}

public sealed class Tally
{
    public List<Group> Groups { get; } = [];
    internal HashSet<int> Counted { get; } = [];
    internal HashSet<int> CountedSwitches { get; } = [];
    public int Got => Groups.Where(g => g.Kind != GroupKind.Other && !g.Broken).Sum(g => g.Got);
    public int Total => Groups.Where(g => g.Kind != GroupKind.Other && !g.Broken).Sum(g => g.Total);
}

public sealed class SaveCopy
{
    internal RunState State { get; }
    internal SaveCopy(RunState state) => State = state;
}

public sealed partial class Completion
{
    public ProgressScan Scan { get; }
    public IReadOnlyDictionary<Stat, int[]> Stats => _scheme.Stats;
    private readonly GameCode _code;
    private readonly Scheme _scheme;
    private readonly HashSet<int> _flags;

    private Completion(ProgressScan scan, GameCode code, Scheme scheme) =>
        (Scan, _code, _scheme, _flags) = (scan, code, scheme, [.. scan.Flags.Select(f => f.Id)]);

    private static readonly GroupKind[] ListKinds = [GroupKind.MenuTypes, GroupKind.SoundEffects, GroupKind.ScreenBgm, GroupKind.Endings, GroupKind.Masks];

    public static Completion Build(GameSnapshot game, Action<int, int>? progress = null, CancellationToken cancel = default)
    {
        var code = new GameCode(game);
        var scheme = new Scheme(code);
        scheme.Try(scheme.FindRoutines, GroupKind.Wallpapers, GroupKind.SoundRoom, GroupKind.Puzzles, GroupKind.Worlds, GroupKind.Effects);
        var scan = ProgressScan.Run(game, ScanOptions.Yume2kki, progress, cancel, scheme.Look);
        scheme.Try(scheme.FindLists, ListKinds);
        scheme.FindEntries(scan);
        return new Completion(scan, code, scheme);
    }

    public SaveCopy Copy(SaveFile save) => new(RunState.Of(save, _code.Db));

    private const string TextEvents = "文字ｲﾍﾞﾝﾄ";

    public SaveCopy NewGame()
    {
        var state = RunState.Blank(_code.Db);
        for (int id = 1; id < state.Variables.Length; id++)
            if (_code.Db.VariableName(id).StartsWith(TextEvents, StringComparison.Ordinal)) state.Variables[id] = 1;
        return new(state);
    }

    public Tally Count(SaveCopy copy, CancellationToken cancel = default) => Count(copy.State, cancel);

    private Tally Count(RunState state, CancellationToken cancel)
    {
        var tally = new Tally();
        Group walls = Add(tally, GroupKind.Wallpapers), sounds = Add(tally, GroupKind.SoundRoom), puzzles = Add(tally, GroupKind.Puzzles);
        Guard(state, () => CountPc(state, tally, walls, sounds, puzzles, cancel), walls, sounds, puzzles);
        cancel.ThrowIfCancellationRequested();
        var worlds = Add(tally, GroupKind.Worlds);
        Guard(state, () => CountWorlds(state, tally, worlds), worlds);
        var effects = Add(tally, GroupKind.Effects);
        Guard(state, () => CountEffects(state, effects), effects);
        CountLists(state, tally);
        var other = Add(tally, GroupKind.Other);
        Guard(state, () => CountOther(state, tally, other), other);
        foreach (var group in tally.Groups) Guard(state, () => Locate(group, state, tally), group);
        foreach (var group in tally.Groups.Where(g => g.Broken)) group.Entries.Clear();
        return tally;
    }

    private static void Guard(RunState state, Action count, params Group[] groups)
    {
        int mark = state.Mark;
        try
        {
            count();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            state.Undo(mark);
            foreach (var group in groups) group.Broken = true;
        }
    }

    private Group Add(Tally tally, GroupKind kind, string where = "")
    {
        var group = new Group { Kind = kind, Where = where, TextMap = kind == GroupKind.Wallpapers ? _scheme.WallMap : 0, Broken = _scheme.Broken.Contains(kind) };
        tally.Groups.Add(group);
        return group;
    }

    private static bool Sane(int got, int total) => total > 0 && got >= 0 && got <= total;

    private void CountPc(RunState state, Tally tally, Group walls, Group sounds, Group puzzles, CancellationToken cancel)
    {
        var s = _scheme;
        if (walls.Broken && sounds.Broken && puzzles.Broken) return;
        int mark = state.Mark;
        try
        {
            try
            {
                var run = new EventRun(_code, state);
                if (!puzzles.Broken) run.Common(s.PuzzleEvent);
                if (!walls.Broken || !sounds.Broken) run.Common(s.CollectEvent);
                (walls.Got, walls.Total) = (state.Variable(s.V.WallGot), state.Variable(s.V.WallTotal));
                (sounds.Got, sounds.Total) = (state.Variable(s.V.VariantGot), state.Variable(s.V.VariantTotal));
                (sounds.TracksGot, sounds.Tracks) = (state.Variable(s.V.TrackGot), state.Variable(s.V.TrackTotal));
                (puzzles.Got, puzzles.Total) = (state.Variable(s.V.PuzzleGot), state.Variable(s.V.PuzzleTotal));
                if (run.Reached.Count > 0) walls.Broken = sounds.Broken = puzzles.Broken = true;
            }
            catch (CountLimitException)
            {
                walls.Broken = sounds.Broken = puzzles.Broken = true;
            }
            finally { state.Touched(mark, tally.Counted, tally.CountedSwitches); }
            walls.Broken |= !Sane(walls.Got, walls.Total);
            sounds.Broken |= !Sane(sounds.Got, sounds.Total) || !Sane(sounds.TracksGot, sounds.Tracks);
            puzzles.Broken |= !Sane(puzzles.Got, puzzles.Total);
            if (!puzzles.Broken) Guard(state, () => Puzzles(state, puzzles), puzzles);
            if (!walls.Broken) Guard(state, () => Wallpapers(state, walls, cancel), walls);
            if (!sounds.Broken) Guard(state, () => SoundRoom(state, sounds, cancel), sounds);
        }
        finally { state.Undo(mark); }
    }

    private void Wallpapers(RunState state, Group group, CancellationToken cancel)
    {
        var s = _scheme;
        for (int n = 1; n <= group.Total; n++)
        {
            if (!s.Walls.TryGetValue(n, out var block))
            {
                group.Broken = true;
                return;
            }
            cancel.ThrowIfCancellationRequested();
            bool owned = Owned(state, block, n);
            group.Entries.Add(new Entry
            {
                Group = GroupKind.Wallpapers, Number = n, Name = block.Title, Detail = block.Author, Done = owned, Pictures = block.Pictures,
                Key = Id(GroupKind.Wallpapers, n),
            });
        }
        group.Broken |= group.Entries.Count(e => e.Done) != group.Got;
    }

    private bool Owned(RunState state, Block block, int n)
    {
        var s = _scheme;
        int mark = state.Mark;
        state.SetVariable(s.V.WallNo, n);
        state.SetName(1, "");
        new EventRun(_code, state).Run(block.Commands, 0);
        bool owned = state.Variable(s.V.WallOwned) == 1;
        state.Undo(mark);
        return owned;
    }

    private void SoundRoom(RunState state, Group group, CancellationToken cancel)
    {
        var s = _scheme;
        int unlocked = 0, tracks = 0, variants = 0;
        for (int n = 1; n <= group.Tracks; n++)
        {
            if (!s.Tracks.TryGetValue(n, out var track))
            {
                group.Broken = true;
                return;
            }
            cancel.ThrowIfCancellationRequested();
            bool any = false;
            foreach (var variant in track.Variants)
            {
                bool open = !Locked(state, track, n, variant.Number);
                any |= open;
                unlocked += open ? 1 : 0;
                variants++;
                group.Entries.Add(new Entry
                {
                    Group = GroupKind.SoundRoom, Number = n, Variant = variant.Number, Name = variant.Music, Done = open, Tune = variant.Tune,
                    Key = Id(GroupKind.SoundRoom, n, variant.Number),
                });
            }
            tracks += any ? 1 : 0;
        }
        group.Broken |= unlocked != group.Got || variants != group.Total || tracks != group.TracksGot;
    }

    private bool Locked(RunState state, Track track, int n, int variant)
    {
        var s = _scheme;
        int mark = state.Mark;
        state.SetVariable(s.V.WallNo, n);
        state.SetVariable(s.V.VariantNo, variant);
        state.SetVariable(s.V.Increment, 0);
        state.SetVariable(s.V.VariantLocked, 0);
        state.SetName(1, "");
        new EventRun(_code, state).Run(track.Commands, 0);
        bool locked = state.Variable(s.V.VariantLocked) > 0;
        state.Undo(mark);
        return locked;
    }

    private void Puzzles(RunState state, Group group)
    {
        var s = _scheme;
        var designs = s.DesignAt;
        var seen = new List<(Design Design, bool Done)>();
        int pending = -1;
        new EventRun(_code, state)
        {
            Added = (c, variable, _) =>
            {
                if (variable == s.V.PuzzleTotal)
                {
                    pending = -1;
                    if (!designs.TryGetValue(c, out var design)) return;
                    seen.Add((design, false));
                    pending = seen.Count - 1;
                }
                else if (variable == s.V.PuzzleGot && pending >= 0)
                {
                    seen[pending] = (seen[pending].Design, true);
                    pending = -1;
                }
            },
        }.Common(s.PuzzleEvent);
        foreach (var (design, done) in seen)
            group.Entries.Add(new Entry
            {
                Group = GroupKind.Puzzles, Number = design.Number, Name = design.Variable > 0 ? _code.Db.VariableName(design.Variable) : "",
                Done = done, Pictures = s.PuzzlePictures.GetValueOrDefault(design.Number, []), Key = Id(GroupKind.Puzzles, design.Number),
            });
        group.Broken |= group.Entries.Count != group.Total || group.Entries.Count(e => e.Done) != group.Got;
    }

    private void CountWorlds(RunState state, Tally tally, Group group)
    {
        var s = _scheme;
        if (group.Broken) return;
        int mark = state.Mark;
        var seen = new List<(EventCommand Command, int Weight, bool Done)>();
        int pending = -1;
        try
        {
            var run = new EventRun(_code, state)
            {
                Added = (c, variable, amount) =>
                {
                    if (variable == s.V.MapTotal)
                    {
                        pending = -1;
                        if (amount <= 0) return;
                        seen.Add((c, amount, false));
                        pending = seen.Count - 1;
                    }
                    else if (variable == s.V.MapGot && pending >= 0)
                    {
                        seen[pending] = seen[pending] with { Done = true };
                        pending = -1;
                    }
                },
            };
            run.Common(s.MapEvent);
            (group.Got, group.Total) = (state.Variable(s.V.MapGot), state.Variable(s.V.MapTotal));
            group.Broken |= run.Reached.Count > 0;
        }
        catch (CountLimitException)
        {
            group.Broken = true;
        }
        finally
        {
            state.Touched(mark, tally.Counted, tally.CountedSwitches);
            state.Undo(mark);
        }
        for (int i = 0; i < seen.Count; i++)
        {
            var (c, weight, done) = seen[i];
            var entry = s.MapEntries.GetValueOrDefault(c);
            group.Entries.Add(new Entry
            {
                Group = GroupKind.Worlds, Number = entry?.Map ?? 0, Weight = weight, Name = entry?.Name ?? "", Done = done,
                Key = entry?.Key ?? Id(GroupKind.Worlds, -1, i),
            });
        }
        group.Broken |= !Sane(group.Got, group.Total) || seen.Where(e => e.Done).Sum(e => e.Weight) != group.Got || seen.Sum(e => e.Weight) != group.Total;
    }

    private void CountEffects(RunState state, Group group)
    {
        var s = _scheme;
        if (group.Broken) return;
        foreach (var (id, amount) in s.EffectSwitches)
        {
            bool on = state.Switch(id);
            group.Got += on ? amount : 0;
            if (amount > 0)
                group.Entries.Add(new Entry
                {
                    Group = GroupKind.Effects, Number = id, Weight = amount, Name = s.Pickups.TryGetValue(id, out var pickup) ? pickup.Effect.Name : _code.Db.SwitchName(id), Done = on,
                    Key = Id(GroupKind.Effects, id),
                });
        }
        group.Total = s.EffectTotal;
        group.Broken |= !Sane(group.Got, group.Total) || group.Entries.Sum(e => e.Weight) != group.Total;
    }

    private void CountLists(RunState state, Tally tally)
    {
        foreach (var kind in ListKinds)
            if (_scheme.Broken.Contains(kind) && !_scheme.Lists.Exists(l => l.Kind == kind)) Add(tally, kind);
        foreach (var list in _scheme.Lists)
        {
            var group = Add(tally, list.Kind, list.Where);
            Guard(state, () =>
            {
                try
                {
                    foreach (int k in list.Numbers)
                    {
                        bool open = !list.Blocks.TryGetValue(k, out var block) || !Closed(state, list, k, block);
                        group.Entries.Add(new Entry
                        {
                            Group = list.Kind, Number = k, Name = block.Picture ?? "", Done = open, Pictures = list.Pictures.GetValueOrDefault(k, []),
                            Tune = list.Tunes.GetValueOrDefault(k), Key = Id(list.Kind, k, list.Key),
                        });
                    }
                }
                catch (CountLimitException)
                {
                    group.Broken = true;
                }
                (group.Got, group.Total) = (group.Entries.Count(e => e.Done), group.Entries.Count);
                group.Broken |= group.Total == 0;
            }, group);
        }
    }

    private bool Closed(RunState state, CursorList list, int k, ListBlock block)
    {
        int mark = state.Mark;
        state.SetVariable(list.Variable, k);
        state.SetSwitch(list.Lock, false);
        new EventRun(_code, state).Run(list.Commands[block.Start..block.End], 0);
        bool closed = state.Switch(list.Lock);
        state.Undo(mark);
        return closed;
    }

    internal static string Id(GroupKind kind, int number, int variant = 0) => $"{kind}:{number}:{variant}";

    internal static string Id(GroupKind kind, int number, string list) => $"{kind}:{list}:{number}";
}
