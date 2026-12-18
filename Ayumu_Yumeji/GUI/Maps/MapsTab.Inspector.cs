using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private const string EventTab = "Event", EventsTab = "Events", TilesTab = "Tiles", MapTab = "Map", ConditionsTab = "Conditions";

    private string? _tabAsked;
    private string _tabShown = EventTab;
    private string _eventsLabel = "";
    private int _eventsCounted = -1;

    private int _selectedPage;
    private bool _pageSettings;
    private readonly CommandListView _commands = new();
    private string _eventFilter = "", _eventFilterApplied = "\0";
    private List<MapEvent>? _eventRows;
    private int _eventMost, _chosenMost;
    private readonly List<MapEvent> _chosenRows = [];
    private int _markLine = -1;
    private MapEvent? _headEvent, _pagesOf;
    private (int X, int Y) _headAt;
    private string _headName = "", _headProblem = "";
    private int _headNumber, _headX, _headY, _headEditFrame;
    private (Map Map, MapEvent Event, int Number, int X, int Y)? _headEdit;
    private EventPage? _pagesActive, _pagesShown;
    private readonly List<string> _pageLabels = [];
    private readonly ButtonStrip _pageStrip = new();
    private string _pageWhy = "";

    private void Select(int id)
    {
        Choose(id);
        _selectedPage = 0;
        _tabAsked = EventTab;
    }

    private void CenterOn(MapEvent ev) => _center = new Vector2(ev.X * 16f + 8f, ev.Y * 16f + 8f);

    private static string EventLabel(MapEvent ev) =>
        ev.Name.Contains(ev.Id.ToString("0000"), StringComparison.Ordinal) ? ev.Name : $"EV{ev.Id:0000} {ev.Name}";

    private Game? _namesOf;
    private Func<int, string> _switchName = NoName, _variableName = NoName, _itemName = NoName, _actorName = NoName, _chipsetName = NoName;
    private int _itemCount = 1, _actorCount = 1, _chipsetCount = 1;
    private List<string> _charSets = [], _panoramas = [], _backdrops = [], _music = [];
    private RouteSources? _routeSources;
    private readonly RouteEditor _pageRoute = new();
    private MoveRoute? _routeDraft;
    private bool _openRoute;
    private Func<string, Texture?> _charSetPicture = NoPicture, _panoramaPicture = NoPicture, _backdropPicture = NoPicture;
    private Func<int, Texture?> _chipsetPicture = NoPicture;

    private static Texture? NoPicture(string name) => null;
    private static Texture? NoPicture(int id) => null;

    private static string NoName(int id) => "";

    private void Names(Game game)
    {
        if (ReferenceEquals(_namesOf, game)) return;
        _namesOf = game;
        var db = game.Database;
        _switchName = id => work.Term(db.SwitchName(id));
        _variableName = id => work.Term(db.VariableName(id));
        _itemName = id => work.Term(db.ItemName(id));
        _actorName = id => work.Term(db.ActorName(id));
        _chipsetName = id => work.Term(db.Chipsets.TryGetValue(id, out var chipset) ? chipset.Name : "");
        _itemCount = db.Items.Count == 0 ? 1 : db.Items.Keys.Max();
        _actorCount = db.Actors.Count == 0 ? 1 : db.Actors.Keys.Max();
        _chipsetCount = db.Chipsets.Count == 0 ? 1 : db.Chipsets.Keys.Max();
        _charSets = game.AssetNames("CharSet");
        _panoramas = game.AssetNames("Panorama");
        _backdrops = game.AssetNames("Backdrop");
        _music = game.FileNames("Music");
        var previews = work.Previews;
        _charSetPicture = name => previews.Get(game, "CharSet", name);
        _panoramaPicture = name => previews.Get(game, "Panorama", name);
        _backdropPicture = name => previews.Get(game, "Backdrop", name);
        _chipsetPicture = id => db.Chipsets.TryGetValue(id, out var chipset) ? previews.Get(game, "ChipSet", chipset.File) : null;
        _routeSources = new RouteSources(() => game.Database.SwitchCount, _switchName, _charSets, _charSetPicture, game.FileNames("Sound"), work);
    }

    private void DrawInspector(Game game)
    {
        if (Map is not { } map)
        {
            ColoredText(Gray, "No map open.");
            return;
        }
        Names(game);
        float bar = ImGui.GetContentRegionAvail().X;
        if (!ImGui.BeginTabBar("##inspector_tabs")) return;
        string? asked = _tabAsked;
        _tabAsked = null;
        string shown = _tabShown;
        if (_eventsCounted != map.Events.Count)
        {
            _eventsCounted = map.Events.Count;
            _eventsLabel = $"Events ({map.Events.Count})###events";
        }
        if (Tab(EventTab, EventTab, asked))
        {
            shown = EventTab;
            DrawEvent(game, map);
            ImGui.EndTabItem();
        }
        if (Tab(_eventsLabel, EventsTab, asked))
        {
            shown = EventsTab;
            DrawEventList(map);
            ImGui.EndTabItem();
        }
        if (Tab(TilesTab, TilesTab, asked))
        {
            shown = TilesTab;
            if (_scene is { } scene) DrawPalette(scene);
            ImGui.EndTabItem();
        }
        var area = PickedArea(game, map);
        string mapLabel = area != null ? "Area###map_pane" : "Map###map_pane";
        if (Tab(mapLabel, MapTab, asked))
        {
            shown = MapTab;
            if (area != null) DrawAreaInfo(game, map, area);
            else DrawMapInfo(game, map);
            ImGui.EndTabItem();
        }
        TabGap(bar, EventTab, _eventsLabel, TilesTab, mapLabel, ConditionsTab);
        if (Tab(ConditionsTab, ConditionsTab, asked))
        {
            shown = ConditionsTab;
            DrawConditions(game, map);
            ImGui.EndTabItem();
        }
        ImGui.EndTabBar();
        if (shown == _tabShown) return;
        _tabShown = shown;
        if (shown == TilesTab && _layer == EditLayer.Events) SetLayer(_paletteUpper ? EditLayer.Upper : EditLayer.Lower);
        else if (shown is EventTab or EventsTab && _layer != EditLayer.Events) SetLayer(EditLayer.Events);
    }

    private static bool HeadNumber(ref OptionRow row, string label, string id, ref int value, ref bool active)
    {
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        row.Place(TextWidth(label) + inner + ShortNumberWidth);
        ImGui.AlignTextToFramePadding();
        ColoredText(Gray, label);
        ImGui.SameLine(0, inner);
        ImGui.SetNextItemWidth(ShortNumberWidth);
        ImGui.InputInt(id, ref value, 0, 0);
        active |= ImGui.IsItemActive();
        return ImGui.IsItemDeactivatedAfterEdit();
    }

    private string ApplyHead(Map map, MapEvent ev, int number, int x, int y)
    {
        if ((x, y) != (ev.X, ev.Y) && !MoveEvents(map, [ev], x - ev.X, y - ev.Y)) return $"({x}, {y}) is taken or outside the map.";
        return RenumberEvent(map, ev, number) ?? "";
    }

    private void ApplyLeftHead()
    {
        if (_headEdit is not { } edit || _headEditFrame >= ImGui.GetFrameCount() - 1) return;
        _headEdit = null;
        var (map, ev, number, x, y) = edit;
        if (ReferenceEquals(_doc?.Map, map) && map.Events.TryGetValue(ev.Id, out var now) && ReferenceEquals(now, ev) && ApplyHead(map, ev, number, x, y) is { Length: > 0 } problem)
            work.Log.LogWarning($"EV{ev.Id:0000} on map {map.Id:0000}: {problem}");
    }

    private static EventPage? PageNumbered(MapEvent ev, int number)
    {
        foreach (var page in ev.Pages)
            if (page.Number == number) return page;
        return null;
    }

    private void DrawEvent(Game game, Map map)
    {
        if (_chosen.Count > 1)
        {
            DrawChosen(map);
            return;
        }
        if (!map.Events.TryGetValue(_selected, out var ev))
        {
            ImGui.PushTextWrapPos(0f);
            ColoredText(Gray, Locked ? "No event selected. Click one on the map, or select one in the Events list and press Enter."
                : "No event selected. Click one on the map, or select one in the Events list and press Enter. Double-click an empty square to add one.");
            ImGui.PopTextWrapPos();
            return;
        }
        var text = work.Text!;
        var style = ImGui.GetStyle();
        if (_headEvent != ev || _headAt != (ev.X, ev.Y))
        {
            (_headEvent, _headAt) = (ev, (ev.X, ev.Y));
            (_headName, _headProblem) = (ev.Name, "");
        }
        if (!ReferenceEquals(_headEdit?.Event, ev)) (_headNumber, _headX, _headY) = (ev.Id, ev.X, ev.Y);
        float inner = style.ItemInnerSpacing.X, gap = style.ItemSpacing.X;
        float beside = gap + TextWidth("EV") + TextWidth("X") + TextWidth("Y") + inner * 3f + ShortNumberWidth * 3f + gap * 3f + ButtonWidth("Center");
        bool oneLine = ImGui.GetContentRegionAvail().X - beside >= Em(11f);
        ImGui.SetNextItemWidth(oneLine ? -beside : Fill);
        ImGui.BeginDisabled(Locked);
        ImGui.PushID(ev.Id);
        if (InputHint("##event_name", "Name", ref _headName, 256) && _headName != ev.Name)
        {
            var before = ev.Clone();
            ev.Name = _headName;
            Commit(map, ev, before);
        }
        if (oneLine) ImGui.SameLine();
        var row = new OptionRow(gap);
        bool typing = false;
        bool applied = HeadNumber(ref row, "EV", "##event_number", ref _headNumber, ref typing) | HeadNumber(ref row, "X", "##event_x", ref _headX, ref typing) |
                       HeadNumber(ref row, "Y", "##event_y", ref _headY, ref typing);
        ImGui.PopID();
        ImGui.EndDisabled();
        if (applied) _headProblem = ApplyHead(map, ev, _headNumber, _headX, _headY);
        _headEdit = typing ? (map, ev, _headNumber, _headX, _headY) : null;
        if (typing) _headEditFrame = ImGui.GetFrameCount();
        row.Right(ButtonWidth("Center"));
        if (ImGui.Button("Center")) CenterOn(ev);
        if (_headProblem.Length > 0)
        {
            ImGui.PushTextWrapPos(0f);
            ColoredText(Yellow, _headProblem);
            ImGui.PopTextWrapPos();
        }

        if (ev.Pages.Count == 0)
        {
            ColoredText(Gray, "The event has no pages.");
            ImGui.BeginDisabled(Locked);
            if (Glyphs.Button("New page", Glyph.Add)) AddPage(map, ev, null, copy: false);
            ImGui.EndDisabled();
            return;
        }
        var active = PageRules.Active(ev, work.Pages, game.Database.Is2003);
        var page = PageNumbered(ev, _selectedPage) ?? active ?? ev.Pages[0];

        static float PageButtons(bool named) =>
            Glyphs.Width("New page", Glyph.Add, named) + Glyphs.Width("Copy page", Glyph.Copy, named) + Glyphs.Width("Paste page", Glyph.Paste, named) +
            Glyphs.Width("Delete page", Glyph.Delete, named) + ImGui.GetStyle().ItemInnerSpacing.X * 3f;
        bool named = PageButtons(true) <= ImGui.GetContentRegionAvail().X;
        float operations = PageButtons(named);
        ColoredText(Gray, "Page");
        if (HelpHovered())
            WrappedTooltip("* marks the page the game shows: the last one whose conditions are met by the values on the Conditions tab. " +
                           "No * means the event doesn't appear at all. Right-click a page to see the map as if its conditions were met. " +
                           "That changes the values on the Conditions tab, where Reset undoes it.");
        ImGui.SameLine(0, inner);
        if (_pagesOf != ev || _pagesActive != active)
        {
            (_pagesOf, _pagesActive) = (ev, active);
            _pageLabels.Clear();
            foreach (var p in ev.Pages) _pageLabels.Add(p == active ? $"{p.Number}*##page{p.Number}" : $"{p.Number}##page{p.Number}");
        }
        int index = ev.Pages.IndexOf(page);
        if (_pagesShown != page)
        {
            _pagesShown = page;
            _pageStrip.Reveal(index);
        }
        float room = ImGui.GetContentRegionAvail().X;
        bool onLine = room - operations - style.ItemSpacing.X >= Em(7f);
        if (onLine) room -= operations + style.ItemSpacing.X;
        float lineEnd = ImGui.GetCursorPosX() + room;
        int clicked = _pageStrip.Draw("##pages", _pageLabels, index, room);
        if (clicked >= 0) _selectedPage = ev.Pages[clicked].Number;
        if (_pageStrip.RightClicked >= 0) ShowPage(game, ev, ev.Pages[_pageStrip.RightClicked]);
        if (ImGui.BeginPopup("##page_why"))
        {
            ImGui.TextUnformatted(_pageWhy);
            ImGui.EndPopup();
        }
        if (onLine)
        {
            ImGui.SameLine(0, 0);
            ImGui.SetCursorPosX(lineEnd + style.ItemSpacing.X);
        }
        var buttons = new OptionRow(inner, wraps: !onLine);
        buttons.Place(Glyphs.Width("New page", Glyph.Add, named));
        ImGui.BeginDisabled(Locked);
        if (Glyphs.Button("New page", Glyph.Add, name: named, small: true)) AddPage(map, ev, page, copy: false);
        ImGui.EndDisabled();
        buttons.Place(Glyphs.Width("Copy page", Glyph.Copy, named));
        if (Glyphs.Button("Copy page", Glyph.Copy, name: named, small: true) && work.Game is { } source) Clips.Put(EventClip.CopyPage(source, map, page));
        buttons.Place(Glyphs.Width("Paste page", Glyph.Paste, named));
        var copiedPage = Clips.Held(EventClip.PageKind, EventClip.Of);
        ImGui.BeginDisabled(Locked || copiedPage == null);
        if (Glyphs.Button("Paste page", Glyph.Paste, name: named, small: true) && copiedPage != null) PastePage(map, ev, page, copiedPage);
        ImGui.EndDisabled();
        buttons.Place(Glyphs.Width("Delete page", Glyph.Delete, named));
        ImGui.BeginDisabled(Locked || ev.Pages.Count <= 1);
        bool delete = Glyphs.Button("Delete page", Glyph.Delete, name: named, small: true);
        ImGui.EndDisabled();
        if (delete)
        {
            var before = ev.Clone();
            map.RemovePage(ev, page);
            Commit(map, ev, before, merge: false);
            _selectedPage = ev.Pages[Math.Min(index, ev.Pages.Count - 1)].Number;
            return;
        }

        if (_pageSettings ? ImGui.Button("Contents") : Theme.PrimaryButton("Contents")) _pageSettings = false;
        ImGui.SameLine(0, 1f);
        if (_pageSettings ? Theme.PrimaryButton("Settings") : ImGui.Button("Settings")) _pageSettings = true;

        if (_scene is { } scene) DrawGraphicDialog(scene, map, ev, page);
        if (_pageSettings)
        {
            DrawPageSettings(game, map, ev, page);
            return;
        }
        if (_factsOf != page)
        {
            _factsOf = page;
            _showsWhen = text.PageCondition(page.Condition);
            _startsBy = $"{page.TriggerName}, {page.LayerName}";
            _graphic = page.UsesTile ? (page.CharIndex > 0 ? $"Tile {page.CharIndex}" : "(none)")
                                     : $"{page.CharSet} {page.CharIndex + 1}{(page.Translucent ? ", Transparent" : "")}";
        }
        if (BeginFacts("##page_facts"))
        {
            Fact("Conditions", _showsWhen);
            Fact("Trigger", _startsBy);
            FactName("Graphic");
            if (GraphicPreview(page)) _openGraphic = true;
            ImGui.SameLine();
            ImGui.PushTextWrapPos(0f);
            ImGui.TextUnformatted(_graphic);
            ImGui.PopTextWrapPos();
            EndFacts();
        }
        ImGui.Spacing();

        _commands.Changed ??= ApplyCommands;
        _commands.Events ??= EventNames;
        _commandsOn = (map, ev, page);
        _commands.Own = ev.Id;
        _commands.Set(page.Commands, text, work, map.Id);
        if (work.Asks.Take(out CommandAsk asked)) _commands.Edit(asked.Line);
        if (_markLine >= 0)
        {
            _commands.Mark(_markLine);
            _markLine = -1;
        }
        _commands.Draw("##event_commands", work, map.Id);
    }

    private EventPage? _factsOf;
    private string _showsWhen = "", _startsBy = "", _graphic = "";
    private (Map Map, MapEvent Event, EventPage Page)? _commandsOn;

    private readonly List<(int Id, string Name)> _eventNames = [];

    private IReadOnlyList<(int Id, string Name)> EventNames()
    {
        _eventNames.Clear();
        if (Map is { } map)
            foreach (var ev in map.Events.Values) _eventNames.Add((ev.Id, ev.Name));
        return _eventNames;
    }

    private void ApplyCommands(EventCommand[] list)
    {
        if (Locked || _commandsOn is not { } on || !on.Event.Pages.Contains(on.Page)) return;
        var before = on.Event.Clone();
        on.Page.Commands = list;
        Commit(on.Map, on.Event, before, merge: false);
    }

    private void ShowPage(Game game, MapEvent ev, EventPage page)
    {
        var (shown, instead, always) = work.Pages.Show(ev, page, game.Database.Is2003);
        if (shown != null)
        {
            work.Pages = shown;
            return;
        }
        _pageWhy = instead == null ? $"Page {page.Number} can't show."
            : !instead.Condition.Any ? $"Page {instead.Number} would show instead: it has no conditions."
            : always ? $"Page {instead.Number} would show instead: its conditions are met whenever page {page.Number}'s are."
            : $"Page {instead.Number} would show instead.";
        ImGui.OpenPopup("##page_why");
    }

    private void AddPage(Map map, MapEvent ev, EventPage? after, bool copy)
    {
        var before = ev.Clone();
        var added = map.AddPage(ev, after, copy);
        Commit(map, ev, before, merge: false);
        _selectedPage = added.Number;
    }

    private static bool Pick(string id, ref int value, string[] names)
    {
        if (!FittedCombo(id, value >= 0 && value < names.Length ? names[value] : value.ToString())) return false;
        bool changed = false;
        for (int i = 0; i < names.Length; i++)
            if (ImGui.Selectable(names[i], i == value) && i != value) (value, changed) = (i, true);
        ImGui.EndCombo();
        return changed;
    }

    private static bool ConditionRow(string label, int bit, ref int flags)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        bool on = (flags & bit) != 0, clicked = ImGui.Checkbox(label, ref on);
        if (clicked) flags = on ? flags | bit : flags & ~bit;
        ImGui.TableNextColumn();
        ImGui.BeginDisabled(!on);
        return clicked;
    }

    private static readonly string[] MusicTypes = ["Same as parent map", "Event setting", "Specify"];
    private static readonly string[] BackgroundTypes = ["Same as parent map", "Terrain based", "Specify"];
    private static readonly string[] Access = ["Same as parent map", "Enable", "Disable"];
    private static readonly string[] Comparisons =
        ["Equal to", "Greater than or equal to", "Less than or equal to", "Greater than", "Less than", "Not equal to"];
    private static readonly string[] Frequencies = ["1", "2", "3", "4", "5", "6", "7", "8"];
    private static readonly string[] ScrollTypes = ["No loop", "Loop vertically", "Loop horizontally", "Both loop"];

    private void PastePage(Map map, MapEvent ev, EventPage after, EventClip clip)
    {
        if (work.Game is not { } game) return;
        var (lost, lacks) = (new List<string>(), new List<string>());
        if (clip.For(game, lost, lacks) is not [{ Pages: [var pasted, ..] }, ..])
        {
            work.LogUnpasted("page");
            return;
        }
        var before = ev.Clone();
        _selectedPage = map.AddPage(ev, after, pasted).Number;
        Commit(map, ev, before, merge: false);
        work.LogPasted("page", lost, lacks);
    }

    private static void Trailing(string text)
    {
        ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
        ImGui.TextUnformatted(text);
    }

    private void DrawPageSettings(Game game, Map map, MapEvent ev, EventPage page)
    {
        ImGui.BeginChild("##page_settings", new Vector2(0, 0));
        ImGui.BeginDisabled(Locked);
        var db = game.Database;
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X;

        ImGui.SeparatorText("Conditions");
        float after = -(MathF.Max(TextWidth("is ON"), TextWidth("exists")) + inner);
        var c = page.Condition;
        int flags = c.Flags, switchA = c.SwitchA, switchB = c.SwitchB, variable = c.Variable, value = c.Value, item = c.Item,
            actor = c.Actor, timer = c.Timer, timer2 = c.Timer2, comparison = c.Operator;
        bool changed = false;
        if (ImGui.BeginTable("##conditions", 2, ImGuiTableFlags.SizingFixedFit))
        {
            ImGui.TableSetupColumn("##what", ImGuiTableColumnFlags.WidthFixed);
            ImGui.TableSetupColumn("##which", ImGuiTableColumnFlags.WidthStretch);

            changed |= ConditionRow("Switch##a", PageCondition.UsesSwitchA, ref flags);
            changed |= NamePicker.Number("##switch_a", ref switchA, db.SwitchCount, _switchName, after, grows: true);
            Trailing("is ON");
            ImGui.EndDisabled();

            changed |= ConditionRow("Switch##b", PageCondition.UsesSwitchB, ref flags);
            changed |= NamePicker.Number("##switch_b", ref switchB, db.SwitchCount, _switchName, after, grows: true);
            Trailing("is ON");
            ImGui.EndDisabled();

            changed |= ConditionRow("Variable", PageCondition.UsesVariable, ref flags);
            changed |= NamePicker.Number("##variable", ref variable, db.VariableCount, _variableName, after, grows: true);
            Trailing("is");
            var compared = new OptionRow(inner);
            compared.Place(NumberWidth);
            ImGui.SetNextItemWidth(NumberWidth);
            changed |= NumberInput("##value", ref value, game.Runtime.Note(Measure.Variable, value));
            if (db.Is2003)
            {
                compared.Place(NumberWidth);
                ImGui.SetNextItemWidth(Fill);
                changed |= Pick("##comparison", ref comparison, Comparisons);
            }
            else Trailing("or higher");
            ImGui.EndDisabled();

            changed |= ConditionRow("Item", PageCondition.UsesItem, ref flags);
            changed |= NamePicker.Number("##item", ref item, _itemCount, _itemName, after);
            Trailing("exists");
            ImGui.EndDisabled();

            changed |= ConditionRow("Actor", PageCondition.UsesActor, ref flags);
            changed |= NamePicker.Number("##actor", ref actor, _actorCount, _actorName, after);
            Trailing("exists");
            ImGui.EndDisabled();

            changed |= ConditionRow(db.Is2003 ? "Timer 1" : "Timer", PageCondition.UsesTimer, ref flags);
            changed |= Seconds("##timer", ref timer);
            ImGui.EndDisabled();

            if (db.Is2003)
            {
                changed |= ConditionRow("Timer 2", PageCondition.UsesTimer2, ref flags);
                changed |= Seconds("##timer2", ref timer2);
                ImGui.EndDisabled();
            }
            ImGui.EndTable();
        }
        if (changed)
        {
            var before = ev.Clone();
            page.Condition = new PageCondition(flags, switchA, switchB, variable, value, item, actor, Math.Max(0, timer), Math.Max(0, timer2), comparison);
            Commit(map, ev, before);
        }

        ImGui.SeparatorText("Options");
        int trigger = page.Trigger, layer = page.Layer, animation = page.AnimationType, moveType = page.MoveType,
            speed = Math.Clamp(page.MoveSpeed, 1, 6) - 1, frequency = Math.Clamp(page.MoveFrequency, 1, 8) - 1;
        bool noOverlap = page.NoOverlap, set = false;
        if (BeginFacts("##page_form", PageLabel))
        {
            FactName("Movement type", framed: true);
            ImGui.SetNextItemWidth(Fill);
            set |= Pick("##move_type", ref moveType, EventPage.MoveTypeNames);
            FactName("Frequency", framed: true);
            bool beside = ImGui.GetContentRegionAvail().X >= NumberWidth + ImGui.GetStyle().ItemSpacing.X + ButtonWidth("Set custom route...");
            ImGui.SetNextItemWidth(NumberWidth);
            set |= Pick("##frequency", ref frequency, Frequencies);
            if (page.MoveType == 6)
            {
                if (beside) ImGui.SameLine();
                else FactName("", framed: true);
                ImGui.EndDisabled();
                bool route = ImGui.Button("Set custom route...");
                ImGui.BeginDisabled(Locked);
                if (route)
                {
                    var own = page.Route(game.Encoding);
                    _routeDraft = new MoveRoute { Steps = [.. own.Steps], Repeats = own.Repeats, Skips = own.Skips };
                    _pageRoute.Reset();
                    _openRoute = true;
                }
            }
            FactName("Trigger", framed: true);
            ImGui.SetNextItemWidth(Fill);
            set |= Pick("##trigger", ref trigger, EventPage.TriggerNames);
            FactName("Priority", framed: true);
            ImGui.SetNextItemWidth(Fill);
            set |= Pick("##layer", ref layer, EventPage.LayerNames);
            FactName("", framed: true);
            set |= ImGui.Checkbox("Forbid event overlap", ref noOverlap);
            FactName("Animation type", framed: true);
            ImGui.SetNextItemWidth(Fill);
            set |= Pick("##animation", ref animation, EventPage.AnimationNames);
            FactName("Movement speed", framed: true);
            ImGui.SetNextItemWidth(Fill);
            set |= Pick("##speed", ref speed, EventPage.SpeedNames);
            EndFacts();
        }
        if (set)
        {
            var before = ev.Clone();
            (page.Trigger, page.Layer, page.NoOverlap, page.AnimationType, page.MoveType) = (trigger, layer, noOverlap, animation, moveType);
            (page.MoveSpeed, page.MoveFrequency) = (speed + 1, frequency + 1);
            Commit(map, ev, before);
        }

        ImGui.EndDisabled();
        DrawRouteDialog(game, map, ev, page);
        ImGui.BeginDisabled(Locked);

        ImGui.SeparatorText("Graphic");
        string charSet = page.CharSet;
        bool translucent = page.Translucent;
        ImGui.SetNextItemWidth(Fill);
        if (NamePicker.Name("##charset", ref charSet, _charSets, "(Tileset)", _charSetPicture))
        {
            var before = ev.Clone();
            if (charSet.Length == 0 || page.CharSet.Length == 0) page.CharIndex = 0;
            page.CharSet = charSet;
            Commit(map, ev, before, merge: false);
        }
        if (GraphicPreview(page)) _focusGraphic = true;
        ImGui.SameLine();
        if (ImGui.Checkbox("Transparent", ref translucent))
        {
            var before = ev.Clone();
            page.Translucent = translucent;
            Commit(map, ev, before);
        }
        if (_scene is { } inline) DrawGraphicPicker(inline, map, ev, page,
            new Vector2(ImGui.GetContentRegionAvail().X - (ImGui.GetScrollMaxY() > 0f ? 0f : ImGui.GetStyle().ScrollbarSize), float.MaxValue));
        ImGui.EndDisabled();
        ImGui.EndChild();
    }

    private void DrawRouteDialog(Game game, Map map, MapEvent ev, EventPage page)
    {
        if (_openRoute)
        {
            _openRoute = false;
            ImGui.OpenPopup("Move route");
        }
        if (!BeginGrowing("Move route", "move_route", out var grown)) return;
        if (_routeDraft is not { } draft || _routeSources is not { } sources)
        {
            ImGui.CloseCurrentPopup();
            EndGrowing("move_route", grown);
            ImGui.EndPopup();
            return;
        }
        bool repeats = draft.Repeats, skips = draft.Skips;
        _pageRoute.Draw("##page_route", draft.Steps, sources, ref repeats, ref skips, grown);
        (draft.Repeats, draft.Skips) = (repeats, skips);
        ImGui.Spacing();
        ImGui.BeginDisabled(Locked);
        bool apply = Theme.PrimaryButton("OK", DialogButton);
        ImGui.EndDisabled();
        if (apply)
        {
            var before = ev.Clone();
            page.SetRoute(draft, game.Encoding);
            Commit(map, ev, before, merge: false);
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        CancelButton();
        EndGrowing("move_route", grown);
        ImGui.EndPopup();
    }

    private static bool Seconds(string id, ref int seconds)
    {
        int minutes = seconds / 60, rest = seconds % 60;
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        ImGui.PushID(id);
        var row = new OptionRow(inner);
        row.Place(ShortNumberWidth + inner + TextWidth("min"));
        ImGui.SetNextItemWidth(ShortNumberWidth);
        bool changed = ImGui.InputInt("##min", ref minutes, 0, 0);
        Trailing("min");
        row.Place(ShortNumberWidth + inner + TextWidth("sec or less"));
        ImGui.SetNextItemWidth(ShortNumberWidth);
        changed |= ImGui.InputInt("##sec", ref rest, 0, 0);
        ImGui.SameLine(0, inner);
        TextFitted("sec or less");
        ImGui.PopID();
        if (changed) seconds = PlayerLimits.Seconds(minutes, rest);
        return changed;
    }

    private readonly GridCursor _graphicCursor = new();
    private bool _focusGraphic, _openGraphic;

    private void DrawGraphicDialog(MapScene scene, Map map, MapEvent ev, EventPage page)
    {
        if (_openGraphic)
        {
            _openGraphic = false;
            ImGui.OpenPopup("Graphic");
        }
        if (!BeginDialog("Graphic")) return;
        DrawGraphicPicker(scene, map, ev, page, ImGui.GetMainViewport().WorkSize - new Vector2(Em(3f), Em(8f)));
        ImGui.Spacing();
        if (ImGui.Button("Close", DialogButton)) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    private void FocusGraphic()
    {
        if (!_focusGraphic) return;
        _focusGraphic = false;
        ImGui.SetKeyboardFocusHere();
    }

    private static Vector2 GraphicBox => new(Em(60f / 17f), Em(68f / 17f));

    private bool GraphicPreview(EventPage page)
    {
        Vector2 box = GraphicBox, at = ImGui.GetCursorScreenPos();
        bool clicked = ImGui.InvisibleButton("##graphic_preview", box);
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(at, at + box, Rgba(0, 0, 0));
        long ticks = work.Settings.AnimateEvents ? (long)(ImGui.GetTime() * 60.0) : 0;
        if (_scene?.GameSprite(page, ticks) is { } sprite)
        {
            float zoom = MathF.Max(1f, MathF.Min(PixelZoom(2f), MathF.Floor(MathF.Min(box.X / sprite.Width, box.Y / sprite.Height))));
            Sampling.Pixel(dl);
            MapCanvas.SpriteImage(dl, sprite, page, Snap(at + (box - new Vector2(sprite.Width, sprite.Height) * zoom) * 0.5f), zoom, 255);
            Sampling.Smooth(dl);
        }
        dl.AddOutline(at, at + box, ImGui.GetColorU32(ImGuiCol.Border));
        return clicked;
    }

    private void DrawGraphicPicker(MapScene scene, Map map, MapEvent ev, EventPage page, Vector2 room)
    {
        var dl = ImGui.GetWindowDrawList();
        uint accent = ImGui.GetColorU32(Theme.AccentActive);
        var mouse = ImGui.GetIO().MousePos;
        if (page.UsesTile)
        {
            if (scene.Palette(upper: true) is not { } palette)
            {
                ColoredText(Gray, scene.Problem ?? "The map's tileset has no picture.");
                return;
            }
            int scale = Math.Clamp((int)MathF.Min(room.X / palette.Width, room.Y / palette.Height), 1, (int)PixelZoom(2f));
            float cell = TileSet.Size * scale;
            Vector2 origin = ImGui.GetCursorScreenPos(), size = new Vector2(palette.Width, palette.Height) * scale;
            FocusGraphic();
            ImGui.InvisibleButton("##tile_graphic", size, ImGuiButtonFlags.EnableNav);
            var tiles = _graphicCursor;
            bool keys = tiles.Update(MapScene.PaletteColumns, TileId.UpperCount / MapScene.PaletteColumns);
            dl.AddRectFilled(origin, origin + size, Rgba(12, 13, 17));
            Sampling.Pixel(dl);
            dl.AddImage(palette.Ref, origin, origin + size);
            Sampling.Smooth(dl);
            int n = Math.Clamp(page.CharIndex, 0, TileId.UpperCount - 1);
            Frame(dl, origin + new Vector2(n % MapScene.PaletteColumns, n / MapScene.PaletteColumns) * cell, new Vector2(cell), accent);
            if (keys) tiles.Mark(dl, origin + new Vector2(tiles.X, tiles.Y) * cell, origin + new Vector2(tiles.X + 1, tiles.Y + 1) * cell);
            else tiles.Place(n % MapScene.PaletteColumns, n / MapScene.PaletteColumns);
            int picked;
            if (MouseActivated())
                picked = Math.Clamp((int)((mouse.X - origin.X) / cell), 0, MapScene.PaletteColumns - 1) +
                         Math.Clamp((int)((mouse.Y - origin.Y) / cell), 0, TileId.UpperCount / MapScene.PaletteColumns - 1) * MapScene.PaletteColumns;
            else if (tiles.Space || tiles.Enter) picked = tiles.X + tiles.Y * MapScene.PaletteColumns;
            else return;
            if (Locked || picked == page.CharIndex) return;
            var before = ev.Clone();
            page.CharIndex = picked;
            Commit(map, ev, before, merge: false);
            return;
        }
        DrawFrameChoice(map, ev, page);
        if (scene.Sheet(page.CharSet) is not { } sheet)
        {
            ColoredText(Gray, $"CharSet\\{page.CharSet} is missing or can't be read.");
            return;
        }
        {
            float fits = MathF.Min(room.X / sheet.Texture.Width, room.Y / sheet.Texture.Height), scale = fits >= 1f ? MathF.Min(MathF.Floor(fits), PixelZoom(2f)) : fits;
            Vector2 origin = ImGui.GetCursorScreenPos(), size = new Vector2(sheet.Texture.Width, sheet.Texture.Height) * scale;
            FocusGraphic();
            ImGui.InvisibleButton("##sheet_graphic", size, ImGuiButtonFlags.EnableNav);
            var frames = _graphicCursor;
            bool keys = frames.Update(12, 8);
            dl.AddRectFilled(origin, origin + size, sheet.Key != 0 ? sheet.Key : Rgba(12, 13, 17));
            if (scale >= 1f) Sampling.Pixel(dl);
            dl.AddImage(sheet.Texture.Ref, origin, origin + size);
            if (scale >= 1f) Sampling.Smooth(dl);
            int index = Math.Clamp(page.CharIndex, 0, 7), direction = Math.Clamp(page.Direction, 0, 3), step = Math.Clamp(page.Pattern, 0, 2);
            var (frameX, frameY) = MapPicture.CharSetFrame(index, step, direction);
            Frame(dl, origin + new Vector2(frameX, frameY) * scale, new Vector2(24f, 32f) * scale, accent);
            Vector2 frame = new Vector2(24f, 32f) * scale;
            if (keys) frames.Mark(dl, origin + new Vector2(frames.X, frames.Y) * frame, origin + new Vector2(frames.X + 1, frames.Y + 1) * frame);
            else frames.Place(index % 4 * 3 + step, index / 4 * 4 + direction);
            int toIndex, toStep, toDirection;
            if (MouseActivated())
            {
                int x = Math.Clamp((int)((mouse.X - origin.X) / scale), 0, 287), y = Math.Clamp((int)((mouse.Y - origin.Y) / scale), 0, 255);
                (toIndex, toStep, toDirection) = (x / 72 + y / 128 * 4, x % 72 / 24, y % 128 / 32);
            }
            else if (frames.Space || frames.Enter) (toIndex, toStep, toDirection) = (frames.X / 3 + frames.Y / 4 * 4, frames.X % 3, frames.Y % 4);
            else return;
            if (Locked || (toIndex, toStep, toDirection) == (page.CharIndex, page.Pattern, page.Direction)) return;
            var before = ev.Clone();
            (page.CharIndex, page.Pattern, page.Direction) = (toIndex, toStep, toDirection);
            Commit(map, ev, before, merge: false);
            return;
        }
    }

    private void DrawFrameChoice(Map map, MapEvent ev, EventPage page)
    {
        int direction = Math.Clamp(page.Direction, 0, 3), step = Math.Clamp(page.Pattern, 0, 2);
        ImGui.BeginDisabled(Locked);
        if (BeginFacts("##frame_form", PageLabel))
        {
            FactName("Direction", framed: true);
            ImGui.SetNextItemWidth(Fill);
            bool turned = Pick("##direction", ref direction, EventPage.DirectionNames);
            FactName("Pattern", framed: true);
            ImGui.SetNextItemWidth(Fill);
            turned |= Pick("##pattern", ref step, EventPage.PatternNames);
            EndFacts();
            if (turned && !Locked)
            {
                var before = ev.Clone();
                (page.Direction, page.Pattern) = (direction, step);
                Commit(map, ev, before, merge: false);
            }
        }
        ImGui.EndDisabled();
    }

    private static readonly string[] PageLabels = ["Movement type", "Frequency", "Trigger", "Priority", "Animation type", "Movement speed", "Direction", "Pattern"];

    private static float PageLabel => PageLabels.Max(TextWidth);

    private static void Frame(ImDrawListPtr dl, Vector2 min, Vector2 size, uint color)
    {
        Vector2 max = min + size;
        dl.AddOutline(min - Vector2.One, max + Vector2.One, Rgba(0, 0, 0, 200));
        dl.AddOutline(min, max, color);
        dl.AddOutline(min + Vector2.One, max - Vector2.One, color);
    }

    private void DrawEventList(Map map)
    {
        ImGui.SetNextItemWidth(-(ClearButtonSize + ImGui.GetStyle().ItemInnerSpacing.X));
        InputHint("##event_filter", FittingHint("Filter by name or number", "Filter"), ref _eventFilter, 128);
        ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
        ClearButton("×##clear_event_filter", "Clear the filter", ref _eventFilter);

        string filter = _eventFilter.Trim();
        bool fresh = false;
        if (_eventRows == null || filter != _eventFilterApplied)
        {
            fresh = true;
            _eventFilterApplied = filter;
            _eventRows = [.. map.Events.Values.Where(e => filter.Length == 0 ||
                e.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) || e.Id.ToString("0000").Contains(filter, StringComparison.Ordinal))];
            _eventMost = map.Events.Count == 0 ? 0 : map.Events.Keys.Max();
        }
        DrawEventTable(map, _eventRows, fresh, NumberedTable("##event_table", _eventMost), _eventMost);
    }

    private void DrawChosen(Map map)
    {
        bool fresh = _chosenRows.Count != _chosen.Count ||
                     !_chosenRows.TrueForAll(ev => _chosen.Contains(ev.Id) && map.Events.TryGetValue(ev.Id, out var now) && ReferenceEquals(now, ev));
        if (fresh)
        {
            _chosenRows.Clear();
            _chosenRows.AddRange(Chosen(map));
            _chosenMost = _chosenRows.Count == 0 ? 0 : _chosenRows.Max(ev => ev.Id);
        }
        ImGui.PushTextWrapPos(0f);
        ColoredText(Gray, $"{_chosen.Count} events selected");
        ImGui.PopTextWrapPos();
        DrawEventTable(map, _chosenRows, fresh, NumberedTable("##chosen_table", _chosenMost), _chosenMost);
    }

    private void DrawEventTable(Map map, List<MapEvent> rows, bool fresh, string id, int most)
    {
        if (!ImGui.BeginTable(id, 4, Grid | ImGuiTableFlags.ScrollY)) return;
        ImGui.TableSetupScrollFreeze(0, 1);
        string side = (FileLimits.MapSide - 1).ToString();
        NumberColumn("No.", most);
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch);
        TextColumn("At", TextWidth(Id(side, ", ", side)));
        TextColumn("Pages", TextWidth("00"));
        HeadersRow("map_events", rows, fresh, EventOrder);
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(rows.Count);
        MapEvent? deleted = null;
        while (clipper.Step())
            for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                var ev = rows[i];
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                string number = Id(ev.Id.ToString("0000"), "");
                bool chosen = _chosen.Contains(ev.Id), picked = RowSelectable(Id("##ev", number), chosen), enter = EnterOnItem();
                if (picked) ClickRow(rows, i);
                else if (enter && ev.Id != _selected)
                {
                    if (chosen) SetSelected(ev.Id);
                    else Choose(ev.Id);
                    CenterOn(ev);
                }
                if ((ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) || enter) _tabAsked = EventTab;
                if (DeleteOnItem()) deleted = ev;
                ImGui.SameLine(0, 0);
                TextFitted(number);
                ImGui.TableNextColumn(); TextFitted(ev.Name);
                ImGui.TableNextColumn(); TextFitted(Id(ev.X.ToString(), ", ", ev.Y.ToString()));
                ImGui.TableNextColumn(); TextFitted(Id(ev.Pages.Count.ToString(), ""));
            }
        clipper.End();
        clipper.Destroy();
        EndGrid();
        var io = ImGui.GetIO();
        if (deleted != null && map.Events.ContainsKey(deleted.Id)) DeleteEvents(map, _chosen.Contains(deleted.Id) ? Chosen(map) : [deleted]);
        else if (io.KeyCtrl && !io.WantTextInput && ImGui.IsWindowFocused(ImGuiFocusedFlags.ChildWindows) && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup))
        {
            if (!ImGui.IsKeyPressed(ImGuiKey.A, false)) ClipKeys(map, null);
            else
            {
                _chosen.Clear();
                foreach (var ev in rows) _chosen.Add(ev.Id);
                KeepSelected();
            }
        }
    }

    private static Comparison<MapEvent>? EventOrder(string column) => column switch
    {
        "No." => (a, b) => a.Id.CompareTo(b.Id),
        "Name" => (a, b) => Natural.Compare(a.Name, b.Name),
        "At" => (a, b) => a.X.CompareTo(b.X) is var c and not 0 ? c : a.Y.CompareTo(b.Y),
        "Pages" => (a, b) => a.Pages.Count.CompareTo(b.Pages.Count),
        _ => null,
    };

    private void ClickRow(List<MapEvent> rows, int row)
    {
        var ev = rows[row];
        var io = ImGui.GetIO();
        if (io.KeyShift)
        {
            int from = rows.FindIndex(e => e.Id == _eventAnchor);
            if (from < 0) (from, _eventAnchor) = (row, ev.Id);
            _chosen.Clear();
            for (int i = Math.Min(from, row); i <= Math.Max(from, row); i++) _chosen.Add(rows[i].Id);
            SetSelected(ev.Id);
        }
        else if (!io.KeyCtrl) Choose(ev.Id);
        else if (!Toggle(ev.Id)) return;
        CenterOn(ev);
    }

    private Map? _mapFactsOf, _settingsOf;
    private string _mapFile = "", _mapName = "", _mapUnder = "", _leadsTo = "", _reachedFrom = "";
    private int _sizeWidth, _sizeHeight;
    private int _linksCounted = -1;

    private void DrawMapInfo(Game game, Map map)
    {
        ImGui.BeginChild("##map_info_scroll");
        var text = work.Text!;
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X;
        if (_mapFactsOf != map)
        {
            _mapFactsOf = map;
            var node = game.Tree.Maps.GetValueOrDefault(map.Id);
            _mapFile = game.MapFiles.ContainsKey(map.Id) ? Path.GetFileName(map.Path) : "None yet";
            _mapName = node?.Name ?? "";
            _mapUnder = node != null && game.Tree.Maps.TryGetValue(node.Parent, out var parent) && parent.Id != 0 ? text.MapName(parent.Id) : "";
        }
        var tree = game.Tree;
        tree.Maps.TryGetValue(map.Id, out var info);
        if (_settingsOf != map)
        {
            _settingsOf = map;
            (_sizeWidth, _sizeHeight) = (map.Width, map.Height);
        }

        var settings = map.Settings;
        var to = settings;
        if (BeginFacts("##map_form"))
        {
            ImGui.BeginDisabled(Locked);
            if (info != null)
            {
                FactName("Name", framed: true);
                ImGui.SetNextItemWidth(Fill);
                if (Input("##map_name", ref _mapName, 128) && _mapName != info.Name)
                {
                    tree.Rename(map.Id, _mapName);
                    _labels.Clear();
                    _treeLabels.Clear();
                    _title = work.MapLabel(map.Id);
                }
            }
            Fact("File", _mapFile);
            if (_mapUnder.Length > 0) Fact("Under", _mapUnder);

            FactName("Tileset", framed: true);
            int chipset = settings.ChipsetId;
            if (NamePicker.Number("##chipset", ref chipset, _chipsetCount, _chipsetName, Fill, _chipsetPicture)) to = to with { ChipsetId = chipset };

            FactName("Map size", framed: true);
            float side = ShortNumberWidth;
            var size = new OptionRow(inner);
            size.Place(side * 2f + inner * 2f + TextWidth("x"));
            ImGui.SetNextItemWidth(side);
            ImGui.InputInt("##width", ref _sizeWidth, 0, 0);
            ImGui.SameLine(0, inner);
            ImGui.TextUnformatted("x");
            ImGui.SameLine(0, inner);
            ImGui.SetNextItemWidth(side);
            ImGui.InputInt("##height", ref _sizeHeight, 0, 0);
            (_sizeWidth, _sizeHeight) = (Math.Clamp(_sizeWidth, 1, FileLimits.MapSide), Math.Clamp(_sizeHeight, 1, FileLimits.MapSide));
            size.Place(ButtonWidth("Resize"));
            ImGui.BeginDisabled(Locked || _sizeWidth == map.Width && _sizeHeight == map.Height);
            if (ImGui.Button("Resize")) Resize(map, _sizeWidth, _sizeHeight);
            ImGui.EndDisabled();
            if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                WrappedTooltip("Resizes from the top left corner. New squares get the selected lower tile; squares cut off are " +
                               "lost, and events on them stay put.");

            FactName("Scroll type", framed: true);
            int scroll = Math.Clamp(settings.ScrollType, 0, 3);
            ImGui.SetNextItemWidth(Fill);
            if (Pick("##scroll_type", ref scroll, ScrollTypes)) to = to with { ScrollType = scroll };

            if (info != null)
            {
                FactName(game.Database.Is2003 ? "Encounters" : "Encounter(s)", framed: true);
                DrawEncounters(game, info);
                FactName("Set encounter rate", framed: true);
                int steps = info.EncounterSteps;
                ImGui.SetNextItemWidth(NumberWidth);
                if (ImGui.InputInt("##encounter_steps", ref steps, 0, 0)) tree.SetEncounterSteps(map.Id, Math.Max(0, steps));
                if (HelpHovered()) WrappedTooltip("Average number of steps between encounters. 0 means none.");
            }

            FactName("Parallax background", framed: true);
            string picture = settings.HasParallax ? settings.ParallaxName : "";
            ImGui.SetNextItemWidth(Fill);
            if (NamePicker.Name("##parallax", ref picture, _panoramas, "(none)", _panoramaPicture)) to = to with { HasParallax = picture.Length > 0, ParallaxName = picture };

            if (settings.HasParallax)
            {
                bool loopX = settings.ParallaxLoopX, autoX = settings.ParallaxAutoX, loopY = settings.ParallaxLoopY, autoY = settings.ParallaxAutoY;
                int speedX = settings.ParallaxSpeedX, speedY = settings.ParallaxSpeedY;
                float first = MathF.Max(OptionRow.ControlWidth("Loop horizontally", null), OptionRow.ControlWidth("Loop vertically", null));
                FactName("", framed: true);
                Drift("Loop horizontally", first, ref loopX, ref autoX, ref speedX);
                FactName("", framed: true);
                Drift("Loop vertically", first, ref loopY, ref autoY, ref speedY);
                to = to with { ParallaxLoopX = loopX, ParallaxAutoX = autoX, ParallaxSpeedX = speedX, ParallaxLoopY = loopY, ParallaxAutoY = autoY, ParallaxSpeedY = speedY };
            }
            if (info != null)
            {
                FactName("BGM", framed: true);
                int musicType = info.MusicType;
                string music = info.Music == "(OFF)" ? "" : info.Music;
                ImGui.SetNextItemWidth(Fill);
                bool musicSet = Pick("##music_type", ref musicType, MusicTypes);
                if (musicType == 2)
                {
                    ImGui.SetNextItemWidth(-(ImGui.GetFrameHeight() + inner));
                    musicSet |= NamePicker.Name("##music", ref music, _music, "(none)");
                    ImGui.SameLine(0, inner);
                    bool playing = work.IsPlaying("Music", music);
                    ImGui.EndDisabled();
                    bool play = PlayButton("##play_music", playing);
                    ImGui.BeginDisabled(Locked);
                    if (play)
                    {
                        if (playing) work.Sounds.Stop();
                        else work.PlaySound("Music", music);
                    }
                }
                if (musicSet) tree.SetMusic(map.Id, musicType, music);

                FactName("Battle background", framed: true);
                int backType = info.BackgroundType;
                string backdrop = info.Background;
                ImGui.SetNextItemWidth(Fill);
                bool backSet = Pick("##background_type", ref backType, BackgroundTypes);
                if (backType == 2)
                {
                    ImGui.SetNextItemWidth(Fill);
                    backSet |= NamePicker.Name("##background", ref backdrop, _backdrops, "(none)", _backdropPicture);
                }
                if (backSet) tree.SetBackground(map.Id, backType, backdrop);

                int teleport = info.Teleport, escape = info.Escape, saving = info.Save;
                FactName("Teleport", framed: true);
                ImGui.SetNextItemWidth(Fill);
                bool access = Pick("##teleport", ref teleport, Access);
                FactName("Escape", framed: true);
                ImGui.SetNextItemWidth(Fill);
                access |= Pick("##escape", ref escape, Access);
                FactName("Save", framed: true);
                ImGui.SetNextItemWidth(Fill);
                access |= Pick("##saving", ref saving, Access);
                if (access) tree.SetAccess(map.Id, teleport, escape, saving);
            }
            ImGui.EndDisabled();
            EndFacts();
        }
        if (to != settings) ChangeSettings(map, to);
        ImGui.Spacing();
        ImGui.BeginDisabled(Locked);
        if (ImGui.Button("Generate dungeon...")) AskDungeon(game, map.Id);
        ImGui.EndDisabled();

        RefreshLinks(map);
        if (work.Index == null)
        {
            ImGui.Spacing();
            ColoredText(Gray, work.IndexBuilding ? "Reading the game's maps; links show when it's done." : "No links are known.");
            ImGui.EndChild();
            return;
        }
        if (_linksCounted != _linksStamp)
        {
            _linksCounted = _linksStamp;
            _leadsTo = $"Leads to ({Words.Counted(_leads.Maps.Length, "map")})";
            _reachedFrom = $"Reached from ({Words.Counted(_leads.Sources.Length, "map")})";
        }

        ImGui.SeparatorText(_leadsTo);
        for (int i = 0; i < _leads.Maps.Length; i++)
        {
            var way = _leads.Maps[i];
            if (WayRow("##to", i, $"{text.MapName(way.Map)}  x{way.Count}{KindWord(way.Kind)}", out bool hovered))
                work.Asks.Put(new MapTarget(way.Map, way.Lead.ToX, way.Lead.ToY));
            if (!hovered) continue;
            ImGui.BeginTooltip();
            int shown = 0;
            foreach (var (ev, destinations) in _leads.Events)
                foreach (var d in destinations)
                    if (d.Map == way.Map && shown++ < 10)
                    {
                        ImGui.TextUnformatted($"EV{ev:0000}{(d.Lead.Known ? $" to ({d.Lead.ToX}, {d.Lead.ToY})" : "")}{KindWord(d.Kind)}");
                        int shows = _scene!.Map.Events.TryGetValue(ev, out var found) ? Shows(found) : 0;
                        WaitsLine(MapLeads.Under(_guards, _leads.Through(ev, d), work.Pages, shows));
                    }
            ImGui.EndTooltip();
        }

        ImGui.SeparatorText(_reachedFrom);
        for (int i = 0; i < _leads.Sources.Length; i++)
        {
            var way = _leads.Sources[i];
            var at = way.Lead.At;
            if (way.From == 0)
            {
                if (WayRow("##from_ce", i, $"Common event {work.Label(at.Event, game.Database.CommonEventName(at.Event))}", out _))
                    work.OpenRecord(DbSections.CommonEvents, at.Event);
                continue;
            }
            if (WayRow("##from", i, $"{text.MapName(way.From)}  x{way.Count}{KindWord(way.Kind)}", out bool hovered))
                work.Asks.Put(new MapTarget(way.From, way.Lead.FromX, way.Lead.FromY, at.Event, at.Page, at.Line));
            if (!hovered) continue;
            var best = MapLeads.Under(_guards, _leads.From(way.From), work.Pages);
            if (Waits(best.Lead).Length == 0) continue;
            ImGui.BeginTooltip();
            WaitsLine(best);
            ImGui.EndTooltip();
        }
        ImGui.EndChild();
    }

    private static string KindWord(WayKind kind) => kind == WayKind.Free ? "" : ", " + WayWords.Kind(kind);

    private static bool WayRow(string id, int row, string text, out bool hovered)
    {
        ImGui.PushID(row);
        bool clicked = ImGui.Selectable(id);
        ImGui.PopID();
        hovered = ImGui.IsItemHovered();
        ImGui.SameLine(0, 0);
        ImGui.TextUnformatted(Fit(text, ImGui.GetContentRegionAvail().X));
        return clicked;
    }

    private Database? _troopsOf;
    private int _troopsVersion = -1;
    private string[] _troopLines = [];
    private Func<int, string>? _troopLine;

    private string[] TroopLines(Database db)
    {
        if (ReferenceEquals(_troopsOf, db) && _troopsVersion == db.Version) return _troopLines;
        (_troopsOf, _troopsVersion) = (db, db.Version);
        _troopLines = new string[db.Count(DbSections.Troops)];
        for (int i = 0; i < _troopLines.Length; i++) _troopLines[i] = $"{i + 1:0000}: {work.Term(db.Name(DbSections.Troops, i + 1))}";
        return _troopLines;
    }

    private (int Node, int Line) _encounterPicked = (0, -1);
    private static EncounterClip? CopiedEncounter => Clips.Held(EncounterClip.Kind, EncounterClip.Of);

    private void CopyEncounter(int troop)
    {
        if (work.Game is { } game) Clips.Put(EncounterClip.Copy(game, troop));
    }

    private void CutEncounter(IReadOnlyList<int> met, int line, out List<int> to)
    {
        CopyEncounter(met[line]);
        to = [.. met];
        to.RemoveAt(line);
    }

    private List<int>? PastedEncounter(IReadOnlyList<int> met, int line)
    {
        if (work.Game is not { } game || CopiedEncounter is not { } clip) return null;
        var lacks = new List<string>();
        List<int> to = [.. met];
        to.Insert(line, clip.For(game, lacks));
        work.LogPasted("encounter", [], lacks);
        return to;
    }

    private void DrawEncounters(Game game, MapInfo info)
    {
        string[] lines = TroopLines(game.Database);
        _troopLine ??= i => i >= 0 && i < _troopLines.Length ? _troopLines[i] : "";
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X, cross = ImGui.GetFrameHeight();
        var met = info.Encounters;
        List<int>? to = null;
        for (int i = 0; i < met.Count; i++)
        {
            int troop = met[i];
            ImGui.PushID(i);
            ImGui.SetNextItemWidth(-(cross + inner));
            string line = troop >= 1 && troop <= lines.Length ? lines[troop - 1] : troop.ToString("0000");
            int picked = NamePicker.Pick("##troop", line, lines.Length, _troopLine, troop - 1);
            if (picked >= 0 && picked + 1 != troop)
            {
                to = [.. met];
                to[i] = picked + 1;
            }
            Vector2 lineMin = ImGui.GetItemRectMin(), lineMax = ImGui.GetItemRectMax();
            if (ImGui.IsItemClicked(ImGuiMouseButton.Left) || ImGui.IsItemClicked(ImGuiMouseButton.Right) || ImGui.IsItemFocused()) _encounterPicked = (info.Id, i);
            if (_encounterPicked == (info.Id, i))
                ImGui.GetWindowDrawList().AddOutline(lineMin, lineMax, ImGui.GetColorU32(Theme.AccentActive), 2f, style.FrameRounding);
            bool delete = DeleteOnItem();
            if (MenuKeyOnItem()) ImGui.OpenPopup("##encounter_menu");
            if (ImGui.BeginPopupContextItem("##encounter_menu"))
            {
                if (ImGui.MenuItem("Cut", "Ctrl+X")) CutEncounter(met, i, out to);
                if (ImGui.MenuItem("Copy", "Ctrl+C")) CopyEncounter(troop);
                if (ImGui.MenuItem("Paste", "Ctrl+V", false, CopiedEncounter != null)) to = PastedEncounter(met, i);
                ImGui.EndPopup();
            }
            ImGui.SameLine(0, inner);
            if (GlyphButton("×##delete", cross) || (delete && to == null))
            {
                to = [.. met];
                to.RemoveAt(i);
            }
            if (HelpHovered()) ImGui.SetTooltip("Delete");
            ImGui.PopID();
        }
        ImGui.BeginDisabled(lines.Length == 0);
        if (Glyphs.Button("Add troop...", Glyph.Add)) ImGui.OpenPopup("##add_troop");
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip("Each line is equally likely, so a troop listed twice is met twice as often.");
        if (ImGui.BeginPopupContextItem("##encounter_end_menu"))
        {
            _encounterPicked = (info.Id, -1);
            if (ImGui.MenuItem("Paste", "Ctrl+V", false, CopiedEncounter != null)) to = PastedEncounter(met, met.Count);
            ImGui.EndPopup();
        }
        var io = ImGui.GetIO();
        if (to == null && _encounterPicked.Node == info.Id && io.KeyCtrl && ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) && !io.WantTextInput &&
            !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup))
        {
            int line = _encounterPicked.Line;
            bool onLine = line >= 0 && line < met.Count;
            if (onLine && ImGui.IsKeyPressed(ImGuiKey.X, false)) CutEncounter(met, line, out to);
            else if (onLine && ImGui.IsKeyPressed(ImGuiKey.C, false)) CopyEncounter(met[line]);
            else if (ImGui.IsKeyPressed(ImGuiKey.V, false) && CopiedEncounter != null) to = PastedEncounter(met, onLine ? line : met.Count);
        }
        if (ImGui.BeginPopup("##add_troop"))
        {
            int picked = NamePicker.Inside(lines.Length, _troopLine, -1);
            if (picked >= 0)
            {
                to = [.. met];
                to.Add(picked + 1);
            }
            ImGui.EndPopup();
        }
        if (to != null && !Locked) game.Tree.SetEncounters(info.Id, to);
    }

    private int _areaFactsOf;
    private string _areaName = "", _boundsText = "";
    private (int Left, int Top, int Right, int Bottom) _boundsOf = (-1, 0, 0, 0);
    private readonly PlacePicker _boundsPicker = new();
    private const uint BoundsField = 2;

    private void DrawAreaInfo(Game game, Map map, MapInfo area)
    {
        ImGui.BeginChild("##area_info_scroll");
        var tree = game.Tree;
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        if (_areaFactsOf != area.Id) (_areaFactsOf, _areaName) = (area.Id, area.Name);
        if (BeginFacts("##area_form"))
        {
            ImGui.BeginDisabled(Locked);
            FactName("Name", framed: true);
            ImGui.SetNextItemWidth(Fill);
            if (Input("##area_name", ref _areaName, 128) && _areaName != area.Name)
            {
                tree.Rename(area.Id, _areaName);
                _labels.Clear();
                _treeLabels.Clear();
            }

            FactName("Boundaries", framed: true);
            var (left, top, right, bottom) = area.Area;
            if (_boundsOf != area.Area) (_boundsOf, _boundsText) = (area.Area, PlacePicker.BoundsLine(left, top, right - 1, bottom - 1));
            string line = _boundsText;
            ImGui.SetNextItemWidth(-(ButtonWidth("...") + inner));
            Input("##boundaries", ref line, 64, ImGuiInputTextFlags.ReadOnly);
            bool ask = ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
            ImGui.SameLine(0, inner);
            ask |= ImGui.Button("...");
            if (ask)
            {
                int first = Math.Clamp(left, 0, map.Width - 1), firstRow = Math.Clamp(top, 0, map.Height - 1);
                _boundsPicker.AskBounds(BoundsField, "Set boundaries", map.Id, first, firstRow,
                                        Math.Clamp(right - 1, first, map.Width - 1), Math.Clamp(bottom - 1, firstRow, map.Height - 1));
            }

            FactName("Enemy encounters", framed: true);
            DrawEncounters(game, area);
            ImGui.EndDisabled();
            EndFacts();
        }
        _boundsPicker.Draw(game, work);
        if (_boundsPicker.Took(BoundsField, out _, out _, out _) && !Locked)
        {
            var picked = _boundsPicker.Bounds;
            tree.SetArea(area.Id, picked.Left, picked.Top, picked.Right + 1, picked.Bottom + 1);
        }

        ImGui.Spacing();
        ImGui.BeginDisabled(Locked);
        if (Glyphs.Button("Delete area...", Glyph.Delete)) (_deleteNode, _openDelete) = (area.Id, true);
        ImGui.EndDisabled();
        ImGui.EndChild();
    }

    private static void Drift(string loop, float first, ref bool loops, ref bool scrolls, ref int speed)
    {
        ImGui.PushID(loop);
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        var row = new OptionRow();
        row.Checkbox(loop, ref loops, width: first);
        row.Checkbox("Auto scroll", ref scrolls, disabled: !loops);
        row.Place(TextWidth("Speed") + inner + ShortNumberWidth);
        ImGui.BeginDisabled(!loops || !scrolls);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Speed");
        ImGui.SameLine(0, inner);
        ImGui.SetNextItemWidth(ShortNumberWidth);
        ImGui.InputInt("##speed", ref speed, 0, 0);
        speed = Math.Clamp(speed, -PlayerLimits.ParallaxSpeed, PlayerLimits.ParallaxSpeed);
        ImGui.EndDisabled();
        ImGui.PopID();
    }
}
