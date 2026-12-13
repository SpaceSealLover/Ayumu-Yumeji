namespace Ayumu_Yumeji.Lcf;

public sealed record GameProfile(string Name, int DebugSwitch = 0, int DebugItem = 0, int NightsVariable = 0,
                                 (int Map, int X, int Y) ShortcutVariables = default)
{
    public static GameProfile Unknown { get; } = new("");

    public bool HasShortcut => ShortcutVariables.Map > 0;
}
