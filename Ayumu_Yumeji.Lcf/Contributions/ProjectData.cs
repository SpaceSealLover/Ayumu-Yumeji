using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ayumu_Yumeji.Lcf;

public sealed record NumberRange(string Name, int SwitchFrom, int SwitchTo, int VariableFrom, int VariableTo)
{
    private const int Listed = 8;

    public (int From, int To) Of(bool switches) => switches ? (SwitchFrom, SwitchTo) : (VariableFrom, VariableTo);

    public bool Holds(bool switches, int id) => Of(switches) is var (from, to) && (to <= 0 || id >= from && id <= to);

    public string? Outside(IEnumerable<DeltaChange> changes)
    {
        var parts = new List<string>();
        foreach (var (switches, section) in new[] { (true, DbSections.Switches), (false, DbSections.Variables) })
        {
            var ids = changes.Where(c => c.Part == section.Key && c.Kind != DeltaKind.Removed && !Holds(switches, c.Id))
                             .Select(c => c.Id).Distinct().Order().ToList();
            if (ids.Count == 0) continue;
            var (from, to) = Of(switches);
            parts.Add($"{section.Key} {string.Join(", ", ids.Take(Listed).Select(id => id.ToString("0000")))}{(ids.Count > Listed ? $" and {ids.Count - Listed} more" : "")} (outside {from} to {to})");
        }
        return parts.Count == 0 ? null : string.Join(" and ", parts);
    }
}

public sealed record ProjectData(List<NumberRange> Ranges, List<int> DebugRooms, Dictionary<int, string> Notes, Players? Players);

[JsonSerializable(typeof(ProjectData))]
[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
internal sealed partial class ProjectJson : JsonSerializerContext { }

public static class ProjectFile
{
    public const string Name = "ayumu-yumeji.json";

    public static string Target(Game game) => game.Delta is { } delta ? Path.Combine(delta, DeltaFolder.MetadataFile) : Path.Combine(game.Folder, Name);

    public static string? Found(Game game)
    {
        if (game.Delta is { } delta && DeltaFolder.Read(delta)?.Project != null) return Path.Combine(delta, DeltaFolder.MetadataFile);
        string file = Path.Combine(game.Folder, Name);
        return File.Exists(file) ? file : null;
    }

    public static ProjectData? Read(Game game)
    {
        if (game.Delta is { } delta && DeltaFolder.Read(delta)?.Project is { } shared) return Whole(shared);
        string file = Path.Combine(game.Folder, Name);
        if (!File.Exists(file)) return null;
        try { return JsonSerializer.Deserialize(File.ReadAllBytes(file), ProjectJson.Default.ProjectData) is { } data ? Whole(data) : null; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    private static ProjectData Whole(ProjectData data) => data with { Ranges = data.Ranges ?? [], DebugRooms = data.DebugRooms ?? [], Notes = data.Notes ?? [] };

    public static void Write(Game game, ProjectData data)
    {
        if (game.ReadOnly) throw new ReadOnlyGameException();
        if (game.Delta is { } delta) DeltaFolder.WriteProject(delta, data, game.Title);
        else SafeWrite.Write(Target(game), JsonSerializer.SerializeToUtf8Bytes(data, ProjectJson.Default.ProjectData), keep: 0);
    }

    public static void Remove(Game game, bool keepDeleted)
    {
        if (game.ReadOnly) throw new ReadOnlyGameException();
        if (game.Delta is { } delta)
        {
            if (DeltaFolder.Read(delta)?.Project != null) DeltaFolder.WriteProject(delta, null, game.Title);
        }
        else if (File.Exists(Target(game))) game.Discard(Target(game), keepDeleted);
    }
}
