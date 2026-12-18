using System.Diagnostics;
using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab(Workspace work, string configDir) : ITab
{
    public string Title => "Explorer";

    private Game? _game;
    private GameIndex? _index;
    private MapGraph? _graph;
    private string _folder = "";

    private float[] _linkX = [], _linkY = [];
    private bool _placed;
    private Dictionary<int, (float X, float Y, bool Linked)>? _saved;
    private float[] _ringX = [], _ringY = [];
    private MapArrangement.Ring[] _rings = [];
    private MapGraph? _ringsOf;

    private sealed record Arranged(MapGraph Graph, float[] X, float[] Y, float Progress, bool Done, double Seconds);
    private CancellationTokenSource? _arranging;
    private volatile Arranged? _arranged;
    private Arranged? _taken;
    private float _progress = -1f;

    private ExplorerThumbnails? _thumbnails;

    private readonly FloatingPane _floatingPane = new("Properties###explorer_pane_float", "##explorer_pane", right: true, rows: true);

    private int _selected, _routeFrom;
    private int _centerMap;

    private readonly List<int> _history = [];
    private int _historyAt = -1, _stepped;
    private const int MostHistory = 200;

    public void Dispose() => Forget();

    private void Forget()
    {
        ForgetMarks();
        ForgetCompare();
        _arranging?.Cancel();
        _arranging = null;
        _thumbnails?.Dispose();
        _thumbnails = null;
        (_game, _index, _graph, _ringsOf, _saved, _arranged, _taken) = (null, null, null, null, null, null, null);
        (_placed, _progress, _selected, _routeFrom, _hover, _centerMap) = (false, -1f, 0, 0, -1, 0);
        _history.Clear();
        (_historyAt, _stepped, _previewRoute) = (-1, 0, null);
        (_fit, _follow, _move, _glide) = (true, false, null, null);
        (_styled, _open, _openOf, _linksOf, _connectedOf, _nearFor) = (null, null, default, default, default, default);
        ForgetRoutes();
        (_wasAlone, _viewBefore) = (false, null);
        _foundOf = (null, "");
        _found.Clear();
        _find = "";
    }

    public void Draw()
    {
        var game = work.Game;
        if (game == null)
        {
            Forget();
            ColoredText(Gray, "Open a game on the Game tab first.");
            return;
        }
        if (work.Index is null)
        {
            ColoredText(Gray, work.IndexBuilding ? "The game's maps are still being read." : "The game's maps could not be read.");
            return;
        }
        UseGame(game);
        if (work.Graph is { } made && !ReferenceEquals(made, _graph)) Rebuild(work.GraphIndex!, made);
        else if (_graph == null)
        {
            ColoredText(Gray, work.GraphFailed ? "The map graph could not be made. The log says why." : "The game's maps are still being read.");
            return;
        }
        var graph = _graph!;
        Relink(graph);
        ReadPalette();
        MakeHidden(graph);
        MakeLabels(graph);
        TakeArranged(graph);
        Find(graph);
        TakeAsked(graph);

        var settings = work.Settings;
        if (_thumbnails != null && (!settings.ExplorerThumbnails || _thumbnails.Whole != settings.ExplorerWholeMaps))
        {
            _thumbnails.Dispose();
            _thumbnails = null;
        }
        if (_thumbnails == null && settings.ExplorerThumbnails && graph.Count > 0)
        {
            _thumbnails = new ExplorerThumbnails(game, settings.ExplorerWholeMaps, _folder, work.Log);
            _thumbnails.Sync(graph);
        }
        _thumbnails?.Frame(settings.LargePictures);

        var style = ImGui.GetStyle();
        float avail = ImGui.GetContentRegionAvail().X;
        const float splitter = 6f;
        float least = Em(15f), pane = Em(22f);
        bool floating = settings.SidePanes == "floating";
        if (settings.ExplorerPaneWidth <= 0f) settings.ExplorerPaneWidth = Math.Clamp(avail * 0.27f, pane, Em(25f));
        settings.ExplorerPaneWidth = Math.Clamp(settings.ExplorerPaneWidth, pane, MathF.Max(pane, avail * 0.5f));
        float left = floating ? 0f : MathF.Max(least, avail - settings.ExplorerPaneWidth - splitter - style.ItemSpacing.X * 2f);

        ImGui.BeginChild("##explorer_graph", new Vector2(left, 0), ImGuiChildFlags.None, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        DrawToolbar(graph);
        if (floating)
        {
            Vector2 min = ImGui.GetCursorScreenPos();
            _floatingPane.Place(ref settings.ExplorerPaneFloat, ref settings.ExplorerPaneStuck, settings.ExplorerPaneWidth, min, min + ImGui.GetContentRegionAvail(), new Vector2(pane, Em(8f)));
        }
        DrawCanvas(graph, floating ? [_floatingPane.Rect] : []);
        ImGui.EndChild();
        if (!floating)
        {
            ImGui.SameLine();
            settings.ExplorerPaneWidth -= Splitter("##explorer_split", new Vector2(splitter, ImGui.GetContentRegionAvail().Y), sideBySide: true, wholeLine: true);
            ImGui.SameLine();
            BeginRowChild("##explorer_pane");
            DrawTabs(game, graph);
            ImGui.EndChild();
        }
        else if (_floatingPane.Begin(ref settings.ExplorerPaneFloat, settings.ExplorerPaneStuck, ref settings.ExplorerPaneWidth))
        {
            DrawTabs(game, graph);
            _floatingPane.End();
        }
        Keys(graph);
        Remember();
        WriteMarks(force: false);
    }

    private void Keys(MapGraph graph)
    {
        var io = ImGui.GetIO();
        if (ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel)) return;
        if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.F, false)) _findFocus = true;
        if ((io.KeyAlt && ImGui.IsKeyPressed(ImGuiKey.LeftArrow, false)) || ImGui.IsMouseClicked((ImGuiMouseButton)3)) Step(graph, -1);
        else if ((io.KeyAlt && ImGui.IsKeyPressed(ImGuiKey.RightArrow, false)) || ImGui.IsMouseClicked((ImGuiMouseButton)4)) Step(graph, 1);
        if (io.WantTextInput) return;
        if (io.KeyAlt)
        {
            if (ImGui.IsKeyPressed(ImGuiKey.C, false)) ShowConnections(outward: false, inward: true);
            return;
        }
        if (io.KeyCtrl)
        {
            if (ImGui.IsKeyPressed(ImGuiKey.R, false)) TickAll(!work.Settings.ExplorerTickAll);
            if (ImGui.IsKeyPressed(ImGuiKey.C, false)) ShowConnections(outward: true, inward: false);
            return;
        }
        if (ImGui.IsKeyPressed(ImGuiKey.F, false)) (_fit, _fitGlides) = (true, true);
        if (ImGui.IsKeyPressed(ImGuiKey.Home, false) && _graph is { } shown) Reveal(shown.Center, always: true);
        if (ImGui.IsKeyPressed(ImGuiKey.R, false) && (_shownRoutes.Count > 0 || _onlyRoutes)) (_onlyRoutes, _onlyConnections) = (!_onlyRoutes, false);
        if (ImGui.IsKeyPressed(ImGuiKey.C, false)) ShowConnections(outward: true, inward: true);
        if (ImGui.IsKeyPressed(ImGuiKey.S, false) && graph.NodeOf(_selected) is >= 0 and int start) SetCenter(_selected, start != graph.Center);
        if (ImGui.IsKeyPressed(ImGuiKey.D, false) && _selected != 0) SetDebugRoom(_selected, !_marks.IsDebugRoom(_selected));
        if (ImGui.IsKeyPressed(ImGuiKey.B, false) && graph.NodeOf(_selected) >= 0) SetBookmark(_selected, !_marks.IsBookmarked(_selected));
    }

    private void ShowConnections(bool outward, bool inward)
    {
        if (_onlyConnections && _connectionsOut == outward && _connectionsIn == inward) _onlyConnections = false;
        else if (_selected != 0 || _onlyConnections) (_onlyConnections, _onlyRoutes, _connectionsOut, _connectionsIn) = (true, false, outward, inward);
    }

    private void UseGame(Game game)
    {
        if (ReferenceEquals(game, _game)) return;
        Forget();
        _game = game;
        _folder = Path.Combine(configDir, "explorer", work.GameKey);
        _saved = ExplorerMarks.ReadArrangement(_folder);
        _centerMap = ExplorerMarks.ReadCenter(_folder);
        _marks = ExplorerMarks.Read(_folder);
        _data = work.Data;
        _data.ApplyShared(_marks);
    }

    private void Remember()
    {
        if (_selected == 0 || _selected == _stepped || (_historyAt >= 0 && _history[_historyAt] == _selected)) return;
        _stepped = 0;
        _history.RemoveRange(_historyAt + 1, _history.Count - _historyAt - 1);
        _history.Add(_selected);
        if (_history.Count > MostHistory) _history.RemoveAt(0);
        _historyAt = _history.Count - 1;
    }

    private bool CanStep(int by) => by < 0 ? (_selected == 0 && _historyAt >= 0) || _historyAt > 0 : _historyAt < _history.Count - 1;

    private void Step(MapGraph graph, int by)
    {
        if (!CanStep(by)) return;
        bool moving = by > 0 || _selected != 0;
        while (true)
        {
            if (moving)
            {
                if (by < 0 ? _historyAt <= 0 : _historyAt >= _history.Count - 1) return;
                _historyAt += by;
            }
            moving = true;
            int map = _history[_historyAt];
            if (graph.NodeOf(map) is not (>= 0 and int node)) continue;
            (_selected, _stepped) = (map, map);
            Reveal(node);
            return;
        }
    }

    private void TakeAsked(MapGraph graph)
    {
        if (!work.Asks.Take(out ExplorerAsk asked)) return;
        if (asked.From != 0 && graph.NodeOf(asked.From) is >= 0 and int from) _routeFrom = from == graph.Center ? 0 : graph.Ids[from];
        if (asked.Select != 0 && graph.NodeOf(asked.Select) is >= 0 and int node)
        {
            Select(graph, node);
            _focusPane = true;
        }
        if (asked.OnlyRoutes) (_onlyRoutes, _onlyConnections) = (true, false);
    }

    private bool _focusPane;

    public bool IsCenter(int map)
    {
        if (work.Game is not { } game) return false;
        UseGame(game);
        return map == (_centerMap != 0 ? _centerMap : game.Tree.StartMap);
    }

    public void SetCenter(int map, bool on)
    {
        if (work.Game is not { } game) return;
        UseGame(game);
        _centerMap = on && map != game.Tree.StartMap ? map : 0;
        if (_graph is { } graph)
        {
            graph.SetCenter(_centerMap != 0 && graph.NodeOf(_centerMap) is >= 0 and int node ? node : graph.Start);
            DistancesChanged(graph);
        }
        WriteMark(ExplorerMarks.CenterFile, _centerMap == 0 ? "" : ExplorerMarks.CenterText(_centerMap));
    }

    private const string DebugRoomHelp = "Only reachable in a test play, so routes and distances from the Start/Center don't go through it. D";
    private const string CenterHelp = "Routes start from it and distances are counted from it. Only one map can be the Start/Center; turning it off moves it back to the map a new game starts on. S";
    private const string BookmarkHelp = "Marks the map on the graph and adds it to the Bookmarks list. B";

    public bool IsDebugRoom(int map)
    {
        if (work.Game is not { } game) return false;
        UseGame(game);
        return _marks.IsDebugRoom(map);
    }

    public ExplorerMarks Marks()
    {
        if (work.Game is { } game) UseGame(game);
        return _marks;
    }

    public void KeepingMarks(Action change)
    {
        Marks();
        change();
        NotesChanged();
        WriteMarks(force: true);
    }

    public void SetDebugRoom(int map, bool on)
    {
        if (work.Game is not { } game) return;
        UseGame(game);
        _marks.SetDebugRoom(map, on);
        DebugRoomsChanged();
    }

    private void ClearDebugRooms()
    {
        _marks.ClearDebugRooms();
        DebugRoomsChanged();
    }

    private void DebugRoomsChanged()
    {
        NotesChanged();
        WriteMarks(force: true);
        if (_graph is not { } graph) return;
        graph.SetDebugRooms(_marks.DebugRooms);
        DistancesChanged(graph);
    }

    private void DistancesChanged(MapGraph graph)
    {
        (_routesOf, _paneOf, _overviewOf, _hiddenOf, _styled, _ringsOf, _blocks, _linksOf) = (default, default, default, default, null, null, default, default);
        if (work.Settings.ExplorerArrangement is "distance" or "levels" or "branches" && _x.Length == graph.Count)
        {
            _glide = ((float[])_x.Clone(), (float[])_y.Clone(), ImGui.GetTime());
            (_fit, _fitGlides) = (true, true);
        }
    }

    private void Rebuild(GameIndex index, MapGraph graph)
    {
        var before = _placed && _progress < 0f ? _graph : null;
        graph.SetDebugRooms(_marks.DebugRooms);
        if (_centerMap != 0 && graph.NodeOf(_centerMap) is >= 0 and int center) graph.SetCenter(center);
        (_index, _graph) = (index, graph);
        _hover = -1;
        _glide = null;
        _arranging?.Cancel();
        _arranging = null;
        _progress = -1f;

        float[] wasX = _linkX, wasY = _linkY;
        Func<int, (float X, float Y, bool Linked)?>? places =
            before != null ? map => before.NodeOf(map) is >= 0 and int node ? (wasX[node], wasY[node], before.Groups[node] >= 0) : null
            : _saved is { } saved ? map => saved.TryGetValue(map, out var place) ? place : null
            : null;
        bool written = before == null && _saved is { } file && file.Count == graph.Count;
        for (int node = 0; written && node < graph.Count; node++)
            written = _saved!.TryGetValue(graph.Ids[node], out var place) && place.Linked == graph.Groups[node] >= 0;
        if (before != null && before.Ids.AsSpan().SequenceEqual(graph.Ids) && SameLinked(before, graph)) (_placed, written) = (true, true);
        else if (places != null && MapArrangement.Kept(graph, places) is { } kept) (_linkX, _linkY, _placed) = (kept.X, kept.Y, true);
        else
        {
            _placed = false;
            if (graph.Count > 0) Arrange(graph);
        }
        _saved = null;
        if (_placed && !written) WritePlaces(graph, _linkX, _linkY);
        _thumbnails?.Sync(graph);
    }

    private static bool SameLinked(MapGraph a, MapGraph b)
    {
        for (int node = 0; node < a.Count; node++)
            if (a.Groups[node] >= 0 != b.Groups[node] >= 0) return false;
        return true;
    }

    private void Arrange(MapGraph graph)
    {
        _arranging?.Cancel();
        var cancel = _arranging = new CancellationTokenSource();
        (_progress, _follow) = (0f, true);
        var log = work.Log;
        _ = Task.Run(() =>
        {
            long began = Stopwatch.GetTimestamp();
            try
            {
                MapArrangement.ByLinks(graph, (x, y, progress) =>
                {
                    if (!cancel.IsCancellationRequested)
                        _arranged = new Arranged(graph, x, y, progress, progress >= 1f, Stopwatch.GetElapsedTime(began).TotalSeconds);
                }, cancel.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { log.LogError("Could not arrange the maps: " + ex.Message); }
        });
    }

    private void TakeArranged(MapGraph graph)
    {
        if (_arranged is not { } arranged || ReferenceEquals(arranged, _taken)) return;
        _taken = arranged;
        if (!ReferenceEquals(arranged.Graph, graph)) return;
        (_linkX, _linkY, _placed) = (arranged.X, arranged.Y, true);
        _progress = arranged.Done ? -1f : arranged.Progress;
        if (!arranged.Done) return;
        _arranging = null;
        _fit |= _follow;
        WritePlaces(graph, _linkX, _linkY);
        if (arranged.Seconds >= 0.1) work.Log.Log($"Arranged {Words.Counted(graph.Count, "map")} for the Explorer in {arranged.Seconds:0.0} s.");
    }

    private void WritePlaces(MapGraph graph, float[] x, float[] y) => WriteMark(ExplorerMarks.ArrangementFile, ExplorerMarks.ArrangementText(graph, x, y));

    private static readonly string[] Arrangements = ["Links", "Levels", "Distance from the Start/Center", "Branches from the Start/Center", "Map tree", "Folders"],
                                     ArrangementKeys = ["links", "levels", "distance", "branches", "tree", "folders"];
    private static readonly string[] Colours = ["None", "Distance from the Start/Center", "Folder"], ColourKeys = ["none", "distance", "folder"];
    private static readonly string[] LinkKinds = ["All", "Two-way", "One-way"], LinkKeys = ["all", "two-way", "one-way"];
    private static readonly string[] Unreached = ["Show", "Dim", "Hide"], UnreachedKeys = ["show", "dim", "hide"];

    private void DrawToolbar(MapGraph graph)
    {
        var settings = work.Settings;
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X, square = ImGui.GetFrameHeight();
        var row = new OptionRow(style.ItemSpacing.X);

        row.Place(square * 2f + inner);
        ImGui.BeginDisabled(!CanStep(-1));
        if (Glyphs.Square("<##explorer_back", Glyph.Back, "Back  Alt+Left", square)) Step(graph, -1);
        ImGui.EndDisabled();
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(!CanStep(1));
        if (Glyphs.Square(">##explorer_forward", Glyph.Forward, "Forward  Alt+Right", square)) Step(graph, 1);
        ImGui.EndDisabled();

        float arrangement = ComboWidth(Arrangements);
        row.Place(TextWidth("Arrangement") + inner + arrangement);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Arrangement");
        ImGui.SameLine(0, inner);
        if (Pick("##arrangement", ref settings.ExplorerArrangement, Arrangements, ArrangementKeys, arrangement) && _placed)
        {
            _glide = ((float[])_x.Clone(), (float[])_y.Clone(), ImGui.GetTime());
            _fit = true;
        }

        row.Place(Glyphs.Width("Arrange again", Glyph.Refresh));
        ImGui.BeginDisabled(settings.ExplorerArrangement != "links" || _progress >= 0f || graph.Count == 0);
        if (Glyphs.Button("Arrange again", Glyph.Refresh)) Arrange(graph);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip("Lays out all the maps again.");

        row.Place(square * 2f + inner * 3f + Glyphs.Width("Fit", Glyph.Fit) + Glyphs.Width("Go to Start/Center", Glyph.Home));
        if (Glyphs.Square("-##explorer_out", Glyph.ZoomOut, "Zoom out", square)) ZoomBy(1f / 1.5f, null);
        ImGui.SameLine(0, inner);
        if (Glyphs.Square("+##explorer_in", Glyph.ZoomIn, "Zoom in", square)) ZoomBy(1.5f, null);
        ImGui.SameLine(0, inner);
        if (Glyphs.Button("Fit", Glyph.Fit)) (_fit, _fitGlides) = (true, true);
        if (HelpHovered()) WrappedTooltip("Fits every shown map in the view. F");
        ImGui.SameLine(0, inner);
        if (Glyphs.Button("Go to Start/Center", Glyph.Home)) Reveal(graph.Center, always: true);
        if (HelpHovered()) WrappedTooltip("Moves the view to the Start/Center map. Home");

        row.Place(Glyphs.Width("Show...", Glyph.Show));
        if (Glyphs.Button("Show...", Glyph.Show)) ImGui.OpenPopup("##explorer_show");
        if (ImGui.BeginPopup("##explorer_show"))
        {
            float label = LabelWidth("Not reached from the Start/Center", "Thumbnails");
            float combo = MathF.Max(ComboWidth(Colours), ComboWidth(ThumbnailKinds));
            ImGui.Checkbox("Names", ref settings.ExplorerNames);
            FormLabel("Thumbnails", label);
            ImGui.BeginDisabled(!settings.ExplorerThumbnails);
            int kind = settings.ExplorerWholeMaps ? 1 : 0;
            ImGui.SetNextItemWidth(combo);
            if (ImGui.BeginCombo("##thumbnail_kind", ThumbnailKinds[kind]))
            {
                for (int i = 0; i < ThumbnailKinds.Length; i++)
                    if (ImGui.Selectable(ThumbnailKinds[i], i == kind)) settings.ExplorerWholeMaps = i == 1;
                ImGui.EndCombo();
            }
            ImGui.EndDisabled();
            FormLabel("Colour", label);
            Pick("##colour", ref settings.ExplorerColour, Colours, ColourKeys, combo);
            FormLabel("Links", label);
            Pick("##links", ref settings.ExplorerLinks, LinkKinds, LinkKeys, combo);
            FormLabel("Not reached from the Start/Center", label);
            Pick("##unreached", ref settings.ExplorerUnreached, Unreached, UnreachedKeys, combo);
            if (HelpHovered()) WrappedTooltip("Maps no link reaches from the Start/Center. Teleports whose map comes from variables may still reach them.");
            ImGui.Checkbox("Maps with no links", ref settings.ExplorerUnlinked);
            ImGui.Checkbox("Bookmarks and notes", ref settings.ExplorerShowMarks);
            if (HelpHovered()) WrappedTooltip("Marks the bookmarked maps on the graph, and shows a map's note where the mouse rests on it.");
            ImGui.Checkbox("Hide spoilers", ref settings.ExplorerHideSpoilers);
            if (HelpHovered())
                WrappedTooltip("Maps not reached yet show no name, picture, note, or route. With a save open that is every map it has no way to; without one, the maps not reached from the Start/Center or farther from it than Only maps up to.");
            ImGui.BeginDisabled(_compared == null);
            ImGui.Checkbox("Highlight changes", ref settings.ExplorerChanges);
            ImGui.EndDisabled();
            if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("Draws the links added, removed, and changed since the other version in their own colours.");
            bool limited = settings.ExplorerDepthLimit;
            int depth = settings.ExplorerDepth;
            ImGui.Checkbox("Only maps up to", ref settings.ExplorerDepthLimit);
            ImGui.SameLine(0, inner);
            ImGui.SetNextItemWidth(NumberWidth);
            if (ImGui.InputInt("##depth", ref depth, 0, 0)) settings.ExplorerDepth = Math.Clamp(depth, 0, Config.AppSettings.MostDepth);
            ImGui.SameLine(0, inner);
            ImGui.TextUnformatted("teleports from the Start/Center");
            if (limited != settings.ExplorerDepthLimit || (limited && depth != settings.ExplorerDepth)) (_fit, _fitGlides) = (true, true);
            ImGui.SeparatorText("Colours");
            DrawGradient(label);
            FormLabel("No way found", label);
            string unreached = settings.ExplorerUnreachedColour;
            if (ColourSquare("##unreached_colour", ref unreached)) settings.ExplorerUnreachedColour = unreached;
            if (ImGui.Button("Reset colours"))
                (settings.ExplorerGradient, settings.ExplorerUnreachedColour) = ([.. Config.AppSettings.DefaultGradient], Config.AppSettings.DefaultUnreached);
            ImGui.EndPopup();
        }

        row.Place(Glyphs.Width("Export...", Glyph.Export));
        ImGui.BeginDisabled(!CanExport(graph));
        if (Glyphs.Button("Export...", Glyph.Export)) Export(graph);
        ImGui.EndDisabled();

        row.Place(Glyphs.Width("Version compare...", Glyph.Compare));
        ImGui.BeginDisabled(_comparing.Running);
        if (Glyphs.Button("Version compare...", Glyph.Compare)) Compare(graph);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("Picks another folder of this game and lists the links that differ from this version's.");

        row.Place(Glyphs.Width("Thumbnails", Glyph.Picture));
        if (Glyphs.Button("Thumbnails", Glyph.Picture, filled: settings.ExplorerThumbnails)) settings.ExplorerThumbnails = !settings.ExplorerThumbnails;

        float routes = Glyphs.Width("Routes only", Glyph.Directions), connections = Glyphs.Width("Connections only", Glyph.Link);
        float outward = Glyphs.Width("Out", Glyph.Upload), inward = Glyphs.Width("In", Glyph.Download);
        row.Right(routes + connections + outward + inward + style.ItemSpacing.X * 3f);
        row.Place(routes);
        ImGui.BeginDisabled(_shownRoutes.Count == 0 && !_onlyRoutes);
        if (Glyphs.Button("Routes only", Glyph.Directions, filled: _onlyRoutes)) (_onlyRoutes, _onlyConnections) = (!_onlyRoutes, false);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("Shows only the maps on ticked routes, laid out from start to end. R");

        row.Place(connections);
        ImGui.BeginDisabled(_selected == 0 && !_onlyConnections);
        if (Glyphs.Button("Connections only", Glyph.Link, filled: _onlyConnections)) (_onlyConnections, _onlyRoutes) = (!_onlyConnections, false);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip("Shows only the selected map and the maps it leads to or that lead to it. White arrows go both ways with no conditions. Click another map to see its connections. C");
        ImGui.BeginDisabled(!_onlyConnections);
        row.Place(outward);
        if (DirectionButton("Out", Glyph.Upload, _connectionsOut, OutRoute) && (_connectionsIn || !_connectionsOut)) _connectionsOut = !_connectionsOut;
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("Yellow arrows to the maps it leads to. Ctrl+C");
        row.Place(inward);
        if (DirectionButton("In", Glyph.Download, _connectionsIn, InRoute) && (_connectionsOut || !_connectionsIn)) _connectionsIn = !_connectionsIn;
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("Cyan arrows from the maps that lead to it. Alt+C");
        ImGui.EndDisabled();
    }

    private bool DirectionButton(string label, Glyph glyph, bool on, int route)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, on ? RouteColour(route) : ImGui.GetColorU32(ImGuiCol.TextDisabled));
        bool pressed = Glyphs.Button(label, glyph);
        ImGui.PopStyleColor();
        return pressed;
    }

    private static readonly string[] ThumbnailKinds = ["Arrival screen", "Whole map"];

    private void DrawGradient(float label)
    {
        var stops = work.Settings.ExplorerGradient;
        var style = ImGui.GetStyle();
        float square = ImGui.GetFrameHeight(), inner = style.ItemInnerSpacing.X;
        FormLabel("Distance", label);
        float wide = MathF.Max(Em(10f), stops.Count * (square + inner) - inner);
        Vector2 at = ImGui.GetCursorScreenPos();
        if (ImGui.InvisibleButton("##gradient", new Vector2(wide, square)) && ImGui.IsMouseReleased(ImGuiMouseButton.Left))
        {
            float along = Math.Clamp((ImGui.GetIO().MousePos.X - at.X) / wide, 0f, 1f);
            uint colour = Shade(along);
            stops.Insert(Math.Min((int)(along * (stops.Count - 1)) + 1, stops.Count - 1), $"#{colour & 0xFF:X2}{colour >> 8 & 0xFF:X2}{colour >> 16 & 0xFF:X2}");
        }
        var dl = ImGui.GetWindowDrawList();
        for (int step = 0; step < (int)wide; step += 2)
            dl.AddRectFilled(new Vector2(at.X + step, at.Y + 3f), new Vector2(at.X + MathF.Min(step + 2, wide), at.Y + square - 3f), Shade(step / wide));
        HelpMarker("Click the bar to add a colour. Click a colour to change it; right-click it or press Delete to remove it.");
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + label);
        int gone = -1;
        for (int i = 0; i < stops.Count; i++)
        {
            if (i > 0) ImGui.SameLine(0, inner);
            string colour = stops[i];
            if (ColourSquare(Id("##stop", i.ToString()), ref colour)) stops[i] = colour;
            if ((ImGui.IsItemClicked(ImGuiMouseButton.Right) || DeleteOnItem()) && stops.Count > 2) gone = i;
        }
        if (gone >= 0) stops.RemoveAt(gone);
    }

    private static bool ColourSquare(string id, ref string colour)
    {
        int rgb = Convert.ToInt32(colour[1..], 16);
        var picked = new Vector3((rgb >> 16 & 0xFF) / 255f, (rgb >> 8 & 0xFF) / 255f, (rgb & 0xFF) / 255f);
        if (!ImGui.ColorEdit3(id, ref picked, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoLabel | ImGuiColorEditFlags.NoOptions)) return false;
        colour = $"#{(int)MathF.Round(picked.X * 255f):X2}{(int)MathF.Round(picked.Y * 255f):X2}{(int)MathF.Round(picked.Z * 255f):X2}";
        return true;
    }
}
