using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab(Workspace work) : ITab
{
    public string Title => "Editor";

    internal Map? OpenMap => _scene?.Map;

    private MapScene? _scene;
    private Map? Map => _scene?.Map;
    private int _gameVersion = -1, _translationVersion = -1;
    private string _filter = "";
    private string _treeFilterApplied = "\0";
    private readonly List<MapInfo> _filtered = [];
    private bool _scrollTreeToMap;

    public void Dispose()
    {
        if (_sceneGame is { Tree.Dirty: true } left) FlushTree(left);
        _sceneGame = null;
        _scene?.Dispose();
        _scene = null;
        foreach (var preview in _toPreviews) preview.Dispose();
        _fromPreview.Dispose();
        _doc = null;
        _unsaved.Clear();
        _kept.Clear();
        _stroking = false;
        _strokeOld.Clear();
        Deselect();
        _area = 0;
        _mapClip = null;
        _places.Clear();
        _place = -1;
        _labels.Clear();
        _treeLabels.Clear();
        _playtest.Release();
        _tabs.Clear();
        _tabNames.Clear();
        _tabsCut.Clear();
        _closingTabs.Clear();
        _promptTabs.Clear();
        (_pickedTab, _shownTab, _menuTab, _openPrompt, _openTabMenu, _reopenTab, _triedInitial) = (0, 0, 0, false, false, false, false);
    }

    private readonly record struct Place(int Map, Vector2 Center, int Event);

    private readonly List<Place> _places = [];
    private int _place = -1;
    private const int MostPlaces = 100;

    private void KeepPlace()
    {
        if (_place >= 0 && Map is { } map) _places[_place] = new Place(map.Id, _center, _selected);
    }

    private void AddPlace()
    {
        if (Map is not { } map) return;
        if (_place + 1 < _places.Count) _places.RemoveRange(_place + 1, _places.Count - _place - 1);
        _places.Add(new Place(map.Id, _center, _selected));
        if (_places.Count > MostPlaces) _places.RemoveAt(0);
        _place = _places.Count - 1;
    }

    private void Step(Game game, int direction)
    {
        int to = _place + direction;
        if (to < 0 || to >= _places.Count) return;
        KeepPlace();
        var place = _places[to];
        if (!Visit(game, place.Map, () => _tabs.Show(place.Map, ImGui.GetTime())) || Map is not { } map) return;
        _place = to;
        (_fitOnDraw, _fitFrames) = (false, 0);
        _center = place.Center;
        Choose(map.Events.ContainsKey(place.Event) ? place.Event : 0);
        _selectedPage = 0;
        if (map.Events.TryGetValue(_selected, out var ev)) _flash = (ev.X, ev.Y, ImGui.GetTime());
    }

    public void Draw()
    {
        var game = work.Game;
        if (game == null)
        {
            Dispose();
            ColoredText(Gray, "Open a game on the Game tab first.");
            return;
        }
        work.MapInMemory ??= InMemory;
        if (_gameVersion != work.GameVersion)
        {
            bool replaced = _scene != null && !ReferenceEquals(_sceneGame, game);
            _gameVersion = work.GameVersion;
            _treeFilterApplied = "\0";
            _labels.Clear();
            _treeLabels.Clear();
            if (replaced) Dispose();
        }
        if (_translationVersion != work.TranslationVersion)
        {
            _translationVersion = work.TranslationVersion;
            TreeChanged();
            (_factsOf, _troopsOf) = (null, null);
            _waits.Clear();
        }
        if (!_triedInitial)
        {
            _triedInitial = true;
            RestoreTabs(game);
        }
        TakeTabs(game);
        if (work.Asks.Take(out MapTarget target))
        {
            KeepPlace();
            if (Show(game, target)) AddPlace();
        }
        var io = ImGui.GetIO();
        if (!io.WantTextInput) FlushTree(game);
        if (!io.WantTextInput && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup))
        {
            if ((io.KeyAlt && ImGui.IsKeyPressed(ImGuiKey.LeftArrow, false)) || ImGui.IsMouseClicked((ImGuiMouseButton)3)) Step(game, -1);
            else if ((io.KeyAlt && ImGui.IsKeyPressed(ImGuiKey.RightArrow, false)) || ImGui.IsMouseClicked((ImGuiMouseButton)4)) Step(game, 1);
            else TabKeys(game);
            if (io.KeyAlt && (ImGui.IsKeyDown(ImGuiKey.LeftArrow) || ImGui.IsKeyDown(ImGuiKey.RightArrow))) ImGuiP.NavMoveRequestCancel();
        }
        if (_scene != null && work.Asks.Take(out ZoomAsk asked))
        {
            work.Settings.MapZoom = asked.Zoom;
            (_fitOnDraw, _fitFrames) = (false, 0);
        }
        if (Map is { } open)
        {
            if (work.Asks.Take(out PaneAsk pane)) ShowPane(pane.Pane);
            EndTyping();
            if (!io.WantTextInput && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup)) Keys(open);
            if (_reshaped)
            {
                _reshaped = false;
                Rebuild(game, open);
            }
        }

        var style = ImGui.GetStyle();
        var settings = work.Settings;
        float avail = ImGui.GetContentRegionAvail().X;
        if (settings.MapTreeWidth <= 0f) settings.MapTreeWidth = Math.Clamp(avail * 0.2f, Em(13f), Em(20f));
        if (settings.InspectorWidth <= 0f) settings.InspectorWidth = Math.Clamp(avail * 0.3f, Em(19f), Em(29.5f));
        if (settings.SidePanes == "floating")
        {
            DrawMiddle(game, 0f, floating: true);
            if (_treePane.Begin(ref settings.MapTreeFloat))
            {
                DrawTree(game);
                _treePane.End();
            }
            if (_inspectorPane.Begin(ref settings.InspectorFloat))
            {
                DrawInspector(game);
                _inspectorPane.End();
            }
            return;
        }
        const float splitter = 6f;
        float least = Em(Least), leastInspector = LeastInspectorWidth();
        settings.MapTreeWidth = Math.Clamp(settings.MapTreeWidth, least, MathF.Max(least, avail * 0.5f));
        settings.InspectorWidth = Math.Clamp(settings.InspectorWidth, leastInspector, MathF.Max(leastInspector, avail * 0.6f));
        float middle = MathF.Max(least, avail - settings.MapTreeWidth - settings.InspectorWidth - splitter * 2f - style.ItemSpacing.X * 4f);

        ImGui.BeginChild("##map_tree", new Vector2(settings.MapTreeWidth, 0));
        DrawTree(game);
        ImGui.EndChild();
        ImGui.SameLine();
        settings.MapTreeWidth += Splitter("##tree_split", new Vector2(splitter, ImGui.GetContentRegionAvail().Y), sideBySide: true, wholeLine: true);
        ImGui.SameLine();
        DrawMiddle(game, middle, floating: false);
        ImGui.SameLine();
        settings.InspectorWidth -= Splitter("##inspector_split", new Vector2(splitter, ImGui.GetContentRegionAvail().Y), sideBySide: true, wholeLine: true);
        ImGui.SameLine();

        ImGui.BeginChild("##map_inspector", new Vector2(0, 0));
        DrawInspector(game);
        ImGui.EndChild();
    }

    private const float Least = 8f, LeastInspector = 17f;

    private static float LeastInspectorWidth()
    {
        var style = ImGui.GetStyle();
        float tabs = style.ItemInnerSpacing.X * 4f + style.WindowPadding.X * 2f;
        foreach (string label in (ReadOnlySpan<string>)[EventTab, "Events (0000)", TilesTab, "Area", ConditionsTab]) tabs += TextWidth(label) + style.FramePadding.X * 2f;
        return MathF.Max(Em(LeastInspector), tabs);
    }

    private readonly FloatingPane _treePane = new("Map Tree###map_tree_float", "##map_tree", right: false),
                                  _inspectorPane = new("Properties###map_inspector_float", "##map_inspector", right: true);

    private void DrawMiddle(Game game, float width, bool floating)
    {
        ImGui.BeginChild("##map_middle", new Vector2(width, 0), ImGuiChildFlags.None,
                         ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        DrawToolbar(game);
        DrawTabs(game);
        if (floating) PlacePanes();
        DrawCanvas(game, floating ? [_treePane.Rect, _inspectorPane.Rect] : []);
        DrawClosePrompt(game);
        ImGui.EndChild();
    }

    private void PlacePanes()
    {
        var settings = work.Settings;
        Vector2 min = ImGui.GetCursorScreenPos(), max = min + ImGui.GetContentRegionAvail();
        _treePane.Place(ref settings.MapTreeFloat, min, max, new Vector2(Em(Least)), settings.MapTreeWidth);
        _inspectorPane.Place(ref settings.InspectorFloat, min, max, new Vector2(LeastInspectorWidth(), Em(Least)), settings.InspectorWidth);
    }

    private Map? InMemory(int id) => !ReferenceEquals(_sceneGame, work.Game) ? null : Edited(id)?.Map;

    private void ShowPane(string pane)
    {
        switch (pane.ToLowerInvariant())
        {
            case "event": (_tabAsked, _pageSettings) = (EventTab, false); break;
            case "settings": (_tabAsked, _pageSettings) = (EventTab, true); break;
            case "events": _tabAsked = EventsTab; break;
            case "lower": SetLayer(EditLayer.Lower); break;
            case "upper": SetLayer(EditLayer.Upper); break;
            case "map": _tabAsked = MapTab; break;
            case "conditions": _tabAsked = ConditionsTab; break;
            case "new-map" when work.Game is { } game: AskNewMap(game, Map?.Id ?? 0); break;
        }
    }

    private void Keys(Map map)
    {
        var io = ImGui.GetIO();
        if (ImGui.IsKeyPressed(ImGuiKey.F5, false)) SetLayer(EditLayer.Lower);
        else if (ImGui.IsKeyPressed(ImGuiKey.F6, false)) SetLayer(EditLayer.Upper);
        else if (ImGui.IsKeyPressed(ImGuiKey.F7, false)) SetLayer(EditLayer.Events);
        if (!io.KeyCtrl) return;
        if (ImGui.IsKeyPressed(ImGuiKey.Equal) || ImGui.IsKeyPressed(ImGuiKey.KeypadAdd)) Zoom(1, null);
        else if (ImGui.IsKeyPressed(ImGuiKey.Minus) || ImGui.IsKeyPressed(ImGuiKey.KeypadSubtract)) Zoom(-1, null);
        else if (ImGui.IsKeyPressed(ImGuiKey.Key0, false) || ImGui.IsKeyPressed(ImGuiKey.Keypad0, false)) _fitOnDraw = true;
        else if (ImGui.IsKeyPressed(ImGuiKey.Z))
        {
            if (io.KeyShift) MakeAgain();
            else TakeBack();
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.Y)) MakeAgain();
        else if (ImGui.IsKeyPressed(ImGuiKey.S, false))
        {
            if (io.KeyShift) SaveAll();
            else Save(map);
        }
    }

    private Game? _sceneGame;
    private bool _triedInitial;

    private bool Show(Game game, MapTarget target)
    {
        if (!Visit(game, target.Map, () => _tabs.Show(target.Map, ImGui.GetTime())) || Map is not { } map) return false;
        (_fitOnDraw, _fitFrames) = (false, 0);
        if (target.Event > 0 && map.Events.TryGetValue(target.Event, out var ev))
        {
            Select(ev.Id);
            _selectedPage = target.Page;
            _markLine = target.Line;
            _center = new Vector2(ev.X * 16f + 8f, ev.Y * 16f + 8f);
        }
        else if (target.X >= 0 && target.Y >= 0)
        {
            _center = new Vector2(target.X * 16f + 8f, target.Y * 16f + 8f);
            _flash = (target.X, target.Y, ImGui.GetTime());
            var here = map.Events.Values.FirstOrDefault(e => e.X == target.X && e.Y == target.Y);
            if (here != null) Select(here.Id);
        }
        if (work.Settings.MapZoom < 1f) work.Settings.MapZoom = 2f;
        _focusView = !(target.Line >= 0 && map.Events.ContainsKey(target.Event));
        return true;
    }

    private bool _focusView;

    private (int X, int Y, double At)? _flash;

    internal static readonly float[] ZoomSteps = [0.125f, 0.25f, 0.5f, 1f, 1.5f, 2f, 3f, 4f, 6f, 8f];

    private readonly Playtest _playtest = new();
    private float _playtestWidth;

    private string _title = "", _facts = "";
    private string _zoomLabel = "";
    private float _zoomShown = -1f;

    private void DrawToolbar(Game game)
    {
        var settings = work.Settings;
        var style = ImGui.GetStyle();
        var map = Map;
        if (map == null) ColoredText(Gray, "No map open");
        else
        {
            float across = ImGui.GetContentRegionAvail().X, start = ImGui.GetCursorPosX(), note = TextWidth(ReadOnlyHelp);
            float line = TextWidth(_title) + style.ItemSpacing.X + TextWidth(_facts);
            bool beside = line <= across, noteBeside = beside && line + style.ItemSpacing.X + note <= across;
            ImGui.PushTextWrapPos(0f);
            ImGui.TextUnformatted(_title);
            if (beside) ImGui.SameLine();
            ColoredText(Gray, _facts);
            ImGui.PopTextWrapPos();
            if (work.ReadOnly)
            {
                if (noteBeside)
                {
                    ImGui.SameLine(0f, 0f);
                    ImGui.SetCursorPosX(start + across - note);
                }
                ImGui.PushTextWrapPos(noteBeside ? -1f : 0f);
                ColoredText(Gray, ReadOnlyHelp);
                ImGui.PopTextWrapPos();
            }
        }

        float gap = style.ItemSpacing.X, inner = style.ItemInnerSpacing.X, square = ImGui.GetFrameHeight();
        float zoomWidth = ButtonWidth("12.5%");
        float left = ImGui.GetCursorPosX(), room = ImGui.GetContentRegionAvail().X;
        Span<float> widths = stackalloc float[12];
        int fewerView = 0, fewerEdit = 0;
        MeasureToolbar(widths, fewerView, fewerEdit);
        if (Glyphs.DropsNames)
        {
            Span<float> names = stackalloc float[12];
            MeasureToolbar(names, -1, -1);
            if (map != null && OneLine(names, gap, room))
                while (fewerView < 3 && !OneLine(widths, gap, room)) MeasureToolbar(widths, ++fewerView, ++fewerEdit);
            else
            {
                int lines = OptionRow.Lines(names[..5], gap);
                while (fewerView < 3 && !Fits(widths[..5], gap, room, lines)) MeasureToolbar(widths, ++fewerView, fewerEdit);
                lines = OptionRow.Lines(names[5..], gap);
                while (map != null && fewerEdit < 3 && !Fits(widths[5..], gap, room, lines)) MeasureToolbar(widths, fewerView, ++fewerEdit);
            }
        }
        bool nameSteps = fewerView < 1, nameViews = fewerView < 3, nameClip = fewerEdit < 1, nameTools = fewerEdit < 2, nameRest = fewerEdit < 3;
        float steps = widths[0], zoom = widths[1], views = widths[2], show = widths[3], grid = widths[4],
              layers = widths[5], tools = widths[6], random = widths[7], clip = widths[8], history = widths[9], files = widths[10], play = widths[11];
        float editWidth = layers + tools + random + clip + history + files + play + gap * 6f;
        bool oneLine = map != null && OneLine(widths, gap, room);

        var row = new OptionRow(gap, lines: true);
        row.Place(steps);
        ImGui.BeginDisabled(_place <= 0);
        if (Glyphs.Button("Back", Glyph.Back, name: nameSteps)) Step(game, -1);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip("Go back to the previous map and view. Alt+Left or the mouse's back button.");
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(_place >= _places.Count - 1);
        if (Glyphs.Button("Forward", Glyph.Forward, name: nameSteps)) Step(game, 1);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip("Go forward again. Alt+Right or the mouse's forward button.");

        if (_zoomShown != settings.MapZoom)
        {
            _zoomShown = settings.MapZoom;
            _zoomLabel = $"{settings.MapZoom * 100:0.#}%##zoom";
        }
        row.Place(zoom);
        if (Glyphs.Square("-##zoom_out", Glyph.ZoomOut, "Zoom out", square)) Zoom(-1, null);
        ImGui.SameLine(0, inner);
        if (ImGui.Button(_zoomLabel, new Vector2(zoomWidth, 0f))) _fitOnDraw = true;
        if (HelpHovered()) WrappedTooltip("Fit the map to the view. Ctrl+0. Scroll, or press Ctrl+Plus and Ctrl+Minus, to zoom; drag with the right or middle button, or press Ctrl+arrow keys, to move.");
        ImGui.SameLine(0, inner);
        if (Glyphs.Square("+##zoom_in", Glyph.ZoomIn, "Zoom in", square)) Zoom(1, null);

        row.Place(views);
        ViewButton("Game", Glyph.GameView, nameViews, editor: false,
            "Shows events the way the game draws them.");
        ImGui.SameLine(0, 1f);
        ViewButton("Editor", Glyph.EditorView, nameViews, editor: true,
            "Shows every event as a box with its first page's graphic, like RPG Maker's editor.");

        row.Place(show);
        if (Glyphs.Button("Show...", Glyph.Show, name: nameViews)) ImGui.OpenPopup("##map_show");
        if (ImGui.BeginPopup("##map_show"))
        {
            ImGui.Checkbox("Events", ref settings.ShowEvents);
            ImGui.Checkbox("Event numbers", ref settings.ShowEventIds);
            ImGui.Checkbox("Teleport marks", ref settings.ShowLinks);
            ImGui.SameLine(0, OptionGap);
            ImGui.BeginDisabled(!settings.ShowLinks);
            ImGui.Checkbox("Dots", ref settings.LinkDots);
            ImGui.EndDisabled();
            ImGui.Checkbox("Teleport lines", ref settings.ShowLinkLines);
            ImGui.Checkbox("Where teleports lead", ref settings.ShowLinkPreviews);
            if (HelpHovered()) WrappedTooltip("Hovering a teleport event shows a preview of where it leads.");
            ImGui.Checkbox("Parallax background", ref settings.ShowParallax);
            ImGui.Checkbox("Copies around looping maps", ref settings.ShowLoopCopies);
            if (HelpHovered()) WrappedTooltip("Shows dimmed copies around a looping map so you can see where its edges meet. Drawing on a copy draws on the map.");
            ImGui.BeginDisabled(!settings.ShowLoopCopies);
            float under = ImGui.GetFrameHeight() + style.ItemInnerSpacing.X;
            ImGui.Indent(under);
            float copiesLabel = LabelWidth("Copies each way", "Opacity");
            FormLabel("Copies each way", copiesLabel);
            ImGui.SetNextItemWidth(Em(9f));
            if (ImGui.InputInt("##loop_copy_rings", ref settings.LoopCopyRings, 0, 0)) settings.LoopCopyRings = Math.Clamp(settings.LoopCopyRings, 1, 99);
            FormLabel("Opacity", copiesLabel);
            ImGui.SetNextItemWidth(Em(9f));
            int opacity = (int)MathF.Round(settings.LoopCopyOpacity * 100f);
            if (SliderInt("##loop_copy_opacity", ref opacity, 10, 100, "%d%%")) settings.LoopCopyOpacity = Math.Clamp(opacity, 10, 100) / 100f;
            ImGui.Unindent(under);
            ImGui.EndDisabled();
            ImGui.Checkbox("Blocked collision tiles", ref settings.ShowPassability);
            ImGui.Separator();
            ColoredText(Gray, "Game view");
            ImGui.BeginDisabled(settings.EditorView);
            ImGui.Checkbox("Animated water and tiles", ref settings.AnimateTiles);
            ImGui.Checkbox("Animated events", ref settings.AnimateEvents);
            if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                WrappedTooltip("Plays the events' stepping and spinning. Events don't move from their squares.");
            ImGui.Checkbox("Scrolling parallax background", ref settings.AnimateParallax);
            if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                WrappedTooltip("Scrolls the parallax background at the map's speed.");
            ImGui.Checkbox("Boxes on events that draw nothing", ref settings.ShowEventMarks);
            ImGui.Checkbox("Event pages as the open save picks them", ref settings.PagesFromSave);
            if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                WrappedTooltip("When off, each event shows the page it would in a new game. The changes on the Conditions tab count either way.");
            ImGui.EndDisabled();
            ImGui.EndPopup();
        }
        row.Place(grid);
        if (Glyphs.Button("Grid", Glyph.Grid, filled: settings.ShowGrid, name: nameViews)) settings.ShowGrid = !settings.ShowGrid;
        if (map == null) return;

        if (oneLine)
        {
            ImGui.SameLine(0, 0);
            ImGui.SetCursorPosX(left + room - editWidth);
        }
        var edit = new OptionRow(gap, wraps: !oneLine, lines: true);
        edit.Place(layers);
        LayerButton("Lower", Glyph.Lower, nameRest, EditLayer.Lower, "Draw tiles on the lower layer. F5");
        ImGui.SameLine(0, 1f);
        LayerButton("Upper", Glyph.Upper, nameRest, EditLayer.Upper, "Draw tiles on the upper layer. F6");
        ImGui.SameLine(0, 1f);
        LayerButton("Events", Glyph.Events, nameRest, EditLayer.Events,
            "Edit events: click to select, Ctrl+click to add or drop one, drag to move, double-click an empty square to add one, " +
            "right-click for more. Turn on Select to select several with a box. " +
            "Del, Ctrl+X, Ctrl+C, and Ctrl+V work on the selected events; Ctrl+A selects every event. F7\n" +
            "On the map, the arrow keys move a cursor: Space selects, Enter works like a double-click, " +
            "Shift+arrow keys move the selected events, and Shift+F10 opens the menu.");

        edit.Place(tools);
        bool onTiles = _layer != EditLayer.Events;
        ToolButton("Select", Glyph.Select, nameTools, Tool.Select, onTiles
            ? "Select an area to cut, copy, clear, or move. It takes both layers; squares it leaves get the selected lower tile.\n" +
              "With the keyboard, hold Shift and press the arrow keys to select."
            : "When this is on, dragging draws a box that selects the events in it, and Ctrl+drag adds to the selection. " +
              "Dragging selected events still moves them.");
        ImGui.SameLine(0, 1f);
        ImGui.BeginDisabled(!onTiles);
        ToolButton("Pencil", Glyph.Pencil, nameTools, Tool.Pencil,
            "Draws the selected tiles. Water and terrain blend with what's around them; hold Shift to place a tile as it is. " +
            "Right-click the map, or press I, to pick up a tile.\n" +
            "With the keyboard, the arrow keys move a cursor on the map and Space draws there.");
        ImGui.SameLine(0, 1f);
        ToolButton("Rectangle", Glyph.Rectangle, nameTools, Tool.Rectangle,
            "Drag to fill a rectangle with the selected tiles.\nWith the keyboard, hold Shift and press the arrow keys to size it, then press Space.");
        ImGui.SameLine(0, 1f);
        ToolButton("Oval", Glyph.Oval, nameTools, Tool.Oval,
            "Drag to fill an oval with the selected tiles.\nWith the keyboard, hold Shift and press the arrow keys to size it, then press Space.");
        ImGui.SameLine(0, 1f);
        ToolButton("Fill", Glyph.Fill, nameTools, Tool.Fill,
            "Fills the connected area of the clicked tile.\nWith the keyboard, the arrow keys move a cursor on the map and Space fills from there.");
        edit.Place(random);
        ImGui.BeginDisabled(Locked);
        if (Glyphs.Button("Random", Glyph.Shuffle, filled: work.Settings.RandomTiles, name: nameTools)) work.Settings.RandomTiles = !work.Settings.RandomTiles;
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip("Each square gets a random tile from the selected ones instead of the whole block. Ctrl+click tiles in the palette to pick them one by one.");
        ImGui.EndDisabled();
        ImGui.EndDisabled();

        edit.Place(clip);
        bool selected = onTiles ? _selection != null : _chosen.Count > 0;
        if (ClipButton("Cut", Glyph.Cut, nameClip, selected && !Locked, Helped("Ctrl+X")))
        {
            if (onTiles) CutTiles(map);
            else CutEvents(map);
        }
        ImGui.SameLine(0, inner);
        if (ClipButton("Copy", Glyph.Copy, nameClip, selected, "Ctrl+C"))
        {
            if (onTiles) CopyTiles();
            else CopyEvents(map);
        }
        ImGui.SameLine(0, inner);
        if (ClipButton("Paste", Glyph.Paste, nameClip, (onTiles ? _tileClip != null : _eventClip.Length > 0) && !Locked,
                Helped(onTiles ? "Pastes the cut or copied tiles in the middle of the view, ready to drag into place. Ctrl+V"
                    : "Pastes the cut or copied events in the middle of the view. Ctrl+V")))
        {
            if (onTiles) PasteTiles(map);
            else PasteEvents(map, null);
        }
        ImGui.SameLine(0, inner);
        if (ClipButton("Clear", Glyph.Clear, nameClip, selected && !Locked, Helped(onTiles ? "Del" : "Deletes the selected events. Del")))
        {
            if (onTiles) ClearTiles(map);
            else DeleteEvents(map, Chosen(map));
        }

        var doc = _doc;
        edit.Place(history);
        ImGui.BeginDisabled(Locked || doc is not { Undo.Count: > 0 } && _selection == null);
        if (Glyphs.Button("Undo", Glyph.Undo, name: nameClip)) TakeBack();
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("Ctrl+Z");
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(Locked || doc is not { Redo.Count: > 0 });
        if (Glyphs.Button("Redo", Glyph.Redo, name: nameClip)) MakeAgain();
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("Ctrl+Y");

        edit.Place(files);
        ImGui.BeginDisabled(!map.Dirty || work.ReadOnly);
        if (Glyphs.Button("Save map", Glyph.Save, filled: map.Dirty, name: nameRest)) Save(map);
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip(work.ReadOnly ? "The game is open read-only." : "Saves the map and keeps a backup of the old file. Ctrl+S. Ctrl+Shift+S saves every changed map.");
        ImGui.SameLine(0, inner);
        if (Glyphs.Button("Revert", Glyph.Revert, name: nameRest)) ImGui.OpenPopup("Revert map");
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("Discards every change since the map was last saved.");
        ImGui.EndDisabled();

        edit.Place(play);
        if (Glyphs.Button("Play", Glyph.Play, name: nameRest)) work.Play(null, testMode: true);
        if (HelpHovered())
            WrappedTooltip("Starts a test play with the playtest options. To start on a square, right-click it on the Events layer, " +
                           "or move the keyboard cursor to it and press Shift+F10.");
        float playLeft = ImGui.GetItemRectMin().X;
        ImGui.SameLine(0, 1f);
        if (ImGui.ArrowButton("##playtest_options", ImGuiDir.Down)) ImGui.OpenPopup("##playtest");
        if (HelpHovered()) WrappedTooltip("Playtest options");
        var window = ImGui.GetMainViewport();
        float furthest = window.WorkPos.X + window.WorkSize.X - _playtestWidth - style.WindowPadding.X;
        ImGui.SetNextWindowPos(new Vector2(MathF.Max(window.WorkPos.X, MathF.Min(playLeft, furthest)), ImGui.GetItemRectMax().Y + style.ItemSpacing.Y));
        if (ImGui.BeginPopup("##playtest"))
        {
            _playtestWidth = ImGui.GetWindowSize().X;
            if (ImGui.BeginTable("##playtest_rows", 2, ImGuiTableFlags.SizingFixedFit))
            {
                _playtest.Rows(work, game, wraps: false);
                ImGui.EndTable();
            }
            _playtest.Dialogs(work, game);
            ImGui.EndPopup();
        }

        if (BeginDialog("Revert map"))
        {
            ImGui.TextUnformatted($"Drop every change to map {map.Id:0000} since it was last saved?");
            ImGui.Spacing();
            if (Theme.DangerButton("Revert", DialogButton))
            {
                Revert(game);
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            CancelButton();
            ImGui.SetItemDefaultFocus();
            ImGui.EndPopup();
        }
    }

    private static void MeasureToolbar(Span<float> widths, int view, int edit)
    {
        static float Width(string label, Glyph glyph, int dropped, int set) =>
            dropped < 0 ? ButtonWidth(label) : Glyphs.Width(label, glyph, dropped < set);
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        widths[0] = Width("Back", Glyph.Back, view, 1) + inner + Width("Forward", Glyph.Forward, view, 1);
        widths[1] = ImGui.GetFrameHeight() * 2f + inner * 2f + ButtonWidth("12.5%");
        widths[2] = Width("Game", Glyph.GameView, view, 3) + 1f + Width("Editor", Glyph.EditorView, view, 3);
        widths[3] = Width("Show...", Glyph.Show, view, 3);
        widths[4] = Width("Grid", Glyph.Grid, view, 3);
        widths[5] = Width("Lower", Glyph.Lower, edit, 3) + Width("Upper", Glyph.Upper, edit, 3) + Width("Events", Glyph.Events, edit, 3) + 2f;
        widths[6] = Width("Select", Glyph.Select, edit, 2) + Width("Pencil", Glyph.Pencil, edit, 2) + Width("Rectangle", Glyph.Rectangle, edit, 2) +
                    Width("Oval", Glyph.Oval, edit, 2) + Width("Fill", Glyph.Fill, edit, 2) + 4f;
        widths[7] = Width("Random", Glyph.Shuffle, edit, 2);
        widths[8] = Width("Cut", Glyph.Cut, edit, 1) + Width("Copy", Glyph.Copy, edit, 1) + Width("Paste", Glyph.Paste, edit, 1) +
                    Width("Clear", Glyph.Clear, edit, 1) + inner * 3f;
        widths[9] = Width("Undo", Glyph.Undo, edit, 1) + inner + Width("Redo", Glyph.Redo, edit, 1);
        widths[10] = Width("Save map", Glyph.Save, edit, 3) + inner + Width("Revert", Glyph.Revert, edit, 3);
        widths[11] = Width("Play", Glyph.Play, edit, 3) + (edit < 0 ? 0f : 1f + ImGui.GetFrameHeight());
    }

    private static bool OneLine(ReadOnlySpan<float> widths, float gap, float room) =>
        widths[0] + widths[1] + widths[2] + widths[3] + widths[4] + gap * 4f + gap * 3f +
        (widths[5] + widths[6] + widths[7] + widths[8] + widths[9] + widths[10] + widths[11] + gap * 6f) <= room;

    private static bool Fits(ReadOnlySpan<float> widths, float gap, float room, int lines)
    {
        foreach (float width in widths)
            if (width > room) return false;
        return OptionRow.Lines(widths, gap) <= lines;
    }

    private void LayerButton(string label, Glyph glyph, bool name, EditLayer layer, string help)
    {
        if (Glyphs.Button(label, glyph, filled: _layer == layer, name: name)) SetLayer(layer);
        if (HelpHovered()) WrappedTooltip(help);
    }

    private void ToolButton(string label, Glyph glyph, bool name, Tool tool, string help)
    {
        bool off = Locked && tool != Tool.Select, onTiles = _layer != EditLayer.Events;
        ImGui.BeginDisabled(off);
        if (Glyphs.Button(label, glyph, filled: onTiles ? _tool == tool : _selectsEvents && tool == Tool.Select, name: name))
        {
            if (onTiles) SetTool(tool);
            else _selectsEvents = !_selectsEvents;
        }
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip(off ? ReadOnlyHelp : help);
    }

    private const string ReadOnlyHelp = "The game is open read-only.";

    private string Helped(string help) => Locked ? ReadOnlyHelp : help;

    private static bool ClipButton(string label, Glyph glyph, bool name, bool enabled, string help)
    {
        ImGui.BeginDisabled(!enabled);
        bool pressed = Glyphs.Button(label, glyph, name: name);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip(help);
        return pressed;
    }

    private void ViewButton(string label, Glyph glyph, bool name, bool editor, string help)
    {
        var settings = work.Settings;
        if (Glyphs.Button(label, glyph, filled: settings.EditorView == editor, name: name)) settings.EditorView = editor;
        if (HelpHovered()) WrappedTooltip(help);
    }

    private bool SaveMap(Map map, bool force = false)
    {
        if (work.Game is not { } game) return false;
        try
        {
            string? backup = game.SaveMap(map, work.Settings.SaveBackups, force);
            _mapFactsOf = null;
            if (DocOf(map) is { } saved)
            {
                saved.MarkSaved();
                if (!ReferenceEquals(saved, _doc)) Keep(saved);
            }
            work.Log.Log($"Saved {Path.GetFileName(map.Path)}" + (backup != null ? $"; the old file is kept as {Path.GetFileName(backup)}." : "."));
            return true;
        }
        catch (FileChangedException ex) when (!force)
        {
            work.AskOverwrite(ex, () =>
            {
                if (DocOf(map) != null && SaveMap(map, force: true)) work.Reindex([map.Id]);
            });
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogError($"Could not save {Path.GetFileName(map.Path)}: {ex.Message}");
            return false;
        }
    }

    private Doc? DocOf(Map map) =>
        _doc is { } open && ReferenceEquals(open.Map, map) ? open
        : _unsaved.TryGetValue(map.Id, out var kept) && ReferenceEquals(kept.Map, map) ? kept
        : _kept.TryGetValue(map.Id, out kept) && ReferenceEquals(kept.Map, map) ? kept : null;

    private void Zoom(int steps, Vector2? around)
    {
        float zoom = work.Settings.MapZoom;
        int index = 0;
        for (int i = 0; i < ZoomSteps.Length; i++)
            if (MathF.Abs(ZoomSteps[i] - zoom) < MathF.Abs(ZoomSteps[index] - zoom)) index = i;
        float next = ZoomSteps[Math.Clamp(index + steps, 0, ZoomSteps.Length - 1)];
        if (around is { } offset) _center += offset / zoom - offset / next;
        work.Settings.MapZoom = next;
        _fitFrames = 0;
    }

    private bool IsYume2kki => work.IsYume2kki;
}
