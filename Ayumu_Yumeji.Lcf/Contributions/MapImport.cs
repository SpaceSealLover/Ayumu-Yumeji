namespace Ayumu_Yumeji.Lcf;

public sealed class MapImport
{
    public sealed record Node(int From, int To, string Name, int FromParent, bool IsArea);

    public IReadOnlyList<Node> Nodes => _nodes;
    public IReadOnlyList<(string Folder, string Path)> Files => _files;
    public IReadOnlyList<string> Warnings => _warnings;
    public string? Blocked { get; private set; }

    private readonly Game _game, _other;
    private readonly int _under;
    private readonly List<Node> _nodes = [];
    private readonly List<(string Folder, string Path)> _files = [];
    private readonly List<string> _warnings = [];
    private readonly Dictionary<int, byte[]> _maps = [];
    private readonly Dictionary<int, ChunkList> _fields = [];

    private MapImport(Game game, Game other, int under) => (_game, _other, _under) = (game, other, under);

    public static MapImport Plan(Game game, Game other, int root, int under = 0)
    {
        var plan = new MapImport(game, other, under);
        plan.Pick(root);
        if (plan.Blocked == null) plan.Read();
        if (plan.Blocked == null) plan.Check();
        return plan;
    }

    private string Theirs(int map) => $"{map:0000} {_other.Tree.Name(map)}".TrimEnd();

    private void Pick(int root)
    {
        var tree = _other.Tree;
        var taken = new HashSet<int>(_game.Tree.Maps.Keys);
        int next = 1;
        foreach (int id in tree.Subtree(root))
        {
            if (!tree.Maps.TryGetValue(id, out var info)) continue;
            bool comes = info.IsMap ? _other.MapFiles.ContainsKey(id) : info.IsArea && _nodes.Exists(n => n.From == info.Parent && !n.IsArea);
            if (!comes) continue;
            while (!taken.Add(next) || _game.FileOf($"Map{next:0000}.{(_game.IsEasyRpg ? "emu" : "lmu")}") != null) next++;
            int parent = id == root ? -1 : Above(info.Parent);
            _nodes.Add(new Node(id, next, info.Name, parent, info.IsArea));
        }
        if (_nodes.Count == 0) Blocked = $"Map {Theirs(root)} of the other copy has no file to import.";
    }

    private int Above(int id)
    {
        for (int guard = 0; guard < 256 && id != 0; guard++)
        {
            if (_nodes.Exists(n => n.From == id)) return id;
            if (!_other.Tree.Maps.TryGetValue(id, out var info)) break;
            id = info.Parent;
        }
        return -1;
    }

