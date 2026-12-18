using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

[JsonSerializable(typeof(List<NumberRange>))]
internal sealed partial class RangesJson : JsonSerializerContext { }

internal sealed class GameData(string configDir, string key)
{
    private Game? _game;
    public ProjectData? Shared { get; private set; }
    public string? SharedAt { get; private set; }
    private string ContributorFile => Path.Combine(Templates, "contributor.txt");

    public string Templates { get; } = Path.Combine(configDir, "templates", key);
    public string Ranges => Path.Combine(Templates, "ranges.json");
    public string ContributionMode => Path.Combine(Templates, "contribution_mode.json");
    public string BroughtIn => Path.Combine(Templates, "brought_in.json");
    public string BroughtInMaps => Path.Combine(Templates, "brought_in");
    private string PlayersFile => Path.Combine(Templates, "players.txt");
    private const string RpgRtWord = "RPG_RT", EasyRpgWord = "EasyRPG";
    private string ConditionsFile => Path.Combine(Templates, "conditions.txt");
    private static readonly (NeedKind Kind, string Word)[] ConditionWords =
        [(NeedKind.Switch, "switch"), (NeedKind.Variable, "variable"), (NeedKind.Item, "item"), (NeedKind.Actor, "actor"), (NeedKind.Other, "timer")];

    public void Use(Game game)
    {
        _game = game;
        Reread(game);
    }

    private void Reread(Game game) => (Shared, SharedAt) = (ProjectFile.Read(game), ProjectFile.Found(game));

    private void Update(Func<ProjectData, ProjectData> change)
    {
        if (Shared is not { } data || _game is not { ReadOnly: false } game) return;
        var next = change(data);
        ProjectFile.Write(game, next);
        Shared = next;
    }

    public void Share(ExplorerMarks marks)
    {
        if (_game is not { } game) return;
        ProjectFile.Write(game, new ProjectData(ReadRanges(), [.. marks.DebugRooms.Order()], new(marks.Notes), LocalPlayers()));
        Reread(game);
    }

    public void Unshare(bool keepDeleted)
    {
        if (_game is not { } game || Shared is not { } data) return;
        WriteLocalRanges(data.Ranges);
        if (data.Players is { } players) WriteLocalPlayers(players);
        ProjectFile.Remove(game, keepDeleted);
        Reread(game);
    }

    public void ApplyShared(ExplorerMarks marks)
    {
        if (Shared is { } data) marks.Replace(data.Notes, data.DebugRooms);
    }

    public void WriteShared(ExplorerMarks marks) => Update(data => data with { DebugRooms = [.. marks.DebugRooms.Order()], Notes = new(marks.Notes) });

    public string Contributor
    {
        get
        {
            try { return File.Exists(ContributorFile) ? File.ReadAllText(ContributorFile).Trim() : ""; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
        }
        set
        {
            Directory.CreateDirectory(Templates);
            File.WriteAllText(ContributorFile, value);
        }
    }

    public NumberRange? OwnRange() => Contributor is { Length: > 0 } name ? ReadRanges().Find(range => range.Name == name) : null;

    public List<NumberRange> ReadRanges()
    {
        if (Shared is { } shared) return [.. shared.Ranges];
        try { return File.Exists(Ranges) ? JsonSerializer.Deserialize(File.ReadAllText(Ranges), RangesJson.Default.ListNumberRange) ?? [] : []; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return []; }
    }

    public void WriteRanges(List<NumberRange> ranges)
    {
        WriteLocalRanges(ranges);
        Update(data => data with { Ranges = [.. ranges] });
    }

    private void WriteLocalRanges(List<NumberRange> ranges)
    {
        Directory.CreateDirectory(Templates);
        File.WriteAllText(Ranges, JsonSerializer.Serialize(ranges, RangesJson.Default.ListNumberRange));
    }

    public Players? ReadPlayers() => Shared?.Players ?? LocalPlayers();

    private Players? LocalPlayers()
    {
        string text;
        try { text = File.Exists(PlayersFile) ? File.ReadAllText(PlayersFile) : ""; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        var players = Players.None;
        foreach (string word in text.Split((char[])[' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries))
            players |= word switch { RpgRtWord => Players.RpgRt, EasyRpgWord => Players.EasyRpg, _ => Players.None };
        return players == Players.None ? null : players;
    }

    public void WritePlayers(Players players)
    {
        WriteLocalPlayers(players);
        Update(data => data with { Players = players });
    }

    private void WriteLocalPlayers(Players players)
    {
        Directory.CreateDirectory(Templates);
        var words = new List<string>(2);
        if ((players & Players.RpgRt) != 0) words.Add(RpgRtWord);
        if ((players & Players.EasyRpg) != 0) words.Add(EasyRpgWord);
        File.WriteAllText(PlayersFile, string.Join(' ', words));
    }

    public List<(NeedKind Kind, int Id, int Value)> ReadConditions()
    {
        var facts = new List<(NeedKind Kind, int Id, int Value)>();
        string[] lines;
        try { lines = File.Exists(ConditionsFile) ? File.ReadAllLines(ConditionsFile) : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return facts; }
        foreach (string line in lines)
        {
            string[] words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int known = words.Length == 3 ? Array.FindIndex(ConditionWords, condition => condition.Word == words[0]) : -1;
            if (known >= 0 && int.TryParse(words[1], CultureInfo.InvariantCulture, out int id) && int.TryParse(words[2], CultureInfo.InvariantCulture, out int value))
                facts.Add((ConditionWords[known].Kind, id, value));
        }
        return facts;
    }

    public void WriteConditions(IEnumerable<(NeedKind Kind, int Id, int Value)> facts)
    {
        Directory.CreateDirectory(Templates);
        File.WriteAllLines(ConditionsFile, facts.Order().Select(fact =>
            string.Create(CultureInfo.InvariantCulture, $"{Array.Find(ConditionWords, condition => condition.Kind == fact.Kind).Word} {fact.Id} {fact.Value}")));
    }

    public string Play(string game) =>
        new[] { Path.Combine(Templates, "play"), Path.Combine(Path.GetTempPath(), "ayumu-yumeji-play", key) }.FirstOrDefault(folder => PlayFolder.SameDrive(folder, game))
        ?? Path.Combine(Templates, "play");
    public string Playtest { get; } = Path.Combine(Path.GetTempPath(), "ayumu-yumeji-playtest", key);
    public string Copy => Path.Combine(Playtest, "game");
}

internal static class GameProfiles
{
    public static GameProfile Of(Game game) => Yume2kki.Yume2kkiGame.Detect(game) ? Yume2kki.Yume2kkiGame.Profile : GameProfile.Unknown;
}
