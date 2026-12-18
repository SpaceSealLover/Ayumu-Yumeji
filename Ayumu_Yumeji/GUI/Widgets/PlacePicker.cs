using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class PlacePicker
{
    private uint _for, _doneFor;
    private bool _open, _dialog;
    private string _title = "";
    private static int _made;
    private readonly string _id = "###place_picker" + ++_made;

    public int Node { get; private set; }
    public int X { get; private set; }
    public int Y { get; private set; }
    public int Direction { get; private set; } = -1;
    private string[] _directions = [];
    private bool _tree;
    private bool _areas;
    private bool _bounds, _dragging;
    private (int X, int Y) _from, _to;
    private readonly GridCursor _cursor = new();

    public (int Left, int Top, int Right, int Bottom) Bounds =>
        (Math.Min(_from.X, _to.X), Math.Min(_from.Y, _to.Y), Math.Max(_from.X, _to.X), Math.Max(_from.Y, _to.Y));

    private string _filter = "", _applied = "\0";
    private readonly List<MapInfo> _filtered = [], _listed = [];
    private readonly RowKeys _keys = new();
    private readonly Dictionary<(int Id, bool Changed), (float Room, string Label, bool Cut)> _labels = [];
    private bool _reveal;
    public bool TookEnter { get; private set; }

    private MapScene? _scene;
    private readonly SceneLoader _loader = new();
    private Game? _sceneGame;
    private int _sceneMap;
    private string? _problem;
    private readonly MapLens _view = new();
    private (MapEvent Event, EventPage? Page)[] _shown = [];
    private bool _toSquare, _fitWhole;
    private bool _moved;
    private string _line = "", _boundsLine = "";
    private (int Node, int X, int Y, int Version, int Translation) _lineOf = (-1, 0, 0, 0, 0);
    private (int Left, int Top, int Right, int Bottom) _boundsLineOf = (-1, 0, 0, 0);

    private void Set(int node, int x, int y, bool tree, bool areas, string[]? directions, int direction)
    {
        (Node, X, Y, _tree, _areas) = (node, x, y, tree, areas);
        (_bounds, _dragging) = (false, false);
        _directions = directions ?? [];
        Direction = _directions.Length > 0 ? Math.Clamp(direction, 0, _directions.Length - 1) : -1;
        (_filter, _applied, _reveal, _moved, TookEnter) = ("", "\0", true, false, false);
        _labels.Clear();
        Release();
    }

    public void Ask(uint field, string title, int node, int x, int y, bool tree = true, bool areas = false,
                    string[]? directions = null, int direction = 0)
    {
        (_for, _title, _open, _dialog) = (field, title, true, true);
        Set(node, x, y, tree, areas, directions, direction);
    }

    public void Start(int node, int x, int y, string[]? directions = null, int direction = 0)
    {
        _dialog = false;
        Set(node, x, y, tree: true, areas: false, directions, direction);
    }

    public void AskBounds(uint field, string title, int map, int left, int top, int right, int bottom)
    {
        (_for, _title, _open, _dialog) = (field, title, true, true);
        Set(map, left, top, tree: false, areas: false, null, 0);
        (_bounds, _from, _to) = (true, (left, top), (right, bottom));
    }

    public bool Took(uint field, out int node, out int x, out int y)
    {
        (node, x, y) = (Node, X, Y);
        if (field == 0 || _doneFor != field) return false;
        _doneFor = 0;
        return true;
    }

    public void Release()
    {
        _loader.Dispose();
        (_scene, _sceneGame, _sceneMap, _problem) = (null, null, 0, null);
    }

    public void Draw(Game game, Workspace work)
    {
        if (_open)
        {
            _open = false;
            ImGui.OpenPopup(_id);
        }
        var style = ImGui.GetStyle();
        float frame = ImGui.GetFrameHeight(), gap = style.ItemSpacing.Y, list = _tree ? Em(16f) + style.ItemSpacing.X : 0f;
        float under = Direction >= 0 ? frame * 3f + gap * 4f : frame * 2f + gap * 3f;
        Vector2 Around(Vector2 box) => DialogAround(new Vector2(list + box.X, box.Y + under));
        var least = new Vector2(Em(20f), Em(10f));
        if (!BeginResizable(Id(_title, _id), "place_picker", Around(Room(list, least)), Around(least), work.Settings.DialogSizes))
        {
            if (_dialog) Release();
            return;
        }
        var space = ImGui.GetContentRegionAvail();
        bool accept = Body(game, work, new Vector2(space.X - list, space.Y - under));
        ImGui.Spacing();
        var io = ImGui.GetIO();
        bool enter = (ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false)) &&
                     ImGui.IsWindowFocused() && (io.WantTextInput || !io.NavVisible) && !TookEnter;
        if (Theme.PrimaryButton("OK", DialogButton) || accept || enter)
        {
            _doneFor = _for;
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        CancelButton();
        ImGui.EndPopup();
    }

    public bool Body(Game game, Workspace work, Vector2? room = null)
    {
        var style = ImGui.GetStyle();
        float list = _tree ? Em(16f) : 0f;
        Vector2 box = room ?? Room(list, new Vector2(Em(8f)));
        TookEnter = false;
        if (_tree)
        {
            ImGui.BeginGroup();
            DrawTree(game, work, new Vector2(list, box.Y));
            ImGui.EndGroup();
            ImGui.SameLine();
        }
        bool accept = DrawMap(game, work, box);

        var at = (Node, X, Y, work.GameVersion, work.TranslationVersion);
        if (_lineOf != at) (_lineOf, _line) = (at, Node > 0 ? work.Text?.Place(Node, X, Y) ?? "" : "(none)");
        var bounds = Bounds;
        if (_bounds && _boundsLineOf != bounds)
            (_boundsLineOf, _boundsLine) = (bounds, BoundsLine(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom));
        float left = ImGui.GetCursorPosX();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(_bounds ? _boundsLine : _line);
        ImGui.SameLine();
        if (_tree) ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX(), left + list + style.ItemSpacing.X));
        var (zoomed, fitted) = MapLens.ZoomButtons("place_zoom", _view.Zoom,
            "Fit the map to the view. Scroll to zoom; drag with the right or middle button, or press Ctrl+arrow keys, to move.");
        if (zoomed != 0) _view.Step(zoomed);
        _fitWhole |= fitted;

        if (Direction >= 0)
        {
            FormLabel("Direction", LabelWidth("Direction"));
            for (int i = 0; i < _directions.Length; i++)
            {
                if (i > 0) ImGui.SameLine(0, Em(1.2f));
                if (ImGui.RadioButton(_directions[i], Direction == i)) Direction = i;
            }
        }
        return accept;
    }

    private static Vector2 Room(float list, Vector2 least)
    {
        var work = ImGui.GetMainViewport().WorkSize;
        return new(Math.Clamp(work.X - list - Em(6f), least.X, Em(38f)), Math.Clamp(work.Y - Em(16f), least.Y, Em(28f)));
    }

    internal static string BoundsLine(int left, int top, int right, int bottom) =>
        $"{CommandText.Square(left, top)} - {CommandText.Square(right, bottom)}";

    private static int MapOf(Game game, int node)
    {
        for (int guard = 0; guard < 16 && game.Tree.Maps.TryGetValue(node, out var info) && info.Type == 2; guard++) node = info.Parent;
        return node;
    }

    private void Pick(Game game, MapInfo info)
    {
        int node = _areas ? info.Id : MapOf(game, info.Id);
        if (node == Node) return;
        (Node, _moved) = (node, true);
    }

    private void DrawTree(Game game, Workspace work, Vector2 size)
    {
        ImGui.SetNextItemWidth(size.X);
        FilterBox("##place_filter", FittingHint("Filter by name or number", "Filter"), ref _filter);
        bool entered = EnterPressed();
        string filter = _filter.Trim();
        ImGui.BeginChild("##place_tree", new Vector2(size.X, size.Y - ImGui.GetFrameHeightWithSpacing()), ImGuiChildFlags.Borders | ImGuiChildFlags.NavFlattened);
        if (filter.Length > 0)
        {
            if (filter != _applied)
            {
                _applied = filter;
                MapsTab.FilterMaps(work, game, filter, _filtered);
            }
            if (_filtered.Count == 0) ColoredText(Gray, "No map matches.");
            if (entered)
            {
                TookEnter = true;
                if (_filtered.Count > 0) Pick(game, _filtered[0]);
            }
            _keys.Begin(_filtered.Count, row => MapsTab.NodeLabel(work, _filtered[row]));
            var clipper = ImGui.ImGuiListClipper();
            clipper.Begin(_filtered.Count);
            _keys.Include(clipper);
            while (clipper.Step())
                for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
                {
                    DrawLeaf(game, work, _filtered[i], reveal: false);
                    _keys.Row(i);
                }
            clipper.End();
            clipper.Destroy();
            _reveal = true;
        }
        else
        {
            _applied = "\0";
            _keys.Begin(_listed.Count, row => MapsTab.NodeLabel(work, _listed[row]));
            _listed.Clear();
            if (game.Tree.Maps.TryGetValue(0, out var root)) foreach (int child in root.Children) DrawNode(game, work, child);
            else
                foreach (var info in game.Tree.Maps.Values)
                {
                    DrawLeaf(game, work, info, _reveal);
                    Listed(info);
                }
            _reveal = false;
        }
        ImGui.EndChild();
    }

    private void Listed(MapInfo info)
    {
        _keys.Row(_listed.Count);
        _listed.Add(info);
    }

    private void DrawNode(Game game, Workspace work, int id)
    {
        if (!game.Tree.Maps.TryGetValue(id, out var info)) return;
        if (info.Children.Count == 0)
        {
            DrawLeaf(game, work, info, _reveal);
            Listed(info);
            return;
        }
        var flags = ImGuiTreeNodeFlags.OpenOnArrow | ImGuiTreeNodeFlags.OpenOnDoubleClick | ImGuiTreeNodeFlags.SpanAvailWidth;
        if (Node == id) flags |= ImGuiTreeNodeFlags.Selected;
        if (_reveal && MapsTab.IsAncestor(game, id, Node)) ImGui.SetNextItemOpen(true);
        string label = MapsTab.FittedNode(work, info, false, _labels, out bool cut);
        bool enter = EnterOn(label), gray = MapsTab.GrayIfNoFile(game, work, info);
        bool open = ImGui.TreeNodeEx(label, flags);
        if (gray) ImGui.PopStyleColor();
        MapsTab.WholeName(work, info, cut);
        if ((ImGui.IsItemClicked() && !ImGui.IsItemToggledOpen()) || enter) Pick(game, info);
        if (_reveal && Node == id) ImGui.SetScrollHereY(0.3f);
        Listed(info);
        if (!open) return;
        foreach (int child in info.Children) DrawNode(game, work, child);
        ImGui.TreePop();
    }

    private void DrawLeaf(Game game, Workspace work, MapInfo info, bool reveal)
    {
        var flags = ImGuiTreeNodeFlags.Leaf | ImGuiTreeNodeFlags.NoTreePushOnOpen | ImGuiTreeNodeFlags.SpanAvailWidth;
        if (Node == info.Id) flags |= ImGuiTreeNodeFlags.Selected;
        string label = MapsTab.FittedNode(work, info, false, _labels, out bool cut);
        bool enter = EnterOn(label), gray = MapsTab.GrayIfNoFile(game, work, info);
        ImGui.TreeNodeEx(label, flags);
        if (gray) ImGui.PopStyleColor();
        MapsTab.WholeName(work, info, cut);
        if (ImGui.IsItemClicked() || enter || ImGui.IsItemActivated()) Pick(game, info);
        if (reveal && Node == info.Id) ImGui.SetScrollHereY(0.3f);
    }

    private MapScene? Scene(Game game, Workspace work)
    {
        int id = MapOf(game, Node);
        if (!ReferenceEquals(_sceneGame, game) || _sceneMap != id)
        {
            Release();
            (_sceneGame, _sceneMap) = (game, id);
            _loader.Want(game, id, work.MapInMemory);
        }
        var scene = _loader.Scene();
        if (scene != null && !ReferenceEquals(scene, _scene)) (_toSquare, _shown) = (true, MapCanvas.Shown(scene.Map, work.Pages, editor: true, game.Database.Is2003));
        _scene = scene;
        _problem = _loader.Loading ? "Reading the map." : _loader.Problem;
        return _scene;
    }

    private bool DrawMap(Game game, Workspace work, Vector2 size)
    {
        Vector2 origin = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##place_map", size,
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonMiddle | ImGuiButtonFlags.EnableNav);
        if (_tree) ImGui.SetItemDefaultFocus();
        bool hovered = MouseOver(), active = ImGui.IsItemActive();
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(origin, origin + size, GameArt.Back);
        if (Scene(game, work) is not { } scene)
        {
            dl.PushClipRect(origin, origin + size, true);
            dl.AddText(origin + ImGui.GetStyle().WindowPadding, ImGui.GetColorU32(ImGuiCol.TextDisabled), _problem ?? "Pick a map from the list.");
            dl.PopClipRect();
            return false;
        }
        var map = scene.Map;
        bool keys = _cursor.Update(map.Width, map.Height, _bounds ? GridCursor.Shift.Stretches : GridCursor.Shift.Moves);
        var io = ImGui.GetIO();
        var extent = MapLens.Extent(map);
        if (_moved)
        {
            _moved = false;
            (X, Y) = (Math.Clamp(X, 0, map.Width - 1), Math.Clamp(Y, 0, map.Height - 1));
        }
        if (_toSquare && _bounds) (_toSquare, _fitWhole) = (false, true);
        if (_toSquare)
        {
            _toSquare = false;
            _cursor.Place(X, Y);
            float fit = MathF.Min(size.X / extent.X, size.Y / extent.Y);
            _view.Zoom = fit >= 2f ? 2f : fit >= 1.5f ? 1.5f : 1f;
            _view.Look(new Vector2(X * 16f + 8f, Y * 16f + 8f), size, extent);
        }
        if (_fitWhole)
        {
            _fitWhole = false;
            _view.Fit(size, extent);
        }
        _view.Move(origin, size, hovered, active);
        float z = _view.Zoom, tile = 16f * z;
        if (keys) _cursor.View(ref _view.Center, size * 0.5f / z);
        Vector2 topLeft = _view.TopLeft(origin, size, extent);
        Vector2 At(float x, float y) => topLeft + new Vector2(x, y) * z;

        dl.PushClipRect(origin, origin + size, true);
        _view.DrawMap(dl, scene, work.Settings, _shown, editor: true, origin, size, topLeft);

        if (_bounds)
        {
            (int X, int Y) on = (Math.Clamp((int)MathF.Floor((io.MousePos.X - topLeft.X) / tile), 0, map.Width - 1),
                                 Math.Clamp((int)MathF.Floor((io.MousePos.Y - topLeft.Y) / tile), 0, map.Height - 1));
            if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) (_dragging, _from, _to) = (true, on, on);
            else if (_dragging && ImGui.IsMouseDown(ImGuiMouseButton.Left)) _to = on;
            else _dragging = false;
            if (_cursor.Space)
            {
                (_from, _to) = ((_cursor.X, _cursor.Y), (_cursor.X, _cursor.Y));
                _cursor.Stretched = false;
            }
            else if (keys && _cursor.Stretched) (_from, _to) = ((_cursor.FromX, _cursor.FromY), (_cursor.X, _cursor.Y));
            var (left, top, right, bottom) = Bounds;
            MapCanvas.AreaFrame(dl, At(left * 16f, top * 16f), At(right * 16f + 16f, bottom * 16f + 16f));
            if (keys) GridCursor.Draw(dl, At(_cursor.X * 16f, _cursor.Y * 16f), At(_cursor.X * 16f + 16f, _cursor.Y * 16f + 16f));
            else
            {
                _cursor.Place(_to.X, _to.Y);
                (_cursor.FromX, _cursor.FromY, _cursor.Stretched) = (_from.X, _from.Y, true);
            }
            if (scene.Problem != null) MapCanvas.ViewNote(dl, origin, ImGui.GetColorU32(Yellow), scene.Problem);
            dl.PopClipRect();
            return _cursor.Enter;
        }

        var hover = hovered && !keys ? _view.SquareAt(io.MousePos, topLeft, map) : null;
        if (hover is { } under)
        {
            if (active && ImGui.IsMouseDown(ImGuiMouseButton.Left)) (X, Y) = under;
            if (under != (X, Y)) dl.AddOutline(At(under.X * 16f, under.Y * 16f), At(under.X * 16f + 16f, under.Y * 16f + 16f), Rgba(255, 255, 255, 110));
        }
        if (_cursor.Space || _cursor.Enter) (X, Y) = (_cursor.X, _cursor.Y);
        if (map.Holds(X, Y))
        {
            uint accent = ImGui.GetColorU32(Theme.AccentActive);
            Vector2 min = At(X * 16f, Y * 16f), max = min + new Vector2(tile);
            dl.AddOutline(min, max, accent);
            dl.AddOutline(min + Vector2.One, max - Vector2.One, accent);
            if (tile >= 8f) dl.AddOutline(min + new Vector2(2f), max - new Vector2(2f), Rgba(0, 0, 0, 200));
        }
        if (keys) GridCursor.Draw(dl, At(_cursor.X * 16f, _cursor.Y * 16f), At(_cursor.X * 16f + 16f, _cursor.Y * 16f + 16f));
        else _cursor.Place(X, Y);
        if (scene.Problem != null) MapCanvas.ViewNote(dl, origin, ImGui.GetColorU32(Yellow), scene.Problem);
        dl.PopClipRect();
        return (hover != null && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left) && !ImGui.IsWindowAppearing()) || _cursor.Enter;
    }
}
