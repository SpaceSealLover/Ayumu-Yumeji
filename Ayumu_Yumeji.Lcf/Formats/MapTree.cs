using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed class MapInfo
{
    public int Id { get; init; }
    public string Name { get; internal set; } = "";
    public int Parent { get; internal set; }
    public int Type { get; init; }
    public int MusicType { get; internal set; }
    public string Music { get; internal set; } = "";
    public int MusicVolume { get; internal set; } = 100;
    public int MusicTempo { get; internal set; } = 100;
    public int MusicBalance { get; internal set; } = 50;
    public int Teleport { get; internal set; }
    public int Escape { get; internal set; }
    public int Save { get; internal set; }
    public int BackgroundType { get; internal set; }
    public string Background { get; internal set; } = "";
    public IReadOnlyList<int> Encounters { get; internal set; } = [];
    public int EncounterSteps { get; internal set; }
    public (int Left, int Top, int Right, int Bottom) Area { get; internal set; }
    public List<int> Children { get; } = [];
    public ChunkList Raw { get; init; } = [];

    public bool IsMap => Type == 1;
    public bool IsArea => Type == 2;
}

public sealed class MapTree
{
    public string Path { get; private set; } = "";
    public FileStamp Stamp { get; private set; } = FileStamp.None;
    public string? Under { get; private set; }
    internal Func<int, bool>? Taken { get; set; }

    internal void SaveTo(string path, string under) => (Path, Under, Stamp) = (path, under, FileStamp.Of(path, under));
    internal string ReadPath => FileStamp.ReadFrom(Path, Under);
    public bool ReadOnly { get; internal set; }
    private Encoding _encoding = Encoding.UTF8;
    private bool _is2003;
    public SortedDictionary<int, MapInfo> Maps { get; } = [];
    private readonly List<int> _order = [];
    public IReadOnlyList<int> Order => _order;
    private int _active;
    private ChunkList _start = [];
    private byte[] _tail = [];
    public bool Dirty { get; private set; }

    public int StartMap => _start.Int(1);
    public int StartX => _start.Int(2);
    public int StartY => _start.Int(3);

    public static readonly string[] VehicleNames = ["Boat", "Ship", "Airship"];

    public (int Map, int X, int Y) StartOf(int who)
    {
        int place = StartField(who);
        return (_start.Int(place), _start.Int(place + 1), _start.Int(place + 2));
    }

    private static int StartField(int who) => 1 + 10 * Math.Clamp(who, 0, 3);

    public string Name(int id) => Maps.TryGetValue(id, out var info) ? info.Name : "";

    public static MapTree Load(string path, Encoding encoding, bool is2003 = false)
    {
        byte[] data = ProjectFiles.Read(path, LcfPart.Tree, encoding, is2003, out var stamp);
        int pos = 0;
        string header = LcfIO.ReadHeader(data, ref pos);
        if (header != "LcfMapTree") throw new InvalidDataException($"{System.IO.Path.GetFileName(path)} is not a map tree file.");

        var tree = new MapTree { Path = path, Stamp = stamp, _encoding = encoding, _is2003 = is2003 };
        ReadOnlySpan<byte> span = data;
        foreach (var (id, c) in LcfIO.ReadArray(data, ref pos))
        {
            var info = new MapInfo { Id = id, Type = c.Int(4), Raw = c };
            tree.Read(info);
            tree.Maps[id] = info;
        }
        if (pos < span.Length)
        {
            int count = Ber.Read(span, ref pos);
            for (int i = 0; i < count && pos < span.Length; i++) tree._order.Add(Ber.Read(span, ref pos));
        }
        if (pos < span.Length)
        {
            tree._active = Ber.Read(span, ref pos);
            tree._start = LcfIO.ReadStruct(data, ref pos);
        }
        tree._tail = span[Math.Min(pos, span.Length)..].ToArray();
        tree.Link();
        return tree;
    }

    internal void Reencode(Encoding to, ICollection<string> lost)
    {
        foreach (var info in Maps.Values)
        {
            var moved = Transcode.TreeFields(info.Raw, _encoding, to, lost);
            if (moved.Get(1) is { } name) moved.Set(1, Transcode.Text(name, _encoding, to, lost));
            info.Raw.Clear();
            info.Raw.AddRange(moved);
            Read(info, to);
        }
        _encoding = to;
    }

