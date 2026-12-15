using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class GameData(string configDir, string key)
{
    public string Templates { get; } = Path.Combine(configDir, "templates", key);
    public string Ranges => Path.Combine(Templates, "ranges.json");
    public string ContributionMode => Path.Combine(Templates, "contribution_mode.json");
    public string BroughtIn => Path.Combine(Templates, "brought_in.json");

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
