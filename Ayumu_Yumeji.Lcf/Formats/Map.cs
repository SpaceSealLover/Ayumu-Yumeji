using System.Text;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public readonly record struct PageCondition(int Flags, int SwitchA, int SwitchB, int Variable, int Value, int Item,
                                            int Actor, int Timer, int Timer2, int Operator)
{
    public const int UsesSwitchA = 1, UsesSwitchB = 2, UsesVariable = 4, UsesItem = 8, UsesActor = 16,
                     UsesTimer = 32, UsesTimer2 = 64;

    public static PageCondition None => new(0, 1, 1, 1, 0, 1, 1, 0, 0, 1);

    public bool Any => Flags != 0;
}

public sealed class EventPage
{
    public int Number { get; set; }
    public PageCondition Condition { get; set; } = PageCondition.None;
    public string CharSet { get; set; } = "";
    public int CharIndex { get; set; }
    public int Direction { get; set; } = 2;
    public int Pattern { get; set; } = 1;
    public bool Translucent { get; set; }
    public int MoveType { get; set; } = 1;
    public int MoveFrequency { get; set; } = 3;
    public int Trigger { get; set; }
    public int Layer { get; set; }
    public bool NoOverlap { get; set; }
    public int AnimationType { get; set; }
    public int MoveSpeed { get; set; } = 3;
    public EventCommand[] Commands { get; set; } = [new EventCommand(Cmd.EmptyLine, 0, [], [])];
    internal ChunkList Raw { get; set; } = [];

    private MoveRoute? _route;
    private ReadOnlyMemory<byte>? _routeFrom;

    public MoveRoute Route(Encoding encoding)
    {
        var data = Raw.Get(RouteField);
        if (_route == null || !Nullable.Equals(data, _routeFrom)) (_route, _routeFrom) = (MoveRoute.Read(data, encoding), data);
        return _route;
    }

    public void SetRoute(MoveRoute route, Encoding encoding) => Raw.Set(RouteField, route.Write(Raw.Get(RouteField), encoding));

    internal const int RouteField = 0x29;

    // Frames (1/60 s) per facing when spinning and per step when stepping in place, by move speed 1 to 6. Same values as the engine.
    private static readonly int[] SpinTicks = [24, 16, 12, 8, 6, 4], StepTicks = [16, 12, 10, 8, 7, 6];

    public const int TranslucentAlpha = 159;

    public (int Pattern, int Direction) Shown(long ticks)
    {
        int direction = Math.Clamp(Direction, 0, 3), own = Math.Clamp(Pattern, 0, 2), speed = Math.Clamp(MoveSpeed, 1, 6) - 1;
        switch (AnimationType)
        {
            case 4: return (own, direction);
            case 5: return (own, (int)((direction + ticks / SpinTicks[speed]) % 4));
            case 1 or 3:
                int step = (int)((1 + ticks / StepTicks[speed]) % 4);
                return (step == 3 ? 1 : step, direction);
            default: return (1, direction);
        }
    }

    public IEnumerable<(int Pattern, int Direction)> ShownFrames()
    {
        int direction = Math.Clamp(Direction, 0, 3), own = Math.Clamp(Pattern, 0, 2);
        if (AnimationType == 5)
            for (int d = 0; d < 4; d++) yield return (own, d);
        else if (AnimationType is 1 or 3)
            for (int p = 0; p < 3; p++) yield return (p, direction);
        else yield return (AnimationType == 4 ? own : 1, direction);
    }

    public bool UsesTile => CharSet.Length == 0;

    public static readonly string[] TriggerNames = ["Action button", "Player touch", "Event touch", "Autorun", "Parallel process"];
    public static readonly string[] LayerNames = ["Below characters", "Same as characters", "Above characters"];
    public static readonly string[] MoveTypeNames = ["Fixed", "Random", "Vertical", "Horizontal", "Approach player", "Away from player", "Custom"];
    public static readonly string[] AnimationNames =
        ["Standing animation", "Walking animation", "Direction fix/inanimate", "Direction fix/animated", "Fixed graphic", "Spin"];
    public static readonly string[] SpeedNames = ["1: x8 slower", "2: x4 slower", "3: x2 slower", "4: Normal", "5: x2 faster", "6: x4 faster"];
    public static readonly string[] DirectionNames = ["Up", "Right", "Down", "Left"];
    public static readonly string[] PatternNames = ["Left", "Middle", "Right"];

