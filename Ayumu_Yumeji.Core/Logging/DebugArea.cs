namespace Ayumu_Yumeji.Core;

internal static class DebugArea
{
    public const string Graphics = "graphics";
    public const string Frames = "frames";
    public const string Sound = "sound";

    public static readonly string[] All = [Graphics, Frames, Sound];

    public static int Bit(string? area)
    {
        int index = Array.IndexOf(All, area);
        return index < 0 ? 0 : 1 << index;
    }

    public static int Mask(IEnumerable<string>? areas) => Flags.Mask(areas, Bit);

    public static readonly int DefaultMask = Mask(All);

    public static List<string> Values(int mask) => Flags.Values(All, mask, Bit);
}
