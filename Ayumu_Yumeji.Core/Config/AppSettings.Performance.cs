using Tomlyn.Model;
using static Ayumu_Yumeji.Config.ConfigToml;

namespace Ayumu_Yumeji.Config;

internal readonly record struct PerformanceItem(string Key, int Default, int Min, int PastMin, int Safe);

internal sealed partial class AppSettings
{
    public static class Perf
    {
        public const int Threads = 0, MemoryGB = 1, MapPictureMB = 2, LargePictures = 3, PreviewPictures = 4,
                         ThumbnailPictures = 5, SearchResults = 6, Routes = 7, UndoSteps = 8,
                         Analysis = 9, Files = 19, Count = 24;
    }

    public static readonly PerformanceItem[] PerformanceItems = MakeItems();

    public int[] Performance = [.. PerformanceItems.Select(i => i.Default)];
    public bool AllowPastSafe;
    public bool DrawMapsOnCard = DrawMapsOnCardDefault;
    public const bool DrawMapsOnCardDefault = true;

    private static PerformanceItem[] MakeItems()
    {
        int cores = Environment.ProcessorCount;
        int memory = Math.Max(1, (int)Math.Min(int.MaxValue, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes >> 30));
        var items = new PerformanceItem[Perf.Count];
        items[Perf.Threads] = new("threads", 0, 0, 0, cores);
        items[Perf.MemoryGB] = new("memory_gb", 8, 1, 0, memory);
        items[Perf.MapPictureMB] = new("map_picture_mb", 512, 64, 0, 4096);
        items[Perf.LargePictures] = new("large_pictures", 320, 16, 1, 4096);
        items[Perf.PreviewPictures] = new("preview_pictures", 96, 16, 1, 4096);
        items[Perf.ThumbnailPictures] = new("thumbnail_pictures", 64, 16, 1, 4096);
        items[Perf.SearchResults] = new("search_results", 5000, 100, 1, 1_000_000);
        items[Perf.Routes] = new("routes", Lcf.RouteSearch.MostEver, 1, 1, Lcf.RouteSearch.MostEver);
        items[Perf.UndoSteps] = new("undo_steps", 300, 10, 0, 10_000);
        string[] analysis = ["call_depth", "call_commands", "called_page", "held_at_jump", "runs", "arrival_bytes",
                             "pointer_writes", "pointer_reads", "targets", "number_runs"];
        int[] normal = Values(Lcf.AnalysisLimits.Default), most = Values(Lcf.AnalysisLimits.Safe);
        for (int i = 0; i < analysis.Length; i++) items[Perf.Analysis + i] = new(analysis[i], normal[i], 1, 1, most[i]);
        string[] files = ["map_side", "map_squares", "names", "picture_side", "map_picture_pixels"];
        int[] kept = [Lcf.FileLimits.DefaultMapSide, (int)Lcf.FileLimits.DefaultMapSquares, Lcf.FileLimits.DefaultNames,
                      Lcf.FileLimits.DefaultPictureSide, (int)Lcf.FileLimits.DefaultMapPicturePixels];
        for (int i = 0; i < files.Length; i++) items[Perf.Files + i] = new(files[i], kept[i], 1, 1, kept[i]);
        return items;
    }

    private static int[] Values(Lcf.AnalysisLimits l) =>
        [l.CallDepth, l.CallCommands, l.CalledPage, l.HeldAtJump, l.Runs, l.ArrivalBytes, l.PointerWrites, l.PointerReads, l.Targets, l.NumberRuns];

    public int Threads => Performance[Perf.Threads];
    public long MemoryBytes => (long)Performance[Perf.MemoryGB] << 30;
    public long MapPictureBytes => (long)Performance[Perf.MapPictureMB] << 20;
    public int LargePictures => Performance[Perf.LargePictures];
    public int PreviewPictures => Performance[Perf.PreviewPictures];
    public int ThumbnailPictures => Performance[Perf.ThumbnailPictures];
    public int SearchResults => Performance[Perf.SearchResults];
    public int RoutesAtMost => Performance[Perf.Routes];
    public int UndoSteps => Performance[Perf.UndoSteps];

    public Lcf.AnalysisLimits AnalysisLimits
    {
        get
        {
            var p = Performance;
            int a = Perf.Analysis;
            return new(p[a], p[a + 1], p[a + 2], p[a + 3], p[a + 4], p[a + 5], p[a + 6], p[a + 7], p[a + 8], p[a + 9]);
        }
    }

    public (int MapSide, long MapSquares, int Names, int PictureSide, long MapPicturePixels) FileLimits
    {
        get
        {
            var p = Performance;
            int f = Perf.Files;
            return (p[f], p[f + 1], p[f + 2], p[f + 3], p[f + 4]);
        }
    }

    public void KeepPerformance()
    {
        for (int i = 0; i < Performance.Length; i++)
        {
            var item = PerformanceItems[i];
            Performance[i] = AllowPastSafe ? Math.Max(item.PastMin, Performance[i]) : Math.Clamp(Performance[i], item.Min, item.Safe);
        }
        ExplorerMostRoutes = Math.Clamp(ExplorerMostRoutes, 1, Math.Max(1, RoutesAtMost));
    }

    public void ResetPerformance()
    {
        AllowPastSafe = false;
        DrawMapsOnCard = DrawMapsOnCardDefault;
        for (int i = 0; i < Performance.Length; i++) Performance[i] = PerformanceItems[i].Default;
        KeepPerformance();
    }

    private void LoadPerformance(TomlTable t)
    {
        AllowPastSafe = Bool(t, "allow_past_safe") ?? AllowPastSafe;
        DrawMapsOnCard = Bool(t, "draw_maps_on_card") ?? DrawMapsOnCard;
        for (int i = 0; i < Performance.Length; i++)
            Performance[i] = Int(t, PerformanceItems[i].Key) ?? Performance[i];
    }

    private TomlTable PerformanceTable()
    {
        var table = new TomlTable();
        for (int i = 0; i < Performance.Length; i++) table[PerformanceItems[i].Key] = (long)Performance[i];
        table["allow_past_safe"] = AllowPastSafe;
        table["draw_maps_on_card"] = DrawMapsOnCard;
        return table;
    }
}
