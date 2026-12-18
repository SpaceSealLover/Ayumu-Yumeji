using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public enum DeltaKind { Added, Changed, Removed }

public sealed record DeltaChange(string File, string Part, int Id, DeltaKind Kind, string Name, string Detail, string? Base,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Content = null)
{
    public const string MapPart = "map", TreePart = "tree", StartPart = "start", FilePart = "file";

    private static readonly Dictionary<string, string> Singular = new()
    {
        ["actors"] = "Actor", ["skills"] = "Skill", ["items"] = "Item", ["enemies"] = "Enemy", ["troops"] = "Troop", ["elements"] = "Element",
        ["states"] = "State", ["animations"] = "Animation", ["tilesets"] = "Tileset", ["common"] = "Common Event", ["switches"] = "Switch",
        ["variables"] = "Variable", ["classes"] = "Class", ["battlers"] = "Battler Animation",
    };

    public string Type => Part switch
    {
        MapPart => "Map", TreePart => "Map tree", StartPart => "Start position", FilePart => "File",
        _ => Singular.GetValueOrDefault(Part) ?? DbSections.All.FirstOrDefault(s => s.Key == Part)?.Label ?? Part,
    };

    public string Label => Part switch
    {
        StartPart => "",
        FilePart => File,
        _ => Id > 0 ? $"{Id:0000} {Name}".TrimEnd() : Name,
    };

    public string What => $"{Type} {Label}".TrimEnd();
}

public sealed record DeltaFile(string Path, string Hash);

public sealed record DeltaMetadata(int Format, string Id, string Game, List<DeltaFile> Files, List<DeltaChange> Changes,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Contributor = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ProjectData? Project = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<MapFingerprint>? Originals = null);