    public static MapTree Empty(string path, Encoding encoding, string title)
    {
        var tree = new MapTree { Path = path, _encoding = encoding, Dirty = true };
        var root = new ChunkList();
        root.Set(1, encoding.GetBytes(title));
        root.SetInt(4, 0);
        root.SetInt(7, 1);
        Defaults(root);
        var info = new MapInfo { Id = 0, Type = 0, Raw = root };
        tree.Read(info);
        tree.Maps[0] = info;
        tree._order.Add(0);
        return tree;
    }

    public static MapInfo Info(ChunkList fields, Encoding encoding)
    {
        var info = new MapInfo { Type = fields.Int(4), Raw = fields };
        Read(info, encoding);
        return info;
    }

    private void Read(MapInfo info) => Read(info, _encoding);

    private static void Read(MapInfo info, Encoding encoding)
    {
        var c = info.Raw;
        info.Name = c.Str(1, encoding);
        info.Parent = c.Int(2);
        info.MusicType = c.Int(0x0B);
        var music = LcfIO.ReadStruct(c.Get(0x0C));
        info.Music = music.Str(1, encoding);
        (info.MusicVolume, info.MusicTempo, info.MusicBalance) = (music.Int(3, 100), music.Int(4, 100), music.Int(5, 50));
        info.Teleport = c.Int(0x1F);
        info.Escape = c.Int(0x20);
        info.Save = c.Int(0x21);
        info.BackgroundType = c.Int(0x15);
        info.Background = c.Str(0x16, encoding);
        info.Encounters = c.Get(0x29) is { Length: > 1 } met ? [.. LcfIO.ReadArray(met).Values.Select(e => e.Int(1))] : [];
        info.EncounterSteps = c.Int(0x2C, DefaultSteps);
        info.Area = LcfIO.Numbers<int>(c.Get(0x33)) is [int left, int top, int right, int bottom] ? (left, top, right, bottom) : default;
    }

    public const int DefaultSteps = 25;

    private void Link()
    {
        foreach (var info in Maps.Values) info.Children.Clear();
        var rank = new Dictionary<int, int>();
        for (int i = 0; i < _order.Count; i++) rank.TryAdd(_order[i], i);
        foreach (var info in Maps.Values.OrderBy(m => rank.GetValueOrDefault(m.Id, int.MaxValue)).ThenBy(m => m.Id))
            if (info.Id != 0 && Maps.TryGetValue(info.Parent, out var parent) && parent != info)
                parent.Children.Add(info.Id);
    }

    private static void Defaults(ChunkList c)
    {
        c.SetInt(0x0B, 0);
        var music = new ChunkList();
        music.Set(1, Encoding.ASCII.GetBytes("(OFF)"));
        c.Set(0x0C, LcfIO.StructBytes(music));
        c.SetInt(0x15, 0);
        c.SetInt(0x1F, 0);
        c.SetInt(0x20, 0);
        c.SetInt(0x21, 0);
        c.Set(0x29, [0]);
        c.Set(0x33, new byte[16]);
    }

    private int Depth(int id)
    {
        int depth = 0;
        for (int guard = 0; guard < 256 && id != 0 && Maps.TryGetValue(id, out var info); guard++)
        {
            id = info.Parent;
            depth++;
        }
        return depth;
    }

    public List<int> Subtree(int id)
    {
        var all = new List<int>();
        void Walk(int node)
        {
            all.Add(node);
            if (Maps.TryGetValue(node, out var info))
                foreach (int child in info.Children) Walk(child);
        }
        Walk(id);
        return all;
    }

    public int FreeId()
    {
        int id = 1;
        while (Maps.ContainsKey(id) || Taken?.Invoke(id) == true) id++;
        return id;
    }

    public MapInfo Add(int parent, string name, ChunkList? fields = null)
    {
        if (!Maps.ContainsKey(parent)) parent = 0;
        var c = fields == null ? new ChunkList() : new ChunkList(fields);
        if (fields == null) Defaults(c);
        return AddNode(parent, name, 1, c);
    }

    public MapInfo? AddArea(int map, string name, int left, int top, int right, int bottom)
    {
        if (!Maps.TryGetValue(map, out var on) || !on.IsMap) return null;
        var c = new ChunkList();
        Defaults(c);
        c.Set(0x33, LcfIO.NumberBytes<int>([left, top, right, bottom]));
        return AddNode(map, name, 2, c);
    }