    public string TriggerName => Trigger >= 0 && Trigger < TriggerNames.Length ? TriggerNames[Trigger] : Trigger.ToString();
    public string LayerName => Layer >= 0 && Layer < LayerNames.Length ? LayerNames[Layer] : Layer.ToString();

    public static EventPage New() => new() { MoveType = 0 };

    public EventPage Clone() => new()
    {
        Number = Number, Condition = Condition, CharSet = CharSet, CharIndex = CharIndex, Direction = Direction, Pattern = Pattern,
        Translucent = Translucent, MoveType = MoveType, MoveFrequency = MoveFrequency, Trigger = Trigger, Layer = Layer,
        NoOverlap = NoOverlap, AnimationType = AnimationType, MoveSpeed = MoveSpeed, Commands = [.. Commands], Raw = new ChunkList(Raw),
    };

    public const int CustomRoute = 6;
    private static readonly int[] Fields = [2, 0x15, 0x16, 0x17, 0x18, 0x19, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, RouteField, 0x33, 0x34];

    public bool Same(EventPage other) => ReferenceEquals(this, other) || Contents().AsSpan().SequenceEqual(other.Contents());

    internal byte[] Contents()
    {
        using var ms = new MemoryStream();
        void Number(int value) => Ber.Write(ms, value);
        void Bytes(ReadOnlySpan<byte> bytes)
        {
            Number(bytes.Length);
            ms.Write(bytes);
        }
        var c = Condition;
        Number(c.Flags);
        foreach (var (bit, value) in (ReadOnlySpan<(int, int)>)
                 [(PageCondition.UsesSwitchA, c.SwitchA), (PageCondition.UsesSwitchB, c.SwitchB), (PageCondition.UsesVariable, c.Variable), (PageCondition.UsesVariable, c.Value),
                  (PageCondition.UsesVariable, c.Operator), (PageCondition.UsesItem, c.Item), (PageCondition.UsesActor, c.Actor), (PageCondition.UsesTimer, c.Timer),
                  (PageCondition.UsesTimer2, c.Timer2)])
            if ((c.Flags & bit) != 0) Number(value);
        Bytes(Encoding.UTF8.GetBytes(CharSet));
        foreach (int value in (ReadOnlySpan<int>)
                 [CharIndex, Direction, Pattern, Translucent ? 1 : 0, MoveType, MoveFrequency, Trigger, Layer, NoOverlap ? 1 : 0, AnimationType, MoveSpeed])
            Number(value);
        if (MoveType == CustomRoute)
        {
            var route = MoveRoute.Read(Raw.Get(RouteField), Encoding.Latin1);
            Number((route.Repeats ? 1 : 0) | (route.Skips ? 2 : 0));
            Bytes(MoveRoute.StepBytes(route.Steps, Encoding.Latin1));
        }
        Bytes(EventCommand.WriteList(Commands is [.. var lines, { Code: Cmd.EmptyLine, Indent: 0 }] ? lines : Commands));
        ms.Write(LcfIO.StructBytes(Raw.Except(Fields)));
        return ms.ToArray();
    }
}

public sealed class MapEvent
{
    public const int MostId = 9999;

    public static string DefaultName(int id) => $"EV{id:0000}";

