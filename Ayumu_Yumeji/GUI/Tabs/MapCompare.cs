using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed record Comparison(string Title, Func<MapMerge?> Read, Game Here, Game There, Game? Origin)
{
    public Func<MapMerge?>? Chosen { get; init; }
    public Func<bool>? WholeFromDelta { get; init; }
    public Func<bool, MapMerge?>? TakeWhole { get; init; }
    public Func<string> Left { get; init; } = () => "";
    public bool Chooses => Chosen != null;
    public bool Waits => Left().Length > 0;
    public string Label => Waits ? $"{Title}, {Left()}" : Title;
}

internal sealed partial class MapCompare(Workspace work)
{
    private readonly record struct Row(MapChange Change, bool Here);

    private IReadOnlyList<Comparison> _all = [];
    private Comparison? _of, _next;
    private MapMerge? _map, _chosen;
    private int _gameVersion, _mapVersion, _translationVersion;
    private MapChange? _selected;
    private readonly List<Row> _rows = [];
    private bool _rowsStale, _reveal, _takeKeys;
    private Row? _focused;
    private IReadOnlyList<(MapProblem Problem, MapEventChange? Change)> _problems = [];
    private CommandText? _ourText, _theirText;

    private readonly FloatingPane _pane = new("Changes###compare_changes", "##compare_pane", work.Settings.ComparePane);

    public bool IsOpen => _of != null;

    private bool Chooses => _of!.Chooses && _map!.Whole == null;

    private string Theirs => Words.Capital(_map!.Theirs) + "'s";
    private string By(bool here) => here ? "This game" : Words.Capital(_map!.Theirs["the ".Length..]);

    public void Open(IReadOnlyList<Comparison> all, int at)
    {
        Close();
        _all = all;
        Go(all[at]);
    }

    private void Go(Comparison of)
    {
        if (of.Read() is not { } map)
        {
            work.Log.LogError($"Could not read map {of.Title} to compare it.");
            return;
        }
        (_of, _selected, _chosen) = (of, null, null);
        Use(map);
        _version = of.Chooses && map.Whole == null ? Version.Result : Version.There;
        _fit = true;
        Select(_rows.Count > 0 ? _rows[0].Change : null);
        _takeKeys = true;
    }

    private void Use(MapMerge map)
    {
        DropLayers();
        (_map, _gameVersion, _translationVersion) = (map, work.GameVersion, work.TranslationVersion);
        (_ourText, _theirText) = (TextOf(_of!.Here), TextOf(_of.There));
        _selected = _selected == null ? null : map.Find(_selected);
        _marks = [.. map.Changes.Select(MarkOf)];
        MakeRows();
        Changed();
        Show(_selected);

        CommandText TextOf(Game of) => new(of.Database, of.Tree, map.Encoding, work.Translation);
    }

    public void Close()
    {
        DropLayers();
        (_all, _of, _next, _map, _chosen, _selected, _ourText, _theirText, _focused) = ([], null, null, null, null, null, null, null, null);
        _rows.Clear();
        _marks = [];
        _problems = [];
    }

    private void MakeRows()
    {
        _rows.Clear();
        foreach (var change in _map!.Changes)
        {
            if (!Shows(change)) continue;
            bool both = Chooses && change.Conflict;
            if (both) _rows.Add(new Row(change, true));
            _rows.Add(new Row(change, !both && change.Side == MapSide.Here));
        }
        _rowsStale = true;
    }

    private void Changed()
    {
        _mapVersion = _map!.Version;
        RefreshResult();
        _problems = !Chooses ? []
            : [.. _map.Problems.Select(problem => (problem, _map.Changes.OfType<MapEventChange>().FirstOrDefault(ev => ev.Id == problem.Event || ev.CopyId == problem.Event)))];
    }

    private void Choose(Action choose)
    {
        choose();
        Settle(_of!.Chosen!());
    }

    private void Settle(MapMerge? now)
    {
        if (now != null && now != _map) _chosen = now;
        else Changed();
    }

    private static bool Taken(Row row) => row.Change.Pick switch
    {
        MapPick.Here => row.Here,
        MapPick.Delta => !row.Here,
        MapPick.None => false,
        _ => true,
    };