    internal MapInfo Put(int id, int parent, ChunkList c) => AddNode(parent, c.Str(1, _encoding), c.Int(4), c, id);

    internal void Replace(int id, ChunkList c)
    {
        var info = Maps[id];
        var moving = Subtree(id);
        int parent = Maps.ContainsKey(c.Int(2)) && !moving.Contains(c.Int(2)) ? c.Int(2) : 0;
        bool moved = parent != info.Parent;
        if (parent != 0) c.SetInt(2, parent);
        else c.Drop(2);
        info.Raw.Clear();
        info.Raw.AddRange(c);
        Read(info);
        if (moved)
        {
            _order.RemoveAll(moving.Contains);
            Link();
            int after = _order.IndexOf(Subtree(parent).Where(node => !moving.Contains(node)).Last());
            _order.InsertRange(after < 0 ? _order.Count : after + 1, moving);
        }
        Link();
        foreach (int node in moving) Maps[node].Raw.SetInt(3, Depth(node));
        Dirty = true;
    }

    private MapInfo AddNode(int parent, string name, int type, ChunkList c, int id = 0)
    {
        if (id == 0) id = FreeId();
        c.Set(1, _encoding.GetBytes(name));
        if (parent != 0) c.SetInt(2, parent);
        else c.Drop(2);
        c.SetInt(3, Depth(parent) + 1);
        c.SetInt(4, type);
        var info = new MapInfo { Id = id, Type = type, Raw = c };
        Read(info);
        Maps[id] = info;
        int after = _order.IndexOf(Subtree(parent)[^1]);
        _order.Insert(after < 0 ? _order.Count : after + 1, id);
        Link();
        Dirty = true;
        return info;
    }

    public List<int> Remove(int id)
    {
        if (id == 0 || !Maps.ContainsKey(id)) return [];
        var gone = Subtree(id);
        int parent = Maps[id].Parent;
        foreach (int node in gone) Maps.Remove(node);
        _order.RemoveAll(gone.Contains);
        if (gone.Contains(_active)) _active = parent;
        Link();
        Dirty = true;
        return gone;
    }

    public void Rename(int id, string name)
    {
        if (!Maps.TryGetValue(id, out var info) || info.Name == name) return;
        info.Raw.Set(1, _encoding.GetBytes(name));
        info.Name = name;
        Dirty = true;
    }

    public void SetMusic(int id, int type, string file)
    {
        if (!Maps.TryGetValue(id, out var info) || (info.MusicType == type && info.Music == file)) return;
        info.Raw.SetInt(0x0B, type);
        var music = LcfIO.ReadStruct(info.Raw.Get(0x0C));
        music.Set(1, _encoding.GetBytes(file.Length == 0 ? "(OFF)" : file));
        info.Raw.Set(0x0C, LcfIO.StructBytes(music));
        Read(info);
        Dirty = true;
    }

    public void SetAccess(int id, int teleport, int escape, int save)
    {
        if (!Maps.TryGetValue(id, out var info) || (info.Teleport, info.Escape, info.Save) == (teleport, escape, save)) return;
        info.Raw.SetInt(0x1F, teleport);
        info.Raw.SetInt(0x20, escape);
        info.Raw.SetInt(0x21, save);
        Read(info);
        Dirty = true;
    }

    public void SetBackground(int id, int type, string file)
    {
        if (!Maps.TryGetValue(id, out var info) || (info.BackgroundType == type && info.Background == file)) return;
        info.Raw.SetInt(0x15, type);
        if (file.Length > 0) info.Raw.Set(0x16, _encoding.GetBytes(file));
        else info.Raw.Drop(0x16);
        Read(info);
        Dirty = true;
    }

    public void SetEncounters(int id, IReadOnlyList<int> troops)
    {
        if (!Maps.TryGetValue(id, out var info) || info.Encounters.SequenceEqual(troops)) return;
        var met = new SortedDictionary<int, ChunkList>();
        for (int i = 0; i < troops.Count; i++)
        {
            var one = new ChunkList();
            one.SetInt(1, troops[i]);
            met[i + 1] = one;
        }
        info.Raw.Set(0x29, LcfIO.ArrayBytes(met));
        Read(info);
        Dirty = true;
    }

    public void SetEncounterSteps(int id, int steps)
    {
        if (!Maps.TryGetValue(id, out var info) || info.EncounterSteps == steps) return;
        if (steps == DefaultSteps) info.Raw.Drop(0x2C);
        else info.Raw.SetInt(0x2C, steps);
        Read(info);
        Dirty = true;
    }