    public int Id { get; init; }
    public string Name { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    public List<EventPage> Pages { get; } = [];
    public ChunkList Raw { get; init; } = [];
    public bool Changed { get; internal set; }

    public string NameFor(int id) => Regex.Replace(Name, $"(?<![A-Za-z0-9]){DefaultName(Id)}(?![0-9])", DefaultName(id));

    public MapEvent Clone(int id = 0)
    {
        var copy = new MapEvent { Id = id > 0 ? id : Id, Name = Name, X = X, Y = Y, Raw = new ChunkList(Raw), Changed = Changed };
        foreach (var page in Pages) copy.Pages.Add(page.Clone());
        return copy;
    }

    private static readonly int[] Fields = [1, 2, 3, 5];

    internal ChunkList Rest => Raw.Except(Fields);

    internal bool SameRest(MapEvent other) => Rest.Same(other.Rest);

    public bool Same(MapEvent other)
    {
        if (ReferenceEquals(this, other) || (!Changed && !other.Changed && Raw.Same(other.Raw))) return true;
        if (Name != other.Name || (X, Y) != (other.X, other.Y) || Pages.Count != other.Pages.Count || !SameRest(other)) return false;
        for (int i = 0; i < Pages.Count; i++)
            if (!Pages[i].Same(other.Pages[i])) return false;
        return true;
    }
}

public readonly record struct MapSettings(int ChipsetId, int ScrollType, bool HasParallax, string ParallaxName, bool ParallaxLoopX,
                                          bool ParallaxLoopY, bool ParallaxAutoX, int ParallaxSpeedX, bool ParallaxAutoY, int ParallaxSpeedY);

public sealed class Map
{
    public int Id { get; init; }
    public string Path { get; private set; } = "";
    public FileStamp Stamp { get; private set; } = FileStamp.None;
    public string? Under { get; private set; }
    private LcfFile _file = null!;
    private Encoding _encoding = Encoding.UTF8;
    public ChunkList Raw => _file.Top;
    public int ChipsetId { get; private set; } = 1;
    public int Width { get; private set; } = 20;
    public int Height { get; private set; } = 15;
    public int ScrollType { get; private set; }
    public bool HasParallax { get; private set; }
    public string ParallaxName { get; private set; } = "";
    public bool ParallaxLoopX { get; private set; }
    public bool ParallaxLoopY { get; private set; }
    public bool ParallaxAutoX { get; private set; }
    public bool ParallaxAutoY { get; private set; }
    public int ParallaxSpeedX { get; private set; }
    public int ParallaxSpeedY { get; private set; }
    private ushort[]? _lower, _upper;
    public ushort[] Lower
    {
        get => _lower ?? Interlocked.CompareExchange(ref _lower, Layer(Raw.Get(0x47), Width * Height, 0), null) ?? _lower!;
        private set => _lower = value;
    }
    public ushort[] Upper
    {
        get => _upper ?? Interlocked.CompareExchange(ref _upper, Layer(Raw.Get(0x48), Width * Height, TileId.Upper), null) ?? _upper!;
        private set => _upper = value;
    }
    public SortedDictionary<int, MapEvent> Events { get; } = [];
    public int SaveCount { get; private set; }
    public bool Dirty { get; private set; }
    private bool _settingsChanged;

    public bool LoopsVertically => (ScrollType & 1) != 0;
    public bool LoopsHorizontally => (ScrollType & 2) != 0;

    public static Map Load(string path, int id, Encoding encoding, bool is2003 = false)
    {
        var file = LcfFile.Read(ProjectFiles.Read(path, LcfPart.Map, encoding, is2003, out var stamp), "LcfMapUnit", System.IO.Path.GetFileName(path));
        var map = new Map { Id = id, Path = path, Stamp = stamp, _file = file, _encoding = encoding, _is2003 = is2003 };
        map.Read(encoding);
        return map;
    }

    public void Reencode(Encoding to, ICollection<string>? lost)
    {
        var from = _encoding;
        if (!Transcode.Same(from, to))
        {
            foreach (var ev in Events.Values) Reencode(ev, from, to, lost);
            if (!Transcode.Fits(ParallaxName, to)) lost?.Add(ParallaxName);
            _encoding = to;
            Dirty = _settingsChanged = true;
        }
        foreach (var ev in Events.Values) Touch(ev);
    }

    public static void Reencode(MapEvent ev, Encoding from, Encoding to, ICollection<string>? lost)
    {
        if (Transcode.Same(from, to)) return;
        if (!Transcode.Fits(ev.Name, to)) lost?.Add(ev.Name);
        foreach (var page in ev.Pages)
        {
            page.Commands = Transcode.Commands(page.Commands, from, to, lost);
            if (!Transcode.Fits(page.CharSet, to)) lost?.Add(page.CharSet);
            var route = page.Route(from);
            if (!route.Steps.Exists(step => step.Text.Length > 0)) continue;
            foreach (var step in route.Steps) Transcode.Step(step, to, lost);
            page.SetRoute(route, to);
        }
    }

    internal void SaveTo(string path, string under) => (Path, Under, Stamp) = (path, under, FileStamp.Of(path, under));

    public static Map FromBytes(byte[] lcf, string path, int id, Encoding encoding, bool is2003 = false)
    {
        var map = new Map { Id = id, Path = path, _file = LcfFile.Read(lcf, "LcfMapUnit", System.IO.Path.GetFileName(path)), _encoding = encoding, _is2003 = is2003 };
        map.Read(encoding);
        return map;
    }

