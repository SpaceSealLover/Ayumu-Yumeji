using System.Numerics;
using System.Runtime.CompilerServices;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private readonly MapTabs _tabs = new();
    private int _pickedTab, _shownTab, _menuTab;
    private bool _openPrompt, _promptFailed, _openTabMenu, _reopenTab;
    private readonly List<int> _closingTabs = [], _promptTabs = [];
    private readonly List<string> _promptNames = [];
    private readonly List<Map> _promptMaps = [];
    private string _promptText = "";
    private readonly List<(int Order, int Key)> _tabOrder = [];
    private readonly HashSet<int> _tabsCut = [];
    private float _tabBarWidth;

    private readonly record struct TabName(int Map, bool Changed, float Font, float Most, string Label, string Hidden, bool Cut, float Width);
    private readonly Dictionary<int, TabName> _tabNames = [];
    private const float MostTab = 20f;
    private const string ClosePrompt = "Unsaved changes###close_tab", TabMenu = "##tab_menu";

    internal static void Forget(AppSettings settings) => (settings.MapId, settings.MapTabs) = (0, []);

    private void RestoreTabs(Game game)
    {
        _tabs.Restore(work.Settings.MapTabs, work.Settings.MapId, game.HasMap);
        if (_tabs.Current == null)
        {
            int first = game.HasMap(game.Tree.StartMap) ? game.Tree.StartMap : game.MapFiles.Keys.DefaultIfEmpty(0).Min();
            if (first > 0) _tabs.Open(first);
        }
        Follow(game);
        if (Map != null) AddPlace();
    }

    private bool ShowMap(Game game, int id) => Go(game, id, () => _tabs.Show(id, ImGui.GetTime()));

    private bool OpenTab(Game game, int id) => Go(game, id, () => _tabs.Open(id));

    private bool Go(Game game, int id, Action change)
    {
        bool moved = Map?.Id != id;
        if (moved) KeepPlace();
        if (!Visit(game, id, change)) return false;
        if (moved) AddPlace();
        return true;
    }

    private bool Visit(Game game, int id, Action change)
    {
        if (Map?.Id == id && ReferenceEquals(_sceneGame, game))
        {
            change();
            TabsChanged();
            return true;
        }
        if (Fetch(game, id) is not { } doc) return false;
        Leave();
        change();
        Enter(game, doc);
        TabsChanged();
        return true;
    }

    private void Follow(Game game)
    {
        while (_tabs.Current is { } tab && !(Map?.Id == tab.Map && ReferenceEquals(_sceneGame, game)))
        {
            if (Fetch(game, tab.Map) is { } doc)
            {
                Enter(game, doc);
                break;
            }
            _tabs.Close(_tabs.Active);
        }
        if (_tabs.Current == null)
        {
            _doc = null;
            _scene?.Dispose();
            _scene = null;
        }
        TabsChanged();
    }

    private Doc? Fetch(Game game, int id)
    {
        if (_unsaved.TryGetValue(id, out var doc)) return doc;
        if (_kept.Remove(id, out doc) && FileStamp.Of(doc.Map.Path) == doc.Map.Stamp) return doc;
        try { return new Doc(game.LoadMap(id)); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException)
        {
            work.Log.LogError($"Could not open map {id:0000}: {ex.Message}");
            return null;
        }
    }

    private void Leave()
    {
        if (_stroking && Map is { } drawnOn) EndStroke(drawnOn);
        Deselect();
        (_dragEvent, _collapse) = (0, 0);
        if (_tabs.Current is { } tab && Map is { } map && tab.Map == map.Id)
            tab.View = _fitOnDraw ? null : new MapView(_center, work.Settings.MapZoom, [.. _chosen], _selected, _selectedPage, _eventAnchor, _area);
        Shelve();
    }

    private void Enter(Game game, Doc doc)
    {
        var map = doc.Map;
        _doc = doc;
        _scene?.Dispose();
        _scene = new MapScene(game, map);
        _sceneGame = game;
        if (_scene.Problem != null) work.Log.LogWarning($"Map {map.Id:0000}: {_scene.Problem}");
        work.Settings.MapId = map.Id;
        _title = work.MapLabel(map.Id);
        _facts = Facts(map);
        _shownFor = default;
        _eventRows = null;
        _scrollTreeToMap = true;
        if (_tabs.Current?.View is { } view)
        {
            (_center, work.Settings.MapZoom, _fitOnDraw, _fitFrames) = (view.Center, view.Zoom, false, 0);
            _chosen.Clear();
            foreach (int id in view.Chosen)
                if (map.Events.ContainsKey(id)) _chosen.Add(id);
            (_selected, _selectedPage, _eventAnchor, _area) = (view.Selected, view.Page, view.Anchor, view.Area);
            KeepSelected();
            return;
        }
        _center = new Vector2(map.Width * 8f, map.Height * 8f);
        (_fitOnDraw, _fitFrames) = (true, 30);
        Choose(0);
        (_selectedPage, _area) = (0, 0);
    }

    private void TabsChanged()
    {
        foreach (int id in _kept.Keys.ToList())
            if (!Keeps(_kept[id])) _kept.Remove(id);
        foreach (int key in _tabNames.Keys.ToList())
            if (_tabs.IndexOfKey(key) < 0) _tabNames.Remove(key);
        _tabsCut.RemoveWhere(key => _tabs.IndexOfKey(key) < 0);
        work.Settings.MapTabs = [.. _tabs.Maps];
    }

    private void TakeTabs(Game game)
    {
        int picked = _tabs.IndexOfKey(_pickedTab);
        _pickedTab = 0;
        ActivateTab(game, picked);
        if (_reopenTab) ReopenTab(game);
        if (_closingTabs.Count == 0) return;
        int[] closing = [.. _closingTabs];
        _closingTabs.Clear();
        AskClose(game, closing);
    }

    private void ReopenTab(Game game)
    {
        _reopenTab = false;
        if (_tabs.ToReopen(game.HasMap) is > 0 and int id) Go(game, id, _tabs.Reopen);
    }

    private void ActivateTab(Game game, int index)
    {
        if (index < 0 || index == _tabs.Active) return;
        var tab = _tabs.All[index];
        if (!Go(game, tab.Map, () => _tabs.Activate(index))) _shownTab = tab.Key;
    }

    private void TabKeys(Game game)
    {
        if (ImGui.IsKeyChordPressed((int)(ImGuiKey.ModCtrl | ImGuiKey.W)))
        {
            if (_tabs.Current is { } tab) AskClose(game, [tab.Key]);
        }
        else if (ImGui.IsKeyChordPressed((int)(ImGuiKey.ModCtrl | ImGuiKey.ModShift | ImGuiKey.T))) ReopenTab(game);
        else if (ImGuiP.IsKeyChordPressed((int)(ImGuiKey.ModCtrl | ImGuiKey.ModShift | ImGuiKey.PageDown), ImGuiInputFlags.Repeat)) StepTab(game, 1);
        else if (ImGuiP.IsKeyChordPressed((int)(ImGuiKey.ModCtrl | ImGuiKey.ModShift | ImGuiKey.PageUp), ImGuiInputFlags.Repeat)) StepTab(game, -1);
    }

    private void StepTab(Game game, int by)
    {
        ImGuiP.NavMoveRequestCancel();
        ActivateTab(game, _tabs.Beside(by));
    }

    private void AskClose(Game game, IReadOnlyList<int> keys)
    {
        var closing = new List<int>(keys.Count);
        _promptTabs.Clear();
        _promptNames.Clear();
        foreach (int key in keys)
        {
            int index = _tabs.IndexOfKey(key);
            if (index < 0) continue;
            int id = _tabs.All[index].Map;
            if (!Changed(id)) closing.Add(key);
            else
            {
                _promptTabs.Add(key);
                _promptNames.Add(TreeLabel(game, id));
            }
        }
        CloseTabs(game, closing);
        if (_promptTabs.Count == 0) return;
        (_openPrompt, _promptFailed) = (true, false);
        _promptText = _promptNames.Count == 1 ? $"Save the changes to {_promptNames[0]}?" : $"{_promptNames.Count} maps have unsaved changes:";
    }

    private void CloseTabs(Game game, IReadOnlyCollection<int> keys)
    {
        if (keys.Count == 0) return;
        bool current = _tabs.Current is { } tab && keys.Contains(tab.Key);
        if (current)
        {
            KeepPlace();
            Leave();
        }
        foreach (int key in keys) _tabs.Close(_tabs.IndexOfKey(key), keep: true);
        if (!current)
        {
            TabsChanged();
            return;
        }
        Follow(game);
        if (Map != null) AddPlace();
    }

    private void DrawClosePrompt(Game game)
    {
        if (_openPrompt)
        {
            _openPrompt = false;
            ImGui.OpenPopup(ClosePrompt);
        }
        if (!BeginDialog(ClosePrompt)) return;
        _promptMaps.Clear();
        foreach (int key in _promptTabs)
            if (_tabs.IndexOfKey(key) is >= 0 and int index && Edited(_tabs.All[index].Map) is { Map.Dirty: true } doc) _promptMaps.Add(doc.Map);
        if (_promptMaps.Count == 0)
        {
            ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
            return;
        }
        bool one = _promptNames.Count == 1, saving = false, close = false;
        ImGui.TextUnformatted(_promptText);
        if (!one) DialogList(_promptNames);
        if (_promptFailed) ColoredText(Red, one ? "The map could not be saved. The log says why." : "Some maps could not be saved. The log says why.");
        ImGui.Spacing();
        if (!work.ReadOnly && Theme.PrimaryButton(one ? "Save###save_tabs" : "Save all###save_tabs", DialogButton))
        {
            Save(_promptMaps);
            saving = close = true;
        }
        if (!work.ReadOnly) ImGui.SameLine();
        if (ImGui.Button("Discard changes"))
        {
            foreach (var map in _promptMaps) DiscardMap(game, map.Id);
            close = true;
        }
        ImGui.SameLine();
        CancelButton();
        if (close)
        {
            AskClose(game, [.. _promptTabs]);
            _promptFailed = saving && _openPrompt;
            if (_openPrompt) _openPrompt = false;
            else ImGui.CloseCurrentPopup();
        }
        ImGui.EndPopup();
    }

    private string TreeLabel(Game game, int id) => game.Tree.Maps.TryGetValue(id, out var info) ? NodeLabel(work, info) : work.MapLabel(id);

    private TabName Name(Game game, MapTabs.Tab tab, float most)
    {
        bool changed = Changed(tab.Map);
        float font = ImGui.GetFontSize();
        if (_tabNames.TryGetValue(tab.Key, out var name) && name.Map == tab.Map && name.Changed == changed && name.Font == font && name.Most == most) return name;
        var style = ImGui.GetStyle();
        float around = style.FramePadding.X * 2f + style.ItemInnerSpacing.X + MathF.Round(font);
        string full = Starred(TreeLabel(game, tab.Map), changed), shown = Fit(full, most - around);
        _tabNames[tab.Key] = name = new TabName(tab.Map, changed, font, most, $"{shown}###map_tab{tab.Key}", $"###map_tab{tab.Key}", !ReferenceEquals(shown, full),
                                                MathF.Ceiling(TextWidth(shown) + around));
        return name;
    }

    private void DrawTabs(Game game)
    {
        var tabs = _tabs.All;
        if (tabs.Count == 0) return;
        ImGui.BeginChild("##map_tabs", new Vector2(0f, ImGui.GetFrameHeight()), ImGuiChildFlags.None,
                         ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        float font = ImGui.GetFontSize(), arrows = (font - 2f) * 2f + 1f, hints = font * 2f;
        float most = MathF.Floor(MathF.Min(Em(MostTab), ImGui.GetContentRegionAvail().X - arrows - hints));
        if (ImGui.BeginTabBar("##map_tab_bar", ImGuiTabBarFlags.Reorderable | ImGuiTabBarFlags.FittingPolicyScroll | ImGuiTabBarFlags.NoTooltip))
        {
            var bar = ImGuiP.GetCurrentTabBar();
            int current = _tabs.Current?.Key ?? 0, shown = 0, last = int.MinValue;
            uint active = 0;
            bool moved = false;
            _tabOrder.Clear();
            foreach (var tab in tabs)
            {
                var name = Name(game, tab, most);
                bool tinted = game.Tree.Maps.TryGetValue(tab.Map, out var info) && Tint(game, info, name.Changed);
                ImGui.SetNextItemWidth(name.Width);
                bool open = ImGui.BeginTabItem(_tabsCut.Contains(tab.Key) ? name.Hidden : name.Label, ref Unsafe.NullRef<bool>(),
                                               tab.Key == current && current != _shownTab ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None);
                if (tinted) ImGui.PopStyleColor();
                uint id = ImGui.GetItemID();
                if (tab.Key == current) active = id;
                Vector2 min = ImGui.GetItemRectMin(), max = ImGui.GetItemRectMax();
                bool whole = ImGui.IsItemVisible() && min.X >= bar.ScrollingRectMinX && max.X <= bar.ScrollingRectMaxX;
                if (whole || max.X <= min.X) _tabsCut.Remove(tab.Key);
                else _tabsCut.Add(tab.Key);
                bool over = ImGui.IsItemHovered(), menu = MenuKeyOnItem();
                if (ImGui.IsItemActivated()) _pickedTab = tab.Key;
                if (info != null) WholeName(work, info, name.Cut || !whole);
                if (whole && CloseButton(min, max, tab.Key)) _closingTabs.Add(tab.Key);
                over |= ImGui.IsItemHovered();
                if (over && ImGui.IsMouseClicked(ImGuiMouseButton.Middle)) _closingTabs.Add(tab.Key);
                if ((over && ImGui.IsMouseReleased(ImGuiMouseButton.Right)) || menu) (_menuTab, _openTabMenu) = (tab.Key, true);
                if (open)
                {
                    shown = tab.Key;
                    ImGui.EndTabItem();
                }
                int order = ImGuiP.TabBarGetTabOrder(bar, ImGuiP.TabBarFindTabByID(bar, id));
                (moved, last) = (moved || order < last, order);
                _tabOrder.Add((order, tab.Key));
            }
            if (moved)
            {
                _tabOrder.Sort();
                _tabs.Reorder([.. _tabOrder.Select(tab => tab.Key)]);
                TabsChanged();
            }
            uint arrow = ImGuiP.GetActiveID();
            if (shown != 0 && shown != current && arrow != 0 && (arrow == ImGui.GetID("##<") || arrow == ImGui.GetID("##>"))) _pickedTab = shown;
            if (shown != 0) _shownTab = shown;
            float seen = bar.ScrollingRectMaxX - bar.ScrollingRectMinX;
            if (seen != _tabBarWidth && active != 0)
            {
                _tabBarWidth = seen;
                ImGuiP.TabBarQueueFocus(bar, ImGuiP.TabBarFindTabByID(bar, active));
            }
            var io = ImGui.GetIO();
            if (io.MouseWheel != 0f && io.MouseWheelH == 0f && ImGui.IsWindowHovered()) bar.ScrollingTarget -= io.MouseWheel * seen / 3f;
            ImGui.EndTabBar();
        }
        if (_openTabMenu)
        {
            _openTabMenu = false;
            ImGui.OpenPopup(TabMenu);
        }
        DrawTabMenu(game);
        ImGui.EndChild();
    }

    private void DrawTabMenu(Game game)
    {
        if (!ImGui.BeginPopup(TabMenu)) return;
        var tabs = _tabs.All;
        int at = _tabs.IndexOfKey(_menuTab), count = tabs.Count;
        if (at < 0)
        {
            ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
            return;
        }
        void Closing(int from, int to, int keep = -1)
        {
            for (int i = from; i < to; i++)
                if (i != keep) _closingTabs.Add(tabs[i].Key);
        }
        if (ImGui.MenuItem("Close", "Ctrl+W")) Closing(at, at + 1);
        if (ImGui.MenuItem("Close other tabs", "", false, count > 1)) Closing(0, count, keep: at);
        if (ImGui.MenuItem("Close tabs to the right", "", false, at < count - 1)) Closing(at + 1, count);
        if (ImGui.MenuItem("Close all tabs")) Closing(0, count);
        ImGui.Separator();
        if (ImGui.MenuItem("Reopen closed tab", "Ctrl+Shift+T", false, _tabs.ToReopen(game.HasMap) > 0)) _reopenTab = true;
        ImGui.EndPopup();
    }

    private static bool CloseButton(Vector2 min, Vector2 max, int key)
    {
        var style = ImGui.GetStyle();
        float side = MathF.Round(ImGui.GetFontSize());
        ImGui.SetCursorScreenPos(Snap(new Vector2(max.X - style.FramePadding.X - side, min.Y + style.FramePadding.Y)));
        ImGui.PushID(key);
        ImGui.PushStyleColor(ImGuiCol.Button, 0u);
        bool pressed = GlyphButton("×##close_tab", side);
        ImGui.PopStyleColor();
        ImGui.PopID();
        if (HelpHovered()) WrappedTooltip("Close the tab. Ctrl+W, or middle-click the tab. Ctrl+Shift+T opens it again.");
        return pressed;
    }
}
