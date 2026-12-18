using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private sealed record Compared(string Folder, GraphDiff Diff, int GameVersion);

    private readonly Background<Compared> _comparing = new();
    private Compared? _compared;
    private string _comparingFolder = "";

    private static readonly uint[] ChangeColours = [Hex(0x2F7DFF), Hex(0xE8332A), Hex(0xF2A900)];
    private const int LinkAdded = 0, LinkRemoved = 1, LinkChanged = 2;

    private void ForgetCompare()
    {
        _comparing.Cancel();
        work.EndProgress(_comparing);
        (_compared, _comparingFolder, _changesOf, _compareLinesOf) = (null, "", default, default);
        _changes.Clear();
        foreach (var lines in _compareLines) lines.Clear();
    }

    private void Compare(MapGraph graph)
    {
        if (work.Game is not { } game || !NativeDialogs.PickFolder(Path.GetDirectoryName(game.Folder.TrimEnd('\\', '/')), out string path)) return;
        if (!Game.LooksLikeGame(path))
        {
            work.Log.LogError($"Could not compare with {path}: it is not a game folder.");
            return;
        }
        if (string.Equals(Path.GetFullPath(path).TrimEnd('\\', '/'), Path.GetFullPath(game.Folder).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
        {
            work.Log.LogError("Could not compare with the game that is open. Pick another version's folder.");
            return;
        }
        int version = work.GameVersion;
        _comparingFolder = path;
        _comparing.Start((cancel, progress) =>
        {
            var other = Game.Open(path, readOnly: true);
            var snapshot = GameSnapshot.Take(other);
            var index = GameIndex.Build(snapshot, progress, cancel);
            var there = MapGraph.Build(snapshot, index, cancel);
            return new Compared(path, GraphCompare.Compare(graph, there, cancel), version);
        });
    }

    public void Frame()
    {
        if (work.Game == null && _comparing.Running)
        {
            _comparing.Cancel();
            work.EndProgress(_comparing);
            return;
        }
        if (_comparing.TryTake(out var made, out var error))
        {
            work.EndProgress(_comparing);
            if (made == null) work.Log.LogError($"Could not compare with {_comparingFolder}: {error?.Message}");
            else
            {
                _compared = made;
                var diff = made.Diff;
                work.Log.Log($"Compared with {made.Folder}: {Words.Counted(diff.Added.Length, "link")} added, {Words.Counted(diff.Removed.Length, "link")} removed, " +
                             $"{Words.Counted(diff.Changed.Length, "link")} changed, {Words.Counted(diff.OnlyHere.Length, "map")} only in this version and {Words.Counted(diff.OnlyThere.Length, "map")} only in the other.");
            }
        }
        else if (_comparing.Progress is var (done, total)) work.ShowProgress(_comparing, done, total, "Comparing versions");
        else if (!_comparing.Running) work.EndProgress(_comparing);
    }

    private readonly record struct ChangeLink(int A, int B, int Kind, ExportDash Dash, bool Forth, bool Back);
    private readonly List<ChangeLink> _changes = [];
    private (MapGraph? Graph, Compared? Of) _changesOf;

    private void MakeChanges(MapGraph graph)
    {
        if (_changesOf == (graph, _compared)) return;
        _changesOf = (graph, _compared);
        _changes.Clear();
        if (_compared is not { } compared) return;
        void Add(LinkState[] states, int kind)
        {
            foreach (var state in states)
                if (graph.NodeOf(state.A) is >= 0 and int a && graph.NodeOf(state.B) is >= 0 and int b)
                    _changes.Add(new ChangeLink(a, b, kind, ExportWay.DashOf(state.Kind, false), state.Forth, state.Back));
        }
        Add(compared.Diff.Changed, LinkChanged);
        Add(compared.Diff.Removed, LinkRemoved);
        Add(compared.Diff.Added, LinkAdded);
    }

    private bool Beyond(int a, int b, float left, float right, float top, float bottom) =>
        (_x[a] < left && _x[b] < left) || (_x[a] > right && _x[b] > right) || (_y[a] < top && _y[b] < top) || (_y[a] > bottom && _y[b] > bottom);

    private void DrawChanges(ImDrawListPtr dl, float arrow, Func<int, Vector2> at, Func<int, Vector2, Vector2, Vector2> leave,
                             float left, float right, float top, float bottom)
    {
        if (_compared == null || !work.Settings.ExplorerChanges) return;
        foreach (var change in _changes)
        {
            int a = change.A, b = change.B;
            if (!_shown[a] || !_shown[b] || !work.Settings.ExplorerLinkKinds[(int)change.Dash]) continue;
            if (Beyond(a, b, left, right, top, bottom)) continue;
            Vector2 from = at(a), to = at(b);
            if ((to - from).LengthSquared() < 9f) continue;
            Vector2 tail = leave(a, from, to), head = leave(b, to, from);
            if (Vector2.Dot(head - tail, to - from) <= 0f) continue;
            bool forth = change.Forth, back = change.Back;
            Link(dl, forth || !back ? tail : head, forth || !back ? head : tail, 2f, ChangeColours[change.Kind], forth != back ? MathF.Max(arrow, 7f) : 0f, change.Dash);
        }
    }

    private readonly record struct CompareLine(int A, int B, string Label);
    private readonly List<CompareLine>[] _compareLines = [[], [], []];
    private readonly List<(int Node, string Label)> _onlyHere = [];
    private readonly List<string> _onlyThere = [];
    private readonly List<int>[] _compareShown = [[], [], []];
    private readonly List<int> _onlyHereShown = [], _onlyThereShown = [];
    private readonly string[] _compareFilters = ["", "", ""];
    private string _onlyHereFilter = "", _onlyThereFilter = "";
    private (MapGraph? Graph, Compared? Of, int Hidden) _compareLinesOf;

    private void MakeCompareLines(MapGraph graph)
    {
        if (_compareLinesOf == (graph, _compared, _namesVersion)) return;
        _compareLinesOf = (graph, _compared, _namesVersion);
        foreach (var lines in _compareLines) lines.Clear();
        _onlyHere.Clear();
        _onlyThere.Clear();
        if (_compared is not { } compared) return;
        var diff = compared.Diff;
        var there = diff.OnlyThere.ToDictionary(map => map.Map, map => map.Label);
        string Of(int map, int node) => node >= 0 ? Name(graph, node) : there.GetValueOrDefault(map, map.ToString("0000"));
        void Fill(LinkState[] states, int kind)
        {
            foreach (var state in states)
            {
                int a = graph.NodeOf(state.A), b = graph.NodeOf(state.B);
                _compareLines[kind].Add(new CompareLine(a, b, $"{Of(state.A, a)}  to  {Of(state.B, b)}"));
            }
        }
        Fill(diff.Added, LinkAdded);
        Fill(diff.Removed, LinkRemoved);
        Fill(diff.Changed, LinkChanged);
        foreach (int map in diff.OnlyHere)
            if (graph.NodeOf(map) is >= 0 and int node) _onlyHere.Add((node, Name(graph, node)));
        foreach (var (_, label) in diff.OnlyThere) _onlyThere.Add(label);
    }

    private static readonly string[] ChangeHeads = ["Links added", "Links removed", "Links changed"], ChangeIds = ["links_added", "links_removed", "links_changed"];

    private void DrawCompare(MapGraph graph)
    {
        if (_compared is not { } compared) return;
        MakeCompareLines(graph);
        ImGui.SeparatorText("Compared with another version");
        ImGui.PushTextWrapPos(0f);
        ImGui.TextUnformatted(compared.Folder);
        ImGui.PopTextWrapPos();
        if (compared.GameVersion != work.GameVersion) Wrapped("This version has changed since. Compare again to bring the lists up to date.");
        if (ImGui.Button("Stop comparing")) (_compared, _comparingFolder) = (null, "");
        if (_compared == null) return;

        var dl = ImGui.GetWindowDrawList();
        float side = ImGui.GetTextLineHeight(), gap = ImGui.GetStyle().ItemInnerSpacing.X, wide = Em(1.6f);
        for (int kind = 0; kind < 3; kind++)
        {
            var lines = _compareLines[kind];
            Vector2 at = ImGui.GetCursorScreenPos();
            float middle = Whole(at.Y + ImGui.GetFrameHeight() * 0.5f);
            Link(dl, new Vector2(at.X, middle), new Vector2(at.X + wide, middle), 2f, ChangeColours[kind], 0f);
            ImGui.SetCursorScreenPos(at + new Vector2(wide + gap + (lines.Count == 0 ? ImGui.GetTreeNodeToLabelSpacing() : 0f), 0f));
            ImGui.AlignTextToFramePadding();
            if (lines.Count == 0)
            {
                ColoredText(Gray, $"{ChangeHeads[kind]} (0)");
                continue;
            }
            if (!Folded($"{ChangeHeads[kind]} ({lines.Count})", ChangeIds[kind], lines.Count, i => lines[i].Label, ref _compareFilters[kind], _compareShown[kind])) continue;
            DrawCompareLines(graph, lines, kind);
        }
        if (_onlyHere.Count > 0 && Folded($"Maps only in this version ({_onlyHere.Count})", "only_here", _onlyHere.Count, i => _onlyHere[i].Label, ref _onlyHereFilter, _onlyHereShown))
            Others(graph, _onlyHere, "##only_here", _onlyHereShown);
        else if (_onlyHere.Count == 0)
            ColoredText(Gray, "No map is only in this version.");
        if (_onlyThere.Count > 0 && Folded($"Maps only in the other version ({_onlyThere.Count})", "only_there", _onlyThere.Count, i => _onlyThere[i], ref _onlyThereFilter, _onlyThereShown))
        {
            var clipper = ImGui.ImGuiListClipper();
            clipper.Begin(_onlyThereShown.Count);
            while (clipper.Step())
                for (int row = clipper.DisplayStart; row < clipper.DisplayEnd; row++) TextFitted(_onlyThere[_onlyThereShown[row]]);
            clipper.End();
            clipper.Destroy();
        }
        else if (_onlyThere.Count == 0)
            ColoredText(Gray, "No map is only in the other version.");
    }

    private void DrawCompareLines(MapGraph graph, List<CompareLine> lines, int kind)
    {
        var shown = _compareShown[kind];
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(shown.Count);
        while (clipper.Step())
            for (int row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
            {
                var line = lines[shown[row]];
                ImGui.PushID(shown[row]);
                if (ImGui.Selectable("##change"))
                {
                    int first = line.A >= 0 ? line.A : line.B;
                    if (first >= 0) Select(graph, first);
                    if (line.A >= 0 && line.B >= 0) ShowAll([line.A, line.B]);
                }
                ImGui.SameLine(0, 0);
                TextFitted(line.Label);
                ImGui.PopID();
            }
        clipper.End();
        clipper.Destroy();
    }
}