    private void Tick(Row row, bool on)
    {
        var change = row.Change;
        bool other = change.Conflict && Taken(row with { Here = !row.Here });
        var alone = row.Here ? MapPick.Here : MapPick.Delta;
        var both = change.Offers(MapPick.Parts) ? MapPick.Parts : change.Offers(MapPick.Both) ? MapPick.Both : alone;
        var pick = on ? other ? both : alone : !change.Conflict || other ? row.Here ? MapPick.Delta : MapPick.Here : MapPick.None;
        Choose(() => _map!.Choose(change, pick));
    }

    private void Select(MapChange? change, bool look = true)
    {
        _selected = change;
        _reveal = true;
        Show(change);
        if (look && change != null) _look = MarkFor(change).Bounds;
    }

    private void Step(int by)
    {
        if (_rows.Count == 0) return;
        var order = _rows.Select(row => row.Change).Distinct().ToList();
        int at = _selected == null ? by > 0 ? -1 : 0 : order.IndexOf(_selected);
        Select(order[((at + by) % order.Count + order.Count) % order.Count]);
        _takeKeys = true;
    }

    private Comparison Beside(int by)
    {
        int count = _all.Count, at = Array.IndexOf([.. _all], _of);
        var around = Enumerable.Range(1, count - 1).Select(step => _all[((at + by * step) % count + count) % count]);
        return around.FirstOrDefault(map => map.Waits) ?? around.First();
    }

    public void Draw()
    {
        if (_next is { } next)
        {
            _next = null;
            Go(next);
        }
        if (_chosen is { } chosen)
        {
            _chosen = null;
            Use(chosen);
        }
        var of = _of!;
        if (_gameVersion != work.GameVersion || _translationVersion != work.TranslationVersion)
        {
            if (of.Read() is { } fresh) Use(fresh);
            else
            {
                Close();
                return;
            }
        }
        if (_mapVersion != _map!.Version) Changed();
        if (!DrawToolbar(of))
        {
            Close();
            return;
        }
        Keys();
        var style = ImGui.GetStyle();
        var settings = work.Settings;
        Vector2 avail = ImGui.GetContentRegionAvail();
        float least = Em(9f), split = FloatingPane.SplitterWidth + style.ItemSpacing.Y * 2f;
        if (settings.CompareSidesHeight <= 0f) settings.CompareSidesHeight = avail.Y * 0.42f;
        float sides = _selected == null ? 0f : Math.Clamp(settings.CompareSidesHeight, least, MathF.Max(least, avail.Y - split - least));
        DrawTop(of, _selected == null ? 0f : MathF.Max(1f, avail.Y - sides - split));
        if (_selected == null) return;
        float moved = Splitter("##compare_split", new Vector2(avail.X, FloatingPane.SplitterWidth), sideBySide: false, wholeLine: true);
        if (moved != 0f) settings.CompareSidesHeight = Math.Clamp(sides - moved, least, MathF.Max(least, avail.Y - split - least));
        ImGui.BeginChild("##compare_sides");
        DrawSides(of, _selected);
        ImGui.EndChild();
    }

