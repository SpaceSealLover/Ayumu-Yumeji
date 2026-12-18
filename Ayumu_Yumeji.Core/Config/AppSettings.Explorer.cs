using Tomlyn.Model;
using static Ayumu_Yumeji.Config.ConfigToml;

namespace Ayumu_Yumeji.Config;

internal sealed partial class AppSettings
{
    public string ExplorerArrangement = "links";
    public bool ExplorerThumbnails = true;
    public bool ExplorerWholeMaps;
    public bool ExplorerNames = true;
    public string ExplorerColour = "distance";
    public string ExplorerLinks = "all";
    public bool[] ExplorerLinkKinds = [true, true, true, true];
    public string ExplorerUnreached = "show";
    public bool ExplorerUnlinked = true;
    public int ExplorerMostRoutes = 6;
    public bool ExplorerTickAll = true;
    public bool ExplorerDepthLimit;
    public int ExplorerDepth = 3;
    public readonly SidePane ExplorerPane = new(SidePane.Right);
    public bool ExplorerUseConditions;
    public bool ExplorerSkipClosed;
    public bool ExplorerConditionsAll;
    public bool ExplorerShowMarks = true;
    public bool ExplorerChanges = true;
    public bool ExplorerHideSpoilers;

    public const int MostDepth = 999;

    public static readonly string[] DefaultGradient = ["#CCE3FD", "#338CED", "#1757AC"];
    public const string DefaultUnreached = "#6B7280";
    public List<string> ExplorerGradient = [.. DefaultGradient];
    public string ExplorerUnreachedColour = DefaultUnreached;

    private static bool IsColour(string text) => text.Length == 7 && text[0] == '#' && text.AsSpan(1).IndexOfAnyExcept("0123456789ABCDEFabcdef") < 0;

    private static Key[] ExplorerKeys() =>
    [
        Choice("arrangement", s => ref s.ExplorerArrangement, "links", "levels", "distance", "branches", "tree", "folders"),
        Flag("thumbnails", s => ref s.ExplorerThumbnails),
        Flag("whole_maps", s => ref s.ExplorerWholeMaps),
        Flag("names", s => ref s.ExplorerNames),
        Choice("colour", s => ref s.ExplorerColour, "none", "distance", "folder"),
        Choice("links", s => ref s.ExplorerLinks, "all", "two-way", "one-way"),
        Flag("plain_links", s => ref s.ExplorerLinkKinds[0]),
        Flag("chance_links", s => ref s.ExplorerLinkKinds[1]),
        Flag("conditional_links", s => ref s.ExplorerLinkKinds[2]),
        Flag("uncertain_links", s => ref s.ExplorerLinkKinds[3]),
        Choice("unreached", s => ref s.ExplorerUnreached, "show", "dim", "hide"),
        Flag("unlinked", s => ref s.ExplorerUnlinked),
        Whole("most_routes", s => ref s.ExplorerMostRoutes, 1),
        Flag("tick_all_routes", s => ref s.ExplorerTickAll),
        Flag("depth_limit", s => ref s.ExplorerDepthLimit),
        Whole("depth", s => ref s.ExplorerDepth, 0, MostDepth),
        Real("pane_width", s => ref s.ExplorerPane.Width),
        Place("pane_free", s => ref s.ExplorerPane.Float),
        Flag("pane_stuck", s => ref s.ExplorerPane.Stuck),
        Choice("pane_side", s => ref s.ExplorerPane.Side, SidePane.Left, SidePane.Right),
        Flag("use_conditions", s => ref s.ExplorerUseConditions),
        Flag("skip_closed", s => ref s.ExplorerSkipClosed),
        Flag("conditions_all", s => ref s.ExplorerConditionsAll),
        Flag("marks", s => ref s.ExplorerShowMarks),
        Flag("changes", s => ref s.ExplorerChanges),
        Flag("hide_spoilers", s => ref s.ExplorerHideSpoilers),
        new("gradient", (s, t) =>
        {
            if (t.TryGetValue("gradient", out var held) && held is TomlArray stops && stops.OfType<string>().Where(IsColour).ToList() is { Count: >= 2 } gradient)
                s.ExplorerGradient = [.. gradient.Select(c => c.ToUpperInvariant())];
        }, s => s.GradientArray()),
        new("unreached_colour", (s, t) =>
        {
            if (Str(t, "unreached_colour") is { } grey && IsColour(grey)) s.ExplorerUnreachedColour = grey.ToUpperInvariant();
        }, s => s.ExplorerUnreachedColour),
    ];

    private TomlArray GradientArray()
    {
        var array = new TomlArray();
        foreach (string colour in ExplorerGradient) array.Add(colour);
        return array;
    }
}