    public string? Save(int keep, bool force = false)
    {
        byte[] bytes = FileBytes();
        var written = SafeWrite.Over(Path, Under, Under != null && BackAs(Under) ? File.ReadAllBytes(Under) : bytes, keep, force ? null : Stamp);
        Stamp = written.Stamp;
        MarkSaved();
        return written.Backup;
    }

    public static byte[] NewFile(int chipset, int width, int height, ushort lower = 0)
    {
        width = Math.Clamp(width, 1, Math.Max(1, FileLimits.MapSide));
        height = Math.Clamp(height, 1, Math.Max(1, FileLimits.MapSide));
        var top = new ChunkList();
        if (chipset != 1) top.SetInt(1, chipset);
        if (width != 20) top.SetInt(2, width);
        if (height != 15) top.SetInt(3, height);
        top.SetInt(0x0B, 0);
        var tiles = new ushort[width * height];
        Array.Fill(tiles, lower);
        top.Set(0x47, LcfIO.NumberBytes<ushort>(tiles));
        Array.Fill(tiles, (ushort)TileId.Upper);
        top.Set(0x48, LcfIO.NumberBytes<ushort>(tiles));
        top.Set(0x51, [0]);
        top.SetInt(0x5B, 1);
        return FileOf(top);
    }

    internal static byte[] FileOf(ChunkList top)
    {
        using var ms = new MemoryStream();
        LcfIO.WriteHeader(ms, "LcfMapUnit");
        LcfIO.WriteStruct(ms, top);
        return ms.ToArray();
    }

    private void Read(Encoding enc)
    {
        ChipsetId = Raw.Int(1, 1);
        Width = Raw.Int(2, 20);
        Height = Raw.Int(3, 15);
        if (Width < 1 || Height < 1 || (long)Width * Height > FileLimits.MapSquares)
            throw new InvalidDataException($"The map's size, {Width} x {Height}, is not one a map can have.");
        ScrollType = Raw.Int(0x0B);
        HasParallax = Raw.Flag(0x1F);
        ParallaxName = Raw.Str(0x20, enc);
        ParallaxLoopX = Raw.Flag(0x21);
        ParallaxLoopY = Raw.Flag(0x22);
        ParallaxAutoX = Raw.Flag(0x23);
        ParallaxSpeedX = Raw.Int(0x24);
        ParallaxAutoY = Raw.Flag(0x25);
        ParallaxSpeedY = Raw.Int(0x26);
        SaveCount = Raw.Int(0x5B);

        foreach (var (id, c) in LcfIO.ReadItems(Raw.Get(0x51))) Events[id] = ReadEvent(id, c, enc);
    }

    private static ushort[] Layer(ReadOnlyMemory<byte>? data, int cells, ushort blank)
    {
        var tiles = LcfIO.Numbers<ushort>(data);
        if (tiles.Length == cells) return tiles;
        var layer = new ushort[cells];
        Array.Fill(layer, blank);
        tiles.AsSpan(0, Math.Min(tiles.Length, cells)).CopyTo(layer);
        return layer;
    }

    public bool Holds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    public ushort LowerAt(int x, int y) => Lower[x + y * Width];
    public ushort UpperAt(int x, int y) => Upper[x + y * Width];

    public void SetLower(int x, int y, ushort tile)
    {
        if (Lower[x + y * Width] == tile) return;
        Lower[x + y * Width] = tile;
        Dirty = true;
    }

    public void SetUpper(int x, int y, ushort tile)
    {
        if (Upper[x + y * Width] == tile) return;
        Upper[x + y * Width] = tile;
        Dirty = true;
    }

    public void Touch(MapEvent ev)
    {
        ev.Changed = true;
        Dirty = true;
    }

    public void MoveEvent(MapEvent ev, int x, int y)
    {
        if (ev.X == x && ev.Y == y) return;
        (ev.X, ev.Y) = (x, y);
        Touch(ev);
    }

    private int FreeId()
    {
        int id = 1;
        while (Events.ContainsKey(id)) id++;
        return id;
    }

    public MapEvent AddEvent(int x, int y)
    {
        int id = FreeId();
        var ev = new MapEvent { Id = id, Name = MapEvent.DefaultName(id), X = x, Y = y };
        var page = EventPage.New();
        page.Number = 1;
        ev.Pages.Add(page);
        Events[id] = ev;
        Touch(ev);
        return ev;
    }