    private void DrawTop(Comparison of, float height)
    {
        var style = ImGui.GetStyle();
        var pane = work.Settings.ComparePane;
        bool floating = work.Settings.SidePanes == "floating";
        float avail = ImGui.GetContentRegionAvail().X, least = Em(12f), leastPane = Em(23f);
        if (pane.Width <= 0f) pane.Width = Math.Clamp(avail * 0.34f, Em(27f), Em(34f));
        pane.Width = Math.Clamp(pane.Width, leastPane, MathF.Max(leastPane, avail * 0.6f));
        ImGui.BeginChild("##compare_top", new Vector2(0f, height), ImGuiChildFlags.None, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        float wide = floating || !pane.OnRight ? 0f : MathF.Max(least, avail - pane.Width - FloatingPane.SplitterWidth - style.ItemSpacing.X * 2f);
        if (!floating && !pane.OnRight) Column(last: false);
        ImGui.BeginChild("##compare_canvas", new Vector2(wide, 0f), ImGuiChildFlags.None, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (floating)
        {
            Vector2 min = ImGui.GetCursorScreenPos();
            _pane.Follow(min, min + ImGui.GetContentRegionAvail(), new Vector2(leastPane, Em(6f)));
            _pane.Place();
        }
        DrawCanvas(floating ? [_pane.Rect] : []);
        ImGui.EndChild();
        if (!floating && pane.OnRight) Column(last: true);
        ImGui.EndChild();
        if (!floating || !_pane.Begin()) return;
        DrawChanges(of);
        _pane.End();

        void Column(bool last)
        {
            _pane.BeginColumn(last);
            DrawChanges(of);
            _pane.EndColumn();
        }
    }

    private void Keys()
    {
        var io = ImGui.GetIO();
        if (io.WantTextInput || ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel)) return;
        if (ImGui.IsKeyPressed(ImGuiKey.F4)) Step(-1);
        else if (ImGui.IsKeyPressed(ImGuiKey.F5)) Step(1);
        if (_all.Count > 1)
            foreach (var (key, by) in (ReadOnlySpan<(ImGuiKey, int)>)[(ImGuiKey.PageDown, 1), (ImGuiKey.PageUp, -1)])
                if (ImGuiP.IsKeyChordPressed((int)(ImGuiKey.ModCtrl | ImGuiKey.ModShift | key), ImGuiInputFlags.Repeat))
                {
                    ImGuiP.NavMoveRequestCancel();
                    _next = Beside(by);
                }
        if (!io.KeyCtrl) return;
        if (ImGui.IsKeyPressed(ImGuiKey.Equal) || ImGui.IsKeyPressed(ImGuiKey.KeypadAdd)) _lens.Step(1);
        else if (ImGui.IsKeyPressed(ImGuiKey.Minus) || ImGui.IsKeyPressed(ImGuiKey.KeypadSubtract)) _lens.Step(-1);
        else if (ImGui.IsKeyPressed(ImGuiKey.Key0, false) || ImGui.IsKeyPressed(ImGuiKey.Keypad0, false)) _fit = true;
    }

    private bool DrawToolbar(Comparison of)
    {
        var io = ImGui.GetIO();
        var settings = work.Settings;
        var row = new OptionRow(ImGui.GetStyle().ItemSpacing.X, lines: true);
        float maps = Em(20f), gap = ImGui.GetStyle().ItemSpacing.X;
        row.Place(Glyphs.Width("Back", Glyph.Back) + gap + (_all.Count > 1 ? maps + gap + ButtonWidth(NextMap) : TextWidth(of.Title)));
        bool back = Glyphs.Button("Back", Glyph.Back);
        if (!io.WantTextInput) back |= io.KeyAlt && ImGui.IsKeyPressed(ImGuiKey.LeftArrow, false) || ImGui.IsMouseClicked((ImGuiMouseButton)3);
        ImGui.SameLine();
        if (_all.Count > 1) DrawMaps(of, maps);
        else
        {
            ImGui.AlignTextToFramePadding();
            ColoredText(Theme.Accent, of.Title);
        }

        row.Place(Versions.Sum(version => ButtonWidth(NameOf(version))) + Versions.Length - 1);
        foreach (var version in Versions)
        {
            if (version != Versions[0]) ImGui.SameLine(0, 1f);
            ImGui.BeginDisabled(!Has(version));
            if (_version == version ? Theme.PrimaryButton(NameOf(version)) : ImGui.Button(NameOf(version))) _version = version;
            ImGui.EndDisabled();
            if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip(HelpOf(version));
        }

        row.Place(MapLens.ZoomButtonsWidth);
        var (steps, fit) = MapLens.ZoomButtons("compare_zoom", _lens.Zoom, MapsTab.ZoomHelp);
        if (steps != 0) _lens.Step(steps);
        _fit |= fit;

        row.Place(Glyphs.Width("Game", Glyph.GameView) + 1f + Glyphs.Width("Editor", Glyph.EditorView));
        if (Glyphs.Button("Game", Glyph.GameView, filled: !settings.EditorView)) settings.EditorView = false;
        if (HelpHovered()) WrappedTooltip("Shows events the way the game draws them.");
        ImGui.SameLine(0, 1f);
        if (Glyphs.Button("Editor", Glyph.EditorView, filled: settings.EditorView)) settings.EditorView = true;
        if (HelpHovered()) WrappedTooltip("Shows every event as a box with its first page's graphic, like RPG Maker's editor.");

        row.Place(Glyphs.Width("Grid", Glyph.Grid));
        if (Glyphs.Button("Grid", Glyph.Grid, filled: settings.ShowGrid)) settings.ShowGrid = !settings.ShowGrid;
        return !back;
    }

    private const string NextMap = "Next map";

    private void DrawMaps(Comparison of, float width)
    {
        ImGui.SetNextItemWidth(width);
        if (FittedCombo("##maps", of.Title))
        {
            for (int i = 0; i < _all.Count; i++)
                if (ComboRow(Id(_all[i].Label, "##", i.ToString()), _all[i] == of)) _next = _all[i];
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        var next = Beside(1);
        if (next.Waits && !of.Waits ? Theme.PrimaryButton(NextMap) : ImGui.Button(NextMap)) _next = next;
        if (HelpHovered()) WrappedTooltip($"Goes to {next.Label}.");
    }

    private void DrawChanges(Comparison of)
    {
        var map = _map!;
        var style = ImGui.GetStyle();
        int count = map.Changes.Count, open = Chooses ? map.Open : 0;
        float square = ImGui.GetFrameHeight(), arrows = square * 2f + style.ItemInnerSpacing.X;
        float right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        ImGui.AlignTextToFramePadding();
        TextFitted(open > 0 ? $"{Words.Counted(count, "change")}, {open} to choose" : Words.Counted(count, of.Chooses ? "change" : "difference"), arrows + style.ItemSpacing.X);
        ImGui.SameLine(right - arrows);
        ImGui.BeginDisabled(_rows.Count == 0);
        if (Glyphs.Square("<##previous_change", Glyph.Back, "Previous change. F4", square)) Step(-1);
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        if (Glyphs.Square(">##next_change", Glyph.Forward, "Next change. F5", square)) Step(1);
        ImGui.EndDisabled();

        if (of.Chooses) DrawWhole(of, map);
        if (Chooses && !map.Known) Note(Yellow, "The original map isn't known, so it can't be told which side changed what. Choose a version for each difference.");
        Vector2 pad = new(style.CellPadding.X, MathF.Ceiling(style.ItemSpacing.Y * 0.5f) + 1f), room = ImGui.GetContentRegionAvail();
        float problems = _problems.Count == 0 ? 0f
            : MathF.Min(_problems.Sum(entry => Wrapped(entry.Problem.Text, room.X - pad.X * 2f) + style.ItemSpacing.Y) + pad.Y * 2f, room.Y * 0.35f);
        DrawTable(new Vector2(0f, MathF.Max(Em(5f), ImGui.GetContentRegionAvail().Y - (problems > 0f ? problems + style.ItemSpacing.Y : 0f))));
        if (problems > 0f) DrawProblems(pad);
    }

    private static float Wrapped(string text, float width) => ImGui.CalcTextSize(text, false, width).Y;

    private void DrawProblems(Vector2 pad)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, pad);
        ImGui.BeginChild("##compare_problems", Vector2.Zero, ImGuiChildFlags.NavFlattened | ImGuiChildFlags.AlwaysUseWindowPadding);
        ImGui.PopStyleVar();
        for (int i = 0; i < _problems.Count; i++)
        {
            var (problem, change) = _problems[i];
            Vector2 at = ImGui.GetCursorPos();
            if (ImGui.Selectable(Id("##problem", i.ToString()), false, ImGuiSelectableFlags.None, new Vector2(0f, Wrapped(problem.Text, ImGui.GetContentRegionAvail().X))))
            {
                if (change != null) Select(change);
                else if (ResultMap.Events.TryGetValue(problem.Event, out var ev)) LookAt(ev);
            }
            ImGui.SetCursorPos(at);
            Note(Yellow, problem.Text);
        }
        ImGui.EndChild();
    }

