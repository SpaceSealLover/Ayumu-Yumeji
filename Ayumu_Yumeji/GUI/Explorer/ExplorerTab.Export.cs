using Ayumu_Yumeji.Core;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private static int BranchOf(MapGraph graph, int node)
    {
        if (node == graph.Center) return node;
        if (graph.Distances[node] < 0) return -1;
        int at = node;
        for (int guard = 0; guard < graph.Count && graph.Before[at] >= 0 && graph.Before[at] != graph.Center; guard++) at = graph.Before[at];
        return at;
    }

    private static readonly (string Name, string Spec)[] ExportTypes =
        [("SVG image (*.svg)", "*.svg"), ("PNG image (*.png)", "*.png"), ("JSON file (*.json)", "*.json"), ("GraphML file (*.graphml)", "*.graphml")];
    private static readonly string[] ExportExtensions = [".svg", ".png", ".json", ".graphml"];

    private bool CanExport(MapGraph graph) =>
        _placed && _styled is { } styled && ReferenceEquals(styled.Graph, graph) && _x.Length == graph.Count && _shown.Length == graph.Count && _tint.Length == graph.Count;

    private static int Rgb(uint colour) => (int)(colour & 0xFF) << 16 | (int)(colour >> 8 & 0xFF) << 8 | (int)(colour >> 16 & 0xFF);

    private void Export(MapGraph graph)
    {
        if (!NativeDialogs.SaveTypedFile(null, "Map graph", ExportTypes, out string path, out int type)) return;
        var log = work.Log;
        int named = Array.FindIndex(ExportExtensions, extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
        if (named >= 0) type = named;
        else
        {
            path += ExportExtensions[type];
            if (File.Exists(path))
            {
                log.LogError($"Could not save {path}: it already exists. Type the extension to replace it.");
                return;
            }
        }

        if (type == 1)
        {
            ScreenGrab.Request(_canvasMin, _canvasSize, (pixels, width, height) =>
            {
                if (width == 0)
                {
                    log.LogError("Could not read the graph from the window.");
                    return;
                }
                _ = Task.Run(() => Write(log, path, () => PngWriter.Encode(pixels, width, height)));
            });
            return;
        }

        var data = BuildExport(graph);
        if (type == 0)
        {
            var thumbs = _thumbnails?.Keys(data.Maps.Select(map => map.Id));
            string pictures = Path.Combine(_folder, (_thumbnails?.Whole ?? work.Settings.ExplorerWholeMaps) ? "whole.thumbs" : "arrival.thumbs");
            _ = Task.Run(() => Write(log, path, () => GraphExport.Svg(data, thumbs == null ? null : ThumbnailFile.Small(pictures, thumbs))));
        }
        else if (type == 2) _ = Task.Run(() => Write(log, path, () => GraphExport.Json(data)));
        else _ = Task.Run(() => Write(log, path, () => GraphExport.GraphMl(data)));
    }

    private static void Write(ILogger log, string path, Func<byte[]> make)
    {
        try
        {
            File.WriteAllBytes(path, make());
            log.Log($"Saved {path}.");
        }
        catch (Exception ex)
        {
            log.LogError($"Could not save {path}: {ex.Message}");
        }
    }

    private ExportGraph BuildExport(MapGraph graph)
    {
        var settings = work.Settings;
        int selected = graph.NodeOf(_selected);
        var open = OpenWays(graph);
        var ticked = TickedWays(graph);
        string kind = settings.ExplorerLinks;
        var maps = new List<ExportMap>();
        for (int node = 0; node < graph.Count; node++)
        {
            if (!_shown[node]) continue;
            int world = BranchOf(graph, node);
            maps.Add(new ExportMap(graph.Ids[node], IsHidden(node) ? "" : graph.Names[node], Caption(graph, node), _x[node], _y[node], graph.Distances[node], world >= 0 ? graph.Ids[world] : 0,
                                   graph.NoWayIn.Length == graph.Count && graph.NoWayIn[node], Rgb(_tint[node]), _faint[node] && node != selected));
        }
        var links = new List<ExportLink>();
        for (int p = 0; p < graph.Pairs.Length; p++)
        {
            var pair = graph.Pairs[p];
            if (!_shown[pair.A] || !_shown[pair.B] || (kind != "all" && pair.TwoWay != (kind == "two-way"))) continue;
            var (dash, dim, forth, back) = Look(graph, p, open, ticked);
            if (!forth && !back) continue;
            float strength = 0.42f * (_linkStrength.Length == graph.Pairs.Length ? _linkStrength[p] : 1f) * (_faint[pair.A] || _faint[pair.B] ? 0.3f : 1f);
            links.Add(new ExportLink(graph.Ids[pair.A], graph.Ids[pair.B], Has(graph, ticked, p, pair.A) ? ExportWay.Of(pair.Forth) : ExportWay.None,
                                     Has(graph, ticked, p, pair.B) ? ExportWay.Of(pair.Back) : ExportWay.None, dash, dim, forth, back, strength));
        }
        var routes = new List<ExportRoute>();
        foreach (var route in _shownRoutes)
        {
            var steps = new (ExportDash Dash, bool Dim)[Math.Max(0, route.Nodes.Length - 1)];
            for (int step = 0; step < steps.Length; step++) steps[step] = StepLook(graph, route.Nodes[step], route.Nodes[step + 1], open);
            routes.Add(new ExportRoute(Rgb(RouteColour(route.Number)), [.. route.Nodes.Select(node => graph.Ids[node])], [.. steps.Select(s => s.Dash)], [.. steps.Select(s => s.Dim)]));
        }
        var rings = new List<ExportRing>();
        if (settings.ExplorerArrangement == "distance" && !RoutesAlone && ReferenceEquals(_ringsOf, graph))
        {
            int most = settings.ExplorerDepthLimit ? settings.ExplorerDepth : int.MaxValue;
            foreach (var ring in _rings)
                if (ring.Distance <= most) rings.Add(new ExportRing(ring.Distance, ring.Outer + RingEdge));
        }
        return new ExportGraph(graph.Center >= 0 ? graph.Ids[graph.Center] : 0, maps, links, routes, rings, DrawLinks: !RoutesAlone);
    }
}