    private static MapEvent ReadEvent(int id, ChunkList c, Encoding enc)
    {
        var ev = new MapEvent { Id = id, Name = c.Str(1, enc), X = c.Int(2), Y = c.Int(3), Raw = c };
        foreach (var (number, p) in LcfIO.ReadItems(c.Get(5)))
        {
            var cond = LcfIO.ReadStruct(p.Get(2));
            ev.Pages.Add(new EventPage
            {
                Number = number,
                Condition = new PageCondition(cond.Int(1), cond.Int(2, 1), cond.Int(3, 1), cond.Int(4, 1), cond.Int(5),
                                              cond.Int(6, 1), cond.Int(7, 1), cond.Int(8), cond.Int(9), cond.Int(10, 1)),
                CharSet = p.Str(0x15, enc),
                CharIndex = p.Int(0x16),
                Direction = p.Int(0x17, 2),
                Pattern = p.Int(0x18, 1),
                Translucent = p.Flag(0x19),
                MoveType = p.Int(0x1F, 1),
                MoveFrequency = p.Int(0x20, 3),
                Trigger = p.Int(0x21),
                Layer = p.Int(0x22),
                NoOverlap = p.Flag(0x23),
                AnimationType = p.Int(0x24),
                MoveSpeed = p.Int(0x25, 3),
                Commands = EventCommand.ReadList(p.Get(0x34)),
                Raw = p,
            });
        }
        return ev;
    }

    public byte[] EventBytes(MapEvent ev)
    {
        var copy = ev.Clone();
        Commit(copy);
        return LcfIO.ArrayBytes(new SortedDictionary<int, ChunkList> { [Math.Max(1, ev.Id)] = copy.Raw });
    }

    public MapEvent? AddFromBytes(byte[] data, int x, int y) => EventOf(data, _encoding) is { } ev ? AddCopy(ev, x, y, rename: false) : null;

    public static MapEvent? EventOf(byte[] data, Encoding encoding)
    {
        foreach (var (id, c) in LcfIO.ReadArray(data)) return ReadEvent(id, c, encoding);
        return null;
    }

    public MapEvent AddCopy(MapEvent source, int x, int y, bool rename)
    {
        var ev = source.Clone(FreeId());
        if (rename) ev.Name = source.NameFor(ev.Id);
        (ev.X, ev.Y) = (x, y);
        Events[ev.Id] = ev;
        Touch(ev);
        return ev;
    }

    public void RemoveEvent(int id)
    {
        if (Events.Remove(id)) Dirty = true;
    }

    internal void Put(MapEvent ev)
    {
        Events[ev.Id] = ev;
        Dirty = true;
    }

    public void Restore(int id, MapEvent? state)
    {
        if (state == null) Events.Remove(id);
        else
        {
            var ev = state.Clone();
            ev.Changed = true;
            Events[id] = ev;
        }
        Dirty = true;
    }

    public EventPage AddPage(MapEvent ev, EventPage? after, bool copy) => AddPage(ev, after, copy && after != null ? after.Clone() : EventPage.New());

    public EventPage AddPage(MapEvent ev, EventPage? after, EventPage page)
    {
        ev.Pages.Insert(after == null ? ev.Pages.Count : ev.Pages.IndexOf(after) + 1, page);
        Renumber(ev);
        return page;
    }

    public void RemovePage(MapEvent ev, EventPage page)
    {
        if (ev.Pages.Count <= 1 || !ev.Pages.Remove(page)) return;
        Renumber(ev);
    }

    private void Renumber(MapEvent ev)
    {
        for (int i = 0; i < ev.Pages.Count; i++) ev.Pages[i].Number = i + 1;
        Touch(ev);
    }

    public MapSettings Settings => new(ChipsetId, ScrollType, HasParallax, ParallaxName, ParallaxLoopX, ParallaxLoopY,
                                       ParallaxAutoX, ParallaxSpeedX, ParallaxAutoY, ParallaxSpeedY);

    public void Set(MapSettings to)
    {
        if (to == Settings) return;
        (ChipsetId, ScrollType, HasParallax, ParallaxName, ParallaxLoopX, ParallaxLoopY) =
            (to.ChipsetId, to.ScrollType, to.HasParallax, to.ParallaxName, to.ParallaxLoopX, to.ParallaxLoopY);
        (ParallaxAutoX, ParallaxSpeedX, ParallaxAutoY, ParallaxSpeedY) = (to.ParallaxAutoX, to.ParallaxSpeedX, to.ParallaxAutoY, to.ParallaxSpeedY);
        Dirty = _settingsChanged = true;
    }