    private static void Note(Vector4 color, string text)
    {
        ImGui.PushTextWrapPos(0f);
        ColoredText(color, text);
        ImGui.PopTextWrapPos();
    }

    private void DrawWhole(Comparison of, MapMerge map)
    {
        if (map.Whole is { } whole)
        {
            Note(Yellow, whole);
            bool delta = of.WholeFromDelta!();
            if (ImGui.RadioButton("This game's map", !delta)) Settle(of.TakeWhole!(false));
            ImGui.SameLine(0, OptionGap);
            if (ImGui.RadioButton($"{Theirs} map", delta)) Settle(of.TakeWhole!(true));
            return;
        }
        var row = new OptionRow(ImGui.GetStyle().ItemSpacing.X);
        ImGui.BeginDisabled(!map.News && map.Changes.All(change => change.Side == MapSide.Here));
        row.Place(ButtonWidth("Accept all"));
        if (ImGui.Button("Accept all")) Choose(() => map.ChooseAll(delta: true));
        if (HelpHovered())
            WrappedTooltip($"Takes everything {map.Theirs} changes. Where both sides changed the same thing, {map.Theirs}'s is used. What you left out at an earlier merge stays out.");
        row.Place(ButtonWidth("Reject all"));
        if (ImGui.Button("Reject all")) Choose(() => map.ChooseAll(delta: false));
        if (HelpHovered()) WrappedTooltip($"Leaves out everything {map.Theirs} changes. Where both sides changed the same thing, this game's is kept.");
        ImGui.EndDisabled();
        if (!map.Changes.Any(change => change.Side == MapSide.Here)) return;
        row.Place(OptionRow.ControlWidth("This game's changes", null));
        if (!ImGui.Checkbox("This game's changes", ref work.Settings.CompareOwn)) return;
        MakeRows();
        if (_selected != null && !Shows(_selected)) Select(_rows.Count > 0 ? _rows[0].Change : null);
    }

