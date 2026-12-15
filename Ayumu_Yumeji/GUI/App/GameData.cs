using System.Globalization;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class GameData(string configDir, string key)
{
    public string Templates { get; } = Path.Combine(configDir, "templates", key);
    public string Ranges => Path.Combine(Templates, "ranges.json");
    public string ContributionMode => Path.Combine(Templates, "contribution_mode.json");
    public string BroughtIn => Path.Combine(Templates, "brought_in.json");
    private string PlayersFile => Path.Combine(Templates, "players.txt");
    private const string RpgRtWord = "RPG_RT", EasyRpgWord = "EasyRPG";
    private string ConditionsFile => Path.Combine(Templates, "conditions.txt");
    private static readonly (NeedKind Kind, string Word)[] ConditionWords =
        [(NeedKind.Switch, "switch"), (NeedKind.Variable, "variable"), (NeedKind.Item, "item"), (NeedKind.Actor, "actor"), (NeedKind.Other, "timer")];

    public Players? ReadPlayers()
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
