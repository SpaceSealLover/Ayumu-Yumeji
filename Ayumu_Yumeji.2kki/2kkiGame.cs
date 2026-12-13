using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.Yume2kki;

public static class Yume2kkiGame
{
    public static GameProfile Profile { get; } = new("Yume 2kki", DebugSwitch: 11, DebugItem: 1, NightsVariable: 43, ShortcutVariables: (96, 97, 98));

    public static bool Detect(Game game)
    {
        string title = game.Title.Replace('２', '2').Replace(" ", "");
        if (title.Contains("ゆめ2っき", StringComparison.Ordinal) || title.Contains("yume2kki", StringComparison.OrdinalIgnoreCase))
            return true;
        var db = game.Database;
        return db.SwitchName(Profile.DebugSwitch) == "デバッグ中" && db.ItemName(Profile.DebugItem).Contains("デバッグ", StringComparison.Ordinal) &&
               db.VariableName(Profile.NightsVariable) == "入眠の回数";
    }
}