    private void DrawTable(Vector2 size)
    {
        bool ticks = Chooses;
        if (!ImGui.BeginTable(Id("##map_changes", By(false)), ticks ? 5 : 3, Grid | ImGuiTableFlags.ScrollY, size)) return;
        ImGui.TableSetupScrollFreeze(0, 1);
        string side = (FileLimits.MapSide - 1).ToString();
        if (ticks) ControlColumn("##ticks", ImGui.GetFrameHeight());
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch);
        TextColumn("Change", TextWidth("Moved and changed") * (ticks && ImGui.GetContentRegionAvail().X < Em(30f) ? 0.7f : 1f));
        TextColumn("At", TextWidth(Id(side, ", ", side)));
        if (ticks) TextColumn("By", MathF.Max(TextWidth(By(true)), TextWidth(By(false))));
        HeadersRow("map_changes", _rows, _rowsStale, RowOrder);
        _rowsStale = false;
        Row? ticked = null;
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(_rows.Count);
        if (_reveal && _rows.FindIndex(row => row.Change == _selected) is >= 0 and int shown) clipper.IncludeItemByIndex(shown);
        while (clipper.Step())
            for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                var row = _rows[i];
                ImGui.PushID(i);
                ImGui.TableNextRow();
                bool on = Taken(row);
                if (ticks)
                {
                    ImGui.TableNextColumn();
                    if (ImGui.Checkbox("##take", ref on)) ticked = row;
                    if (HelpHovered()) WrappedTooltip(TickHelp(row));
                }
                ImGui.TableNextColumn();
                bool selected = row.Change == _selected;
                bool pressed = RowSelectable("##change", selected, framed: ticks, overlap: true), focused = ImGui.IsItemFocused();
                if (_takeKeys && selected)
                {
                    (_takeKeys, _focused) = (false, row);
                    ImGui.SetWindowFocus();
                    ImGuiP.FocusItem();
                }
                else if (focused && _focused != row)
                {
                    _focused = row;
                    pressed |= ImGui.GetCurrentContext().NavCursorVisible;
                }
                if (ticks && focused && ImGui.IsKeyPressed(ImGuiKey.Space, false)) ticked = row;
                else if (pressed) Select(row.Change);
                if (_reveal && selected)
                {
                    _reveal = false;
                    GridCursor.ScrollTo(ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                }
                ImGui.SameLine(0, 0);
                Swatch(ColorOf(row.Change), framed: ticks);
                Text(row, NameOf(row.Change));
                ImGui.TableNextColumn();
                Text(row, WhatOf(row));
                ImGui.TableNextColumn();
                Text(row, PlaceOf(row));
                if (ticks)
                {
                    ImGui.TableNextColumn();
                    Text(row, By(row.Here));
                }
                ImGui.PopID();
            }
        clipper.End();
        clipper.Destroy();
        EndGrid();
        if (ticked is { } change) Tick(change, !Taken(change));