    public void Resize(int width, int height, ushort lowerFill)
    {
        width = Math.Clamp(width, 1, Math.Max(1, FileLimits.MapSide));
        height = Math.Clamp(height, 1, Math.Max(1, FileLimits.MapSide));
        if (width == Width && height == Height) return;
        ushort[] lower = new ushort[width * height], upper = new ushort[width * height];
        Array.Fill(lower, lowerFill);
        Array.Fill(upper, (ushort)TileId.Upper);
        for (int y = 0; y < Math.Min(height, Height); y++)
        {
            int span = Math.Min(width, Width);
            Lower.AsSpan(y * Width, span).CopyTo(lower.AsSpan(y * width));
            Upper.AsSpan(y * Width, span).CopyTo(upper.AsSpan(y * width));
        }
        (Lower, Upper, Width, Height) = (lower, upper, width, height);
        Dirty = _settingsChanged = true;
    }

    public void SetLayers(int width, int height, ushort[] lower, ushort[] upper)
    {
        (Width, Height, Lower, Upper) = (width, height, lower, upper);
        Dirty = _settingsChanged = true;
    }

    public DungeonSettings Dungeon => Lcf.Dungeon.Read(Raw, out _);

    public (int Id, ReadOnlyMemory<byte>? Data)[] DungeonFields() => [.. Lcf.Dungeon.Fields.Select(id => (id, Raw.Get(id)))];

    public void SetDungeonFields((int Id, ReadOnlyMemory<byte>? Data)[] fields)
    {
        foreach (var (id, data) in fields)
        {
            if (data is not { } bytes) Raw.Drop(id);
            else Raw.Set(id, bytes);
        }
        Dirty = true;
    }

    internal void SetRaw(int[] except, ChunkList from)
    {
        Raw.RemoveAll(chunk => Array.IndexOf(except, chunk.Id) < 0);
        foreach (var chunk in from.Except(except)) Raw.Set(chunk.Id, chunk.Data);
        Dirty = true;
    }

    public void SetDungeon(DungeonSettings settings)
    {
        Lcf.Dungeon.Write(Raw, settings);
        Dirty = true;
    }

    public bool Shift(int dx, int dy)
    {
        static int Wrap(int value, int side) => (value % side + side) % side;
        int right = Wrap(dx, Width), down = Wrap(dy, Height);
        bool changed = false;
        if (right != 0 || down != 0)
        {
            ushort[] lower = new ushort[Lower.Length], upper = new ushort[Upper.Length];
            for (int y = 0; y < Height; y++)
            {
                int row = (y + down) % Height * Width;
                for (int x = 0; x < Width; x++)
                {
                    int to = row + (x + right) % Width;
                    lower[to] = Lower[x + y * Width];
                    upper[to] = Upper[x + y * Width];
                }
            }
            changed = !lower.AsSpan().SequenceEqual(Lower) || !upper.AsSpan().SequenceEqual(Upper);
            if (changed) (Lower, Upper, Dirty) = (lower, upper, true);
        }
        foreach (var ev in Events.Values)
        {
            int x = Wrap(ev.X + dx, Width), y = Wrap(ev.Y + dy, Height);
            if ((x, y) == (ev.X, ev.Y)) continue;
            MoveEvent(ev, x, y);
            changed = true;
        }
        return changed;
    }

    private static void Put(ChunkList raw, int id, int value, int fallback)
    {
        if (raw.Has(id) || value != fallback) raw.SetInt(id, value);
    }

    private void Put(ChunkList raw, int id, string value)
    {
        if (raw.Has(id) || value.Length > 0) raw.Set(id, _encoding.GetBytes(value));
    }