    private void Read()
    {
        var lost = new List<string>();
        var (from, to) = (_other.Encoding, _game.Encoding);
        foreach (var node in _nodes)
        {
            var fields = new ChunkList(_other.Tree.Maps[node.From].Raw);
            if (fields.Get(0x0C) is { } music)
            {
                var named = LcfIO.ReadStruct(music);
                if (named.Get(1) is { } name) named.Set(1, Transcode.Text(name, from, to, lost));
                fields.Set(0x0C, LcfIO.StructBytes(named));
            }
            if (fields.Get(0x16) is { } backdrop) fields.Set(0x16, Transcode.Text(backdrop, from, to, lost));
            if (!Transcode.Fits(node.Name, to)) lost.Add(node.Name);
            _fields[node.From] = fields;
            if (node.IsArea) continue;
            try
            {
                var map = _other.LoadMap(node.From);
                map.Reencode(to, lost);
                _maps[node.From] = map.ToBytes();
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException)
            {
                Blocked = $"Map {Theirs(node.From)} of the other copy could not be read: {ex.Message}";
                return;
            }
        }
        if (lost.Count > 0)
            _warnings.Add($"Some text has characters this game's code page ({to.CodePage}) can't store; they become question marks. " +
                          $"For example: {string.Join(", ", lost.Distinct().Take(3).Select(text => $"\"{text}\""))}.");
    }

    private void Check()
    {
        var brought = _nodes.Where(n => !n.IsArea).Select(n => n.From).ToHashSet();
        var behind = new SortedSet<(int From, int To)>();
        var chipsets = new SortedSet<int>();
        var uses = new List<ResourceUse>();
        var (switches, variables, items, commons) = (new SortedSet<int>(), new SortedSet<int>(), new SortedSet<int>(), new SortedSet<int>());
        foreach (var (id, bytes) in _maps)
        {
            var map = Map.FromBytes(bytes, "", id, _game.Encoding, _game.Database.Is2003);
            chipsets.Add(map.ChipsetId);
            uses.AddRange(ResourceUses.InMap(map, _game.Encoding));
            foreach (var page in map.Events.Values.SelectMany(ev => ev.Pages))
            {
                var c = page.Condition;
                if ((c.Flags & PageCondition.UsesSwitchA) != 0) switches.Add(c.SwitchA);
                if ((c.Flags & PageCondition.UsesSwitchB) != 0) switches.Add(c.SwitchB);
                if ((c.Flags & PageCondition.UsesVariable) != 0) variables.Add(c.Variable);
                if ((c.Flags & PageCondition.UsesItem) != 0) items.Add(c.Item);
                foreach (var command in page.Commands)
                {
                    if (Target(command) is int at && command.Arg(at) is int to && to > 0 && !brought.Contains(to)) behind.Add((id, to));
                    switch (command.Code)
                    {
                        case Cmd.Switch when command.Arg(0) == 0: switches.Add(command.Arg(1)); break;
                        case Cmd.Variable when command.Arg(0) == 0: variables.Add(command.Arg(1)); break;
                        case Cmd.Branch when command.Arg(0) == 0: switches.Add(command.Arg(1)); break;
                        case Cmd.Branch when command.Arg(0) == 1: variables.Add(command.Arg(1)); break;
                        case Cmd.Branch when command.Arg(0) == 4: items.Add(command.Arg(1)); break;
                        case Cmd.Item when command.Arg(1) == 0: items.Add(command.Arg(2)); break;
                        case Cmd.CallEvent when command.Arg(0) == 0: commons.Add(command.Arg(1)); break;
                    }
                }
            }
        }
        foreach (var (from, to) in behind)
            _warnings.Add($"Map {Theirs(from)} teleports to map {Theirs(to)}, which isn't imported. " +
                          (_game.Tree.Maps.TryGetValue(to, out var here) ? $"In this game, map {to:0000} is {here.Name}." : $"This game has no map {to:0000}."));
        foreach (int id in chipsets)
        {
            var theirs = _other.Database.Chipsets.GetValueOrDefault(id);
            if (!_game.Database.Chipsets.TryGetValue(id, out var mine)) _warnings.Add($"Tileset {id:0000} {theirs?.Name} isn't in this game's database.");
            else if (theirs != null && (mine.File != theirs.File || mine.Name != theirs.Name))
                _warnings.Add($"Tileset {id:0000} is {theirs.Name} (ChipSet\\{theirs.File}) in the other copy and {mine.Name} (ChipSet\\{mine.File}) here.");
        }
        foreach (var node in _nodes)
            if (_other.Tree.Maps[node.From] is { } info)
            {
                if (info.MusicType == 2 && !ResourceUses.IsNone(info.Music)) uses.Add(new ResourceUse("Music", info.Music, null));
                if (info.BackgroundType == 2 && info.Background.Length > 0) uses.Add(new ResourceUse("Backdrop", info.Background, null));
            }
        Needs(uses);
        var (db, theirDb) = (_game.Database, _other.Database);
        Named("Switch", switches, db.SwitchName, theirDb.SwitchName);
        Named("Variable", variables, db.VariableName, theirDb.VariableName);
        Named("Item", items, db.ItemName, theirDb.ItemName);
        Named("Common event", commons, db.CommonEventName, theirDb.CommonEventName);
    }

    private static int? Target(EventCommand command) => command.Code switch
    {
        Cmd.Teleport or Cmd.EscapeTarget => 0,
        Cmd.TeleportTargets => 1,
        Cmd.SetVehicleLocation when command.Arg(1) == 0 => 2,
        _ => null,
    };

    private void Named(string kind, SortedSet<int> ids, Func<int, string> mine, Func<int, string> theirs)
    {
        foreach (int id in ids.Where(id => mine(id) != theirs(id)))
            _warnings.Add($"{kind} {id:0000} is named \"{mine(id)}\" here and \"{theirs(id)}\" in the other copy.");
    }

    private void Needs(List<ResourceUse> uses)
    {
        foreach (var (folder, name) in uses.Select(use => (use.Folder, use.Name)).Distinct())
        {
            string? mine = _game.MediaPath(folder, name), theirs = _other.MediaPath(folder, name);
            if (mine == null)
            {
                if (theirs != null && !_other.IsRtpFile(theirs) && Resources.Place(folder, name) is { } place) _files.Add((place.Folder, theirs));
                else _warnings.Add(theirs == null ? $"{folder}\\{name} is missing in both copies." : $"{folder}\\{name} is in the other copy's RTP, which this game doesn't read.");
            }
            else if (theirs != null && !_game.IsRtpFile(mine) && !_other.IsRtpFile(theirs) && !SameFile(mine, theirs))
                _warnings.Add($"{folder}\\{name} differs between the two copies; the maps will use this game's.");
        }
    }

    private static bool SameFile(string a, string b)
    {
        try
        {
            var (x, y) = (new FileInfo(a), new FileInfo(b));
            return x.Length == y.Length && File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    public List<Node> Apply(int keep, bool force = false)
    {
        if (Blocked != null) throw new IOException(Blocked);
        if (_game.ReadOnly) throw new ReadOnlyGameException();
        var copied = new List<string>();
        try
        {
            foreach (var (folder, path) in _files)
            {
                string relative = Path.Combine(folder, Path.GetFileName(path));
                if (_game.FileOf(relative) != null) continue;
                _game.Put(relative, File.ReadAllBytes(path), keep: 0);
                copied.Add(Path.Combine(_game.WriteFolder, relative));
            }
            var made = _game.ChangeMaps(Add, keep, force);
            _game.RefreshFiles();
            return made;
        }
        catch
        {
            foreach (string path in copied)
                try { File.Delete(path); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            _game.RefreshFiles();
            throw;
        }
    }

    private List<Node> Add(Game.MapFileChange files)
    {
        var tree = _game.Tree;
        var numbers = new Dictionary<int, int>();
        var made = new List<Node>();
        foreach (var node in _nodes)
        {
            int parent = node.FromParent >= 0 && numbers.TryGetValue(node.FromParent, out int above) ? above : _under;
            var info = _other.Tree.Maps[node.From];
            MapInfo added;
            if (node.IsArea)
            {
                var (left, top, right, bottom) = info.Area;
                added = tree.AddArea(parent, node.Name, left, top, right, bottom) ?? throw new IOException($"Area {node.Name} has no map to go on.");
                tree.SetEncounters(added.Id, info.Encounters);
                tree.SetEncounterSteps(added.Id, info.EncounterSteps);
            }
            else added = tree.Add(parent, node.Name, _fields[node.From]);
            numbers[node.From] = added.Id;
            made.Add(node with { To = added.Id });
        }
        foreach (var node in made.Where(n => !n.IsArea))
        {
            var map = Map.FromBytes(_maps[node.From], "", node.To, _game.Encoding, _game.Database.Is2003);
            foreach (var ev in map.Events.Values)
            {
                bool changed = false;
                foreach (var page in ev.Pages)
                    for (int i = 0; i < page.Commands.Length; i++)
                    {
                        var command = page.Commands[i];
                        if (Target(command) is not int at || !numbers.TryGetValue(command.Arg(at), out int now)) continue;
                        int[] args = [.. command.Args];
                        args[at] = now;
                        page.Commands[i] = new EventCommand(command.Code, command.Indent, command.RawText, args);
                        changed = true;
                    }
                if (changed) map.Touch(ev);
            }
            files.Create(node.To, map.ToBytes());
        }
        return made;
    }
}