        void Text(Row row, string text)
        {
            if (ticks) ImGui.AlignTextToFramePadding();
            if (ticks && !Taken(row) && !row.Change.Open) TextFitted(Gray, text);
            else TextFitted(text);
        }
    }

    private string TickHelp(Row row)
    {
        var change = row.Change;
        if (!change.Conflict) return row.Here ? "This game's change. Untick it to go back to how it was." : $"{Theirs} change. Untick it to leave it out.";
        string both = change.Offers(MapPick.Parts) ? " Tick both to keep both changes: they touch different parts of the event."
            : change.Offers(MapPick.Both) ? $" Tick both to keep both: {_map!.Theirs}'s becomes {MapEvent.DefaultName(((MapEventChange)change).CopyId)}." : "";
        return change.Why + (change.Why.Length > 0 ? " " : "") + (row.Here ? "Tick this to keep this game's." : $"Tick this to use {_map!.Theirs}'s.") + both;
    }

    private Comparison<Row>? RowOrder(string column) => column switch
    {
        "Name" => (a, b) => Natural.Compare(NameOf(a.Change), NameOf(b.Change)),
        "Change" => (a, b) => Natural.Compare(WhatOf(a), WhatOf(b)),
        "At" => (a, b) => (a.Change.Square ?? (-1, -1)).CompareTo(b.Change.Square ?? (-1, -1)),
        "By" => (a, b) => b.Here.CompareTo(a.Here),
        _ => null,
    };

    private static void Swatch(Vector4 color, bool framed)
    {
        float line = framed ? ImGui.GetFrameHeight() : ImGui.GetTextLineHeight(), side = MathF.Round(ImGui.GetTextLineHeight() * 0.6f);
        ImGui.Dummy(new Vector2(side, line));
        Vector2 min = Snap(ImGui.GetItemRectMin() + new Vector2(0f, (line - side) * 0.5f));
        ImGui.GetWindowDrawList().AddRectFilled(min, min + new Vector2(side), ImGui.GetColorU32(color));
        ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
    }

    private static Vector4 ColorOf(MapChange change) =>
        change.Conflict && change.Side != MapSide.Unknown ? Theme.Conflict : change is MapEventChange ev ? ColorOf(ev.Deed) : Theme.Changed;

    private static Vector4 ColorOf(EventDeed deed) => deed switch
    {
        EventDeed.Added => Theme.Added,
        EventDeed.Removed => Theme.Removed,
        EventDeed.Moved or EventDeed.MovedAndChanged => Theme.Moved,
        _ => Theme.Changed,
    };

    private string NameOf(MapChange change) => change switch
    {
        MapEventChange ev => MapsTab.EventLabel(ev.Side == MapSide.Here || _map!.Whole == null ? ev.Id : ev.DeltaId, work.Term((ev.There ?? ev.Here)!.Name)),
        MapTileChange tiles => $"Tiles, {Words.Counted(tiles.Squares.Count, "square")}",
        MapSettingChange { Field: var field } => FieldName(field),
        _ => "",
    };

    private static string FieldName(MapField field) => field switch
    {
        MapField.Size => "Map size",
        MapField.Tileset => "Tileset",
        MapField.ScrollType => "Scroll type",
        MapField.Parallax => "Parallax background",
        MapField.ParallaxAcross => "Parallax, horizontal",
        MapField.ParallaxDown => "Parallax, vertical",
        MapField.Dungeon => "Dungeon settings",
        _ => "Other settings",
    };

    private static string WhatOf(Row row)
    {
        var change = row.Change;
        if (change.Side == MapSide.Here && !row.Here || change.Side == MapSide.Delta && row.Here) return "Unchanged";
        bool unsure = change.Side == MapSide.Unknown;
        if (change is not MapEventChange ev) return unsure && row.Here ? "As it is here" : "Changed";
        if (unsure && row.Here) return ev.Here == null ? "Not here" : "As it is here";
        return Words.Capital(MapEventChange.Did((row.Here ? ev.ByHere : ev.ByDelta) ?? EventDeed.Changed));
    }

    private static string PlaceOf(Row row)
    {
        var at = row.Change is MapEventChange ev && (row.Here ? ev.Here ?? ev.There : ev.There ?? ev.Here) is { } found ? (found.X, found.Y) : row.Change.Square;
        return at is (int x, int y) ? $"{x}, {y}" : "";
    }
}
