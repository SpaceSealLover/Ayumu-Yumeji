using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed class MapMerge
{
    private readonly byte[] _here, _there;
    private readonly bool _is2003, _renames;
    private readonly MapOriginal? _original;
    private readonly IReadOnlySet<int> _reserved;
    private readonly HashSet<string> _left = [];
    private readonly HashSet<(int X, int Y)> _leftSquares = [];
    private readonly HashSet<int> _leftAdded = [];
    private readonly List<MapChange> _changes = [];
    private readonly Dictionary<int, int> _numbers = [];
    private HashSet<int>? _taken;
    private string? _detail;
    private (int Version, List<MapProblem> Found)? _problems;
    private bool _full;

    public Map Here { get; }
    public Map There { get; }
    public Map Made { get; }
    public Map? Original => _original?.Map;
    public bool Known => _original != null;
    public bool Again { get; }
    public string? Whole { get; }
    public string Theirs { get; }
    public Encoding Encoding { get; }
    public IReadOnlyList<MapChange> Changes => _changes;
    public int Version { get; private set; }
    internal IReadOnlyList<CommonEvent> Commons { get; init; } = [];

    public int Conflicts => _changes.Count(change => change.Conflict);
    public int Open => _changes.Count(change => change.Open);
    public int LeftBefore => _changes.Count(change => change.LeftBefore);
    public bool News => _changes.Exists(New);

    internal bool Untaken()
    {
        if (_original is not { } original) return false;
        foreach (int id in There.Events.Keys)
            if (original.Print(OriginalId(id)) is var was && Deed(OriginalId(id), was, Made.Events[DeltaId(id)]) != null && !Back(was, id)) return false;
        foreach (int id in original.Ids.Distinct().ToList())
            if (original.Print(id) is { } was && !Made.Events.ContainsKey(id) && !Back(was, id)) return false;
        foreach (var field in Enum.GetValues<MapField>())
            if (Value(original.Shape, field) is var was && !was.Equals(Value(There, field)) && !was.Equals(Value(Here, field))) return false;
        for (int y = 0; y < Math.Min(Here.Height, There.Height); y++)
            for (int x = 0; x < Math.Min(Here.Width, There.Width); x++)
                if (original.Shape.Holds(x, y) && Tiles(original.Shape, x, y) is var was && was != Tiles(There, x, y) && was != Tiles(Here, x, y)) return false;
        return true;

        bool Back(EventPrint? was, int id) => Here.Events.GetValueOrDefault(id) is { } here ? was != null && Deed(was.Id, was, here) == null : was == null;
    }

    private static bool New(MapChange change) => change.Side != MapSide.Here && !change.LeftBefore;

    internal string Detail => _detail ??= string.Join(", ", GameCompare.Counted(
        _changes.OfType<MapTileChange>().Where(New).Sum(area => area.Squares.Count), _changes.OfType<MapSettingChange>().Any(New),
        [.. _changes.OfType<MapEventChange>().Where(New).Select(ev => ev.ByDelta).OfType<EventDeed>()], ""));

    public static MapMerge Between(Game here, Game there, int id)
    {
        bool same = Transcode.Same(here.Encoding, there.Encoding);
        return new MapMerge(id, BytesOf(here), BytesOf(there), lcf => lcf, null, null, again: false, same ? here.Encoding : Encoding.UTF8, here.Database.Is2003, renames: false,
                            new HashSet<int>(), DeltaMerge.OtherCopy);

        byte[] BytesOf(Game game)
        {
            if (same) return game.ReadMapBytes(id);
            var map = game.LoadMap(id);
            map.Reencode(Encoding.UTF8, null);
            return map.ToBytes();
        }
    }

    internal MapMerge(int id, byte[] here, byte[] made, Func<byte[], byte[]> renumbered, MapOriginal? original, Placed? before, bool again, Encoding encoding, bool is2003, bool renames,
                      IReadOnlySet<int> reserved, string theirs)
    {
        (_original, Again, Encoding, _is2003, _renames, _reserved, Theirs) = (original, again, encoding, is2003, renames, reserved, theirs);
        (_here, _there) = (here, renumbered(made));
        (Here, Made, There) = (Read(id, _here), Read(id, made), Read(id, _there));
        if (before?.LeftOut is { } left) Recall(left);
        Renumber(before?.Events ?? []);
        if (Renumber(Twins()) is { Count: > 0 } met && again)
        {
            Move(_original!.Map!, met);
            _original = MapOriginal.Of(_original.Map!);
        }
        if (_numbers.Count > 0) _there = There.ToBytes();
        AddSettings();
        AddEvents();
        AddTiles();
        _changes = [.. _changes.OrderBy(change => change.Conflict ? 0 : change.Side == MapSide.Here ? 2 : 1)];
        Whole = WholeOnly();
    }

    private Map Read(int id, byte[] lcf) => Map.FromBytes(lcf, "", id, Encoding, _is2003);

    private void Recall(List<string> left)
    {
        foreach (string mark in left)
        {
            string[] parts = mark.Split(' ');
            if (parts is ["tiles", var y, var from, var to] && int.TryParse(y, out int row) && int.TryParse(from, out int first) && int.TryParse(to, out int last))
                for (int x = Math.Max(0, first); x <= Math.Min(last, There.Width - 1); x++) _leftSquares.Add((x, row));
            else if (parts is ["added", var number] && int.TryParse(number, out int id))
            {
                _leftAdded.Add(id);
                _left.Add($"event {id}");
            }
            else _left.Add(mark);
        }
    }

    private Dictionary<int, int> Renumber(Dictionary<int, int> numbers)
    {
        var step = numbers.Where(number => number.Key != number.Value).ToDictionary();
        if (step.Count == 0) return step;
        var made = There.Events.Keys.Union(step.Keys).Union(Uses(There.Events.Values)).ToDictionary(id => id, DeltaId);
        var given = step.Values.ToHashSet();
        foreach (var (from, to) in step) _numbers[made[from]] = to;
        foreach (int id in made.Keys)
            if (!step.ContainsKey(id) && given.Contains(id)) _numbers[made[id]] = step[id] = Free();
        Move(There, step);
        return step;
    }

    private int OriginalId(int id) => Again ? id : DeltaId(id);

    private Dictionary<int, int> Twins()
    {
        var standing = Here.Events.Values.Where(ev => Loose(ev, There, ev.Id)).ToLookup(ev => (ev.X, ev.Y));
        var arriving = There.Events.Values.Where(ev => standing.Contains((ev.X, ev.Y)) && Loose(ev, Here, OriginalId(ev.Id))).ToList();
        var twins = new Dictionary<int, int>();
        foreach (bool alike in _original == null ? (ReadOnlySpan<bool>)[true] : [true, false])
            foreach (var ev in arriving.Where(ev => !twins.ContainsKey(ev.Id)))
                if (standing[(ev.X, ev.Y)].FirstOrDefault(own => !twins.ContainsValue(own.Id) && (!alike || Alike(own, ev))) is { } found) twins[ev.Id] = found.Id;
        while (_original == null && twins.FirstOrDefault(twin => !Same(There.Events[twin.Key], Here.Events[twin.Value])) is { Key: > 0 } wrong) twins.Remove(wrong.Key);
        return twins;

        bool Loose(MapEvent ev, Map other, int original) =>
            _original?.Print(original) == null && (other.Events.GetValueOrDefault(ev.Id) is not { } numbered || (numbered.X, numbered.Y) != (ev.X, ev.Y));

        bool Alike(MapEvent own, MapEvent ev) => own.Pages.Count == ev.Pages.Count && own.Pages.Zip(ev.Pages).All(pages => Unnumbered(pages.First).Same(Unnumbered(pages.Second)));

        EventPage Unnumbered(EventPage page)
        {
            var copy = page.Clone();
            copy.Commands = EventNumbers.Renumbered(page.Commands, Here.Id, _ => 0, _is2003) ?? page.Commands;
            return copy;
        }

        bool Same(MapEvent ev, MapEvent own)
        {
            var (copy, _) = Renumbered(ev, own.Id, twins);
            if (own.Name == ev.Name || own.Name == ev.NameFor(own.Id)) copy.Name = own.Name;
            return copy.Same(own);
        }
    }

    private int DeltaId(int id) => _numbers.FirstOrDefault(number => number.Value == id) is { Key: > 0 } moved ? moved.Key : id;

    private void Move(Map map, IReadOnlyDictionary<int, int> numbers)
    {
        var events = map.Events.Values.ToList();
        map.Events.Clear();
        foreach (var ev in events) Put(map, ev, numbers.GetValueOrDefault(ev.Id, ev.Id), numbers);
    }

    private (MapEvent Copy, bool Changed) Renumbered(MapEvent ev, int id, IReadOnlyDictionary<int, int> numbers)
    {
        var copy = ev.Clone(id);
        if (_renames) copy.Name = ev.NameFor(id);
        bool changed = copy.Name != ev.Name;
        foreach (var page in copy.Pages) changed |= Follow(page, numbers);
        copy.Changed |= changed;
        return (copy, changed);
    }

    private void Put(Map map, MapEvent ev, int id, IReadOnlyDictionary<int, int> numbers)
    {
        var (copy, changed) = Renumbered(ev, id, numbers);
        map.Put(copy);
        if (changed) map.Touch(copy);
    }

    private bool Follow(EventPage page, IReadOnlyDictionary<int, int> numbers)
    {
        if (numbers.Count == 0 || EventNumbers.Renumbered(page.Commands, Here.Id, Number, _is2003) is not { } commands) return false;
        page.Commands = commands;
        return true;

        int Number(int id) => id > MapEvent.MostId ? id : numbers.GetValueOrDefault(id, id);
    }

    private IEnumerable<int> Uses(IEnumerable<MapEvent> events) =>
        events.SelectMany(ev => ev.Pages).SelectMany(page => EventNumbers.Of(page.Commands, Here.Id, _is2003));

    private int Free()
    {
        _taken ??= [.. Here.Events.Keys, .. There.Events.Keys, .. _original?.Ids ?? [], .. _numbers.Keys, .. _numbers.Values, .. _reserved,
                    .. Uses(Here.Events.Values), .. Uses(There.Events.Values)];
        for (int id = 1; id <= MapEvent.MostId; id++)
            if (_taken.Add(id)) return id;
        _full = true;
        return 0;
    }

    private static MapSide SideOf(bool byHere, bool byDelta) => byHere && byDelta ? MapSide.Both : byHere ? MapSide.Here : MapSide.Delta;

    private static bool Conflicting(MapSide side) => side is MapSide.Both or MapSide.Unknown;

    private MapSide LeftAs => Again ? MapSide.Here : MapSide.Delta;

    private string Why(string clash, bool left) =>
        !left ? clash : Again ? $"You left this out when you merged before, and {Theirs} has changed it since." : $"{clash} You left this out when you merged before.";

    private void Add(Func<MapSide, MapChange> change, MapSide side, bool left = false)
    {
        var made = change(side);
        left |= side == LeftAs && _left.Contains(made.Key);
        if (left && side == MapSide.Here) made = change(MapSide.Delta);
        if (left) made.LeaveOut();
        _changes.Add(made);
    }

    public bool BackgroundAsOne => Here.HasParallax != There.HasParallax;

    private void AddSettings()
    {
        foreach (var field in Differing(Here, There))
        {
            var side = MapSide.Unknown;
            if (_original != null)
            {
                object was = Value(_original.Shape, field);
                side = SideOf(!was.Equals(Value(Here, field)), !was.Equals(Value(There, field)));
            }
            bool again = side == MapSide.Both && _left.Contains(field.ToString());
            Add(by => new MapSettingChange(field, by, Conflicting(by), by == MapSide.Both ? Why("Both sides changed it.", again) : "") { AsksAgain = again }, side);
        }
    }

    private static readonly int[] KnownSettings =
        [1, 0x0B, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, .. Dungeon.Fields, .. MapOriginal.NotSettings];

    internal static List<MapField> Differing(Map here, Map there)
    {
        bool asOne = here.HasParallax != there.HasParallax;
        return [.. Enum.GetValues<MapField>().Where(field => !(asOne && field is MapField.ParallaxAcross or MapField.ParallaxDown) &&
                                                             !Value(here, field, asOne).Equals(Value(there, field, asOne)))];
    }

    private object Value(Map map, MapField field) => Value(map, field, BackgroundAsOne);

    private static object Value(Map map, MapField field, bool backgroundAsOne) => field switch
    {
        MapField.Parallax when backgroundAsOne => (map.HasParallax, Background(map), Across(map), Down(map)),
        MapField.Size => (map.Width, map.Height),
        MapField.Tileset => map.ChipsetId,
        MapField.ScrollType => map.ScrollType,
        MapField.Parallax => Background(map),
        MapField.ParallaxAcross => Across(map),
        MapField.ParallaxDown => Down(map),
        MapField.Dungeon => Generator(map),
        _ => Convert.ToBase64String(LcfIO.StructBytes(map.Raw.Except(KnownSettings))),
    };

    private static string Background(Map map) => map.HasParallax ? map.ParallaxName : "";

    private static (bool Loops, bool Scrolls, int Speed) Across(Map map) => Drift(map.HasParallax && map.ParallaxLoopX, map.ParallaxAutoX, map.ParallaxSpeedX);

    private static (bool Loops, bool Scrolls, int Speed) Down(Map map) => Drift(map.HasParallax && map.ParallaxLoopY, map.ParallaxAutoY, map.ParallaxSpeedY);

    private static (bool Loops, bool Scrolls, int Speed) Drift(bool loops, bool scrolls, int speed) =>
        (loops, loops && scrolls, loops && scrolls ? speed : 0);

    private static string Generator(Map map)
    {
        var settings = Dungeon.Read(map.Raw, out bool made);
        if (!made) return "";
        var fields = new ChunkList();
        Dungeon.Write(fields, settings);
        return Convert.ToBase64String(LcfIO.StructBytes(fields));
    }

    private void Set(Map map, Map from, MapField field)
    {
        var (to, take) = (map.Settings, from.Settings);
        switch (field)
        {
            case MapField.Tileset: to = to with { ChipsetId = take.ChipsetId }; break;
            case MapField.ScrollType: to = to with { ScrollType = take.ScrollType }; break;
            case MapField.Parallax when BackgroundAsOne: to = take with { ChipsetId = to.ChipsetId, ScrollType = to.ScrollType }; break;
            case MapField.Parallax: to = to with { HasParallax = take.HasParallax, ParallaxName = take.ParallaxName }; break;
            case MapField.ParallaxAcross:
                to = to with { ParallaxLoopX = take.ParallaxLoopX, ParallaxAutoX = take.ParallaxAutoX, ParallaxSpeedX = take.ParallaxSpeedX };
                break;
            case MapField.ParallaxDown:
                to = to with { ParallaxLoopY = take.ParallaxLoopY, ParallaxAutoY = take.ParallaxAutoY, ParallaxSpeedY = take.ParallaxSpeedY };
                break;
            case MapField.Dungeon: map.SetDungeonFields(from.DungeonFields()); break;
            case MapField.Other: map.SetRaw(KnownSettings, from.Raw); break;
        }
        map.Set(to);
    }

    private void AddEvents()
    {
        foreach (int id in Here.Events.Keys.Union(There.Events.Keys).Order().ToList())
        {
            var (here, there) = (Here.Events.GetValueOrDefault(id), There.Events.GetValueOrDefault(id));
            if (here != null && there != null && here.Same(there)) continue;
            if (_original == null)
            {
                AddEvent(id, here, there, MapSide.Unknown, null, Deed(here, there), null);
                continue;
            }
            var theirs = Again || there == null ? there : Made.Events[DeltaId(id)];
            int key = there == null ? id : OriginalId(id);
            bool left = here != null && _leftAdded.Contains(id);
            if (left) _left.Remove($"event {id}");
            var was = left ? null : _original.Print(key);
            var (byHere, byDelta) = (Deed(key, was, here), Deed(key, was, theirs));
            if (byHere == null && byDelta == null) continue;
            if (was == null && here != null && there != null && (here.X, here.Y) != (there.X, there.Y) && Free() is > 0 and int free)
            {
                AddEvent(id, here, null, MapSide.Here, byHere, null, null);
                AddEvent(id, null, there, MapSide.Delta, null, byDelta, null, free, left);
            }
            else
            {
                var side = SideOf(byHere != null, byDelta != null);
                AddEvent(id, here, side == MapSide.Here ? theirs : there, side, byHere, byDelta, was);
            }
        }
        foreach (var ev in _changes.OfType<MapEventChange>())
            if (ev is { Conflict: true, Here: not null, There: not null }) ev.CopyId = Free();
    }

    private void AddEvent(int id, MapEvent? here, MapEvent? there, MapSide side, EventDeed? byHere, EventDeed? byDelta, EventPrint? was, int to = 0, bool left = false)
    {
        bool again = side == MapSide.Both && _left.Contains($"event {id}");
        string why = side != MapSide.Both ? ""
            : Why(was == null ? "Both sides added an event here." : $"It was {MapEventChange.Did(byHere!.Value)} here and {MapEventChange.Did(byDelta!.Value)} in {Theirs}.", again);
        var (differ, own) = Parts(id, here, there, side, was);
        Add(by => new MapEventChange(here, there, by, Conflicting(by), why, differ, own)
        {
            Id = to > 0 ? to : id, ThereId = id, DeltaId = DeltaId(id),
            ByHere = byHere, ByDelta = by == side ? byDelta : Deed(here, there), Was = was == null ? null : (was.X, was.Y),
            Original = was == null ? null : Original?.Events[was.Id], AsksAgain = again,
        }, side, left);
    }

    private (bool[] Differ, bool?[] Own) Parts(int id, MapEvent? here, MapEvent? there, MapSide side, EventPrint? was)
    {
        if (here == null || there == null || here.Pages.Count != there.Pages.Count) return ([], []);
        bool[] differ = [(here.X, here.Y) != (there.X, there.Y), here.Name != there.Name, .. here.Pages.Zip(there.Pages, (a, b) => !a.Same(b))];
        var own = new bool?[differ.Length];
        if (side is MapSide.Here or MapSide.Delta) Array.Fill(own, side == MapSide.Delta);
        else if (side == MapSide.Both && was != null && was.Pages.Count == here.Pages.Count)
        {
            var (mine, theirs) = (EventPrint.Of(here), EventPrint.Of(Again ? there : Made.Events[DeltaId(id)]));
            own = [By(!was.SamePlace(mine), !was.SamePlace(theirs)), By(was.Name != mine.Name, was.Name != theirs.Name),
                   .. was.Pages.Select((page, at) => By(page != mine.Pages[at], page != theirs.Pages[at]))];
        }
        return (differ, own);

        static bool? By(bool byHere, bool byDelta) => byHere && byDelta ? null : byDelta;
    }

    internal static EventDeed? Deed(MapEvent? was, MapEvent? now) => (was, now) switch
    {
        (null, null) => null,
        (null, _) => EventDeed.Added,
        (_, null) => EventDeed.Removed,
        _ when was.Same(now) => null,
        _ => Deed((was.X, was.Y) != (now.X, now.Y),
                  was.Name != now.Name || !was.SameRest(now) || was.Pages.Count != now.Pages.Count || !was.Pages.Zip(now.Pages).All(pages => pages.First.Same(pages.Second))),
    };

    private EventDeed? Deed(int id, EventPrint? was, MapEvent? now)
    {
        if (was == null || now == null) return was != null ? EventDeed.Removed : now != null ? EventDeed.Added : null;
        if (Original?.Events[id].Same(now) == true) return null;
        var print = EventPrint.Of(now);
        return Deed(!was.SamePlace(print), !was.SameContents(print));
    }

    private static EventDeed? Deed(bool moved, bool changed) =>
        moved && changed ? EventDeed.MovedAndChanged : moved ? EventDeed.Moved : changed ? EventDeed.Changed : null;

    private readonly record struct Cell(MapSide Side, bool Left);

    private void AddTiles()
    {
        int width = Math.Min(Here.Width, There.Width), height = Math.Min(Here.Height, There.Height);
        var was = _original?.Shape;
        var cells = new Cell?[width * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var (here, there) = (Tiles(Here, x, y), Tiles(There, x, y));
                if (here == there) continue;
                var side = was == null ? MapSide.Unknown : was.Holds(x, y) ? SideOf(Tiles(was, x, y) != here, Tiles(was, x, y) != there) : MapSide.Both;
                bool left = (side == LeftAs || side == MapSide.Both) && _leftSquares.Contains((x, y));
                cells[x + y * width] = new Cell(left && side != MapSide.Both ? MapSide.Delta : side, left);
            }
        var retiled = _changes.OfType<MapSettingChange>().FirstOrDefault(change => change is { Field: MapField.Tileset, Conflict: false })?.Side;
        foreach (var ((side, left), squares) in Areas(cells, width, height))
        {
            bool stale = retiled is { } by && by != side && !Conflicting(side);
            bool again = left && side == MapSide.Both;
            string why = side == MapSide.Both ? Why("Both sides changed these squares.", again)
                : !stale ? "" : side == MapSide.Delta ? $"This game's map has another tileset now, so {Theirs}'s tiles may look wrong on it."
                : $"{Words.Capital(Theirs)}'s map has another tileset, so this game's tiles may look wrong on it.";
            Add(of => new MapTileChange(squares, of, stale || Conflicting(of), why) { AsksAgain = again }, side, left && !again);
        }
    }

    private static (ushort Lower, ushort Upper) Tiles(Map map, int x, int y) => (map.LowerAt(x, y), map.UpperAt(x, y));

    private static IEnumerable<(Cell Cell, List<(int X, int Y)> Squares)> Areas(Cell?[] cells, int width, int height)
    {
        var queue = new Queue<(int X, int Y)>();
        for (int at = 0; at < cells.Length; at++)
        {
            if (cells[at] is not { } cell) continue;
            var squares = new List<(int X, int Y)>();
            cells[at] = null;
            queue.Enqueue((at % width, at / width));
            while (queue.TryDequeue(out var square))
            {
                squares.Add(square);
                for (int y = Math.Max(0, square.Y - 1); y <= Math.Min(height - 1, square.Y + 1); y++)
                    for (int x = Math.Max(0, square.X - 1); x <= Math.Min(width - 1, square.X + 1); x++)
                        if (cells[x + y * width] == cell)
                        {
                            cells[x + y * width] = null;
                            queue.Enqueue((x, y));
                        }
            }
            yield return (cell, squares);
        }
    }

    private string? WholeOnly()
    {
        MapSide? Clash(MapField field) => _changes.OfType<MapSettingChange>().FirstOrDefault(change => change.Field == field && change.Conflict)?.Side;
        const string whole = "so one side's whole map has to be used.";
        return Clash(MapField.Size) is { } sized
                ? sized == MapSide.Both ? $"The map was resized both here and in {Theirs}, {whole}" : $"The two maps have different sizes, {whole}"
            : Clash(MapField.Tileset) is { } tiled
                ? tiled == MapSide.Both ? $"The map got another tileset both here and in {Theirs}, {whole}" : $"The two maps have different tilesets, {whole}"
            : _full ? $"The map has no free event numbers left, {whole}" : null;
    }

    public void Choose(MapChange change, MapPick pick)
    {
        if (pick != MapPick.None && !change.Offers(pick)) return;
        change.Take(pick);
        Version++;
    }

    public void Choose(MapEventChange change, int part, bool delta)
    {
        if (!change.ByPart || !change.Differs(part)) return;
        change.Set(part, delta);
        Version++;
    }

    public static (MapStanding Standing, IReadOnlyList<MapChange> Changes) Next(IEnumerable<MapChange> among, bool accept)
    {
        var asked = among.Where(change => change.Conflict || change.Side != MapSide.Here).ToLookup(change => change.Standing);
        foreach (var standing in accept ? (ReadOnlySpan<MapStanding>)[MapStanding.Open, MapStanding.Rejected, MapStanding.LeftBefore]
                                        : [MapStanding.Open, MapStanding.Accepted, MapStanding.Combined])
            if (asked.Contains(standing)) return (standing, [.. asked[standing]]);
        return (MapStanding.None, []);
    }

    public void ChooseAll(IReadOnlyList<MapChange> changes, bool accept)
    {
        foreach (var change in changes) change.Take(accept ? MapPick.Delta : MapPick.Here);
        Version++;
    }

    internal Dictionary<string, MapChoice> Choices => _changes.DistinctBy(change => change.Trace).ToDictionary(change => change.Trace, change => change.Choice);

    internal void Restore(IReadOnlyDictionary<string, MapChoice> choices)
    {
        foreach (var change in _changes)
            if (choices.TryGetValue(change.Trace, out var choice)) change.Restore(choice);
        Version++;
    }

    public MapChange? Find(MapChange like) => _changes.Find(change => change.Trace == like.Trace);

    internal bool Follow(MapMerge other)
    {
        var before = other._changes.ToLookup(change => change.Trace);
        var refused = other._changes.OfType<MapTileChange>().Where(Refused).SelectMany(area => area.Squares).ToHashSet();
        foreach (var change in _changes)
            if (before[change.Trace].FirstOrDefault(change.Like) is { } chosen) change.Restore(chosen.Choice);
            else if (change is { Conflict: false, Side: MapSide.Delta } && (change is MapTileChange area ? area.Squares.Any(refused.Contains) : before[change.Trace].Any(Refused)))
                change.Take(MapPick.Here);
        Version++;
        return _changes.Count == other._changes.Count && _changes.Zip(other._changes).All(pair => pair.First.Like(pair.Second));

        static bool Refused(MapChange change) => change.Side != MapSide.Here && change.Pick == MapPick.Here;
    }

    public bool AllHere => _changes.TrueForAll(change => change.Pick is MapPick.Here or MapPick.None);

    public bool AllDelta => _changes.TrueForAll(change => change.Pick == MapPick.Delta && (change is not MapEventChange ev || ev.Id == ev.ThereId));

    private Dictionary<int, int> Numbers()
    {
        var numbers = new Dictionary<int, int>();
        foreach (var ev in _changes.OfType<MapEventChange>())
            if (ev is { Side: not MapSide.Here, There: not null } && (ev.Pick == MapPick.Both ? ev.CopyId : ev.Id) is var to && to != ev.ThereId) numbers[ev.ThereId] = to;
        return numbers;
    }

    private Dictionary<int, int> FinalNumbers()
    {
        var moved = Numbers();
        return There.Events.Keys.Union(_numbers.Values).Select(id => (From: DeltaId(id), To: moved.GetValueOrDefault(id, id))).Where(number => number.From != number.To)
                    .ToDictionary(number => number.From, number => number.To);
    }

    public Map Result()
    {
        if (AllHere || AllDelta) return Read(Here.Id, AllHere ? _here : _there);
        var map = Read(Here.Id, _here);
        foreach (var setting in _changes.OfType<MapSettingChange>().Where(change => change.Pick == MapPick.Delta).OrderBy(change => change.Field))
            if (setting.Field == MapField.Size) Resize(map);
            else Set(map, There, setting.Field);
        var (numbers, none) = (Numbers(), new Dictionary<int, int>());
        foreach (var change in _changes)
        {
            var follows = change.Side == MapSide.Here ? none : numbers;
            switch (change)
            {
                case MapTileChange { Pick: MapPick.Delta } tiles:
                    foreach (var (x, y) in tiles.Squares)
                    {
                        map.SetLower(x, y, There.LowerAt(x, y));
                        map.SetUpper(x, y, There.UpperAt(x, y));
                    }
                    break;
                case MapEventChange { Pick: MapPick.Delta, There: null } gone:
                    map.RemoveEvent(gone.Id);
                    break;
                case MapEventChange { Pick: MapPick.Delta or MapPick.Both, There: { } there } ev:
                    Put(map, there, ev.Pick == MapPick.Both ? ev.CopyId : ev.Id, follows);
                    break;
                case MapEventChange { Pick: MapPick.Parts, There: { } there } ev:
                    Mix(map, ev, there, follows);
                    break;
            }
        }
        return map;
    }

    private void Resize(Map map)
    {
        ushort[] lower = [.. There.Lower], upper = [.. There.Upper];
        for (int y = 0; y < Math.Min(map.Height, There.Height); y++)
            for (int x = 0; x < Math.Min(map.Width, There.Width); x++)
                (lower[x + y * There.Width], upper[x + y * There.Width]) = Tiles(map, x, y);
        map.SetLayers(There.Width, There.Height, lower, upper);
    }

    private void Mix(Map map, MapEventChange change, MapEvent there, IReadOnlyDictionary<int, int> numbers)
    {
        var ev = map.Events[change.Id];
        if (change.FromDelta(MapEventChange.Place) == true) (ev.X, ev.Y) = (there.X, there.Y);
        if (change.FromDelta(MapEventChange.Name) == true) ev.Name = there.Name;
        for (int page = 0; page < ev.Pages.Count; page++)
        {
            if (change.FromDelta(MapEventChange.FirstPage + page) != true) continue;
            ev.Pages[page] = there.Pages[page].Clone();
            Follow(ev.Pages[page], numbers);
        }
        map.Touch(ev);
    }

    public byte[] ToBytes() => AllHere ? _here : AllDelta ? _there : Result().ToBytes();

    internal (byte[] Lcf, Dictionary<int, int>? Events, List<string>? LeftOut) Settled()
    {
        var (moved, numbers) = (Numbers(), FinalNumbers());
        var left = _changes.Where(change => change.Side != MapSide.Here && change.Pick == MapPick.Here).SelectMany(change => change.Marks).ToList();
        byte[] lcf = _there;
        if (moved.Count > 0)
        {
            var map = Read(Here.Id, _there);
            Move(map, moved);
            lcf = map.ToBytes();
        }
        return (lcf, numbers.Count > 0 ? numbers : null, left.Count > 0 ? left : null);
    }

    public IReadOnlyList<MapProblem> Problems
    {
        get
        {
            if (_problems is not { } kept || kept.Version != Version) _problems = kept = (Version, ProblemsOf(Result()));
            return kept.Found;
        }
    }

    private List<MapProblem> ProblemsOf(Map result)
    {
        var problems = new List<MapProblem>();
        foreach (var ev in result.Events.Values)
            if (!result.Holds(ev.X, ev.Y) && !Stays(Here, ev) && !Stays(There, ev))
                problems.Add(new($"{MapEvent.DefaultName(ev.Id)} at ({ev.X}, {ev.Y}) is outside the map.", ev.Id));
        foreach (var square in result.Events.Values.GroupBy(ev => (ev.X, ev.Y)).Where(square => square.Count() > 1))
            if (!square.All(ev => At(Here, ev)) && !square.All(ev => At(There, ev)))
                problems.Add(new($"{string.Join(" and ", square.Select(ev => MapEvent.DefaultName(ev.Id)))} share the square ({square.Key.X}, {square.Key.Y}).",
                                 [.. square.Select(ev => ev.Id).Reverse()]));
        var gone = Here.Events.Keys.Concat(There.Events.Keys).Concat(_changes.OfType<MapEventChange>().Select(ev => ev.Id))
                       .Where(id => !result.Events.ContainsKey(id)).ToHashSet();
        if (gone.Count > 0)
            foreach (var ev in result.Events.Values)
                foreach (int lost in Uses([ev]).Distinct().Where(gone.Contains))
                    if (!Lost(Here, ev, lost) && !Lost(There, ev, lost))
                        problems.Add(new($"{MapEvent.DefaultName(ev.Id)} uses {MapEvent.DefaultName(lost)}, which isn't on the map.", ev.Id, lost));
        var numbers = Numbers();
        var arrived = new Dictionary<int, MapEventChange>();
        foreach (var ev in _changes.OfType<MapEventChange>())
        {
            if (ev is not { Side: not MapSide.Here, Pick: MapPick.Delta or MapPick.Both or MapPick.Parts, There: { } there }) continue;
            int id = numbers.GetValueOrDefault(there.Id, ev.Id);
            arrived[id] = ev;
            foreach (var (from, to) in numbers)
                if (there.Pages.Exists(page => EventNumbers.MayUse(page.Commands, from)))
                    problems.Add(new($"{MapEvent.DefaultName(id)} may still go by {from}, the old number of {MapEvent.DefaultName(to)}.", id));
            foreach (int used in Uses([there]).Distinct().Where(used => !There.Events.ContainsKey(used) && result.Events.ContainsKey(used)))
                problems.Add(new($"{MapEvent.DefaultName(id)} uses {MapEvent.DefaultName(used)}, which {Theirs}'s map doesn't have. It's another event here.", id));
        }
        var fresh = result.Events.Keys.Where(id => !Here.Events.ContainsKey(id)).ToHashSet();
        foreach (var ev in result.Events.Values.Where(_ => fresh.Count > 0))
            foreach (int used in OwnPages(ev).SelectMany(page => EventNumbers.Of(page.Commands, Here.Id, _is2003)).Distinct().Where(fresh.Contains))
                problems.Add(new($"{MapEvent.DefaultName(ev.Id)} uses {MapEvent.DefaultName(used)}, which wasn't on this map before. It's {Theirs}'s event now.", ev.Id, used));
        foreach (var (from, to) in FinalNumbers())
            foreach (var common in Commons.Where(common => EventNumbers.Uses(common.Commands, Here.Id, from, _is2003)))
                problems.Add(new($"Common event {common.Id:0000} uses {MapEvent.DefaultName(from)}, but {Theirs}'s event is {MapEvent.DefaultName(to)} here.", to));
        return problems;

        IEnumerable<EventPage> OwnPages(MapEvent ev) => !arrived.TryGetValue(ev.Id, out var change) ? ev.Pages
            : change.Pick == MapPick.Parts ? ev.Pages.Where((_, at) => change.FromDelta(MapEventChange.FirstPage + at) != true) : [];
        static bool At(Map map, MapEvent ev) => map.Events.TryGetValue(ev.Id, out var own) && (own.X, own.Y) == (ev.X, ev.Y);
        static bool Stays(Map map, MapEvent ev) => At(map, ev) && !map.Holds(ev.X, ev.Y);
        bool Lost(Map map, MapEvent ev, int id) => !map.Events.ContainsKey(id) && map.Events.TryGetValue(ev.Id, out var own) && Uses([own]).Contains(id);
    }
}
