using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private readonly Dictionary<int, string> _labels = [];
    private readonly Dictionary<(int Id, bool Changed), (float Room, string Label, bool Cut)> _treeLabels = [];
    private int _menuNode;
    private bool _openTreeMenu;
    private bool _intoTree;
    private int _area;

    private MapInfo? PickedArea(Game game, Map map)
    {
        if (_area == 0) return null;
        if (game.Tree.Maps.TryGetValue(_area, out var area) && area.IsArea && area.Parent == map.Id) return area;
        _area = 0;
        return null;
    }

    private int Marked => _area != 0 ? _area : Map?.Id ?? 0;

    private void DrawTree(Game game)
    {
        var style = ImGui.GetStyle();
        ImGui.SetNextItemWidth(-(ClearButtonSize + style.ItemInnerSpacing.X));
        InputHint("##map_filter", FittingHint("Filter by name or number", "Filter"), ref _filter, 128);
        if (EnterPressed() || (ImGui.IsItemFocused() && ImGui.GetCurrentContext().NavMoveDir == ImGuiDir.Down))
        {
            ImGuiP.NavMoveRequestCancel();
            _intoTree = true;
        }
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        ClearButton("×##clear_map_filter", "Clear the filter", ref _filter);
        var row = new OptionRow(style.ItemSpacing.X);
        row.Place(Glyphs.Width("New map...", Glyph.Add));
        ImGui.BeginDisabled(Locked);
        if (Glyphs.Button("New map...", Glyph.Add)) AskNewMap(game, Map?.Id ?? 0);
        ImGui.EndDisabled();
        if (HelpHovered())
            WrappedTooltip("Adds a map under the open one. Right-click a map in the list, or select it and press Shift+F10, to add, rename, move, copy, delete, or shift it.");
        row.Place(Glyphs.Width("New area...", Glyph.Area));
        ImGui.BeginDisabled(Locked || Map is not { } open || !game.Tree.Maps.TryGetValue(open.Id, out var on) || !on.IsMap);
        if (Glyphs.Button("New area...", Glyph.Area)) AskNewArea(game, Map?.Id ?? 0);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip("Adds an area to the open map: a rectangle with its own encounters.");

        ImGui.BeginChild("##map_tree_list", new Vector2(0, 0), ImGuiChildFlags.Borders);
        if (_filter.Trim().Length > 0) DrawFiltered(game);
        else if (game.Tree.Maps.TryGetValue(0, out var root)) foreach (int child in root.Children) DrawNode(game, child);
        else foreach (var info in game.Tree.Maps.Values) DrawLeaf(game, info);
        (_scrollTreeToMap, _intoTree) = (false, false);
        if ((ImGui.IsWindowHovered() && !ImGui.IsAnyItemHovered() && ImGui.IsMouseReleased(ImGuiMouseButton.Right)) ||
            (!_openTreeMenu && ImGui.IsWindowFocused() && MenuKey()))
            (_menuNode, _openTreeMenu) = (0, true);
        if (_openTreeMenu)
        {
            _openTreeMenu = false;
            ImGui.OpenPopup("##tree_menu");
        }
        DrawTreeMenu(game);
        ImGui.EndChild();
        DrawTreeDialogs(game);
        DrawDungeon(game);
    }

    private string Label(MapInfo info)
    {
        if (!_labels.TryGetValue(info.Id, out string? label)) _labels[info.Id] = label = NodeLabel(work, info);
        return label;
    }

    internal static string NodeLabel(Workspace work, MapInfo info)
    {
        string name = work.MapName(info.Name);
        string label = name.Contains(info.Id.ToString("0000"), StringComparison.Ordinal) ? name : $"{info.Id:0000} {name}";
        return info.Type == 2 ? label + "  (area)" : label;
    }

    private static string Starred(string label, bool changed) => changed ? label + " *" : label;

    internal static void FilterMaps(Workspace work, Game game, string filter, List<MapInfo> into)
    {
        into.Clear();
        foreach (var info in game.Tree.Maps.Values)
            if (info.Id != 0 && (info.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) || work.MapName(info.Name).Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                 info.Id.ToString("0000").Contains(filter, StringComparison.Ordinal)))
                into.Add(info);
    }

    internal static string FittedNode(Workspace work, MapInfo info, bool changed, Dictionary<(int Id, bool Changed), (float Room, string Label, bool Cut)> kept,
                                      out bool cut)
    {
        float room = ImGui.GetContentRegionAvail().X - ImGui.GetTreeNodeToLabelSpacing();
        if (!kept.TryGetValue((info.Id, changed), out var label) || label.Room != room)
        {
            string full = Starred(NodeLabel(work, info), changed), shown = Fit(full, room);
            kept[(info.Id, changed)] = label = (room, shown + "###n" + info.Id, !ReferenceEquals(shown, full));
        }
        cut = label.Cut;
        return label.Label;
    }

    internal static void WholeName(Workspace work, MapInfo info, bool cut)
    {
        if (cut && ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip)) WrappedTooltip(NodeLabel(work, info));
    }

    private void NodeClicks(Game game, MapInfo info, bool toggled, bool enter, bool cut)
    {
        WholeName(work, info, cut);
        if ((ImGui.IsItemClicked() || enter) && !toggled) Pick(game, info);
        if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left) && !toggled) Twice(game, info);
        if (ImGui.IsItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Middle)) Pick(game, info, newTab: true);
        if ((ImGui.IsItemHovered() && ImGui.IsMouseReleased(ImGuiMouseButton.Right)) || MenuKeyOnItem()) (_menuNode, _openTreeMenu) = (info.Id, true);
        else if (!Locked && DeleteOnItem()) (_deleteNode, _openDelete) = (info.Id, true);
        if (_scrollTreeToMap && Marked == info.Id) ImGui.SetScrollHereY(0.3f);
        if (_intoTree)
        {
            _intoTree = false;
            ImGuiP.FocusItem();
            ImGui.SetNavCursorVisible(true);
        }
    }

    private void DrawNode(Game game, int id)
    {
        if (!game.Tree.Maps.TryGetValue(id, out var info)) return;
        if (info.Children.Count == 0)
        {
            DrawLeaf(game, info);
            return;
        }
        var flags = ImGuiTreeNodeFlags.OpenOnArrow | ImGuiTreeNodeFlags.SpanAvailWidth;
        if (Marked == id) flags |= ImGuiTreeNodeFlags.Selected;
        if (_scrollTreeToMap && Marked != 0 && IsAncestor(game, id, Marked)) ImGui.SetNextItemOpen(true);
        bool changed = Changed(id);
        string label = FittedNode(work, info, changed, _treeLabels, out bool cut);
        bool enter = EnterOn(label), tinted = Tint(game, info, changed);
        bool open = ImGui.TreeNodeEx(label, flags);
        if (tinted) ImGui.PopStyleColor();
        NodeClicks(game, info, ImGui.IsItemToggledOpen(), enter, cut);
        if (!open) return;
        foreach (int child in info.Children) DrawNode(game, child);
        ImGui.TreePop();
    }

    internal static bool IsAncestor(Game game, int ancestor, int id)
    {
        for (int guard = 0; guard < 64 && game.Tree.Maps.TryGetValue(id, out var info) && info.Id != 0; guard++)
        {
            if (info.Parent == ancestor) return true;
            id = info.Parent;
        }
        return false;
    }

    private void DrawLeaf(Game game, MapInfo info)
    {
        bool changed = Changed(info.Id), tinted = Tint(game, info, changed);
        var flags = ImGuiTreeNodeFlags.Leaf | ImGuiTreeNodeFlags.NoTreePushOnOpen | ImGuiTreeNodeFlags.SpanAvailWidth;
        if (Marked == info.Id) flags |= ImGuiTreeNodeFlags.Selected;
        string label = FittedNode(work, info, changed, _treeLabels, out bool cut);
        bool enter = EnterOn(label);
        ImGui.TreeNodeEx(label, flags);
        if (tinted) ImGui.PopStyleColor();
        NodeClicks(game, info, toggled: false, enter || ImGui.IsItemActivated(), cut);
    }

    private bool Tint(Game game, MapInfo info, bool changed)
    {
        if (!changed) return GrayIfNoFile(game, work, info);
        ImGui.PushStyleColor(ImGuiCol.Text, Yellow);
        return true;
    }

    internal static bool GrayIfNoFile(Game game, Workspace work, MapInfo info)
    {
        if (!info.IsMap || game.MapFiles.ContainsKey(info.Id) || work.MapInMemory?.Invoke(info.Id) is { Dirty: true }) return false;
        ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));
        return true;
    }

    private static int MapOf(Game game, int id)
    {
        for (int guard = 0; guard < 16 && game.Tree.Maps.TryGetValue(id, out var node) && node.Type == 2; guard++) id = node.Parent;
        return id;
    }

    private void Pick(Game game, MapInfo info, bool newTab = false)
    {
        int id = MapOf(game, info.Id);
        if (!game.HasMap(id)) return;
        bool opened = Map?.Id != id;
        if (newTab ? !OpenTab(game, id) : opened && !ShowMap(game, id)) return;
        if (!info.IsArea) _area = 0;
        else ShowArea(info, reveal: !opened);
    }

    private void Twice(Game game, MapInfo info)
    {
        int id = MapOf(game, info.Id);
        if (game.HasMap(id)) Go(game, id, () => _tabs.OpenTwice(id, ImGui.GetTime(), ImGui.GetIO().MouseDoubleClickTime));
    }

    private void ShowArea(MapInfo area, bool reveal)
    {
        (_area, _tabAsked) = (area.Id, MapTab);
        if (!reveal) return;
        var (left, top, right, bottom) = area.Area;
        Vector2 min = new Vector2(left, top) * 16f, max = new Vector2(right, bottom) * 16f, half = _canvasSize * 0.5f / work.Settings.MapZoom;
        if (min.X < _center.X - half.X || min.Y < _center.Y - half.Y || max.X > _center.X + half.X || max.Y > _center.Y + half.Y)
            _center = (min + max) * 0.5f;
    }

    private void DrawFiltered(Game game)
    {
        string filter = _filter.Trim();
        if (filter != _treeFilterApplied)
        {
            _treeFilterApplied = filter;
            FilterMaps(work, game, filter, _filtered);
        }
        if (_filtered.Count == 0) ColoredText(Gray, "No map matches.");
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(_filtered.Count);
        while (clipper.Step())
            for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++) DrawLeaf(game, _filtered[i]);
        clipper.End();
        clipper.Destroy();
    }

    private void TreeChanged()
    {
        _labels.Clear();
        _treeLabels.Clear();
        _treeFilterApplied = "\0";
        _tabNames.Clear();
        if (Map is { } map) _title = work.MapLabel(map.Id);
        _mapFactsOf = null;
        _areaFactsOf = 0;
    }

    private void FlushTree(Game game) => work.WriteTree(game);

    private void DrawTreeMenu(Game game)
    {
        if (!ImGui.BeginPopup("##tree_menu")) return;
        var tree = game.Tree;
        tree.Maps.TryGetValue(_menuNode, out var info);
        bool node = info != null && info.Id != 0;
        if (node) ColoredText(Gray, Label(info!));
        bool area = node && info!.IsArea;
        if (area && ImGui.MenuItem("Area settings")) Pick(game, info!);
        if (node && info!.IsMap)
        {
            if (ImGui.MenuItem("Open in new tab")) OpenTab(game, info.Id);
            ImGui.Separator();
        }
        if (!area && ImGui.MenuItem(node ? "New map under this one..." : "New map...", "", false, !Locked)) AskNewMap(game, node ? info!.Id : 0);
        if (node)
        {
            var siblings = tree.Maps.TryGetValue(info!.Parent, out var parent) ? parent.Children : [];
            int at = siblings.IndexOf(info.Id);
            if (info.IsMap && ImGui.MenuItem("New area...", "", false, !Locked)) AskNewArea(game, info.Id);
            if (ImGui.MenuItem("Rename...", "", false, !Locked)) (_renameNode, _renameText, _openRename) = (info.Id, info.Name, true);
            if (ImGui.MenuItem("Move up", "", false, at > 0 && !Locked) && tree.Shift(info.Id, -1)) TreeChanged();
            if (ImGui.MenuItem("Move down", "", false, at >= 0 && at < siblings.Count - 1 && !Locked) && tree.Shift(info.Id, 1)) TreeChanged();
            ImGui.Separator();
            if (info.IsMap)
            {
                if (ImGui.MenuItem("Copy")) CopyMap(game, info);
                if (ImGui.MenuItem("Paste", "", false, CopiedMap != null && !Locked)) PasteMap(game, info.Id);
            }
            if (ImGui.MenuItem("Delete...", "", false, !Locked)) (_deleteNode, _openDelete) = (info.Id, true);
            if (info.IsMap)
            {
                ImGui.Separator();
                if (ImGui.MenuItem("Shift...", "", false, !Locked)) AskShift(game, info.Id);
                if (ImGui.MenuItem("Generate dungeon...", "", false, !Locked)) AskDungeon(game, info.Id);
                ImGui.Separator();
                ExplorerMenu(info.Id, game.MapFiles.ContainsKey(info.Id));
            }
        }
        else if (ImGui.MenuItem("Paste", "", false, CopiedMap != null && !Locked)) PasteMap(game, 0);
        ImGui.EndPopup();
    }

    private void ExplorerMenu(int map, bool enabled)
    {
        if (!ImGui.BeginMenu("Explorer", enabled)) return;
        bool show = ImGui.MenuItem("Show");
        if (ImGui.MenuItem("Route from here")) work.AskExplorer(from: map);
        bool to = ImGui.MenuItem("Route to here");
        bool center = work.IsCenter(map);
        if (ImGui.MenuItem("Start/Center", "", center, !center || map != work.Game?.Tree.StartMap)) work.SetCenter(map, !center);
        bool debugRoom = work.IsDebugRoom(map);
        if (ImGui.MenuItem("Debug room", "", debugRoom)) work.SetDebugRoom(map, !debugRoom);
        if (show || to) work.AskExplorer(select: map, onlyRoutes: to, show: true);
        ImGui.EndMenu();
    }

    private static MapClip? CopiedMap => Clips.Held(MapClip.Kind, MapClip.Of);

    private void CopyMap(Game game, MapInfo info)
    {
        try
        {
            var doc = Edited(info.Id);
            byte[] file;
            if (doc is { Map.Dirty: true })
            {
                if (_stroking && ReferenceEquals(doc, _doc)) EndStroke(doc.Map);
                file = doc.Map.ToBytes();
                if (doc.Undo is [.., EventEdit typed]) typed.Open = false;
            }
            else file = game.ReadMapBytes(info.Id);
            Clips.Put(MapClip.Copy(game, info, file));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            work.Log.LogError($"Could not copy map {info.Id:0000}: {ex.Message}");
        }
    }

    private void PasteMap(Game game, int parent, bool force = false)
    {
        if (Locked || CopiedMap is not { } clip) return;
        var (lost, lacks) = (new List<string>(), new List<string>());
        if (clip.For(game, lost, lacks) is not { } copy)
        {
            work.LogUnpasted("map");
            return;
        }
        try
        {
            var info = game.PasteMap(parent, copy.Name, copy.File, copy.Fields, work.Settings.SaveBackups, force);
            work.Log.Log($"Made map {info.Id:0000} {info.Name} as a copy of map {clip.Id:0000}.");
            work.LogPasted("map", lost, lacks);
            TreeChanged();
            work.GameChanged();
            work.Reindex([info.Id]);
            OpenTab(game, info.Id);
        }
        catch (FileChangedException ex) when (!force)
        {
            work.AskOverwrite(ex, () =>
            {
                if (ReferenceEquals(work.Game, game)) PasteMap(game, parent, force: true);
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogError($"Could not paste the map: {ex.Message}");
        }
    }

    private void AskShift(Game game, int id)
    {
        if (Locked || !ShowMap(game, id)) return;
        _openShift = true;
    }

    private bool _openNew, _openNewArea, _openRename, _openDelete, _openShift;
    private int _newParent, _newChipset = 1, _newWidth = 20, _newHeight = 15, _renameNode, _deleteNode;
    private string _newName = "", _renameText = "", _deleteText = "";
    private int _newAreaMap;
    private string _newAreaOn = "", _newAreaName = "";
    private bool _renameArea, _deleteArea, _deleteFiles;
    // Direction: 0 up, 1 left, 2 right, 3 down.
    private int _shiftDirection, _shiftCount = 1;
    private readonly List<int> _parents = [];
    private Func<int, string>? _parentName;

    private void AskNewMap(Game game, int parent)
    {
        if (Locked) return;
        parent = MapOf(game, parent);
        (_newParent, _newName, _openNew) = (parent, $"MAP{game.Tree.FreeId():0000}", true);
        if (Map is { } map) _newChipset = map.ChipsetId;
        _parents.Clear();
        _parents.Add(0);
        foreach (int id in game.Tree.Order)
            if (id != 0 && game.Tree.Maps.TryGetValue(id, out var info) && info.IsMap) _parents.Add(id);
        var text = work.Text!;
        _parentName = i => _parents[i] == 0 ? "(the top of the tree)" : text.MapName(_parents[i]);
    }

    private void AskNewArea(Game game, int map)
    {
        if (Locked) return;
        if (!game.Tree.Maps.TryGetValue(map, out var info) || !info.IsMap) return;
        (_newAreaMap, _newAreaOn, _newAreaName, _openNewArea) = (map, work.Text!.MapName(map), $"AREA{game.Tree.FreeId():0000}", true);
    }

    private void CreateArea(Game game)
    {
        if (Locked || !ShowMap(game, _newAreaMap)) return;
        if (Map is not { } map || game.Tree.AddArea(map.Id, _newAreaName.Trim(), 0, 0, map.Width, map.Height) is not { } area) return;
        work.Log.Log($"Made area {area.Id:0000} {area.Name} on map {map.Id:0000}.");
        FlushTree(game);
        TreeChanged();
        ShowArea(area, reveal: false);
        _scrollTreeToMap = true;
    }

    private void DrawTreeDialogs(Game game)
    {
        var style = ImGui.GetStyle();
        if (_openNew) ImGui.OpenPopup("New map");
        if (_openNewArea) ImGui.OpenPopup("New area");
        if (_openRename)
        {
            _renameArea = game.Tree.Maps.TryGetValue(_renameNode, out var renamed) && renamed.IsArea;
            ImGui.OpenPopup("###rename_node");
        }
        if (_openDelete)
        {
            _deleteArea = game.Tree.Maps.TryGetValue(_deleteNode, out var deleted) && deleted.IsArea;
            var under = game.Tree.Subtree(_deleteNode).Skip(1).Select(id => game.Tree.Maps[id]).ToList();
            int maps = under.Count(n => n.IsMap), areas = under.Count - maps;
            string with = (maps, areas) switch
            {
                (0, 0) => "",
                (_, 0) => maps == 1 ? ", with the map under it" : $", with the {maps} maps under it",
                (0, _) => areas == 1 ? ", with its area" : $", with its {areas} areas",
                _ => $", with the {Words.Counted(maps, "map")} and {Words.Counted(areas, "area")} under it",
            };
            _deleteText = $"Delete {(_deleteArea ? "area" : "map")} {work.Text!.MapName(_deleteNode)}{with}?";
            _deleteFiles = game.Tree.Subtree(_deleteNode).Any(game.MapFiles.ContainsKey);
            ImGui.OpenPopup("###delete_node");
        }
        if (_openShift) ImGui.OpenPopup("Shift map");
        bool appearing = _openNew || _openNewArea || _openRename || _openShift;
        _openNew = _openNewArea = _openRename = _openDelete = _openShift = false;

        if (BeginDialog("New map"))
        {
            float label = LabelWidth("Tileset", "Under", "Name", "Size"), field = Em(26f), inner = style.ItemInnerSpacing.X;
            FormLabel("Name", label);
            ImGui.SetNextItemWidth(field);
            if (appearing) ImGui.SetKeyboardFocusHere();
            Input("##new_name", ref _newName, 128);
            bool entered = EnterPressed();

            FormLabel("Under", label);
            ImGui.SetNextItemWidth(field);
            int parentAt = Math.Max(0, _parents.IndexOf(_newParent));
            int picked = NamePicker.Pick("##new_parent", _parentName!(parentAt), _parents.Count, _parentName!, parentAt);
            if (picked >= 0) _newParent = _parents[picked];

            FormLabel("Tileset", label);
            NamePicker.Number("##new_chipset", ref _newChipset, _chipsetCount, _chipsetName, field - NumberWidth - inner, _chipsetPicture);

            FormLabel("Size", label);
            float side = ShortNumberWidth;
            ImGui.SetNextItemWidth(side);
            ImGui.InputInt("##new_width", ref _newWidth, 0, 0);
            ImGui.SameLine(0, inner);
            ImGui.TextUnformatted("x");
            ImGui.SameLine(0, inner);
            ImGui.SetNextItemWidth(side);
            ImGui.InputInt("##new_height", ref _newHeight, 0, 0);
            (_newWidth, _newHeight) = (Math.Clamp(_newWidth, 1, Lcf.FileLimits.MapSide), Math.Clamp(_newHeight, 1, Lcf.FileLimits.MapSide));
            ImGui.SameLine();
            ColoredText(Gray, "squares; a screen is 20 x 15");

            ImGui.Spacing();
            ImGui.BeginDisabled(_newName.Trim().Length == 0);
            bool create = Theme.PrimaryButton("Create", DialogButton) || ((entered || EnterInBox()) && _newName.Trim().Length > 0);
            ImGui.EndDisabled();
            if (create)
            {
                CreateMap(game);
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            CancelButton();
            ImGui.EndPopup();
        }

        if (BeginDialog("New area"))
        {
            float label = LabelWidth("Name", "Map");
            FormLabel("Name", label);
            ImGui.SetNextItemWidth(Em(26f));
            if (appearing) ImGui.SetKeyboardFocusHere();
            Input("##new_area_name", ref _newAreaName, 128);
            bool entered = EnterPressed();
            FormLabel("Map", label);
            ImGui.TextUnformatted(_newAreaOn);

            ImGui.Spacing();
            ImGui.BeginDisabled(_newAreaName.Trim().Length == 0);
            bool create = Theme.PrimaryButton("Create", DialogButton) || (entered && _newAreaName.Trim().Length > 0);
            ImGui.EndDisabled();
            if (create)
            {
                CreateArea(game);
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            CancelButton();
            ImGui.EndPopup();
        }

        if (BeginDialog(_renameArea ? "Rename area###rename_node" : "Rename map###rename_node"))
        {
            ImGui.SetNextItemWidth(Em(26f));
            if (appearing) ImGui.SetKeyboardFocusHere();
            Input("##rename", ref _renameText, 128);
            bool entered = EnterPressed();
            ImGui.Spacing();
            if (Theme.PrimaryButton("Rename", DialogButton) || entered)
            {
                game.Tree.Rename(_renameNode, _renameText);
                TreeChanged();
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            CancelButton();
            ImGui.EndPopup();
        }

        if (BeginDialog(_deleteArea ? "Delete area###delete_node" : "Delete map###delete_node"))
        {
            ImGui.TextUnformatted(_deleteText);
            if (_deleteFiles && (game.Delta != null || work.Settings.KeepDeleted))
                ColoredText(Gray, game.Delta != null ? "The map files in the delta folder are deleted. The game folder keeps its own."
                                                     : "The map files are kept in the game folder with \".deleted\" added to their names.");
            ImGui.Spacing();
            if (Theme.DangerButton("Delete", DialogButton))
            {
                DeleteMaps(game, _deleteNode);
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            CancelButton();
            ImGui.SetItemDefaultFocus();
            ImGui.EndPopup();
        }

        if (BeginDialog("Shift map"))
        {
            float label = LabelWidth("Shift direction", "Tile count");
            float across = OptionRow.ControlWidth("Left", null) + OptionGap + OptionRow.ControlWidth("Right", null);
            float between = (across - MathF.Max(OptionRow.ControlWidth("Up", null), OptionRow.ControlWidth("Down", null))) * 0.5f;
            FormLabel("Shift direction", label);
            float start = ImGui.GetCursorPosX();
            ImGui.SetCursorPosX(start + between);
            if (ImGui.RadioButton("Up", _shiftDirection == 0)) _shiftDirection = 0;
            ImGui.SetCursorPosX(start);
            if (ImGui.RadioButton("Left", _shiftDirection == 1)) _shiftDirection = 1;
            ImGui.SameLine(0, OptionGap);
            if (ImGui.RadioButton("Right", _shiftDirection == 2)) _shiftDirection = 2;
            ImGui.SetCursorPosX(start + between);
            if (ImGui.RadioButton("Down", _shiftDirection == 3)) _shiftDirection = 3;

            FormLabel("Tile count", label);
            ImGui.SetNextItemWidth(ShortNumberWidth);
            if (appearing) ImGui.SetKeyboardFocusHere();
            ImGui.InputInt("##shift_count", ref _shiftCount, 0, 0);
            bool entered = EnterPressed();
            bool sideways = _shiftDirection is 1 or 2;
            _shiftCount = Math.Clamp(_shiftCount, 1, Map is { } open ? sideways ? open.Width : open.Height : 1);

            ImGui.Spacing();
            if (Theme.PrimaryButton("OK", DialogButton) || entered)
            {
                int by = _shiftDirection is 0 or 1 ? -_shiftCount : _shiftCount;
                if (Map is { } map) ShiftMap(game, map, sideways ? by : 0, sideways ? 0 : by);
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            CancelButton();
            ImGui.EndPopup();
        }
    }

    private void CreateMap(Game game, bool force = false)
    {
        if (Locked) return;
        try
        {
            var info = game.CreateMap(_newParent, _newName.Trim(), _newChipset, _newWidth, _newHeight, work.Settings.SaveBackups, force: force);
            work.Log.Log($"Made map {info.Id:0000} {info.Name}, {_newWidth} x {_newHeight}.");
            TreeChanged();
            work.GameChanged();
            OpenTab(game, info.Id);
        }
        catch (FileChangedException ex) when (!force)
        {
            work.AskOverwrite(ex, () =>
            {
                if (ReferenceEquals(work.Game, game)) CreateMap(game, force: true);
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogError($"Could not make the map: {ex.Message}");
        }
    }

    private void DeleteMaps(Game game, int id, bool force = false)
    {
        if (Locked) return;
        try
        {
            int parent = game.Tree.Maps.TryGetValue(id, out var info) ? info.Parent : 0;
            bool area = info is { IsArea: true };
            var gone = game.DeleteMaps(id, work.Settings.SaveBackups, work.Settings.KeepDeleted, force);
            foreach (int map in gone)
            {
                _unsaved.Remove(map);
                _kept.Remove(map);
                _tabs.Close(_tabs.IndexOf(map));
            }
            work.Log.Log(area ? $"Deleted area {id:0000}."
                : gone.Count == 1 ? $"Deleted map {id:0000}." : $"Deleted map {id:0000} and the {gone.Count - 1} under it.");
            TreeChanged();
            work.GameChanged();
            if (gone.Contains(_area)) _area = 0;
            if (!area) work.Reindex(gone);
            if (Map is not { } open || !gone.Contains(open.Id))
            {
                TabsChanged();
                return;
            }
            (_doc, _stroking) = (null, false);
            Deselect();
            _scene?.Dispose();
            _scene = null;
            if (_tabs.Current == null && game.HasMap(parent)) _tabs.Open(parent);
            Follow(game);
        }
        catch (FileChangedException ex) when (!force)
        {
            work.AskOverwrite(ex, () =>
            {
                if (ReferenceEquals(work.Game, game)) DeleteMaps(game, id, force: true);
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogError($"Could not delete the map: {ex.Message}");
        }
    }
}