[JsonSerializable(typeof(DeltaMetadata))]
[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
internal sealed partial class DeltaJson : JsonSerializerContext { }

public static partial class DeltaFolder
{
    public const string MetadataFile = "contribution.json";
    public const string UsedWithoutName = "used without a name", Named = "named";

    private static readonly string[] GameFolders =
        ["Backdrop", "Battle", "Battle2", "BattleCharSet", "BattleWeapon", "CharSet", "ChipSet", "FaceSet", "Frame", "GameOver", "Language",
         "Monster", "Movie", "Music", "Panorama", "Picture", "Sound", "System", "System2", "Title"];

    public static List<string> Files(string delta) =>
        [.. Directory.EnumerateFiles(delta, "*", SearchOption.AllDirectories)
            .Where(f => !SafeWrite.IsKept(f))
            .Select(f => Path.GetRelativePath(delta, f))
            .Where(f => !Game.IsSave(f) && !string.Equals(f, MetadataFile, StringComparison.OrdinalIgnoreCase) && !string.Equals(f, ProjectFile.Name, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase)];

    public static bool Overlaps(string folder, string other) =>
        Full(folder).StartsWith(Full(other), StringComparison.OrdinalIgnoreCase) || Full(other).StartsWith(Full(folder), StringComparison.OrdinalIgnoreCase);

    public static bool SameFolder(string folder, string other) => string.Equals(Full(folder), Full(other), StringComparison.OrdinalIgnoreCase);

    private static string Full(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;

    public static bool Fits(string folder)
    {
        try
        {
            var names = Directory.EnumerateFileSystemEntries(folder).Select(entry => Path.GetFileName(entry)).ToList();
            return names.Count == 0 || names.Exists(name => string.Equals(name, MetadataFile, StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("RPG_RT.", StringComparison.OrdinalIgnoreCase) || name.StartsWith("EASY_RT.", StringComparison.OrdinalIgnoreCase) ||
                MapFileName().IsMatch(name) || GameFolders.Contains(name, StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    internal static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes))[..16];

    internal static string? FileHash(string? path) => path != null && File.Exists(path) ? Hash(File.ReadAllBytes(path)) : null;

    [GeneratedRegex(@"^map(\d{4})\.(?:lmu|emu)$", RegexOptions.IgnoreCase)]
    internal static partial Regex MapFileName();

    internal static bool Is(string file, string path) => string.Equals(file, Path.GetFileName(path), StringComparison.OrdinalIgnoreCase);

    internal static List<DeltaChange> Compare(Game under, Game over, DeltaFiles files, bool uses, List<MapFingerprint>? originals = null, CancellationToken cancel = default)
    {
        var changes = new List<DeltaChange>();
        foreach (string file in files.Changed)
        {
            cancel.ThrowIfCancellationRequested();
            string? mine = under.FileOf(file);
            if (Is(file, over.Database.Path)) changes.AddRange(Database(file, under.Database, over.Database));
            else if (Is(file, over.Tree.Path)) changes.AddRange(Tree(file, under, over.Tree));
            else if (MapFileName().Match(file) is { Success: true } m)
            {
                if (MapChange(file, int.Parse(m.Groups[1].Value), under, over, originals) is { } change) changes.Add(change);
            }
            else changes.Add(new DeltaChange(file, DeltaChange.FilePart, 0, mine != null ? DeltaKind.Changed : DeltaKind.Added, "", "", FileHash(mine)));
        }
        var maps = changes.Where(c => c.Part == DeltaChange.MapPart && c.Kind == DeltaKind.Added).Select(c => c.Id).ToHashSet();
        changes.RemoveAll(c => c.Part == DeltaChange.TreePart && c.Kind == DeltaKind.Added && maps.Contains(c.Id));
        if (uses && changes.Count > 0) Uses(under, over, changes, cancel);
        return changes;
    }

    private static readonly Lock Cached = new();
    private static (string Key, GameIndex Index)? _base;

    internal static GameIndex BaseIndex(Game under, CancellationToken cancel)
    {
        string key = $"{Path.GetFullPath(under.Folder)}|{under.Database.Stamp}|{under.Tree.Stamp}|{under.MapFiles.Count}";
        lock (Cached)
            if (_base is { } kept && kept.Key == key) return kept.Index;
        var index = GameIndex.Build(GameSnapshot.Take(under), cancel: cancel);
        lock (Cached) _base = (key, index);
        return index;
    }

    private static void Uses(Game under, Game over, List<DeltaChange> changes, CancellationToken cancel)
    {
        var before = BaseIndex(under, cancel);
        var maps = new List<Map>();
        foreach (var change in changes.Where(c => c.Part == DeltaChange.MapPart))
            try { maps.Add(over.LoadMap(change.Id)); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException) { }
        var after = GameIndex.Of(maps, over.Database.CommonEvents, over.Encoding, over.Database.Is2003);
        foreach (var (section, used, was) in new[]
                 {
                     (DbSections.Switches, after.Switches, before.Switches), (DbSections.Variables, after.Variables, before.Variables),
                     (DbSections.StringVariables, after.Strings, before.Strings),
                 })
        {
            for (int i = 0; i < changes.Count; i++)
                if (changes[i] is { Kind: DeltaKind.Added } change && change.Part == section.Key && was.ContainsKey(change.Id)) changes[i] = change with { Detail = Named };
            foreach (int id in used.Keys.Where(id => id > 0 && !was.ContainsKey(id)).Order())
                if (Record(section, over.Database.Table(section), id) == null && !changes.Exists(c => c.Part == section.Key && c.Id == id))
                    changes.Add(new DeltaChange("", section.Key, id, DeltaKind.Added, "", UsedWithoutName, null));
        }
    }

    internal static byte[]? MapBytes(Game game, int id) =>
        game.MapFiles.TryGetValue(id, out string? path) && File.Exists(path) ? game.ReadMapBytes(id) : null;

    private static DeltaChange? MapChange(string file, int id, Game under, Game over, List<MapFingerprint>? originals)
    {
        string name = over.Tree.Name(id) is { Length: > 0 } named ? named : under.Tree.Name(id);
        if (MapBytes(under, id) is not { } was) return new DeltaChange(file, DeltaChange.MapPart, id, DeltaKind.Added, name, "", null);
        string detail;
        try
        {
            var (before, after) = (under.LoadMap(id), over.LoadMap(id));
            detail = string.Join(", ", GameCompare.MapChanges(before, after, ""));
            if (detail.Length == 0 && over.Converted) return null;
            originals?.Add(MapFingerprint.Of(before, after));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException) { detail = ""; }
        return new DeltaChange(file, DeltaChange.MapPart, id, DeltaKind.Changed, name, detail.Length > 0 ? detail : "saved differently", Hash(was));
    }

    internal static byte[]? Record(DbSection section, SortedDictionary<int, ChunkList> table, int id) =>
        table.TryGetValue(id, out var record) && !Blank(section, record) ? LcfIO.StructBytes(record) : null;

    private static bool Blank(DbSection section, ChunkList record)
    {
        if (record.Get(1) is { Length: > 0 }) return false;
        var def = LcfSchema.Struct(section.Struct);
        return !record.Exists(chunk => chunk.Data.Length > 1 && def.Field(chunk.Id) is { Kind: FieldKind.Commands });
    }

    private static IEnumerable<DeltaChange> Database(string file, Database under, Database over)
    {
        foreach (var section in DbSections.All)
        {
            if (section.Only2003 && !over.Is2003) continue;
            if (!section.IsTable)
            {
                byte[] was = Single(under, section), now = Single(over, section);
                if (!was.AsSpan().SequenceEqual(now))
                    yield return new DeltaChange(file, section.Key, 0, DeltaKind.Changed, "", Fields(section, under.Single(section), over.Single(section)), Hash(was));
                continue;
            }
            var (before, after) = (under.Table(section), over.Table(section));
            foreach (int id in before.Keys.Union(after.Keys).Order())
            {
                byte[]? b = Record(section, before, id), d = Record(section, after, id);
                if (b == null && d == null || b != null && d != null && b.AsSpan().SequenceEqual(d)) continue;
                var kind = b == null ? DeltaKind.Added : d == null ? DeltaKind.Removed : DeltaKind.Changed;
                string name = (d == null ? under : over).Name(section, id);
                string detail = kind == DeltaKind.Changed ? Fields(section, before[id], after[id]) : "";
                yield return new DeltaChange(file, section.Key, id, kind, name, detail, b == null ? null : Hash(b));
            }
        }
    }

    private static string Fields(DbSection section, ChunkList was, ChunkList now)
    {
        var def = LcfSchema.Struct(section.Struct);
        var labels = new List<string>();
        foreach (int id in was.Select(c => c.Id).Union(now.Select(c => c.Id)).Distinct())
        {
            if (section == DbSections.System && id == SaveCount) continue;
            var (a, b) = (was.Get(id), now.Get(id));
            if (a is { } x && b is { } y && x.Span.SequenceEqual(y.Span)) continue;
            if (def.Field(id) is { } field && field.Label.Length > 0 && !labels.Contains(field.Label)) labels.Add(field.Label);
        }
        return labels.Count <= 4 ? string.Join("; ", labels) : string.Join("; ", labels.Take(4)) + $" and {labels.Count - 4} more";
    }

    internal static byte[] Single(Database database, DbSection section)
    {
        var single = new ChunkList(database.Single(section));
        if (section == DbSections.System) single.Drop(SaveCount);
        return LcfIO.StructBytes(single);
    }

    internal const int SaveCount = 91;
    private static readonly int[] EditorOnly = [3, 5, 6, 7];

    internal static byte[]? Node(MapTree tree, int id) => tree.Maps.TryGetValue(id, out var info) ? Node(info.Raw) : null;

    internal static byte[] Node(ChunkList raw)
    {
        var node = new ChunkList(raw);
        node.RemoveAll(chunk => EditorOnly.Contains(chunk.Id));
        return LcfIO.StructBytes(node);
    }

    internal static string Starts(MapTree tree) => string.Join(";", Enumerable.Range(0, 4).Select(who => tree.StartOf(who).ToString()));

    internal static string? ContentHash(Game game, int map) => MapBytes(game, map) is { } lcf ? Hash(lcf) : null;

    private static IEnumerable<DeltaChange> Tree(string file, Game before, MapTree over)
    {
        var under = before.Tree;
        foreach (int id in under.Maps.Keys.Union(over.Maps.Keys).Where(id => id != 0).Order())
        {
            byte[]? b = Node(under, id), d = Node(over, id);
            if (b != null && d != null && b.AsSpan().SequenceEqual(d)) continue;
            var kind = b == null ? DeltaKind.Added : d == null ? DeltaKind.Removed : DeltaKind.Changed;
            string name = (d == null ? under : over).Name(id);
            yield return new DeltaChange(file, DeltaChange.TreePart, id, kind, name, kind == DeltaKind.Changed ? NodeFields(under.Maps[id], over.Maps[id]) : "",
                                         b == null ? null : Hash(b), kind == DeltaKind.Removed ? ContentHash(before, id) : null);
        }
        if (Starts(under) != Starts(over))
            yield return new DeltaChange(file, DeltaChange.StartPart, 0, DeltaKind.Changed, "", "", Hash(System.Text.Encoding.ASCII.GetBytes(Starts(under))));
    }

    private static string NodeFields(MapInfo was, MapInfo now)
    {
        var said = new List<string>();
        if (was.Name != now.Name) said.Add("name");
        if (was.Parent != now.Parent) said.Add("place in the tree");
        if ((was.MusicType, was.Music) != (now.MusicType, now.Music)) said.Add("BGM");
        if ((was.BackgroundType, was.Background) != (now.BackgroundType, now.Background)) said.Add("battle background");
        if ((was.Teleport, was.Escape, was.Save) != (now.Teleport, now.Escape, now.Save)) said.Add("teleport, escape and save");
        if (!was.Encounters.SequenceEqual(now.Encounters) || was.EncounterSteps != now.EncounterSteps) said.Add("encounters");
        if (was.Area != now.Area) said.Add("area");
        return said.Count > 0 ? string.Join(", ", said) : "saved differently";
    }

    public static DeltaMetadata Describe(Game under, Game over, string? contributor = null, CancellationToken cancel = default)
    {
        string delta = over.Delta ?? throw new ArgumentException("The game has no delta folder.");
        var files = new List<DeltaFile>();
        foreach (string file in Files(delta))
        {
            cancel.ThrowIfCancellationRequested();
            files.Add(new DeltaFile(file, FileHash(Path.Combine(delta, file))!));
        }
        var originals = new List<MapFingerprint>();
        var changes = Compare(under, over, DeltaFiles.Read(under.Layers, delta, cancel: cancel), uses: true, originals, cancel);
        return new DeltaMetadata(1, Read(delta)?.Id ?? Guid.NewGuid().ToString("N"), under.Title, files, changes, contributor, Originals: originals.Count > 0 ? originals : null);
    }

    public static void Write(string delta, DeltaMetadata metadata) => Store(delta, metadata with { Project = Read(delta)?.Project });

    public static void WriteProject(string delta, ProjectData? project, string game) =>
        Store(delta, (Read(delta) ?? new DeltaMetadata(1, Guid.NewGuid().ToString("N"), game, [], [])) with { Project = project });

    private static void Store(string delta, DeltaMetadata metadata)
    {
        string path = Path.Combine(delta, MetadataFile);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(metadata, DeltaJson.Default.DeltaMetadata);
        if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes)) SafeWrite.Write(path, bytes, keep: 0);
    }

    public static DeltaMetadata? Read(string delta)
    {
        string path = Path.Combine(delta, MetadataFile);
        if (!File.Exists(path)) return null;
        try { return Sound(JsonSerializer.Deserialize(File.ReadAllBytes(path), DeltaJson.Default.DeltaMetadata)); }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    private static DeltaMetadata? Sound(DeltaMetadata? metadata)
    {
        bool sound = metadata is { Format: 1, Id: not null, Game: not null, Files: not null, Changes: not null } &&
                     metadata.Files.TrueForAll(file => file is { Path: not null, Hash: not null }) &&
                     metadata.Changes.TrueForAll(change => change is { File: not null, Part: not null, Name: not null, Detail: not null });
        return sound ? metadata! with { Originals = metadata.Originals?.FindAll(MapFingerprint.IsSound) } : null;
    }
}
