using System.Globalization;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using static Ayumu_Yumeji.Config.AppSettings;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MainWindow
{
    private readonly record struct PerformanceRow(int Item, string Label, string Help);

    private static readonly (string Group, PerformanceRow[] Rows)[] PerformanceGroups =
    [
        ("Background work",
        [
            new(Perf.Threads, "Background threads", "How many threads read maps and draw pictures at once. 0 uses every core but one."),
            new(Perf.MemoryGB, "Memory for background work (GB)", "When the program uses more than this, background work waits for other work to finish before it starts more. Past the safe limits, 0 means no limit."),
        ]),
        ("Drawing",
        [
            new(Perf.MapPictureMB, "Memory for map pictures (MB)", "How much memory a map keeps for parts of it that aren't on screen. Past it, the parts shown longest ago are dropped and drawn again when needed. Past the safe limits, 0 means no limit."),
            new(Perf.LargePictures, "Large Explorer pictures", "How many large map pictures the Explorer keeps. It keeps more while more are on screen, and gives the extra back afterwards."),
            new(Perf.PreviewPictures, "Pictures kept for previews", "How many pictures the lists and database pages keep after showing them. Pictures on screen are never dropped."),
            new(Perf.ThumbnailPictures, "Pictures kept while drawing thumbnails", "How many tilesets and character sets are kept while map thumbnails are drawn. Fewer use less memory and read the files more often."),
        ]),
        ("Lists",
        [
            new(Perf.SearchResults, "Search results at most", "The most results the Search tab lists. When more are found, it says how many were left out."),
            new(Perf.Routes, "Routes at most", "The most routes the Explorer can be asked to list between two maps. More routes take longer to find."),
            new(Perf.UndoSteps, "Undo steps kept", "How many changes to a map or the database, or choices in a merge, can be undone. The oldest are dropped past it. Past the safe limits, 0 means no limit."),
        ]),
        ("Connection analysis",
        [
            new(Perf.Analysis, "Nested calls followed", "How many calls to common events inside other calls are followed. Past it, a teleport behind deeper calls is taken to lead to any map its variables allow."),
            new(Perf.Analysis + 1, "Commands read through calls", "How many commands the calls made by one list of commands are read through in all. Past it, the calls left are not followed."),
            new(Perf.Analysis + 2, "Longest event page followed (commands)", "The longest event page that a call is followed into. A longer page is not followed."),
            new(Perf.Analysis + 3, "Variables kept at a jump to a label", "How many variables keep their known numbers where the commands jump to a label. Past it, the rest are forgotten at the jump."),
            new(Perf.Analysis + 4, "Variable runs kept apart", "How many runs of variables that were set together are tracked one by one. Past it, they count as one run that can hold anything."),
            new(Perf.Analysis + 5, "Largest map read again (bytes)", "The largest map file that is read again to find what runs on arriving there. A larger map is not read again."),
            new(Perf.Analysis + 6, "Variables a write can reach", "How many variables a write through another variable is tracked for. Past it, the write counts as reaching any variable."),
            new(Perf.Analysis + 7, "Variables a copy can read from", "How many variables a copy through another variable is read from to find where a teleport leads. Past it, the copy counts as reading any variable."),
            new(Perf.Analysis + 8, "Maps a variable teleport can lead to", "The most maps a teleport by variables can lead to and still be drawn as links. With more, it is not drawn and is counted as unsure."),
            new(Perf.Analysis + 9, "Number ranges kept per variable", "How many separate ranges of numbers a variable can hold are tracked. Past it, they merge into one range from the lowest to the highest."),
        ]),
        ("Files",
        [
            new(Perf.Files, "Map side (squares)", "The largest width or height a map can be made or resized to. RPG Maker's editor makes no map larger than 500 by 500. This one takes effect at once."),
            new(Perf.Files + 1, "Squares in a map file", "The most squares a map file may have. A file past it counts as damaged and is not opened."),
            new(Perf.Files + 2, "Names in a database file", "The most switches or variables a database file may name. A file past it counts as damaged and is not opened."),
            new(Perf.Files + 3, "Picture side (pixels)", "The largest width or height a picture file may have. A file past it counts as damaged and is not opened."),
            new(Perf.Files + 4, "Map picture size (pixels)", "The most pixels a map saved as one picture may have. A map past it can't be saved as a picture."),
        ]),
    ];

    private static readonly string?[,] PerformanceTips = new string?[2, Perf.Count];

    private static string PerformanceTip(PerformanceRow row, bool past)
    {
        int kind = past ? 1 : 0;
        if (PerformanceTips[kind, row.Item] is { } tip) return tip;
        var item = PerformanceItems[row.Item];
        static string Number(int n) => n.ToString("N0", CultureInfo.InvariantCulture);
        string range = past ? $"Past the safe limits: {Number(item.PastMin)} or more." : $"Safe range: {Number(item.Min)} to {Number(item.Safe)}.";
        return (PerformanceTips[kind, row.Item] = row.Help + " " + range)!;
    }

    private Lcf.AnalysisLimits _analysisInUse = Lcf.AnalysisLimits.Current;

    private void DrawPerformanceSettings(float width)
    {
        BeginCard("##set_performance", width, "Performance");
        float label = 0f;
        foreach (var (_, rows) in PerformanceGroups)
            foreach (var row in rows) label = MathF.Max(label, ImGui.CalcTextSize(row.Label).X);
        label += ImGui.GetStyle().ItemSpacing.X;

        bool changed = false;
        foreach (var (group, rows) in PerformanceGroups)
        {
            ImGui.SeparatorText(group);
            if (group == "Files") HelpLine("These take effect the next time a game is opened.");
            foreach (var row in rows)
            {
                FormLabel(row.Label, label);
                ImGui.SetNextItemWidth(NumberWidth);
                int shown = _settings.Performance[row.Item];
                ImGui.PushID(row.Item);
                ImGui.InputInt("##value", ref shown, 0, 0);
                ImGui.PopID();
                if (ImGui.IsItemDeactivatedAfterEdit())
                {
                    _settings.Performance[row.Item] = shown;
                    changed = true;
                }
                HelpMarker(PerformanceTip(row, _settings.AllowPastSafe));
            }
            if (group == "Drawing")
            {
                var option = new OptionRow();
                bool card = _settings.DrawMapsOnCard;
                option.Checkbox("Draw maps on the graphics card", ref card, CardTiles.Available
                    ? "Draws the maps on the graphics card, which opens large maps and previews faster. Turn this off if maps look wrong."
                    : "This isn't available with this computer's graphics driver.", disabled: !CardTiles.Available);
                if (card != _settings.DrawMapsOnCard)
                {
                    _settings.DrawMapsOnCard = card;
                    changed = true;
                }
            }
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        bool past = _settings.AllowPastSafe;
        if (ImGui.Checkbox("Allow values past the safe limits", ref past))
        {
            _settings.AllowPastSafe = past;
            changed = true;
        }
        HelpMarker("Lets the numbers above go past their safe limits, and some of them be 0 for no limit. If the program then slows down or closes, these numbers are the reason.");
        if (past)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, Yellow);
            ImGui.TextWrapped("Past the safe limits, a game can take very long to read, or the program can run out of memory and close.");
            ImGui.PopStyleColor();
        }
        ImGui.Spacing();
        if (ImGui.Button("Reset to defaults"))
        {
            _settings.ResetPerformance();
            changed = true;
        }
        EndCard();

        if (!changed) return;
        _settings.KeepPerformance();
        ApplyPerformance();
        NoteInput();
    }

    private void ApplyPerformance()
    {
        var s = _settings;
        Lcf.Workers.Threads = s.Threads;
        Lcf.Workers.Memory = s.MemoryBytes;
        MapScene.MostBytes = s.MapPictureBytes;
        CardTiles.Wanted = s.DrawMapsOnCard;
        Lcf.MapThumbnails.PicturesKept = s.ThumbnailPictures;
        _work.Previews.Most = s.PreviewPictures;
        var (side, squares, names, picture, pixels) = s.FileLimits;
        (Lcf.FileLimits.MapSide, Lcf.FileLimits.MapSquares, Lcf.FileLimits.Names) = (side, squares, names);
        (Lcf.FileLimits.PictureSide, Lcf.FileLimits.MapPicturePixels) = (picture, pixels);
        var analysis = s.AnalysisLimits;
        if (analysis == _analysisInUse) return;
        _analysisInUse = Lcf.AnalysisLimits.Current = analysis;
        _work.Reindex();
    }
}
