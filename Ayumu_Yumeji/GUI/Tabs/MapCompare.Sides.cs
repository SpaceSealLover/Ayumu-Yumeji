using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapCompare
{
    private readonly record struct Fact(string Name, string Here, string There, int Part = -1, bool Pictures = false);

    private readonly CommandListView _hereList = new() { Tools = false }, _thereList = new() { Tools = false, Leads = false };
    private readonly ListPair _pair = new();
    private readonly ButtonStrip _strip = new();
    private readonly List<string> _pageLabels = [];
    private List<DiffRow> _pages = [];
    private int _page;
    private List<Fact> _facts = [];
    private EventPage? _herePage, _therePage;
    private EventCommand[] _thereCommands = [];
    private readonly MapLens _near = new();
    private bool _nearFit;

    private void Show(MapChange? change)
    {
        (_pages, _facts, _herePage, _therePage, _nearFit) = ([], [], null, null, true);
        _pageLabels.Clear();
        if (change is not MapEventChange ev) return;
        var (here, there) = (ev.Here?.Pages ?? [], ev.There?.Pages ?? []);
        _pages = ev.Here == null || ev.There == null
            ? [.. Enumerable.Range(0, here.Count + there.Count).Select(at => new DiffRow(ev.Here != null ? at : -1, ev.There != null ? at : -1, DiffKind.Same))]
            : here.Count == there.Count ? [.. Enumerable.Range(0, here.Count).Select(at => new DiffRow(at, at, here[at].Same(there[at]) ? DiffKind.Same : DiffKind.Changed))]
            : LineDiff.Pages(here, there);
        foreach (var page in _pages)
        {
            string label = page.Left < 0 ? (page.Right + 1).ToString() : page.Right < 0 || page.Right == page.Left ? (page.Left + 1).ToString() : $"{page.Left + 1}/{page.Right + 1}";
            _pageLabels.Add($"{label}##{_pageLabels.Count}");
        }
        ShowPage(ev, Math.Max(0, _pages.FindIndex(page => page.Kind != DiffKind.Same)));
        _strip.Reveal(_page);
    }

    private void ShowPage(MapEventChange ev, int at)
    {
        _page = at;
        var page = at < _pages.Count ? _pages[at] : new DiffRow(-1, -1, DiffKind.Same);
        (_herePage, _therePage) = (page.Left < 0 ? null : ev.Here!.Pages[page.Left], page.Right < 0 ? null : ev.There!.Pages[page.Right]);
        var made = ev.Side == MapSide.Here ? ev.There : _map!.Made.Events.GetValueOrDefault(ev.DeltaId) ?? ev.There;
        _thereCommands = page.Right < 0 ? [] : made!.Pages[page.Right].Commands;
        MakeFacts(ev, page.Right < 0 ? null : made!.Pages[page.Right]);
        if (_herePage == null || _therePage == null)
        {
            _hereList.Align(null);
            _thereList.Align(null);
            return;
        }
        var rows = LineDiff.Commands(_herePage.Commands, _therePage.Commands);
        var original = ev is { Side: MapSide.Both, Original: { } was } && was.Pages.Count == ev.Here!.Pages.Count ? was.Pages[page.Left].Commands : null;
        bool[]? hereOld = original == null ? null : LineDiff.Holds(_herePage.Commands, original), thereOld = original == null ? null : LineDiff.Holds(_therePage.Commands, original);
        bool delta = (ev.Side == MapSide.Both ? ev.ChangedByDelta(MapEventChange.FirstPage + at) : ev.Side != MapSide.Here) != false;
        LineMark Mark(DiffRow row, bool here)
        {
            int line = here ? row.Left : row.Right;
            if (line < 0 || row.Kind == DiffKind.Same) return LineMark.None;
            if (row.Kind == DiffKind.Changed) return LineMark.Changed;
            bool old = (here ? hereOld : thereOld)?[line] ?? here == delta;
            return old ? LineMark.Removed : LineMark.Added;
        }
        string Unsaid(DiffRow row, bool here)
        {
            if (row.Kind != DiffKind.Changed) return "";
            var (mine, other) = (_herePage.Commands[row.Left], _therePage.Commands[row.Right]);
            return here ? _ourText!.Unsaid(mine, mine, other) : _theirText!.Unsaid(_thereCommands[row.Right], other, mine);
        }
        _hereList.Align(_pair, [.. rows.Select(row => row.Left)], [.. rows.Select(row => Mark(row, here: true))], [.. rows.Select(row => Unsaid(row, here: true))]);
        _thereList.Align(_pair, [.. rows.Select(row => row.Right)], [.. rows.Select(row => Mark(row, here: false))], [.. rows.Select(row => Unsaid(row, here: false))]);
        _pair.Reveal(Math.Max(0, rows.FindIndex(row => row.Kind != DiffKind.Same)));
    }

    private void MakeFacts(MapEventChange ev, EventPage? made)
    {
        _facts = [];
        var (here, there) = (_herePage, _therePage);
        var (text, theirs) = (_ourText!, _theirText!);
        bool both = ev.Here != null && ev.There != null;
        void Add(string name, string mine, string other, int part = -1, bool always = false, bool pictures = false)
        {
            if (always || mine != other) _facts.Add(new Fact(name, mine, other, part, pictures));
        }
        static string At(MapEvent? of) => of == null ? "" : $"{of.X}, {of.Y}";
        Add("Name", ev.Here?.Name ?? "", ev.There?.Name ?? "", MapEventChange.Name, always: !both);
        Add("Position", At(ev.Here), At(ev.There), MapEventChange.Place, always: !both);
        if (here == null && there == null) return;
        string Of(Func<EventPage, string> say, EventPage? page) => page == null ? "" : say(page);
        void Page(string name, Func<EventPage, string> say, bool always = false) => Add(name, Of(say, here), Of(say, there), always: always);
        bool one = here == null || there == null;
        if (one || here!.Condition != there!.Condition)
        {
            string mine = here == null ? "" : text.PageCondition(here.Condition), other = made == null ? "" : theirs.PageCondition(made.Condition);
            Add("Conditions", mine, other, always: one);
        }
        static (string, int, int, int, bool) Look(EventPage page) => (page.CharSet, page.CharIndex, page.Direction, page.Pattern, page.Translucent);
        if (one || Look(here!) != Look(there!)) Add("Graphic", Of(GraphicText, here), Of(GraphicText, there), always: true, pictures: true);
        Page("Trigger", page => page.TriggerName);
        Page("Priority", page => page.LayerName);
        if (one) return;
        Page("Movement type", page => Words.Named(EventPage.MoveTypeNames, page.MoveType));
        Page("Frequency", page => page.MoveFrequency.ToString());
        if (RouteText(here!) != RouteText(there!)) Add("Custom route", RouteText(here!), RouteText(made!), always: true);
        Page("Forbid event overlap", page => page.NoOverlap ? "Yes" : "No");
        Page("Animation type", page => Words.Named(EventPage.AnimationNames, page.AnimationType));
        Page("Movement speed", page => Words.Named(EventPage.SpeedNames, page.MoveSpeed - 1));
    }

    private static string GraphicText(EventPage page) => (page.UsesTile ? page.CharIndex > 0 ? $"Tile {page.CharIndex}" : "(none)" : $"{page.CharSet} {page.CharIndex + 1}") +
        $", {Words.Named(EventPage.DirectionNames, page.Direction)}, {Words.Named(EventPage.PatternNames, page.Pattern)}{(page.Translucent ? ", Transparent" : "")}";

    private string RouteText(EventPage page)
    {
        if (page.MoveType != EventPage.CustomRoute) return "";
        var route = page.Route(_map!.Encoding);
        return string.Join(", ", new[] { CommandText.RouteText(route.Steps), route.Repeats ? "Repeat action" : "", route.Skips ? "Skip if cannot move" : "" }.Where(part => part.Length > 0));
    }

    private void DrawSides(Comparison of, MapChange change)
    {
        var style = ImGui.GetStyle();
        if (Chooses && change.Conflict) DrawOutcome(change);
        if (change is MapEventChange ev && _pages.Count > 1)
        {
            ImGui.AlignTextToFramePadding();
            ColoredText(Gray, "Page");
            ImGui.SameLine(0, style.ItemInnerSpacing.X);
            int clicked = _strip.Draw("##compare_pages", _pageLabels, _page, ImGui.GetContentRegionAvail().X, at => PageColor(ev, _pages[at]));
            if (clicked >= 0) ShowPage(ev, clicked);
        }
        const ImGuiWindowFlags still = ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;
        bool alone = change is MapEventChange { Here: null } or MapEventChange { There: null };
        if (alone) DrawAloneHead((MapEventChange)change);
        Vector2 room = ImGui.GetContentRegionAvail();
        float left = MathF.Floor((room.X - style.ItemSpacing.X) * (alone ? 0.35f : 0.5f));
        for (int side = 0; side < 2; side++)
        {
            bool here = side == 0;
            if (!here) ImGui.SameLine();
            ImGui.BeginChild(here ? "##compare_here" : "##compare_there", new Vector2(here ? left : 0f, 0f), ImGuiChildFlags.None, alone && here ? ImGuiWindowFlags.None : still);
            if (!alone) DrawHead(change, here);
            switch (change)
            {
                case MapEventChange shown when alone && here: DrawFacts(shown, shown.Here != null); break;
                case MapEventChange shown when alone: DrawCommands(shown.Here != null); break;
                case MapEventChange shown: DrawEvent(shown, here); break;
                case MapTileChange tiles: DrawArea(tiles, here); break;
                case MapSettingChange: DrawSettings(of, here); break;
            }
            ImGui.EndChild();
        }
    }

    private void DrawOutcome(MapChange change)
    {
        ImGui.AlignTextToFramePadding();
        ColoredText(change.Open ? Yellow : Gray, "Result");
        ImGui.SameLine(0, OptionGap);
        var row = new OptionRow();
        bool mixed = change is MapEventChange { Mixed: true };
        foreach (var pick in (ReadOnlySpan<MapPick>)[MapPick.Here, MapPick.Delta, MapPick.Both, MapPick.Parts])
            if (change.Offers(pick) && row.Radio(Words.Capital(Outcome(change, pick)), change.Pick == pick && !mixed)) Choose(Said(change, pick), change, () => _map!.Choose(change, pick));
        if (mixed) row.Radio("Mix both as picked below", active: true);
        if (change.Why.Length == 0) return;
        row.Place(TextWidth(change.Why));
        ImGui.AlignTextToFramePadding();
        TextFitted(Gray, change.Why);
    }

    private string Outcome(MapChange change, MapPick pick) => (pick, change) switch
    {
        (MapPick.Here, MapEventChange { Here: null, Side: MapSide.Both }) => "leave it removed",
        (MapPick.Here, MapEventChange { Here: null }) => "leave it out",
        (MapPick.Here, _) => "keep this game's",
        (MapPick.Delta, MapEventChange { There: null }) => "remove it",
        (MapPick.Delta, MapEventChange { Here: null }) => $"add {_map!.Theirs}'s",
        (MapPick.Delta, _) => $"use {_map!.Theirs}'s",
        (MapPick.Both, MapEventChange { CopyId: var copy }) => $"keep both as separate events, {_map!.Theirs}'s as {MapEvent.DefaultName(copy)}",
        _ => "combine both changes",
    };

    private bool Ticks(MapChange change, bool here) => Chooses && !change.Conflict && change.Side == MapSide.Here == here;

    private void DrawTick(MapChange change, bool here)
    {
        var row = new Row(change, here);
        bool on = Taken(row);
        if (ImGui.Checkbox(Id(here ? "This game's" : Theirs, "##take"), ref on)) Tick(row, on);
        if (HelpHovered()) WrappedTooltip(TickHelp(row));
    }

    private void DrawAloneHead(MapEventChange ev)
    {
        bool ticks = Chooses && !ev.Conflict, here = ev.Side == MapSide.Here;
        if (ticks)
        {
            DrawTick(ev, here);
            ImGui.SameLine();
        }
        ImGui.AlignTextToFramePadding();
        string did = ticks ? ", " + Did(ev, here) : ev.Side == MapSide.Both ? "" : ev.There == null ? ", only in this game" : $", only in {_map!.Theirs}";
        TextFitted(Gray, NameOf(ev) + did + Numbered(ev));
    }

    private static string Did(MapChange change, bool here) => WhatOf(new Row(change, here)).ToLowerInvariant();

    private string Numbered(MapEventChange ev) => Chooses && ev.There != null && ev.DeltaId != ev.Id ? $", {MapEvent.DefaultName(ev.DeltaId)} in {_map!.Theirs}" : "";

    private static Vector4? PageColor(MapEventChange ev, DiffRow page) => ev.Here == null || ev.There == null ? null : page.Kind switch
    {
        DiffKind.Same => null,
        DiffKind.Changed => Theme.Changed,
        _ => page.Left < 0 == (ev.Side != MapSide.Here) ? Theme.Added : Theme.Removed,
    };

    private void DrawHead(MapChange change, bool here)
    {
        if (Ticks(change, here)) DrawTick(change, here);
        else
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(here ? "This game's" : Theirs);
        }
        ImGui.SameLine();
        string did = change.Side == MapSide.Unknown ? here ? "" : Did(change, here) : change.Side == MapSide.Both || change.Side == MapSide.Here == here ? Did(change, here) : "unchanged";
        string name = change is MapSettingChange ? "" : NameOf(change);
        TextFitted(Gray, string.Join(", ", new[] { name, did }.Where(part => part.Length > 0)) + (!here && change is MapEventChange ev ? Numbered(ev) : ""));
    }

    private void DrawEvent(MapEventChange ev, bool here)
    {
        bool paged = (here ? _herePage : _therePage) != null;
        if (!paged && _pages.Count > 0)
        {
            ColoredText(Gray, "This version doesn't have the page.");
            return;
        }
        DrawFacts(ev, here);
        if (!paged) return;
        int part = MapEventChange.FirstPage + _page;
        if (Chooses && ev.ByPart && ev.Differs(part)) DrawPart(ev, part, here, "Use this page");
        DrawCommands(here);
    }

    private void DrawFacts(MapEventChange ev, bool here)
    {
        if (_facts.Count == 0 || !BeginFacts("##compare_facts", LabelWidth([.. _facts.Select(fact => fact.Name)]))) return;
        foreach (var fact in _facts) DrawFact(ev, fact, here);
        EndFacts();
    }

    private void DrawCommands(bool here)
    {
        if ((here ? _herePage : _therePage) == null) return;
        var list = here ? _hereList : _thereList;
        list.Set(here ? _herePage!.Commands : _thereCommands, here ? _ourText! : _theirText!, work, _map!.Here.Id);
        list.Draw(here ? "##here_commands" : "##there_commands", work, _map.Here.Id);
    }

    private void DrawPart(MapEventChange ev, int part, bool here, string label)
    {
        bool? delta = ev.Pick == MapPick.Both ? null : ev.FromDelta(part);
        if (ImGui.RadioButton(Id(label, "##part", part.ToString()), delta == !here))
            Choose($"{NameOf(ev)}, {part switch { MapEventChange.Place => "position", MapEventChange.Name => "name", _ => $"page {part - MapEventChange.FirstPage + 1}" }} from {(here ? "this game" : _map!.Theirs)}",
                   ev, () => _map!.Choose(ev, part, !here));
    }

    private void DrawFact(MapEventChange ev, Fact fact, bool here)
    {
        bool part = Chooses && fact.Part >= 0 && ev.ByPart && ev.Differs(fact.Part);
        FactName(fact.Name, framed: part);
        if (part)
        {
            DrawPart(ev, fact.Part, here, "");
            ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
        }
        var page = here ? _herePage : _therePage;
        if (fact.Pictures && page != null)
        {
            Vector2 box = MapsTab.GraphicBox, at = ImGui.GetCursorScreenPos();
            ImGui.Dummy(box);
            MapCanvas.Graphic(ImGui.GetWindowDrawList(), LayerOf(here ? Version.Here : Version.There).Scene, page, at, box, 0);
            ImGui.SameLine();
        }
        TextFitted(here ? fact.Here : fact.There);
    }

    private void DrawArea(MapTileChange tiles, bool here)
    {
        Vector2 origin = ImGui.GetCursorScreenPos(), size = ImGui.GetContentRegionAvail();
        if (size.X < 16f || size.Y < 16f) return;
        ImGui.InvisibleButton("##compare_near", size, ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonMiddle);
        var layer = LayerOf(here ? Version.Here : Version.There);
        var extent = MapLens.Extent(layer.Scene.Map);
        var mark = MarkFor(tiles);
        if (_nearFit && mark.Bounds is var (min, max))
        {
            _nearFit = false;
            _near.Zoom = MapLens.Fitting(size, max - min + new Vector2(64f));
            _near.Look((min + max) * 0.5f, size, extent);
        }
        _near.Move(origin, size, MouseOver(), ImGui.IsItemActive());
        Vector2 topLeft = _near.TopLeft(origin, size, extent);
        float tile = 16f * _near.Zoom;
        var dl = ImGui.GetWindowDrawList();
        dl.PushClipRect(origin, origin + size, true);
        dl.AddRectFilled(origin, origin + size, GameArt.Back);
        _near.DrawMap(dl, layer.Scene, work.Settings, layer.Events, work.Settings.EditorView, origin, size, topLeft);
        MapCanvas.SquaresFrame(dl, topLeft, tile, mark.Rim, MapCanvas.Faded(ImGui.GetColorU32(ColorOf(tiles)), 235), (int.MinValue, int.MaxValue, int.MinValue, int.MaxValue));
        dl.PopClipRect();
        dl.AddOutline(origin, origin + size, ImGui.GetColorU32(ImGuiCol.Border));
    }

    private static string ValueOf(Game game, Map map, MapField field)
    {
        return field switch
        {
            MapField.Size => $"{map.Width} x {map.Height}",
            MapField.Tileset => $"{map.ChipsetId:0000} {game.Database.Chipsets.GetValueOrDefault(map.ChipsetId)?.Name}".TrimEnd(),
            MapField.ScrollType => Words.Named(MapsTab.ScrollTypes, map.ScrollType),
            MapField.Parallax => !map.HasParallax ? "(none)" : map.ParallaxName.Length > 0 ? map.ParallaxName : "(no picture)",
            MapField.ParallaxAcross => Drift(map.ParallaxLoopX, map.ParallaxAutoX, map.ParallaxSpeedX),
            MapField.ParallaxDown => Drift(map.ParallaxLoopY, map.ParallaxAutoY, map.ParallaxSpeedY),
            _ => "",
        };

        string Drift(bool loops, bool scrolls, int speed) => !map.HasParallax ? "(none)" : !loops ? "No loop" : scrolls ? $"Loops, auto scroll at speed {speed}" : "Loops";
    }

    private void DrawSettings(Comparison of, bool here)
    {
        var (game, map) = here ? (of.Here, _map!.Here) : (of.There, _map!.There);
        var changed = _map.Changes.OfType<MapSettingChange>().ToDictionary(setting => setting.Field, ColorOf);
        if (_map.BackgroundAsOne && changed.TryGetValue(MapField.Parallax, out var background))
            (changed[MapField.ParallaxAcross], changed[MapField.ParallaxDown]) = (background, background);
        var fields = Enum.GetValues<MapField>().Where(field => _map.Here.HasParallax || _map.There.HasParallax || field is not (MapField.ParallaxAcross or MapField.ParallaxDown)).ToArray();
        if (BeginFacts("##compare_settings", LabelWidth([.. fields.Select(FieldName)])))
        {
            foreach (var field in fields)
            {
                string value = ValueOf(game, map, field);
                bool differs = changed.TryGetValue(field, out var color);
                if (value.Length == 0 && !differs) continue;
                FactName(FieldName(field));
                if (differs) TextFitted(color, value.Length > 0 ? value : "Different");
                else TextFitted(value);
            }
            EndFacts();
        }
        (string Folder, string Name)[] pictures = [.. new[] { (Field: MapField.Tileset, Folder: "ChipSet", Name: game.Database.Chipsets.GetValueOrDefault(map.ChipsetId)?.File ?? ""),
                                                              (Field: MapField.Parallax, Folder: "Panorama", Name: map.HasParallax ? map.ParallaxName : "") }
            .Where(picture => changed.ContainsKey(picture.Field) && picture.Name.Length > 0).Select(picture => (picture.Folder, picture.Name))];
        Vector2 room = ImGui.GetContentRegionAvail(), at = ImGui.GetCursorScreenPos();
        float gap = ImGui.GetStyle().ItemSpacing.X, wide = (room.X - gap * (pictures.Length - 1)) / Math.Max(1, pictures.Length);
        if (wide < 16f || room.Y < 16f) return;
        for (int i = 0; i < pictures.Length; i++)
            if (work.Previews.Get(game, pictures[i].Folder, pictures[i].Name) is { } picture)
                Previews.DrawFitted(ImGui.GetWindowDrawList(), picture, at + new Vector2((wide + gap) * i, 0f), new Vector2(wide, room.Y));
    }
}
