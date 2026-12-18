using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private Vector2 _center;
    private bool _fitOnDraw;
    private int _fitFrames;
    private Vector2 _canvasSize;
    private bool _panned;
    private int _selected;
    private readonly List<(MapEvent Event, EventPage? Page)> _shown = [];
    private (PageOverlay? Pages, bool Editor) _shownFor;
    private readonly List<MapLink> _links = [];
    private MapLeads _leads = MapLeads.None;
    private Guard[] _guards = [Guard.None];
    private readonly List<(int X, int Y)> _marks = [];
    private readonly HashSet<(int X, int Y)> _marked = [];
    private readonly Dictionary<(int Guard, bool Several), string> _waits = [];
    private int _linksVersion = -1, _linksMap = -1, _linksStamp;
    private MapGraph? _linksGraph;
    private int _dragEvent, _collapse;
    private (int X, int Y) _dragFrom;
    private long _eventTicks;

    private void RefreshShown(Game game, Map map)
    {
        bool editor = work.Settings.EditorView;
        var pages = work.Pages;
        if (_shownFor == (pages, editor)) return;
        _shownFor = (pages, editor);
        _shown.Clear();
        foreach (var ev in map.Events.Values)
            _shown.Add((ev, editor ? ev.Pages.FirstOrDefault() : PageRules.Active(ev, pages, game.Database.Is2003)));
        _shown.Sort((a, b) => (a.Event.Y, a.Event.Id).CompareTo((b.Event.Y, b.Event.Id)));
    }

    private void RefreshLinks(Map map)
    {
        var graph = work.Graph;
        if (_linksVersion == work.GameVersion && _linksMap == map.Id && ReferenceEquals(_linksGraph, graph)) return;
        (_linksVersion, _linksMap, _linksGraph) = (work.GameVersion, map.Id, graph);
        _linksStamp++;
        _links.Clear();
        _marks.Clear();
        _marked.Clear();
        _waits.Clear();
        (_leads, _guards) = (MapLeads.None, [Guard.None]);
        if (work.Index is not { } index) return;
        foreach (var link in index.Links)
            if (link.FromMap == map.Id)
            {
                _links.Add(link);
                if (_marked.Add((link.X, link.Y))) _marks.Add((link.X, link.Y));
            }
        (_leads, _guards) = graph != null ? (graph.LeadsOf(map.Id), graph.Guards) : (MapLeads.FromIndex(index, map.Id), index.Guards);
        foreach (int id in _leads.Events.Keys)
            if (map.Events.TryGetValue(id, out var ev) && _marked.Add((ev.X, ev.Y))) _marks.Add((ev.X, ev.Y));
    }

    private string Waits(Lead lead)
    {
        if (!_waits.TryGetValue((lead.Guard, lead.Several), out string? text))
            _waits[(lead.Guard, lead.Several)] = text = string.Join(" ", WayWords.Conditions(_guards[lead.Guard], lead.Several, work.Game!.Database, work.Translation));
        return text;
    }

    private void DrawCanvas(Game game, ReadOnlySpan<(Vector2 Min, Vector2 Max)> covers)
    {
        Vector2 size = ImGui.GetContentRegionAvail();
        if (size.X < 16f || size.Y < 16f) return;
        Vector2 origin = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##map_canvas", size,
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonMiddle | ImGuiButtonFlags.EnableNav);
        bool active = ImGui.IsItemActive(), pointer = MouseOver(), jumped = _focusView;
        if (_focusView)
        {
            _focusView = false;
            ImGui.SetWindowFocus();
            ImGuiP.FocusItem();
        }
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(origin, origin + size, Rgba(12, 13, 17));
        if (_scene is not { } scene)
        {
            var padding = ImGui.GetStyle().WindowPadding;
            float y = origin.Y + padding.Y;
            dl.AddText(new Vector2(PanePlace.Uncovered(origin.X, padding.X, y, y + ImGui.GetTextLineHeight(), covers), y),
                       ImGui.GetColorU32(ImGuiCol.TextDisabled), "Pick a map from the list.");
            return;
        }
        var map = scene.Map;
        if (Locked) SetTool(Tool.Select);
        bool keys = CursorKeys(map, jumped);
        var settings = work.Settings;
        var io = ImGui.GetIO();
        float mapW = map.Width * 16f, mapH = map.Height * 16f;

        if (_fitFrames > 0) _fitFrames--;
        if (_fitOnDraw || (_fitFrames > 0 && size != _canvasSize))
        {
            _fitOnDraw = false;
            float fit = MathF.Min(size.X / mapW, size.Y / mapH);
            float zoom = ZoomSteps[0];
            foreach (float step in ZoomSteps)
                if (step <= fit && step <= 3f) zoom = step;
            settings.MapZoom = zoom;
            _center = new Vector2(mapW, mapH) * 0.5f;
        }
        _canvasSize = size;
        if (pointer && io.MouseWheel != 0f) Zoom(io.MouseWheel > 0f ? 1 : -1, io.MousePos - (origin + size * 0.5f));
        float z = settings.MapZoom;
        if (active && (ImGui.IsMouseDragging(ImGuiMouseButton.Right, 3f) || ImGui.IsMouseDragging(ImGuiMouseButton.Middle, 0f)))
        {
            _center -= io.MouseDelta / z;
            _panned = true;
        }
        if (keys)
        {
            _cursor.View(ref _center, size * 0.5f / z);
            if (_cursor.Moved || _cursor.Appeared) _cursorMovedAt = ImGui.GetTime();
        }
        bool loopX = settings.ShowLoopCopies && map.LoopsHorizontally, loopY = settings.ShowLoopCopies && map.LoopsVertically;
        int rings = Math.Clamp(settings.LoopCopyRings, 1, 99);
        Vector2 reach = new(loopX ? rings * mapW : 0f, loopY ? rings * mapH : 0f);
        _center = Vector2.Clamp(_center, -reach, new Vector2(mapW, mapH) + reach);

        Vector2 topLeft = origin + size * 0.5f - _center * z;
        topLeft = new Vector2(MathF.Round(topLeft.X), MathF.Round(topLeft.Y));
        Vector2 mapMin = topLeft, mapMax = topLeft + new Vector2(mapW, mapH) * z;
        Vector2 At(float x, float y) => topLeft + new Vector2(x, y) * z;

        dl.PushClipRect(origin, origin + size, true);
        dl.ChannelsSplit(3);
        dl.AddRectFilled(mapMin, mapMax, Rgba(0, 0, 0));

        scene.NextFrame();
        scene.SeeThrough = _layer == EditLayer.Lower;
        long clock = settings.EditorView ? 0 : (long)(ImGui.GetTime() * 60.0), ticks = settings.AnimateTiles ? clock : 0;
        _eventTicks = settings.AnimateEvents ? clock : 0;
        int water = scene.Tiles?.WaterFrame(ticks) ?? 0, animated = TileSet.AnimatedFrame(ticks);

        Sampling.Pixel(dl);
        var back = settings.ShowParallax ? scene.Parallax : null;
        Vector2 backShift = back != null && settings.AnimateParallax ? ParallaxShift(map, back, clock) : Vector2.Zero;
        if (back != null) MapCanvas.Parallax(dl, back, origin, size, mapMin, mapMax, z, backShift);

        float chunkPx = MapScene.ChunkTiles * 16f * z;
        var chunks = MapCanvas.Visible(origin, size, topLeft, chunkPx, scene.ChunksX, scene.ChunksY);
        int budget = MapScene.FrameBudget;
        MapCanvas.Chunks(dl, scene, topLeft, z, chunks, water, animated, above: false, ref budget);

        RefreshShown(game, map);
        bool sprites = settings.ShowEvents && !settings.EditorView;
        dl.ChannelsSetCurrent(2);
        if (sprites)
            foreach (var (ev, page) in _shown)
                if (page is { Layer: < 2 }) MapCanvas.Sprite(dl, scene, ev, page, topLeft, z, _eventTicks, EventAlpha, origin, origin + size);

        MapCanvas.Chunks(dl, scene, topLeft, z, chunks, water, animated, above: true, ref budget);
        if (sprites)
            foreach (var (ev, page) in _shown)
                if (page is { Layer: >= 2 }) MapCanvas.Sprite(dl, scene, ev, page, topLeft, z, _eventTicks, EventAlpha, origin, origin + size);
        dl.ChannelsSetCurrent(1);
        uint veil = Rgba(12, 13, 17, (byte)Math.Clamp((int)MathF.Round((1f - settings.LoopCopyOpacity) * 255f), 0, 255));
        for (int oy = loopY ? -rings : 0; oy <= (loopY ? rings : 0); oy++)
            for (int ox = loopX ? -rings : 0; ox <= (loopX ? rings : 0); ox++)
            {
                if (ox == 0 && oy == 0) continue;
                Vector2 copy = topLeft + new Vector2(ox * mapW, oy * mapH) * z, copyMax = copy + new Vector2(mapW, mapH) * z;
                var pieces = MapCanvas.Visible(origin, size, copy, chunkPx, scene.ChunksX, scene.ChunksY);
                if (pieces.X0 > pieces.X1 || pieces.Y0 > pieces.Y1) continue;
                dl.AddRectFilled(Vector2.Max(copy, origin), Vector2.Min(copyMax, origin + size), Rgba(0, 0, 0));
                if (back != null) MapCanvas.Parallax(dl, back, origin, size, copy, copyMax, z, backShift, tiledFrom: mapMin);
                for (int layer = 0; layer < 2; layer++)
                {
                    MapCanvas.Chunks(dl, scene, copy, z, pieces, water, animated, above: layer == 1, ref budget);
                    if (sprites)
                        foreach (var (ev, page) in _shown)
                            if (page != null && (layer == 0 ? page.Layer < 2 : page.Layer >= 2)) MapCanvas.Sprite(dl, scene, ev, page, copy, z, _eventTicks, EventAlpha, origin, origin + size);
                }
                if (settings.ShowEvents)
                {
                    float square = 16f * z;
                    var (ex0, ex1, ey0, ey1) = MapCanvas.Visible(origin, size, copy, square, map.Width, map.Height);
                    DrawEventBoxes(dl, scene, copy, z, ex0, ex1, ey0, ey1, copied: true);
                }
                Sampling.Pixel(dl);
                dl.AddRectFilled(Vector2.Max(copy, origin), Vector2.Min(copyMax, origin + size), veil);
            }
        dl.ChannelsMerge();
        if (settings.ShowMapBorder && (loopX || loopY)) MapCanvas.Border(dl, mapMin, mapMax, z);
        Sampling.Smooth(dl);

        float tile = 16f * z;
        var (tx0, tx1, ty0, ty1) = MapCanvas.Visible(origin, size, topLeft, tile, map.Width, map.Height);
        long visible = (long)Math.Max(0, tx1 - tx0 + 1) * Math.Max(0, ty1 - ty0 + 1);

        if (settings.ShowPassability && scene.Tiles is { } tiles && visible <= 60000)
            for (int y = ty0; y <= ty1; y++)
                for (int x = tx0; x <= tx1; x++)
                    if (!tiles.Passable(map.LowerAt(x, y), map.UpperAt(x, y)))
                        dl.AddRectFilled(At(x * 16f, y * 16f), At(x * 16f + 16f, y * 16f + 16f), Rgba(230, 60, 60, 70));

        if (settings.ShowGrid && tile >= 6f) MapCanvas.SquareGrid(dl, topLeft, tile, tx0, tx1, ty0, ty1);

        RefreshLinks(map);
        if (settings.ShowEvents) DrawEventBoxes(dl, scene, topLeft, z, tx0, tx1, ty0, ty1);
        if (settings.ShowLinks || settings.ShowLinkLines) DrawLinks(dl, map, topLeft, z, settings.ShowLinks, settings.ShowLinkLines, settings.LinkDots);
        DrawPlaces(dl, game, map, topLeft, z);
        if (PickedArea(game, map) is { Area: var (left, top, right, bottom) })
            MapCanvas.AreaFrame(dl, At(left * 16f, top * 16f), At(right * 16f, bottom * 16f));

        (int X, int Y)? hover = null, cursor = keys ? (_cursor.X, _cursor.Y) : null;
        if (pointer && !keys)
        {
            int hx = (int)MathF.Floor((io.MousePos.X - topLeft.X) / tile), hy = (int)MathF.Floor((io.MousePos.Y - topLeft.Y) / tile);
            if (hx >= 0 && hy >= 0 && hx < map.Width && hy < map.Height) hover = (hx, hy);
        }
        bool onTiles = _layer != EditLayer.Events;
        if (onTiles && _tool == Tool.Select) SelectWithMouse(dl, map, pointer, topLeft, tile, origin, origin + size);
        else if (onTiles)
        {
            PaintWithMouse(map, hover, pointer);
            DrawBrushOutline(dl, topLeft, tile, cursor ?? hover, keys && _cursor.Stretched ? (_cursor.FromX, _cursor.FromY) : null);
        }
        else
        {
            if (hover is { } over && !_selecting && !EventsAt(map, over).Any(e => _chosen.Contains(e.Id)))
                dl.AddOutline(At(over.X * 16f, over.Y * 16f), At(over.X * 16f + 16f, over.Y * 16f + 16f), Rgba(255, 255, 255, 110));
            if (_dragEvent != 0) DragEvents(dl, map, hover, topLeft, tile);
            if (DragArea(dl, map, topLeft, tile, origin, origin + size) is { } area) ChooseIn(map, area);
        }
        if (cursor is { } on) GridCursor.Draw(dl, At(on.X * 16f, on.Y * 16f), At(on.X * 16f + 16f, on.Y * 16f + 16f), inside: true);
        if (scene.Problem != null) MapCanvas.ViewNote(dl, origin, ImGui.GetColorU32(Yellow), scene.Problem, covers);
        DrawStatus(dl, scene, origin, size, cursor ?? hover, covers);
        dl.PopClipRect();

        if (!onTiles)
        {
            bool ends = settings.ShowLinks && settings.LinkDots && tile >= 6f;
            if (hover is { } square)
            {
                if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) DoubleClickSquare(map, square, ends);
                else if (ImGui.IsMouseClicked(ImGuiMouseButton.Left) && ClickSquare(map, square, ends, drags: true)) StartArea(topLeft, tile);
                if (ImGui.IsMouseReleased(ImGuiMouseButton.Right) && !_panned) OpenSquareMenu(map, square, null);
                if (!MouseBusy && !ImGui.IsPopupOpen("##square_menu") && ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip)) HoverTip(map, square);
            }
            else if (pointer && !keys && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                if (!io.KeyCtrl) Choose(0);
                if (_selectsEvents) StartArea(topLeft, tile);
            }
            if (ImGui.IsWindowFocused() && !io.WantTextInput && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup)) EventKeys(map, cursor ?? hover);
        }
        else if (ImGui.IsWindowFocused() && !io.WantTextInput && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup)) TileKeys(map, cursor);
        if (_cursor.Keyboard) CursorActions(map, topLeft, tile, hover);
        if (!keys && hover is { } under) _cursor.Place(under.X, under.Y);
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Right) && !ImGui.IsMouseDown(ImGuiMouseButton.Middle)) _panned = false;
        DrawSquareMenu(game, map);
        DrawSquareDialogs(game, map);
        DrawTileMenu(map);
        if ((_menuAt != null || _tileMenuAt != null) && !ImGui.IsPopupOpen("##square_menu") && !ImGui.IsPopupOpen("##tile_menu"))
            (_menuAt, _tileMenuAt) = (null, null);
    }

    private void TileKeys(Map map, (int X, int Y)? cursor)
    {
        if (ImGui.IsKeyPressed(ImGuiKey.Delete, false)) ClearTiles(map);
        else if (!ImGui.GetIO().KeyCtrl) return;
        else if (ImGui.IsKeyPressed(ImGuiKey.X, false)) CutTiles(map);
        else if (ImGui.IsKeyPressed(ImGuiKey.C, false)) CopyTiles();
        else if (ImGui.IsKeyPressed(ImGuiKey.V, false)) PasteTiles(map, cursor);
        else if (ImGui.IsKeyPressed(ImGuiKey.A, false)) SelectAll(map);
    }

    private void DrawTileMenu(Map map)
    {
        if (_menuAt is { } at) ImGui.SetNextWindowPos(at.At, ImGuiCond.Appearing, at.Pivot);
        if (!ImGui.BeginPopup("##tile_menu")) return;
        bool selected = _selection != null;
        if (ImGui.MenuItem("Cut", "Ctrl+X", false, selected && !Locked)) CutTiles(map);
        if (ImGui.MenuItem("Copy", "Ctrl+C", false, selected)) CopyTiles();
        if (ImGui.MenuItem("Paste", "Ctrl+V", false, CopiedTiles != null && !Locked)) PasteTiles(map, _tileMenuAt);
        if (ImGui.MenuItem("Clear", "Del", false, selected && !Locked)) ClearTiles(map);
        if (ImGui.MenuItem("Select all", "Ctrl+A")) SelectAll(map);
        ImGui.EndPopup();
    }

    private void DragEvents(ImDrawListPtr dl, Map map, (int X, int Y)? hover, Vector2 topLeft, float tile)
    {
        bool held = ImGui.IsMouseDown(ImGuiMouseButton.Left);
        if (hover != _dragFrom) _collapse = 0;
        if (hover is { } to && to != _dragFrom && !Locked && _chosen.Contains(_dragEvent))
        {
            var moving = Chosen(map);
            int dx = to.X - _dragFrom.X, dy = to.Y - _dragFrom.Y;
            bool fits = MapEdits.Fits(map, moving, dx, dy);
            if (held)
                MapCanvas.SquaresFrame(dl, topLeft, tile, moving.Select(e => (e.X + dx, e.Y + dy)).ToHashSet(), fits ? ImGui.GetColorU32(Theme.AccentActive) : Rgba(230, 70, 70));
            else if (fits) MoveEvents(map, moving, dx, dy);
        }
        if (held) return;
        if (_collapse != 0) Select(_collapse);
        (_dragEvent, _collapse) = (0, 0);
    }

    private void EventKeys(Map map, (int X, int Y)? at)
    {
        if (_cursor.Escape) Choose(0);
        else if (ImGui.IsKeyPressed(ImGuiKey.Delete, false)) DeleteEvents(map, Chosen(map));
        else if (!ImGui.GetIO().KeyCtrl) return;
        else if (ImGui.IsKeyPressed(ImGuiKey.A, false)) SelectAll(map);
        else ClipKeys(map, at);
    }

    private void ClipKeys(Map map, (int X, int Y)? at)
    {
        if (ImGui.IsKeyPressed(ImGuiKey.C, false)) CopyEvents(map);
        else if (ImGui.IsKeyPressed(ImGuiKey.X, false)) CutEvents(map);
        else if (ImGui.IsKeyPressed(ImGuiKey.V, false)) PasteEvents(map, at);
    }

    private static Vector2 ParallaxShift(Map map, Texture parallax, long ticks)
    {
        static float Along(bool loops, bool scrolls, int speed, long ticks, int length)
        {
            if (!loops || !scrolls || speed == 0 || length <= 0) return 0f;
            long moved = ticks * (1L << Math.Min(Math.Abs(speed), 8)) / 32 % length;
            return Math.Sign(speed) * moved;
        }
        return new Vector2(Along(map.ParallaxLoopX, map.ParallaxAutoX, map.ParallaxSpeedX, ticks, parallax.Width),
                           Along(map.ParallaxLoopY, map.ParallaxAutoY, map.ParallaxSpeedY, ticks, parallax.Height));
    }

    private int EventAlpha => _layer == EditLayer.Events ? 255 : MapScene.SeeThroughAlpha;

    private void DrawEventBoxes(ImDrawListPtr dl, MapScene scene, Vector2 topLeft, float z, int tx0, int tx1, int ty0, int ty1, bool copied = false)
    {
        var settings = work.Settings;
        float tile = 16f * z;
        if (settings.EditorView && _layer != EditLayer.Events)
        {
            foreach (var (ev, _) in _shown)
                if (ev.X >= tx0 && ev.X <= tx1 && ev.Y >= ty0 && ev.Y <= ty1) MapCanvas.EventCircle(dl, topLeft + new Vector2(ev.X, ev.Y) * tile, z);
            return;
        }
        float inset = MapCanvas.BoxInset(z);
        var (num, den) = MapCanvas.EditorScale(z);
        bool pictures = settings.EditorView && tile >= 8f && num > 0;
        int alpha = EventAlpha;

        if (pictures) Sampling.Pixel(dl);
        foreach (var (ev, page) in _shown)
        {
            if (ev.X < tx0 || ev.X > tx1 || ev.Y < ty0 || ev.Y > ty1) continue;
            Vector2 square = topLeft + new Vector2(ev.X, ev.Y) * tile;
            Vector2 min = square + new Vector2(inset), max = square + new Vector2(tile - inset);
            if (settings.EditorView) MapCanvas.EditorBox(dl, scene, page, min, max, inset >= 2f, pictures, num, den);
            else if (settings.ShowEventMarks && tile >= 3f && (page == null || scene.DrawsNothing(page)))
            {
                dl.AddRectFilled(min, max, MapCanvas.Faded(MapCanvas.TriggerColor(page, page == null ? 26 : 46), alpha));
                dl.AddOutline(min, max, MapCanvas.Faded(MapCanvas.TriggerColor(page, page == null ? 110 : 200), alpha));
            }
        }
        if (pictures) Sampling.Smooth(dl);

        if (copied) return;
        bool numbers = settings.ShowEventIds && tile >= 24f;
        var framed = new HashSet<(int X, int Y)>();
        foreach (var (ev, _) in _shown)
        {
            if (_chosen.Contains(ev.Id) && ev.X >= tx0 - 1 && ev.X <= tx1 + 1 && ev.Y >= ty0 - 1 && ev.Y <= ty1 + 1 && scene.Map.Holds(ev.X, ev.Y))
                framed.Add((ev.X, ev.Y));
            if (!numbers || ev.X < tx0 || ev.X > tx1 || ev.Y < ty0 || ev.Y > ty1) continue;
            Vector2 square = topLeft + new Vector2(ev.X, ev.Y) * tile;
            string id = ev.Id.ToString();
            dl.AddText(square + new Vector2(3f, 2f), MapCanvas.Faded(Rgba(0, 0, 0, 220), alpha), id);
            dl.AddText(square + new Vector2(2f, 1f), MapCanvas.Faded(Rgba(255, 255, 255, 235), alpha), id);
        }
        MapCanvas.SquaresFrame(dl, topLeft, tile, framed, MapCanvas.Faded(ImGui.GetColorU32(Theme.AccentActive), alpha));
    }

    private void DrawLinks(ImDrawListPtr dl, Map map, Vector2 topLeft, float z, bool marks, bool lines, bool dots)
    {
        float tile = 16f * z, inset = MapCanvas.BoxInset(z);
        uint mark = Rgba(240, 132, 214, 230), dot = Rgba(240, 132, 214, 150), line = Rgba(240, 132, 214, 110);
        bool OnMap(int x, int y) => x >= 0 && y >= 0 && x < map.Width && y < map.Height;
        if (lines)
            foreach (var link in _links)
                if (link.ToMap == map.Id && OnMap(link.ToX, link.ToY))
                {
                    Vector2 start = topLeft + new Vector2(link.X + 0.5f, link.Y + 0.5f) * tile;
                    Vector2 end = topLeft + new Vector2(link.ToX + 0.5f, link.ToY + 0.5f) * tile;
                    dl.AddLine(start - new Vector2(0.5f), end - new Vector2(0.5f), line, 1.5f);
                }
        if (marks && tile >= 6f)
            foreach (var (x, y) in _marks)
            {
                Vector2 min = topLeft + new Vector2(x, y) * tile, middle = min + new Vector2(tile * 0.5f);
                if (dots)
                {
                    dl.AddCircleFilled(middle, MathF.Max(2.5f, tile * 0.15f), dot);
                    continue;
                }
                int s = (int)MathF.Max(4f, MathF.Round(tile * 0.25f));
                Vector2 corner = Snap(min + new Vector2(tile - inset, inset));
                for (int row = 0; row < s; row++)
                    dl.AddRectFilled(corner + new Vector2(row - s, row), corner + new Vector2(0f, row + 1), mark);
            }
        if (dots && marks && tile >= 6f)
            foreach (var (x, y) in _leads.Arrivals.Keys)
                if (OnMap(x, y)) dl.AddCircleFilled(topLeft + new Vector2(x + 0.5f, y + 0.5f) * tile, MathF.Max(2f, tile * 0.09f), dot);
    }

    private static readonly string[] StartMarks = ["Start", "Boat start", "Ship start", "Airship start"];
    private readonly Dictionary<int, string> _startLabels = [];

    private void DrawPlaces(ImDrawListPtr dl, Game game, Map map, Vector2 topLeft, float z)
    {
        float tile = 16f * z;
        void Ring(int x, int y, uint color, string label)
        {
            Vector2 middle = topLeft + new Vector2(x + 0.5f, y + 0.5f) * tile;
            float radius = MathF.Max(6f, tile * 0.75f);
            dl.AddCircle(middle, radius, color, 0, 2f);
            Vector2 text = ImGui.CalcTextSize(label), pad = new(MathF.Round(Em(0.18f)), MathF.Round(Em(0.06f)));
            Vector2 at = Snap(middle + new Vector2(-text.X * 0.5f, -radius - text.Y - pad.Y * 2f));
            dl.AddRectFilled(at - pad, at + text + pad, Rgba(0, 0, 0), pad.X);
            dl.AddText(at, color, label);
        }
        for (int i = 0; i < StartMarks.Length; i++)
        {
            var place = game.Tree.StartOf(i);
            if (place.Map != map.Id) continue;
            int sharing = 0;
            for (int k = 0; k < StartMarks.Length; k++)
                if (game.Tree.StartOf(k) == place) sharing |= 1 << k;
            if ((sharing & (1 << i) - 1) != 0) continue;
            if (!_startLabels.TryGetValue(sharing, out string? label))
                _startLabels[sharing] = label = string.Join(", ", StartMarks.Where((_, k) => (sharing >> k & 1) != 0));
            Ring(place.X, place.Y, Rgba(120, 220, 140), label);
        }
        if (work.Save is { } save && save.MapId == map.Id) Ring(save.X, save.Y, ImGui.GetColorU32(Theme.AccentActive), "Party");
        if (work.Profile is { HasShortcut: true, ShortcutVariables: var shortcut } && work.Save is { } s && s.Variable(shortcut.Map) == map.Id)
            Ring(s.Variable(shortcut.X), s.Variable(shortcut.Y), Rgba(255, 210, 90), "Phone shortcut");
        if (_flash is { } flash)
        {
            double age = ImGui.GetTime() - flash.At;
            if (age > 2.5) _flash = null;
            else
            {
                int alpha = (int)(200 * (0.5 + 0.5 * Math.Cos(age * 9.0)) * (1.0 - age / 2.5));
                Vector2 min = topLeft + new Vector2(flash.X, flash.Y) * tile;
                dl.AddOutline(min - new Vector2(3f), min + new Vector2(tile + 3f), Rgba(255, 240, 120, Math.Clamp(alpha + 40, 0, 255)), 3f);
            }
        }
    }

    private void DrawStatus(ImDrawListPtr dl, MapScene scene, Vector2 origin, Vector2 size, (int X, int Y)? hover, ReadOnlySpan<(Vector2 Min, Vector2 Max)> covers)
    {
        if (hover is not { } h) return;
        var map = scene.Map;
        int lower = map.LowerAt(h.X, h.Y), upper = map.UpperAt(h.X, h.Y);
        string text = $"({h.X}, {h.Y})   lower {lower}   upper {upper - TileId.Upper}";
        if (scene.Tiles is { } tiles)
            text += $"   terrain {tiles.Chipset.Terrain[TileId.LowerKind(lower)]}   {(tiles.Passable(lower, upper) ? "passable" : "blocked")}";
        MapCanvas.ViewLine(dl, origin, size.Y, Rgba(223, 226, 232), text, covers);
    }

    private IEnumerable<MapEvent> EventsAt(Map map, (int X, int Y) square) =>
        map.Events.Values.Where(e => e.X == square.X && e.Y == square.Y);

    private bool ClickSquare(Map map, (int X, int Y) square, bool ends, bool drags)
    {
        var here = EventsAt(map, square).ToList();
        bool adding = ImGui.GetIO().KeyCtrl, boxes = drags && _selectsEvents, grabbed = here.Exists(e => _chosen.Contains(e.Id));
        if (here.Count == 0)
        {
            if (adding) return boxes;
            if (ends && !boxes && _leads.Arrivals.TryGetValue(square, out var arriving) && Array.Find(arriving, l => l.At.Map == map.Id) is { At.Map: > 0 } from)
            {
                Select(from.At.Event);
                return false;
            }
            Choose(0);
            return boxes;
        }
        MapEvent picked;
        if (adding)
        {
            picked = here.Find(e => !_chosen.Contains(e.Id)) ?? here.Find(e => e.Id == _selected) ?? here[0];
            if (!Toggle(picked.Id)) return boxes;
        }
        else if (_chosen.Count > 1 && here.Find(e => _chosen.Contains(e.Id)) is { } grouped)
        {
            picked = here.Find(e => e.Id == _selected) ?? grouped;
            if (!drags) Select(picked.Id);
            else
            {
                SetSelected(picked.Id);
                _collapse = picked.Id;
            }
        }
        else
        {
            int index = here.FindIndex(e => e.Id == _selected);
            picked = index >= 0 && here.Count == 1 ? here[0] : here[(index + 1) % here.Count];
            if (picked.Id != _selected) Select(picked.Id);
        }
        if (boxes && (adding || !grabbed || Locked)) return true;
        if (drags) (_dragEvent, _dragFrom) = (picked.Id, square);
        return false;
    }

    private void DoubleClickSquare(Map map, (int X, int Y) square, bool ends)
    {
        _dragEvent = 0;
        bool free = Free(map, square.X, square.Y);
        Lead? arriving = (free ? ends : work.Settings.ShowLinks) && _leads.Arrivals.TryGetValue(square, out var list) ? list[0] : null;
        if (free && arriving == null)
        {
            if (!Locked) NewEvent(map, square.X, square.Y);
            return;
        }
        if (!free)
        {
            if (!map.Events.TryGetValue(_selected, out var ev) || (ev.X, ev.Y) != square) return;
            var ways = Judged(ev);
            if (ways.Length > 0)
            {
                var to = Likely(ways).First().To;
                work.Asks.Put(new MapTarget(to.Map, to.Lead.ToX, to.Lead.ToY));
                return;
            }
        }
        if (arriving is { } from) work.Asks.Put(new MapTarget(from.At.Map, from.FromX, from.FromY, from.At.Event, from.At.Page, from.At.Line));
    }

    private void HoverTip(Map map, (int X, int Y) square, (Vector2 At, Vector2 Pivot)? at = null)
    {
        var here = EventsAt(map, square).ToList();
        var arriving = work.Settings.ShowLinks && _leads.Arrivals.TryGetValue(square, out var list) ? list : null;
        if (here.Count == 0 && arriving == null) return;
        bool previews = work.Settings.ShowLinkPreviews && work.Game != null;
        var shown = new List<Destination>();
        if (at is { } beside) ImGui.SetNextWindowPos(beside.At, ImGuiCond.Always, beside.Pivot);
        ImGui.BeginTooltip();
        foreach (var ev in here)
        {
            var page = _shown.FirstOrDefault(s => s.Event == ev).Page;
            ImGui.TextUnformatted(EventLabel(ev));
            ColoredText(Gray, page == null ? "No page shows" : $"Page {page.Number} of {ev.Pages.Count}: {page.TriggerName}, {page.LayerName}");
            var ways = Judged(ev);
            for (int i = 0; i < Math.Min(ways.Length, MostListed); i++)
            {
                var (to, way) = ways[i];
                ColoredText(CommandListView.Color(CommandKind.Travel), to.Count > 1 ? $"{PlaceOf(way)}, {to.Count} teleports" : PlaceOf(way));
                WaitsLine(way);
            }
            if (ways.Length > MostListed) ColoredText(Gray, $"and {ways.Length - MostListed} more");
            if (previews) DestinationPreviews(ways, shown);
        }
        if (arriving != null)
        {
            if (here.Count > 0) ImGui.Separator();
            var sources = arriving.GroupBy(l => l.At.Map).Select(g => (Lead: g.First(), Count: g.Count())).ToList();
            foreach (var (from, count) in sources.Take(MostListed))
            {
                string name = work.Text!.MapName(from.At.Map);
                string place = from.FromX >= 0 ? $"from {name} ({from.FromX}, {from.FromY})" : $"from {name}, EV{from.At.Event:0000}";
                ColoredText(CommandListView.Color(CommandKind.Travel), count > 1 ? $"{place}, {count} teleports" : place);
                WaitsLine(MapLeads.Under(_guards, _leads.From(from.At.Map).Where(l => l.ToX == from.ToX && l.ToY == from.ToY), work.Pages));
            }
            if (sources.Count > MostListed) ColoredText(Gray, $"and {sources.Count - MostListed} more");
            var source = sources[0].Lead;
            bool elsewhere = !shown.Exists(to => to.Map == source.At.Map
                && (source.FromX < 0 || Math.Max(Math.Abs(to.Lead.ToX - source.FromX), Math.Abs(to.Lead.ToY - source.FromY)) <= 2));
            if (previews && elsewhere) _fromPreview.Draw(work.Game!, source.At.Map, source.FromX, source.FromY, work.MapInMemory, work.Pages);
        }
        ImGui.EndTooltip();
    }

    private const int MostListed = 4;

    private const float PreviewWidth = 20f * 16f;

    private int Shows(MapEvent ev) => PageRules.Active(ev, work.Pages, work.Game!.Database.Is2003)?.Number ?? -1;

    private (Destination To, (Lead Lead, bool? Open) Way)[] Judged(MapEvent ev)
    {
        var to = _leads.Of(ev.Id);
        int shows = Shows(ev);
        var ways = new (Destination, (Lead, bool?))[to.Length];
        for (int i = 0; i < to.Length; i++) ways[i] = (to[i], MapLeads.Under(_guards, _leads.Through(ev.Id, to[i]), work.Pages, shows));
        return ways;
    }

    private static IEnumerable<(Destination To, (Lead Lead, bool? Open) Way)> Likely((Destination To, (Lead Lead, bool? Open) Way)[] ways) =>
        ways.Any(way => way.Way.Open != false) ? ways.Where(way => way.Way.Open != false) : ways.Take(1);

    private string PlaceOf((Lead Lead, bool? Open) way) => way.Lead.Known
        ? $"to {work.Text!.MapName(way.Lead.ToMap)} ({way.Lead.ToX}, {way.Lead.ToY})"
        : $"to {work.Text!.MapName(way.Lead.ToMap)}";

    private void DestinationPreviews((Destination To, (Lead Lead, bool? Open) Way)[] ways, List<Destination> shown)
    {
        var likely = Likely(ways).Take(_toPreviews.Length - shown.Count).ToList();
        for (int i = 0; i < likely.Count; i++)
        {
            var (to, way) = likely[i];
            if (i % 2 == 1) ImGui.SameLine();
            ImGui.BeginGroup();
            if (likely.Count > 1) Wrapped(PlaceOf(way));
            _toPreviews[shown.Count].Draw(work.Game!, to.Map, to.Lead.ToX, to.Lead.ToY, work.MapInMemory, work.Pages);
            ImGui.EndGroup();
            shown.Add(to);
        }
    }

    private void WaitsLine((Lead Lead, bool? Open) way)
    {
        string text = Waits(way.Lead);
        var guard = _guards[way.Lead.Guard];
        if (way.Open == false && guard.Status(work.Pages) != false)
            text = text.Length > 0 ? $"{text.TrimEnd('.')}; only on page {way.Lead.At.Page}" : $"Only on page {way.Lead.At.Page}";
        if (text.Length > 0) Wrapped(guard.Any || way.Lead.Several || way.Open == false ? WayWords.Marked(text, way.Open) : text);
    }

    private static void Wrapped(string text)
    {
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + PreviewWidth);
        ColoredText(Gray, text);
        ImGui.PopTextWrapPos();
    }

    private readonly SceneLoader[] _toPreviews = [new(), new(), new(), new()];
    private readonly SceneLoader _fromPreview = new();
}
