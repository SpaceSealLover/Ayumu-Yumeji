using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed record TreeNode(int Id, string Name, int Parent, int Type, int MusicType, string Music, int BackgroundType, string Background,
                              IReadOnlyList<int> Children)
{
}

public sealed class TreeView
{
    public Dictionary<int, TreeNode> Maps { get; }
    public IReadOnlyList<int> Order { get; }
    public int StartMap { get; }
    public int StartX { get; }
    public int StartY { get; }

    internal TreeView(MapTree tree)
    {
        var maps = new Dictionary<int, TreeNode>(tree.Maps.Count);
        foreach (var (id, info) in tree.Maps)
            maps[id] = new TreeNode(id, info.Name, info.Parent, info.Type, info.MusicType, info.Music, info.BackgroundType, info.Background, [.. info.Children]);
        (Maps, Order) = (maps, [.. tree.Order]);
        (StartMap, StartX, StartY) = (tree.StartMap, tree.StartX, tree.StartY);
    }

    public string Name(int id) => Maps.TryGetValue(id, out var node) ? node.Name : "";
}

public sealed class DatabaseView
{
    public SortedDictionary<int, CommonEvent> CommonEvents { get; }
    public SortedDictionary<int, ItemInfo> Items { get; }
    public SortedDictionary<int, ActorInfo> Actors { get; }
    public SortedDictionary<int, string> Skills { get; }
    public SortedDictionary<int, Chipset> Chipsets { get; }
    public string[] SwitchNames { get; }
    public string[] VariableNames { get; }
    public bool Is2003 { get; }
    public ReadOnlyMemory<byte>? Troops { get; }
    public IReadOnlyDictionary<int, ReadOnlyMemory<byte>?> Parts { get; }

    internal DatabaseView(Database db)
    {
        (CommonEvents, Items, Actors, Skills, SwitchNames, VariableNames) = (db.CommonEvents, db.Items, db.Actors, db.Skills, db.SwitchNames, db.VariableNames);
        (Is2003, Troops, Chipsets, Parts) = (db.Is2003, db.Raw.Get(DbSections.Troops.Chunk), db.Chipsets, ResourceUses.Parts(db));
    }

    public EventCommand[]? TroopCommands(int troop, int page) => TroopPage(LcfIO.ReadArray(Troops).GetValueOrDefault(troop), page);

    public static EventCommand[]? TroopPage(ChunkList? troop, int page) =>
        troop != null && LcfIO.ReadItems(troop.Get(0x0B)).FirstOrDefault(item => item.Key == page).Value is { } chunks
            ? EventCommand.ReadList(chunks.Get(0x0C))
            : null;

    public int SwitchCount => SwitchNames.Length - 1;
    public int VariableCount => VariableNames.Length - 1;
    public string SwitchName(int id) => id > 0 && id < SwitchNames.Length ? SwitchNames[id] : "";
    public string VariableName(int id) => id > 0 && id < VariableNames.Length ? VariableNames[id] : "";
    public string ItemName(int id) => Items.TryGetValue(id, out var item) ? item.Name : "";
}

public sealed class GameSnapshot
{
    public string Folder { get; }
    public IReadOnlyList<string> Layers { get; }
    public string? RtpFolder { get; }
    public Encoding Encoding { get; }
    public bool Is2003 { get; }
    public bool ManiacLoops { get; }
    public Dictionary<int, string> MapFiles { get; }
    public TreeView Tree { get; }
    public DatabaseView Database { get; }

    private GameSnapshot(Game game)
    {
        (Folder, Layers, RtpFolder, Encoding, Is2003, ManiacLoops) = (game.Folder, game.Layers, game.RtpFolder, game.Encoding, game.Database.Is2003, game.Runtime.ManiacLoops);
        MapFiles = new Dictionary<int, string>(game.MapFiles);
        Tree = new TreeView(game.Tree);
        Database = new DatabaseView(game.Database);
    }

    public static GameSnapshot Take(Game game) => new(game);

    public HashSet<string> FileNames(string folder, bool picture)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? rtpDir = RtpFolder is { } rtp ? Path.Combine(rtp, folder) : null;
        foreach (string? dir in (string?[])[.. Layers.Select(layer => Path.Combine(layer, folder)), rtpDir])
            if (dir != null && Directory.Exists(dir))
                foreach (string file in Directory.EnumerateFiles(dir))
                    if (Resources.Counts(picture, file))
                    {
                        string name = Path.GetFileNameWithoutExtension(file);
                        names.Add(name);
                        if (dir == rtpDir && Rtp.Twin(folder, name, Is2003) is { } twin) names.Add(twin);
                    }
        return names;
    }

    public Map LoadMap(int id)
    {
        if (!MapFiles.TryGetValue(id, out string? path)) throw new FileNotFoundException($"Map {id:0000} has no file in the game folder.");
        return Map.Load(path, id, Encoding, Is2003);
    }
}