    public void SetArea(int id, int left, int top, int right, int bottom)
    {
        if (!Maps.TryGetValue(id, out var info) || !info.IsArea || info.Area == (left, top, right, bottom)) return;
        info.Raw.Set(0x33, LcfIO.NumberBytes<int>([left, top, right, bottom]));
        Read(info);
        Dirty = true;
    }

    public bool Shift(int id, int by)
    {
        if (!Maps.TryGetValue(id, out var info) || !Maps.TryGetValue(info.Parent, out var parent)) return false;
        int at = parent.Children.IndexOf(id), to = at + by;
        if (at < 0 || to < 0 || to >= parent.Children.Count) return false;
        var first = Subtree(parent.Children[Math.Min(at, to)]);
        var second = Subtree(parent.Children[Math.Max(at, to)]);
        int start = _order.IndexOf(first[0]);
        if (start < 0 || _order.IndexOf(second[0]) != start + first.Count) return false;
        _order.RemoveRange(start, first.Count + second.Count);
        _order.InsertRange(start, [.. second, .. first]);
        Link();
        Dirty = true;
        return true;
    }

    public void SetStart(int map, int x, int y) => SetStartOf(0, map, x, y);

    public void SetStartOf(int who, int map, int x, int y)
    {
        if (StartOf(who) == (map, x, y)) return;
        int place = StartField(who);
        _start.SetInt(place, map);
        _start.SetInt(place + 1, x);
        _start.SetInt(place + 2, y);
        Dirty = true;
    }

    public void ShiftStarts(int map, int dx, int dy, int width, int height)
    {
        foreach (int place in (ReadOnlySpan<int>)[0x01, 0x0B, 0x15, 0x1F])
        {
            int x = _start.Int(place + 1), y = _start.Int(place + 2);
            if (_start.Int(place) != map || x < 0 || y < 0 || x >= width || y >= height) continue;
            int toX = ((x + dx) % width + width) % width, toY = ((y + dy) % height + height) % height;
            if ((toX, toY) == (x, y)) continue;
            _start.SetInt(place + 1, toX);
            _start.SetInt(place + 2, toY);
            Dirty = true;
        }
    }

    public byte[] ToBytes()
    {
        using var ms = new MemoryStream();
        LcfIO.WriteHeader(ms, "LcfMapTree");
        var nodes = new SortedDictionary<int, ChunkList>();
        foreach (var (id, info) in Maps) nodes[id] = info.Raw;
        ms.Write(LcfIO.ArrayBytes(nodes));
        Ber.Write(ms, _order.Count);
        foreach (int id in _order) Ber.Write(ms, id);
        Ber.Write(ms, _active);
        LcfIO.WriteStruct(ms, _start);
        ms.Write(_tail);
        return ms.ToArray();
    }

    public string? Save(int keep, bool force = false)
    {
        if (ReadOnly) throw new ReadOnlyGameException();
        var written = SafeWrite.Over(Path, Under, ProjectFiles.ForFile(Path, ToBytes(), LcfPart.Tree, _encoding, _is2003), keep, force ? null : Stamp);
        (Stamp, Dirty) = (written.Stamp, false);
        return written.Backup;
    }

    public sealed class Snapshot
    {
        internal readonly (MapInfo Info, ChunkList Raw)[] Nodes;
        internal readonly int[] Order;
        internal readonly int Active;
        internal readonly ChunkList Start;
        internal readonly bool Dirty;

        internal Snapshot(MapTree tree)
        {
            Nodes = [.. tree.Maps.Values.Select(info => (info, new ChunkList(info.Raw)))];
            Order = [.. tree._order];
            (Active, Start, Dirty) = (tree._active, new ChunkList(tree._start), tree.Dirty);
        }
    }

    public Snapshot Take() => new(this);

    internal void MarkChanged() => Dirty = true;

    public void Restore(Snapshot snapshot)
    {
        Maps.Clear();
        foreach (var (info, raw) in snapshot.Nodes)
        {
            info.Raw.Clear();
            info.Raw.AddRange(raw);
            Read(info);
            Maps[info.Id] = info;
        }
        _order.Clear();
        _order.AddRange(snapshot.Order);
        (_active, _start, Dirty) = (snapshot.Active, new ChunkList(snapshot.Start), snapshot.Dirty);
        Link();
    }
}