    private ChunkList PageFields(EventPage page)
    {
        var raw = page.Raw;
        var cond = LcfIO.ReadStruct(raw.Get(2));
        var c = page.Condition;
        Put(cond, 1, c.Flags, 0);
        Put(cond, 2, c.SwitchA, 1);
        Put(cond, 3, c.SwitchB, 1);
        Put(cond, 4, c.Variable, 1);
        Put(cond, 5, c.Value, 0);
        Put(cond, 6, c.Item, 1);
        Put(cond, 7, c.Actor, 1);
        Put(cond, 8, c.Timer, 0);
        Put(cond, 9, c.Timer2, 0);
        Put(cond, 10, c.Operator, 1);
        raw.Set(2, LcfIO.StructBytes(cond));
        Put(raw, 0x15, page.CharSet);
        Put(raw, 0x16, page.CharIndex, 0);
        Put(raw, 0x17, page.Direction, 2);
        Put(raw, 0x18, page.Pattern, 1);
        Put(raw, 0x19, page.Translucent ? 1 : 0, 0);
        Put(raw, 0x1F, page.MoveType, 1);
        Put(raw, 0x20, page.MoveFrequency, 3);
        Put(raw, 0x21, page.Trigger, 0);
        Put(raw, 0x22, page.Layer, 0);
        Put(raw, 0x23, page.NoOverlap ? 1 : 0, 0);
        Put(raw, 0x24, page.AnimationType, 0);
        Put(raw, 0x25, page.MoveSpeed, 3);
        if (!raw.Has(EventPage.RouteField)) raw.Set(EventPage.RouteField, [0x0C, 0x00, 0x00]);
        var commands = page.Commands;
        if (commands.Length == 0 || commands[^1].Code != Cmd.EmptyLine || commands[^1].Indent != 0)
            page.Commands = commands = [.. commands, new EventCommand(Cmd.EmptyLine, 0, [], [])];
        byte[] list = EventCommand.WriteList(commands);
        raw.SetInt(0x33, list.Length);
        raw.Set(0x34, list);
        return raw;
    }

    private void Commit(MapEvent ev)
    {
        ev.Raw.Set(1, _encoding.GetBytes(ev.Name));
        Put(ev.Raw, 2, ev.X, 0);
        Put(ev.Raw, 3, ev.Y, 0);
        var pages = new SortedDictionary<int, ChunkList>();
        for (int i = 0; i < ev.Pages.Count; i++)
        {
            ev.Pages[i].Number = i + 1;
            pages[i + 1] = PageFields(ev.Pages[i]);
        }
        ev.Raw.Set(5, LcfIO.ArrayBytes(pages));
        ev.Changed = false;
    }

    public byte[] ToBytes()
    {
        if (Dirty)
        {
            if (_settingsChanged)
            {
                Put(Raw, 1, ChipsetId, 1);
                Put(Raw, 2, Width, 20);
                Put(Raw, 3, Height, 15);
                Put(Raw, 0x0B, ScrollType, 0);
                Put(Raw, 0x1F, HasParallax ? 1 : 0, 0);
                Put(Raw, 0x20, ParallaxName);
                Put(Raw, 0x21, ParallaxLoopX ? 1 : 0, 0);
                Put(Raw, 0x22, ParallaxLoopY ? 1 : 0, 0);
                Put(Raw, 0x23, ParallaxAutoX ? 1 : 0, 0);
                Put(Raw, 0x24, ParallaxSpeedX, 0);
                Put(Raw, 0x25, ParallaxAutoY ? 1 : 0, 0);
                Put(Raw, 0x26, ParallaxSpeedY, 0);
                _settingsChanged = false;
            }
            Raw.Set(0x47, LcfIO.NumberBytes<ushort>(Lower));
            Raw.Set(0x48, LcfIO.NumberBytes<ushort>(Upper));
            var events = new SortedDictionary<int, ChunkList>();
            foreach (var (id, ev) in Events)
            {
                if (ev.Changed) Commit(ev);
                events[id] = ev.Raw;
            }
            Raw.Set(0x51, LcfIO.ArrayBytes(events));
            if (!_counted)
            {
                SaveCount++;
                Raw.SetInt(0x5B, SaveCount);
                _counted = true;
            }
        }
        return _file.ToBytes();
    }

    private bool _is2003;

    public byte[] FileBytes() => ProjectFiles.ForFile(Path, ToBytes(), LcfPart.Map, _encoding, _is2003);

    private bool BackAs(string under) =>
        File.Exists(under) && LcfFile.Read(ProjectFiles.Read(under, LcfPart.Map, _encoding, _is2003), "LcfMapUnit", System.IO.Path.GetFileName(under)).Top.Except([0x5B]).Same(Raw.Except([0x5B]));

    private bool _counted;

    public void MarkSaved()
    {
        Dirty = false;
        _counted = false;
    }

    public void MarkUnchanged() => Dirty = false;
}
