using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private string _find = "";
    private readonly List<int> _found = [];
    private bool[] _isFound = [];
    private (MapGraph? Graph, string Text) _foundOf = (null, "");
    private int _foundVersion, _foundHidden;
    private double _typedAt = -1;

    private sealed class FoundRoute(int[] nodes, int number)
    {
        public readonly int[] Nodes = nodes;
        public readonly int Number = number;
        public bool Ticked;
        public string? Row;
        public List<(MapTarget Target, string Label, string Detail)>? Steps;
        public string Needs = "", Lacks = "";
        public float Height;
    }

    private RouteSearch? _search;
    private (MapGraph? Graph, int From, int To, bool[]? Open, int Hidden, bool Skip, bool[]? Ticked) _routesOf;
    private bool _closed, _unticked;

    private bool[]? _open;
    private (MapGraph? Graph, IPageState? State) _openOf;
    private int _openVersion;

    private IPageState? UsedState => work.Settings.ExplorerUseConditions ? work.Pages : null;

    private bool[]? OpenWays(MapGraph graph)
    {
        var state = UsedState;
        var now = (graph, state);
        if (_openOf == now) return _open;
        (_openOf, _open) = (now, state == null ? null : graph.Open(state));
        _openVersion++;
        return _open;
    }

    private bool[]? _ticked;
    private (MapGraph? Graph, int Open, int Kinds) _tickedOf;
    private int _tickedVersion;

    private bool[]? TickedWays(MapGraph graph)
    {
        var open = OpenWays(graph);
        var kinds = work.Settings.ExplorerLinkKinds;
        int ticks = (kinds[0] ? 1 : 0) | (kinds[1] ? 2 : 0) | (kinds[2] ? 4 : 0) | (kinds[3] ? 8 : 0);
        var now = (graph, _openVersion, ticks);
        if (_tickedOf == now) return _ticked;
        _tickedOf = now;
        _tickedVersion++;
        if (ticks == 15) return _ticked = null;
        _ticked = new bool[graph.Pairs.Length * 2];
        for (int p = 0; p < graph.Pairs.Length; p++)
        {
            var pair = graph.Pairs[p];
            _ticked[2 * p] = pair.Forth.Any && kinds[(int)WayLook(graph, p, true, open).Dash];
            _ticked[2 * p + 1] = pair.Back.Any && kinds[(int)WayLook(graph, p, false, open).Dash];
        }
        return _ticked;
    }

    private static bool Has(MapGraph graph, bool[]? ticked, int p, int from) =>
        ticked == null ? graph.Pairs[p].From(from).Any : ticked[2 * p + (from == graph.Pairs[p].A ? 0 : 1)];

    private static bool Linked(MapGraph graph, bool[] ticked, int node)
    {
        foreach (int p in graph.PairsOf(node))
            if (ticked[2 * p] || ticked[2 * p + 1]) return true;
        return false;
    }

    private static bool[]? Both(bool[]? open, bool[]? ticked) =>
        open == null ? ticked : ticked == null ? open : [.. open.Zip(ticked, (a, b) => a && b)];
    private readonly List<FoundRoute> _allRoutes = [], _routes = [], _shownRoutes = [];
    private int _routesVersion, _searchedAt = -1;
    private bool _onlyRoutes, _onlyConnections, _connectionsOut = true, _connectionsIn = true;
    private FoundRoute? _previewRoute;
    private bool _findFocus;

    private static readonly TimeSpan SearchTime = TimeSpan.FromMilliseconds(6);

    private int RouteStart(MapGraph graph) => _routeFrom == 0 ? graph.Center : graph.NodeOf(_routeFrom);

    private int WantedRoutes => Math.Clamp(work.Settings.ExplorerMostRoutes, 1, Math.Max(1, work.Settings.RoutesAtMost));

    private List<FoundRoute> ShownRoutes(MapGraph graph)
    {
        if (_routeFrom != 0 && graph.NodeOf(_routeFrom) < 0) _routeFrom = 0;
        var wanted = (graph, _routeFrom, _selected, OpenWays(graph), _hiddenVersion, work.Settings.ExplorerSkipClosed, TickedWays(graph));
        if (_routesOf != wanted)
        {
            _routesOf = wanted;
            int to = graph.NodeOf(_selected), from = RouteStart(graph);
            var (open, ticked) = (wanted.Item4, wanted.Item7);
            var usable = Both(open, ticked);
            bool between = from >= 0 && to >= 0 && from != to;
            _closed = open != null && between && graph.Route(from, to, usable) == null && graph.Route(from, to, ticked) != null;
            _unticked = ticked != null && between && graph.Route(from, to, ticked) == null && graph.Route(from, to) != null;
            if (_closed) usable = ticked;
            _search = to < 0 || from < 0 || from == to || IsHidden(to) || IsHidden(from) || (_closed && wanted.Item6) ? null : new RouteSearch(graph, from, to, WantedRoutes, usable);
            _allRoutes.Clear();
            _routes.Clear();
            ListRoutes();
        }
        if (_search == null || _searchedAt == ImGui.GetFrameCount()) return _shownRoutes;
        _searchedAt = ImGui.GetFrameCount();
        int wantedRoutes = WantedRoutes;
        bool more = _search.Wanted != wantedRoutes;
        _search.Wanted = wantedRoutes;
        more |= _search.Step(SearchTime) || _allRoutes.Count < _search.Found.Count;
        if (more) ListRoutes();
        return _shownRoutes;
    }

    private void ListRoutes()
    {
        if (_search != null)
            for (int i = _allRoutes.Count; i < _search.Found.Count; i++) _allRoutes.Add(new FoundRoute(_search.Found[i], i) { Ticked = i == 0 || work.Settings.ExplorerTickAll });
        int listed = _search is { Wanted: > 0 } search ? Math.Min(search.Wanted, _allRoutes.Count) : _allRoutes.Count;
        if (listed != _routes.Count)
        {
            _routes.Clear();
            _routes.AddRange(_allRoutes.Take(listed).OrderBy(route => route.Nodes.Length).ThenBy(route => route.Number));
        }
        Ticked();
    }

    private void Ticked()
    {
        int before = _shownRoutes.Count;
        bool same = true;
        int at = 0;
        foreach (var route in _routes)
        {
            if (!route.Ticked) continue;
            same &= at < before && ReferenceEquals(_shownRoutes[at], route);
            at++;
        }
        if (same && at == before) return;
        _shownRoutes.Clear();
        _shownRoutes.AddRange(_routes.Where(route => route.Ticked));
        _routesVersion++;
    }

    private void ForgetRoutes()
    {
        (_search, _routesOf, _searchedAt, _closed, _unticked) = (null, default, -1, false, false);
        _allRoutes.Clear();
        _routes.Clear();
        _shownRoutes.Clear();
        _routesVersion++;
    }

    private void Find(MapGraph graph)
    {
        string text = _find.Trim();
        if (_foundOf == (graph, text) && _foundHidden == _namesVersion) return;
        _foundHidden = _namesVersion;
        _foundOf = (graph, text);
        _foundVersion++;
        _found.Clear();
        if (_isFound.Length != graph.Count) _isFound = new bool[graph.Count];
        Array.Clear(_isFound);
        if (text.Length == 0) return;
        for (int node = 0; node < graph.Count; node++)
            if ((!IsHidden(node) && (graph.Names[node].Contains(text, StringComparison.OrdinalIgnoreCase) || ShownCaption(graph, node).Contains(text, StringComparison.OrdinalIgnoreCase))) ||
                graph.Ids[node].ToString("0000").Contains(text, StringComparison.Ordinal))
            {
                _found.Add(node);
                _isFound[node] = true;
            }
    }

    private void Select(MapGraph graph, int node)
    {
        _selected = graph.Ids[node];
        Reveal(node);
    }

    private void DrawTabs(Game game, MapGraph graph)
    {
        if (!ImGui.BeginTabBar("##explorer_tabs")) return;
        if (Tab("Details", "Details", null))
        {
            DrawPane(game, graph);
            ImGui.EndTabItem();
        }
        if (Tab("Conditions", "Conditions", null))
        {
            DrawConditions(game, graph);
            ImGui.EndTabItem();
        }
        ImGui.EndTabBar();
    }

    private void DrawPane(Game game, MapGraph graph)
    {
        var style = ImGui.GetStyle();
        _previewRoute = null;
        if (_focusPane)
        {
            _focusPane = false;
            ImGui.SetWindowFocus();
        }
        ImGui.SetNextItemWidth(-(ClearButtonSize + style.ItemInnerSpacing.X));
        if (_findFocus) ImGui.SetKeyboardFocusHere();
        _findFocus = false;
        string before = _find;
        InputHint("##explorer_find", "Find by name or number", ref _find, 128);
        bool entered = EnterPressed();
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        ClearButton("×##clear_explorer_find", "Clear the search", ref _find);
        if (_find != before) _typedAt = ImGui.GetTime();
        Find(graph);
        if (entered && _found.Count > 0)
        {
            _typedAt = -1;
            Select(graph, _found[0]);
        }
        else if (_typedAt >= 0 && ImGui.GetTime() - _typedAt > 0.4)
        {
            _typedAt = -1;
            ShowAll(_found.Where(node => _shown.Length == graph.Count && _shown[node]).ToList());
        }

        float room = ImGui.GetContentRegionAvail().Y;
        if (_foundOf.Text.Length > 0)
        {
            ColoredText(Gray, _found.Count == 0 ? "No map matches." : $"{_found.Count} found");
            if (_found.Count > 0)
            {
                float line = ImGui.GetTextLineHeightWithSpacing();
                float height = MathF.Min(_found.Count * line + style.WindowPadding.Y * 2f, MathF.Max(line * 4f, room * 0.34f));
                ImGui.BeginChild("##explorer_found", new Vector2(0, height), ImGuiChildFlags.Borders);
                var clipper = ImGui.ImGuiListClipper();
                clipper.Begin(_found.Count, line);
                while (clipper.Step())
                    for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
                    {
                        int node = _found[i];
                        ImGui.PushID(node);
                        if (ImGui.Selectable("##found", graph.Ids[node] == _selected)) Select(graph, node);
                        ImGui.SameLine(0, 0);
                        TextFitted(Name(graph, node));
                        ImGui.PopID();
                    }
                clipper.End();
                clipper.Destroy();
                ImGui.EndChild();
            }
        }

        BeginRowChild("##explorer_facts");
        int selected = graph.NodeOf(_selected);
        if (selected >= 0) DrawSelected(game, graph, selected);
        else DrawOverview(game, graph);
        ImGui.EndChild();
    }

    private string Above(Game game, int map)
    {
        var names = new List<string>();
        var tree = game.Tree;
        for (int at = map, guard = 0; guard < 64 && tree.Maps.TryGetValue(at, out var info) && info.Parent != 0 && info.Parent != at; guard++)
        {
            at = info.Parent;
            names.Add(work.MapName(tree.Name(at)));
        }
        names.Reverse();
        return names.Count == 0 ? tree.Maps.ContainsKey(map) ? "At the top" : "Not in the tree" : string.Join(" > ", names);
    }

    private (MapGraph? Graph, int Node, int From, int Center, bool Closed, int Ways, int Hidden, bool Skip) _paneOf;
    private string _paneTitle = "", _paneAbove = "", _paneSize = "", _paneEvents = "", _paneTileset = "", _paneDistance = "", _leadsTo = "", _reachedFrom = "",
                   _routeLine = "", _whyNoWayIn = "";
    private readonly List<(int Node, string Label)> _paneTo = [], _paneFrom = [];
    private readonly List<(int Node, string Label)> _leadsFromUnreached = [];
    private readonly List<(CommandPlace At, string Label)> _leadsFromCommon = [];
    private (int Count, string Text) _routesHeading = (0, "Routes");

    private void DrawSelected(Game game, MapGraph graph, int node)
    {
        ShownRoutes(graph);
        int from = RouteStart(graph);
        var ticked = TickedWays(graph);
        if (_paneOf != (graph, node, from, graph.Center, _closed, _tickedVersion, _namesVersion, work.Settings.ExplorerSkipClosed))
        {
            _paneOf = (graph, node, from, graph.Center, _closed, _tickedVersion, _namesVersion, work.Settings.ExplorerSkipClosed);
            WhyNoWayIn(game, graph, node);
            _paneTitle = Name(graph, node);
            _paneAbove = Above(game, graph.Ids[node]);
            var (events, width, height) = graph.Sizes[node];
            (_paneSize, _paneEvents) = ($"{width} x {height}", events.ToString());
            int chipset = graph.Chipsets[node];
            _paneTileset = game.Database.Chipsets.TryGetValue(chipset, out var set) ? work.Label(chipset, set.Name).TrimEnd() : chipset.ToString("0000");
            _paneDistance = node == graph.Center ? "This is the Start/Center" : graph.Distances[node] < 0 ? "No way found" : Words.Counted(graph.Distances[node], "teleport");
            _paneTo.Clear();
            _paneFrom.Clear();
            foreach (int p in graph.PairsOf(node))
            {
                var pair = graph.Pairs[p];
                int other = pair.Other(node);
                if (pair.From(node) is { Any: true } leaves && Has(graph, ticked, p, node)) _paneTo.Add((other, leaves.Count == 1 ? Name(graph, other) : $"{Name(graph, other)}  x{leaves.Count}"));
                if (pair.To(node) is { Any: true } arrives && Has(graph, ticked, p, other)) _paneFrom.Add((other, arrives.Count == 1 ? Name(graph, other) : $"{Name(graph, other)}  x{arrives.Count}"));
            }
            _leadsTo = $"Leads to ({Words.Counted(_paneTo.Count, "map")})";
            _reachedFrom = $"Reached from ({Words.Counted(_paneFrom.Count, "map")})";
            _routeLine = from < 0 ? "The start map doesn't exist."
                : from == node ? "The routes start on this map."
                : _routes.Count == 0 ? (_unticked ? "No route uses only the ticked links." : _closed ? "No route is open now." : "No way found.")
                : "";
        }

        ImGui.PushTextWrapPos(0f);
        ImGui.TextUnformatted(_paneTitle);
        ImGui.PopTextWrapPos();
        var row = new OptionRow(ImGui.GetStyle().ItemSpacing.X);
        row.Place(Glyphs.Width("Open in the Editor", Glyph.Open));
        if (Glyphs.Button("Open in the Editor", Glyph.Open)) OpenMap(graph.Ids[node]);
        row.Place(Glyphs.Width("Route from here", Glyph.Flag));
        ImGui.BeginDisabled(from == node);
        if (Glyphs.Button("Route from here", Glyph.Flag)) _routeFrom = graph.Ids[node];
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip("Routes start from this map. Ctrl+click another map to see routes to it, or press Ctrl+F and find it by name or number.");
        row.Place(OptionRow.ControlWidth("Start/Center", null));
        bool center = node == graph.Center;
        ImGui.BeginDisabled(center && node == graph.Start);
        if (ImGui.Checkbox("Start/Center", ref center)) SetCenter(graph.Ids[node], center);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip(CenterHelp);
        row.Place(OptionRow.ControlWidth("Debug room", null));
        bool debugRoom = _marks.IsDebugRoom(graph.Ids[node]);
        if (ImGui.Checkbox("Debug room", ref debugRoom)) SetDebugRoom(graph.Ids[node], debugRoom);
        if (HelpHovered()) WrappedTooltip(DebugRoomHelp);

        if (IsHidden(node))
        {
            ColoredText(Gray, "Not reached yet.");
            return;
        }

        if (BeginFacts("##explorer_map"))
        {
            Fact("Under", _paneAbove);
            Fact("Size", _paneSize);
            Fact("Tileset", _paneTileset);
            Fact("Events", _paneEvents);
            Fact("From the Start/Center", _paneDistance);
            if (_whyNoWayIn.Length > 0) Fact("No way in", _whyNoWayIn);
            if (graph.VariableTeleports[node] > 0)
            {
                FactName("By variables");
                ImGui.TextUnformatted(Words.Counted(graph.VariableTeleports[node], "teleport"));
                HelpMarker("Teleports on this map, or in common events it calls, whose destination comes from variables that the commands before them don't set to a few maps. They aren't drawn as links.");
            }
            EndFacts();
        }
        DrawWhyNoWayIn(graph);
        DrawNote(graph, node);
        DrawLinkKey(graph, OpenWays(graph));

        if (_routesHeading.Count != _routes.Count) _routesHeading = (_routes.Count, _routes.Count > 1 ? $"Routes ({_routes.Count})" : "Routes");
        ImGui.SeparatorText(_routesHeading.Text);
        float fromTo = LabelWidth("From", "To");
        FormLabel("From", fromTo);
        ImGui.SetNextItemWidth(Fill);
        string preview = from >= 0 ? Fit(Name(graph, from), ImGui.CalcItemWidth() - ImGui.GetFrameHeight() - ImGui.GetStyle().FramePadding.X * 2f) : "";
        int picked = NamePicker.Pick("##route_from", preview, graph.Count, n => Name(graph, n), from);
        if (picked >= 0) _routeFrom = picked == graph.Center ? 0 : graph.Ids[picked];
        FormLabel("To", fromTo);
        float swap = Glyphs.Width("Swap", Glyph.Swap);
        ImGui.SetNextItemWidth(MathF.Max(Em(4f), ImGui.GetContentRegionAvail().X - swap - ImGui.GetStyle().ItemSpacing.X));
        string toPreview = Fit(Name(graph, node), ImGui.CalcItemWidth() - ImGui.GetFrameHeight() - ImGui.GetStyle().FramePadding.X * 2f);
        int to = NamePicker.Pick("##route_to", toPreview, graph.Count, n => Name(graph, n), node);
        if (to >= 0 && to != node) Select(graph, to);
        ImGui.SameLine();
        ImGui.BeginDisabled(from < 0 || from == node);
        if (Glyphs.Button("Swap", Glyph.Swap))
        {
            _routeFrom = node == graph.Center ? 0 : graph.Ids[node];
            Select(graph, from);
        }
        ImGui.EndDisabled();
        if (_routeLine.Length > 0) ColoredText(Gray, _routeLine);
        else
        {
            DrawRouteOptions();
            if (_closed)
            {
                ImGui.PushTextWrapPos(0f);
                ColoredText(Gray, "No route is open now. Each route below says what stops it.");
                ImGui.PopTextWrapPos();
            }
            if (_search is { Done: false } search) ColoredText(Gray, $"Finding routes: {search.Found.Count} so far");
            DrawRoutes(game, graph);
        }

        ImGui.SeparatorText(_leadsTo);
        Others(graph, _paneTo, "##to", tip: i => WayTip(game, graph, graph.Way(node, _paneTo[i].Node)), link: i => [node, _paneTo[i].Node]);
        ImGui.SeparatorText(_reachedFrom);
        Others(graph, _paneFrom, "##from", tip: i => WayTip(game, graph, graph.Way(_paneFrom[i].Node, node)), link: i => [_paneFrom[i].Node, node]);
    }

    private string WayTip(Game game, MapGraph graph, MapWay way)
    {
        if (!way.Any) return "";
        var teleport = graph.Easiest(way, UsedState);
        var guard = graph.Guards[teleport.Guard];
        return guard.Any || guard.Odds.Chance || teleport.Several ? string.Join("\n", WayLines(game, graph, way)) : "";
    }

    private const int MostWays = 6;

    private List<string> WayLines(Game game, MapGraph graph, MapWay way)
    {
        var state = UsedState;
        var ways = graph.Ranked(way, state).DistinctBy(teleport => (teleport.Guard, teleport.Several, teleport.At.Event, teleport.Through)).ToList();
        var first = graph.Guards[ways[0].Guard];
        if (!ways[0].Several && !first.Odds.Chance && (state == null ? !first.Any : first.Status(state) == true)) ways.RemoveRange(1, ways.Count - 1);
        var lines = new List<string>(ways.Count * 2);
        foreach (var teleport in ways.Take(MostWays))
        {
            var guard = graph.Guards[teleport.Guard];
            string needs = guard.Text(game.Database, work.Translation) is { Length: > 0 } text ? text : "no conditions";
            if (state != null && guard.Any) needs = WayWords.Marked(needs, MapLeads.Open(guard, teleport.Several, state));
            lines.Add($"{(lines.Count == 0 ? "" : "Or ")}{EventLabel(game, teleport)}{Elsewhere(teleport)}; {needs}");
        }
        if (ways.Count > MostWays) lines.Add($"Or {Words.Counted(ways.Count - MostWays, "other way")}");
        return lines;
    }

    private void WhyNoWayIn(Game game, MapGraph graph, int node)
    {
        (_whyNoWayIn, _unsureHereFilter) = ("", "");
        _leadsFromUnreached.Clear();
        _leadsFromCommon.Clear();
        if (node >= graph.NoWayIn.Length || !graph.NoWayIn[node] || _index == null) return;
        var maps = new HashSet<int>();
        foreach (var at in graph.LeadsIn(_index, node))
        {
            if (at.InCommonEvent)
            {
                if (!_leadsFromCommon.Exists(known => known.At.Event == at.Event))
                    _leadsFromCommon.Add((at, work.Label(at.Event, game.Database.CommonEventName(at.Event)).TrimEnd()));
            }
            else if (graph.NodeOf(at.Map) is >= 0 and int from && maps.Add(from)) _leadsFromUnreached.Add((from, Name(graph, from)));
        }
        _whyNoWayIn = (_leadsFromUnreached.Count > 0, _leadsFromCommon.Count > 0) switch
        {
            (false, false) => graph.Unsure.Count > 0 ? "Nothing leads here but teleports by variables that can hold any number" : "Nothing in the game leads here",
            (true, false) => "Only maps with no way in lead here",
            (false, true) => "Only common events that never run lead here",
            _ => "Only maps with no way in and common events that never run lead here",
        };
    }

    private void DrawWhyNoWayIn(MapGraph graph)
    {
        if (_whyNoWayIn.Length == 0) return;
        if (_leadsFromUnreached.Count > 0)
        {
            Wrapped("These maps lead here, but no way in was found to them either:");
            Others(graph, _leadsFromUnreached, "##leads_from");
        }
        if (_leadsFromCommon.Count > 0)
        {
            Wrapped("These common events lead here, but nothing that runs calls them:");
            for (int i = 0; i < _leadsFromCommon.Count; i++)
            {
                ImGui.PushID(i);
                if (ImGui.Selectable("##leads_common")) work.Open(_leadsFromCommon[i].At);
                ImGui.SameLine(0, 0);
                TextFitted(_leadsFromCommon[i].Label);
                ImGui.PopID();
            }
        }
        if (graph.Unsure.Count == 0) return;
        Wrapped("A teleport whose map comes from a variable that can hold any number might lead here too.");
        DrawUnsure(graph, "unsure_here", ref _unsureHereFilter, _unsureHere);
    }

    private string _unsureHereFilter = "";
    private readonly List<int> _unsureHere = [];

    private static void Wrapped(string text)
    {
        ImGui.PushTextWrapPos(0f);
        ColoredText(Gray, text);
        ImGui.PopTextWrapPos();
    }

    private void DrawRouteOptions()
    {
        var settings = work.Settings;
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X;
        var row = new OptionRow(style.ItemSpacing.X);
        row.Place(TextWidth("At most") + inner + NumberWidth);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("At most");
        ImGui.SameLine(0, inner);
        ImGui.SetNextItemWidth(NumberWidth);
        int most = settings.ExplorerMostRoutes;
        if (ImGui.InputInt("##most_routes", ref most, 0, 0)) settings.ExplorerMostRoutes = Math.Clamp(most, 1, Math.Max(1, settings.RoutesAtMost));
        bool all = settings.ExplorerTickAll;
        row.Checkbox("Tick all", ref all);
        if (HelpHovered()) WrappedTooltip("Ctrl+R");
        if (all != settings.ExplorerTickAll) TickAll(all);
    }

    private void TickAll(bool on)
    {
        work.Settings.ExplorerTickAll = on;
        foreach (var found in _allRoutes) found.Ticked = on || found.Number == 0;
        Ticked();
    }

    private void DrawRoutes(Game game, MapGraph graph)
    {
        var style = ImGui.GetStyle();
        float square = ImGui.GetFrameHeight(), side = ImGui.GetTextLineHeight(), inner = style.ItemInnerSpacing.X;
        var dl = ImGui.GetWindowDrawList();
        float gap = style.ItemSpacing.Y, rowHeight = square + gap;
        foreach (var route in _routes)
        {
            Vector2 top0 = ImGui.GetCursorScreenPos();
            float height = !route.Ticked ? rowHeight : route.Height > 0f ? route.Height : rowHeight + (route.Nodes.Length - 1) * _stepHeight;
            if (!ImGui.IsRectVisible(top0, top0 + new Vector2(1f, height)))
            {
                ImGui.Dummy(new Vector2(0f, height - gap));
                continue;
            }
            ImGui.PushID(route.Number);
            bool on = route.Ticked;
            if (ImGui.Selectable("##route", false, ImGuiSelectableFlags.AllowOverlap, new Vector2(0f, square))) on = !on;
            if (ImGui.BeginPopupContextItem("##route_menu"))
            {
                ConditionsMenu(graph, RouteTargets([route]), "");
                ImGui.EndPopup();
            }
            if (ImGui.IsMouseHoveringRect(ImGui.GetItemRectMin(), ImGui.GetItemRectMax()) && ImGui.IsWindowHovered()) _previewRoute = route;
            ImGui.SameLine(0, 0);
            ImGui.Checkbox("##tick", ref on);
            ImGui.SameLine(0, inner);
            Vector2 at = ImGui.GetCursorScreenPos();
            ImGui.Dummy(new Vector2(side, square));
            float top = at.Y + MathF.Round((square - side) * 0.5f);
            dl.AddRectFilled(new Vector2(at.X + 2f, top + 2f), new Vector2(at.X + side - 2f, top + side - 2f), RouteColour(route.Number));
            ImGui.SameLine(0, inner);
            ImGui.AlignTextToFramePadding();
            TextFitted(route.Row ??= RouteLine(graph, route.Nodes));
            if (on)
            {
                route.Steps ??= RouteSteps(game, graph, route);
                DrawNeeds(route, square + inner);
                DrawSteps(route.Steps, square + inner);
            }
            ImGui.PopID();
            if (on)
            {
                route.Height = ImGui.GetCursorScreenPos().Y - top0.Y;
                if (route.Nodes.Length > 1) _stepHeight = Math.Max(0f, (route.Height - rowHeight) / (route.Nodes.Length - 1));
            }
            if (on == route.Ticked) continue;
            route.Ticked = on;
            _retick = true;
        }
        if (!_retick) return;
        _retick = false;
        Ticked();
    }

    private bool _retick;
    private float _stepHeight = 40f;

    private string RouteLine(MapGraph graph, int[] nodes)
    {
        string via = string.Join(", ", nodes[1..^1].Select(node => ShownCaption(graph, node)));
        return via.Length == 0 ? Words.Counted(nodes.Length - 1, "teleport") : $"{Words.Counted(nodes.Length - 1, "teleport")} via {via}";
    }

    private List<(MapTarget Target, string Label, string Detail)> RouteSteps(Game game, MapGraph graph, FoundRoute route)
    {
        var nodes = route.Nodes;
        var state = UsedState;
        var steps = new List<(MapTarget, string, string)>(nodes.Length - 1);
        var all = Guard.None;
        for (int step = 0; step + 1 < nodes.Length; step++)
        {
            var (teleport, guard, ev, several) = StepTeleport(game, graph, nodes[step], nodes[step + 1]);
            all = Guard.Both(all, guard);
            string needs = guard.Text(game.Database, work.Translation) is { Length: > 0 } text ? "; " + text : "";
            var at = teleport.At;
            steps.Add((new MapTarget(at.Map, teleport.X, teleport.Y, at.Event, at.Page, at.Line),
                       $"{step + 1}  {Name(graph, nodes[step])}", $"{ev}, to {Name(graph, nodes[step + 1])}{several}{needs}"));
        }
        route.Needs = WayWords.Sentence(all.Text(game.Database, work.Translation));
        route.Lacks = "";
        if (!_closed || state == null || all.Status(state) == true) return steps;
        if (all.Size > 1) route.Lacks = WayWords.Status(all, false, game.Database, work.Translation, state);
        else route.Needs = WayWords.Marked(route.Needs, all.Status(state));
        return steps;
    }

    private (WayTeleport Teleport, Guard Guard, string Event, string Several) StepTeleport(Game game, MapGraph graph, int from, int to)
    {
        var teleport = graph.Easiest(graph.Way(from, to), UsedState);
        return (teleport, graph.Guards[teleport.Guard], EventLabel(game, teleport), Elsewhere(teleport));
    }

    private string EventLabel(Game game, WayTeleport teleport)
    {
        string through = teleport.Through > 0 ? $", calling common event {work.Label(teleport.Through, game.Database.CommonEventName(teleport.Through))}".TrimEnd() : "";
        return $"EV{teleport.At.Event:0000}{through}";
    }

    private static string Elsewhere(WayTeleport teleport) => teleport.Several ? ", which may lead elsewhere" : "";

    private static void DrawNeeds(FoundRoute route, float indent)
    {
        if (route.Needs.Length == 0 && route.Lacks.Length == 0) return;
        ImGui.Indent(indent);
        ImGui.PushTextWrapPos(0f);
        if (route.Needs.Length > 0) ColoredText(Gray, route.Needs);
        if (route.Lacks.Length > 0) ImGui.TextUnformatted(route.Lacks);
        ImGui.PopTextWrapPos();
        ImGui.Unindent(indent);
    }

    private void DrawSteps(List<(MapTarget Target, string Label, string Detail)> steps, float indent)
    {
        var style = ImGui.GetStyle();
        float line = ImGui.GetTextLineHeight(), tall = line * 2f + style.ItemSpacing.Y * 0.5f, under = Em(1.4f);
        var dl = ImGui.GetWindowDrawList();
        for (int i = 0; i < steps.Count; i++)
        {
            var (target, label, detail) = steps[i];
            ImGui.PushID(i);
            Vector2 at = ImGui.GetCursorScreenPos() + new Vector2(indent, 0f);
            if (ImGui.Selectable("##step", false, ImGuiSelectableFlags.None, new Vector2(0f, tall)))
            {
                work.OpenMap(target);
            }
            float wide = ImGui.GetContentRegionAvail().X - indent;
            dl.AddText(at, ImGui.GetColorU32(ImGuiCol.Text), Fit(label, wide));
            dl.AddText(at + new Vector2(under, line + style.ItemSpacing.Y * 0.5f), ImGui.GetColorU32(Gray), Fit(detail, wide - under));
            if (ImGui.IsItemHovered() && (TextWidth(label) > wide || TextWidth(detail) > wide - under)) WrappedTooltip(label + "\n" + detail);
            ImGui.PopID();
        }
    }

    private void Others(MapGraph graph, List<(int Node, string Label)> others, string id, List<int>? shown = null, Func<int, string>? tip = null, Func<int, int[]>? link = null)
    {
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(shown?.Count ?? others.Count);
        while (clipper.Step())
            for (int row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
            {
                int i = shown?[row] ?? row;
                ImGui.PushID(i);
                if (ImGui.Selectable(id)) Select(graph, others[i].Node);
                if (link != null && ImGui.BeginPopupContextItem("##link_menu"))
                {
                    ConditionsMenu(graph, [("", link(i), LinkConditions(graph, link(i)), 0u)], "");
                    ImGui.EndPopup();
                }
                if (tip != null && ImGui.IsItemHovered() && tip(i) is { Length: > 0 } text) WrappedTooltip(text);
                ImGui.SameLine(0, 0);
                TextFitted(others[i].Label);
                ImGui.PopID();
            }
        clipper.End();
        clipper.Destroy();
    }

    private (MapGraph? Graph, int Version, int Center, int Open, int Hidden) _overviewOf;
    private readonly List<(string Name, string Value)> _overview = [];
    private readonly string[] _linkKey = ["", "", "", ""];
    private readonly List<(int Node, string Label)> _noWayIn = [];
    private readonly List<(CommandPlace At, string Label)> _unsure = [];
    private (MapGraph? Graph, int Version, int Translation) _unsureOf;
    private string _noWayInFilter = "", _unsureFilter = "";
    private readonly List<int> _noWayInShown = [], _unsureShown = [];
    private const int LongList = 20;

    private bool Folded(string heading, string id, int count, Func<int, string> label, ref string filter, List<int> shown)
    {
        ImGui.SetNextItemOpen(count <= LongList, ImGuiCond.Once);
        if (!ImGui.TreeNodeEx($"{heading}###{id}", ImGuiTreeNodeFlags.SpanAvailWidth | ImGuiTreeNodeFlags.NoTreePushOnOpen)) return false;
        bool filtered = count > LongList;
        if (filtered)
        {
            var style = ImGui.GetStyle();
            ImGui.SetNextItemWidth(-(ClearButtonSize + style.ItemInnerSpacing.X));
            InputHint($"##{id}_filter", "Filter by name or number", ref filter, 128);
            ImGui.SameLine(0, style.ItemInnerSpacing.X);
            ClearButton($"×##clear_{id}_filter", "Clear the filter", ref filter);
        }
        shown.Clear();
        for (int i = 0; i < count; i++)
            if (!filtered || filter.Length == 0 || label(i).Contains(filter, StringComparison.OrdinalIgnoreCase)) shown.Add(i);
        if (shown.Count == 0) ColoredText(Gray, "Nothing matches.");
        return true;
    }

    private void ListUnsure(MapGraph graph)
    {
        if (_unsureOf == (graph, work.GameVersion, work.TranslationVersion)) return;
        _unsureOf = (graph, work.GameVersion, work.TranslationVersion);
        _unsure.Clear();
        if (work.Text != null)
            foreach (var at in graph.Unsure) _unsure.Add((at, work.Place(at)));
    }

    private void DrawUnsure(MapGraph graph, string id, ref string filter, List<int> shown)
    {
        ListUnsure(graph);
        if (_unsure.Count == 0 || !Folded($"Teleports that could go to any map ({_unsure.Count})", id, _unsure.Count, i => _unsure[i].Label, ref filter, shown)) return;
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(shown.Count);
        while (clipper.Step())
            for (int row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
            {
                int i = shown[row];
                ImGui.PushID(i);
                if (ImGui.Selectable("##unsure")) work.Open(_unsure[i].At);
                if (ImGui.IsItemHovered()) WrappedTooltip("Its destination comes from a variable that can hold any number. Click to open it.");
                ImGui.SameLine(0, 0);
                TextFitted(_unsure[i].Label);
                ImGui.PopID();
            }
        clipper.End();
        clipper.Destroy();
    }

    private (MapGraph? Graph, int Open) _linkKeyOf;

    private void DrawLinkKey(MapGraph graph, bool[]? open)
    {
        if (graph.Pairs.Length == 0) return;
        if (_linkKeyOf != (graph, _openVersion))
        {
            _linkKeyOf = (graph, _openVersion);
            var drawn = new int[4];
            for (int p = 0; p < graph.Pairs.Length; p++)
            {
                var pair = graph.Pairs[p];
                int kinds = (pair.Forth.Any ? 1 << (int)WayLook(graph, p, true, open).Dash : 0) | (pair.Back.Any ? 1 << (int)WayLook(graph, p, false, open).Dash : 0);
                for (int i = 0; i < 4; i++) drawn[i] += kinds >> i & 1;
            }
            string[] names = open == null ? ["No conditions", "Chance", "Conditional", "Uncertain"] : ["Open", "Chance", "Closed", "Uncertain"];
            for (int i = 0; i < 4; i++) _linkKey[i] = $"{names[i]} ({drawn[i]})";
        }
        var dl = ImGui.GetWindowDrawList();
        float square = ImGui.GetFrameHeight(), gap = ImGui.GetStyle().ItemInnerSpacing.X, wide = Em(1.6f);
        var ticks = work.Settings.ExplorerLinkKinds;
        ImGui.SeparatorText("Links");
        for (var dash = ExportDash.Solid; dash <= ExportDash.Wavy; dash++)
        {
            ImGui.PushID((int)dash);
            bool on = ticks[(int)dash];
            if (ImGui.Selectable("##link_kind", false, ImGuiSelectableFlags.AllowOverlap, new Vector2(0f, square))) on = !on;
            ImGui.SameLine(0, 0);
            ImGui.Checkbox("##link_tick", ref on);
            ticks[(int)dash] = on;
            ImGui.SameLine(0, gap);
            Vector2 at = ImGui.GetCursorScreenPos();
            ImGui.Dummy(new Vector2(wide, square));
            float middle = Whole(at.Y + square * 0.5f);
            Link(dl, new Vector2(at.X, middle), new Vector2(at.X + wide, middle), 1f, open != null && dash == ExportDash.Dashed ? Faded(ClosedRed, 0.9f * ClosedAlpha) : Faded(Line, 0.9f), 0f, dash);
            ImGui.SameLine(0, gap);
            ImGui.AlignTextToFramePadding();
            TextFitted(_linkKey[(int)dash]);
            if (dash == ExportDash.Dotted && ImGui.IsItemHovered())
                WrappedTooltip("The teleports of these links depend on a random number, so no conditions close them.");
            if (dash == ExportDash.Wavy && ImGui.IsItemHovered())
                WrappedTooltip("The teleports of these links depend on something no save settles, such as a timer, or take their map from variables that can hold several maps.");
            ImGui.PopID();
        }
    }

    private void DrawOverview(Game game, MapGraph graph)
    {
        var open = OpenWays(graph);
        if (_overviewOf != (graph, work.GameVersion, graph.Center, _openVersion, _namesVersion))
        {
            _overviewOf = (graph, work.GameVersion, graph.Center, _openVersion, _namesVersion);
            _overview.Clear();
            int twoWay = graph.Pairs.Count(pair => pair.TwoWay), byVariables = graph.VariableTeleports.Sum();
            _overview.Add(("Maps", graph.Count.ToString()));
            _overview.Add(("Links", graph.Pairs.Length == 0 ? "0" : $"{graph.Pairs.Length}, {twoWay} of them two-way"));
            if (graph.Center >= 0) _overview.Add(("Reached from the Start/Center", graph.Farthest == 0 ? "1" : $"{graph.Reached}, the farthest {Words.Counted(graph.Farthest, "teleport")} away"));
            _overview.Add(("With no links", graph.Unlinked.ToString()));
            if (byVariables > 0) _overview.Add(("By variables", $"{Words.Counted(byVariables, "teleport")}, not drawn as links"));
            _noWayIn.Clear();
            for (int node = 0; node < graph.NoWayIn.Length; node++)
                if (graph.NoWayIn[node]) _noWayIn.Add((node, Name(graph, node)));
            _overview.Add(("No way in", (_noWayIn.Count, graph.Unsure.Count) switch
            {
                (0, 0) => "None",
                (int maps, 0) => Words.Counted(maps, "map"),
                (int maps, int unsure) => $"{Words.Counted(maps, "map")}; {Words.Counted(unsure, "teleport")} that use variables could still lead there",
            }));
        }
        if (BeginFacts("##explorer_overview"))
        {
            foreach (var (name, value) in _overview) Fact(name, value);
            if (graph.Start >= 0)
            {
                FactName("A new game starts on");
                if (ImGui.Selectable("##start")) Select(graph, graph.Start);
                ImGui.SameLine(0, 0);
                TextFitted(Name(graph, graph.Start));
            }
            if (graph.Center >= 0 && graph.Center != graph.Start)
            {
                FactName("Start/Center");
                if (ImGui.Selectable("##center")) Select(graph, graph.Center);
                ImGui.SameLine(0, 0);
                TextFitted(Name(graph, graph.Center));
            }
            EndFacts();
        }
        if (_noWayIn.Count > 0 && Folded($"No way in ({Words.Counted(_noWayIn.Count, "map")})", "no_way_in", _noWayIn.Count, i => _noWayIn[i].Label, ref _noWayInFilter, _noWayInShown))
            Others(graph, _noWayIn, "##no_way_in", _noWayInShown);
        if (_noWayIn.Count > 0) DrawUnsure(graph, "unsure", ref _unsureFilter, _unsureShown);

        var dl = ImGui.GetWindowDrawList();
        float side = ImGui.GetTextLineHeight(), gap = ImGui.GetStyle().ItemInnerSpacing.X;
        DrawDebugRooms(graph);
        DrawBookmarks(graph);
        DrawLinkKey(graph, open);
        DrawCompare(graph);

        string colour = work.Settings.ExplorerColour;
        if (colour == "none") return;
        Style(graph, RoutesAlone, ConnectionsAlone);
        ImGui.SeparatorText(colour == "distance" ? "Colour: distance from the Start/Center" : "Colour: map tree folder");
        if (colour == "distance")
        {
            if (graph.Reached < graph.Count) Swatch(dl, _unreached, side, gap, "Not reached from the Start/Center");
            if (graph.Farthest == 0)
            {
                if (graph.Center >= 0) Swatch(dl, Shade(0f), side, gap, "The Start/Center");
                return;
            }
            string far = graph.Farthest.ToString();
            float wide = MathF.Max(Em(6f), ImGui.GetContentRegionAvail().X - TextWidth("0") - TextWidth(far) - gap * 2f);
            ImGui.TextUnformatted("0");
            ImGui.SameLine(0, gap);
            Vector2 at = ImGui.GetCursorScreenPos();
            ImGui.Dummy(new Vector2(wide, side));
            int steps = Math.Clamp(graph.Farthest + 1, 2, 24);
            for (int step = 0; step < steps; step++)
                dl.AddRectFilled(at + new Vector2(MathF.Floor(wide * step / steps), 2f), at + new Vector2(MathF.Floor(wide * (step + 1) / steps), side - 2f),
                                 Shade(step / (float)(steps - 1)));
            ImGui.SameLine(0, gap);
            ImGui.TextUnformatted(far);
            return;
        }
        foreach (var (folder, maps, color) in _folders) Swatch(dl, color, side, gap, $"{work.MapName(game.Tree.Name(folder))}  ({Words.Counted(maps, "map")})");
        if (_otherMaps > 0) Swatch(dl, Apart, side, gap, _folders.Count == 0 ? "No folder holds more than one map" : $"{Words.Counted(_otherFolders, "other folder")}  ({Words.Counted(_otherMaps, "map")})");
    }

    private static void Swatch(ImDrawListPtr dl, uint color, float side, float gap, string text)
    {
        Vector2 at = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(side, side));
        dl.AddRectFilled(at + new Vector2(2f), at + new Vector2(side - 2f), color);
        ImGui.SameLine(0, gap);
        TextFitted(text);
    }
}
