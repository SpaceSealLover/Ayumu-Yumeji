using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private bool[]? _hidden;
    private string?[] _hiddenText = [];
    private (MapGraph? Graph, bool On, IPageState? State, int SaveVersion, int Center, int Depth) _hiddenOf;
    private int _hiddenVersion, _namesVersion;
    private string[] _labels = [], _captions = [];
    private (MapGraph? Graph, int Translation) _labelsOf;

    private void MakeHidden(MapGraph graph)
    {
        var settings = work.Settings;
        var state = settings.ExplorerHideSpoilers ? UsedState ?? work.Save : null;
        int depth = settings.ExplorerDepthLimit ? settings.ExplorerDepth : -1;
        var now = (graph, settings.ExplorerHideSpoilers, state, state == null ? 0 : work.SaveVersion, graph.Center, depth);
        if (_hiddenOf == now) return;
        (_hiddenOf, _hiddenVersion, _namesVersion) = (now, _hiddenVersion + 1, _namesVersion + 1);
        if (!settings.ExplorerHideSpoilers)
        {
            (_hidden, _hiddenText) = (null, []);
            return;
        }
        bool[]? open = state == null ? null : ReferenceEquals(state, UsedState) ? OpenWays(graph) : graph.Open(state);
        int from = state == null ? -1 : work.Save is { } save && graph.NodeOf(save.MapId) is >= 0 and int at ? at : graph.Center;
        _hidden = Spoilers.Hidden(graph, from, open, depth);
        _hiddenText = new string?[graph.Count];
        for (int node = 0; node < graph.Count; node++)
            if (_hidden[node]) _hiddenText[node] = graph.Ids[node].ToString("0000");
    }

    private void MakeLabels(MapGraph graph)
    {
        if (_labelsOf == (graph, work.TranslationVersion)) return;
        (_labelsOf, _namesVersion) = ((graph, work.TranslationVersion), _namesVersion + 1);
        (_labels, _captions) = (new string[graph.Count], new string[graph.Count]);
        for (int node = 0; node < graph.Count; node++)
        {
            string name = work.MapName(graph.Names[node]);
            _labels[node] = name.Length == 0 ? graph.Ids[node].ToString("0000") : $"{graph.Ids[node]:0000} {name}";
            _captions[node] = name.Length > 0 ? name : _labels[node];
        }
        foreach (var route in _allRoutes) (route.Row, route.Steps) = (null, null);
    }

    private bool IsHidden(int node) => _hidden != null && (uint)node < (uint)_hidden.Length && _hidden[node];

    private string Name(MapGraph graph, int node) =>
        IsHidden(node) ? _hiddenText[node]! : ReferenceEquals(_labelsOf.Graph, graph) ? _labels[node] : graph.Label(node);

    private string ShownCaption(MapGraph graph, int node) =>
        IsHidden(node) ? _hiddenText[node]! : ReferenceEquals(_labelsOf.Graph, graph) ? _captions[node] : graph.Caption(node);

    private string Caption(MapGraph graph, int node) => IsHidden(node) ? _hiddenText[node]! : graph.Caption(node);
}
