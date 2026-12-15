using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;
using Ayumu_Yumeji.Yume2kki;
using Need = Ayumu_Yumeji.Yume2kki.Need;
using NeedKind = Ayumu_Yumeji.Yume2kki.NeedKind;

namespace Ayumu_Yumeji.GUI;

internal sealed class Yume2kkiTab(Workspace work) : ITab
{
    public string Title => "Yume 2kki";
    public bool Available => work.IsYume2kki && work.Settings.Experiment("yume2kki");

    private const double Settle = 0.4;
    private const int MostNamed = 12;
    private const string AlsoPopup = "Lock###y2_also";
    private const string PicturePopup = "###y2_picture";
    private static readonly string[] Units = ["h", "m", "s"];
    private static readonly Vector4 SameFile = Theme.Accent * new Vector4(0.33f, 0.33f, 0.33f, 1f);

    private readonly Background<Completion> _building = new();
    private readonly Background<Tally> _counting = new();
    private readonly Background<Changes> _changing = new();
    private readonly SceneLoader _spot = new();
    private Game? _game;
    private Completion? _completion;
    private int _builtFor = -1, _buildingFor;
    private bool _refresh;
    private (int Version, double Since) _gameSeen = (-1, 0);
    private (SaveFile? Save, int Version, double Since) _saveSeen;
    private Tally? _tally;
    private (Completion? Completion, SaveFile? Save, int Version) _tallyFor, _countFor;
    private (Completion? Completion, SaveFile? Save, int Version, bool Lock) _changeFor;
    private Changes? _pending;
    private bool _ask;
    private string? _viewing;
    private bool _view, _viewOpen;

    private sealed record Line(Group Group, string Name, string Count, string Percent, HashSet<string> Missing, HashSet<string> Earned, bool Open);

    private sealed class Row(Entry entry, Group group, string kind, string number, string name)
    {
        public Entry Entry = entry;
        public Group Group = group;
        public readonly string Kind = kind, Number = number, Name = name;
        public string? Needs, Where;
    }

    private readonly List<Line> _lines = [];
    private readonly List<Row> _rows = [];
    private readonly Dictionary<string, int> _rowAt = [];
    private readonly List<int> _shown = [];
    private (Tally? Tally, int Translation) _rowsFor;
    private Completion? _rowsFrom;
    private int _rowsVersion;
    private (int Rows, string Filter, (GroupKind, string)? Group, bool OnlyMissing) _shownFor = (-1, "", null, false);
    private string _percent = "";
    private bool _unlockAll, _canAll;

    private string _filter = "";
    private (GroupKind Kind, string Where)? _group;
    private float _wider, _quick;
    private int _nights, _nightsSave = -1;

    private bool Busy => _building.Running || _counting.Running || _changing.Running;

    private bool Current => _tally != null && _completion != null && _tallyFor == (_completion, work.Save, work.SaveVersion) && _builtFor == work.GameVersion;

    private bool Viewing => work.Save == null;

    private bool Unlocking => work.Settings.Yume2kkiUnlocker && work.Save != null;

    private bool Changeable => !work.ReadOnly && !Busy && !work.IndexBuilding && Current;

    public void Draw()
    {
        if (work.Game is not { } game) return;
        if (work.Asks.Take(out ScanAsk _)) _refresh = true;
        Watch(game);
        if (_tally is { } tally && _completion is { } completion) Refresh(game, completion, tally);
        ImGui.BeginChild("##y2_scroll");
        if (Viewing) HelpLine("Open a save on the Game tab to see its progress and unlock what's missing.");
        else DrawTop();
        if (_tally != null)
        {
            DrawFilter();
            DrawPanes(game);
        }
        else if (Unlocking && work.Save is { } save) DrawQuick(game, save, ImGui.GetContentRegionAvail().X);
        DrawAlso();
        DrawPicture(game);
        ImGui.EndChild();
    }

    private void Watch(Game game)
    {
        double now = ImGui.GetTime();
        if (_gameSeen.Version != work.GameVersion) _gameSeen = (work.GameVersion, now);
        bool stale = _builtFor != work.GameVersion;
        if (!_building.Running && !_changing.Running && !work.IndexBuilding &&
            (_refresh || (stale && (_builtFor < 0 || now - _gameSeen.Since >= Settle))))
            Build(game);
        if (_completion is not { } completion || _building.Running || _changing.Running) return;
        var save = work.Save;
        if (!ReferenceEquals(_saveSeen.Save, save) || _saveSeen.Version != work.SaveVersion) _saveSeen = (save, work.SaveVersion, now);
        if (_countFor == (completion, save, work.SaveVersion) || (save != null && ReferenceEquals(_tallyFor.Save, save) && now - _saveSeen.Since < Settle)) return;
        _countFor = (completion, save, work.SaveVersion);
        var copy = save != null ? completion.Copy(save) : completion.NewGame();
        _counting.Start((cancel, _) => completion.Count(copy, cancel));
    }

    private static bool Named(Game game, int id, string word) => game.Database.VariableName(id).Contains(word, StringComparison.Ordinal);

    private void DrawTop()
    {
        var style = ImGui.GetStyle();
        var row = new OptionRow();
        if (row.Radio("Tracker", !work.Settings.Yume2kkiUnlocker)) work.Settings.Yume2kkiUnlocker = false;
        if (HelpHovered()) WrappedTooltip("Shows progress. The save is not changed.");
        if (row.Radio("Unlocker", work.Settings.Yume2kkiUnlocker)) work.Settings.Yume2kkiUnlocker = true;
        if (HelpHovered()) WrappedTooltip("Changes the save: quick changes and unlocks.");
        float all = Unlocking ? MathF.Max(Glyphs.Width("Unlock all", Glyph.Unlock), Glyphs.Width("Lock all", Glyph.Lock)) : 0f;
        float right = Glyphs.Width("Refresh", Glyph.Refresh, name: false) + (Unlocking ? style.ItemSpacing.X + all : 0f);
        if (_tally is { Total: > 0 } tally)
        {
            ImGui.SameLine(0, OptionGap);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Completion");
            ImGui.SameLine();
            ImGui.ProgressBar((float)tally.Got / tally.Total, new Vector2(-(right + OptionGap), 0f), _percent);
        }
        row.Right(right);
        RefreshButton();
        if (!Unlocking) return;
        ImGui.SameLine();
        bool unlock = _unlockAll;
        ImGui.BeginDisabled(!Changeable || !_canAll);
        if (Glyphs.Button(unlock ? "Unlock all" : "Lock all", unlock ? Glyph.Unlock : Glyph.Lock, filled: true, width: all)) Change(null, locking: !unlock);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip(work.ReadOnly ? "The game is open read-only." : unlock ? "Unlocks everything the game counts." : "Locks everything the game counts.");
    }

    private void DrawQuick(Game game, SaveFile save, float width)
    {
        if (BeginCard("##y2_quick", width, "Quick changes", "Save", Glyph.Save, save.Dirty && !work.ReadOnly)) work.WriteSave();
        var style = ImGui.GetStyle();
        var stats = _completion?.Stats;
        int[]? Found(Stat stat) => stats != null && stats.TryGetValue(stat, out var ids) ? ids : null;
        var fields = new OptionRow(OptionGap);
        void Field(string label, float wide)
        {
            fields.Place(LabelCol + wide + HelpMarkerWidth);
            float start = ImGui.GetCursorPosX();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(label);
            ImGui.SameLine(0, 0);
            ImGui.SetCursorPosX(start + LabelCol);
        }
        void Number(string label, float wide = 0f)
        {
            Field(label, MathF.Max(wide, NumberWidth));
            ImGui.SetNextItemWidth(MathF.Max(wide, NumberWidth));
        }
        void Clock(string label, int[] ids, string help)
        {
            float box = TextWidth("000000") + style.FramePadding.X * 2f, hours = NumberFits(box, 0, PlayerLimits.MostInt);
            Field(label, hours + box * 2f + style.ItemSpacing.X * 2f + style.ItemInnerSpacing.X * 3f + TextWidth("h") + TextWidth("m") + TextWidth("s"));
            ImGui.PushID(label);
            for (int part = 0; part < 3; part++)
            {
                if (part > 0) ImGui.SameLine();
                ImGui.SetNextItemWidth(part == 0 ? hours : box);
                int value = save.Variable(ids[part]);
                if (NumberInput(Id("##", Units[part]), ref value, game.Runtime.Note(Measure.Variable, value)))
                {
                    save.SetVariable(ids[part], Math.Clamp(value, 0, part == 0 ? PlayerLimits.MostInt : 59));
                    work.SaveChanged();
                }
                ImGui.SameLine(0, style.ItemInnerSpacing.X);
                ImGui.TextUnformatted(Units[part]);
            }
            ImGui.PopID();
            HelpMarker(help);
        }

        ImGui.BeginDisabled(work.ReadOnly);
        if (Found(Stat.PlayTime) is { } played) Clock("Play time", played, "Excludes time spent in menu screens.");
        if (Found(Stat.FirstClear) is { } cleared) Clock("First clear", cleared, "The play time of the first clear.");

        if (Found(Stat.Slept) is [var slept] && slept == Yume2kkiGame.Profile.NightsVariable)
        {
            if (_nightsSave != work.SaveVersion)
            {
                _nightsSave = work.SaveVersion;
                _nights = save.Variable(slept);
            }
            Number("Times slept");
            NumberInput("##nights", ref _nights, game.Runtime.Note(Measure.Variable, _nights));
            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                _nights = Math.Max(0, _nights);
                foreach (var (variable, value) in Yume2kkiRules.Nights(game.Database.VariableName, _nights)) save.SetVariable(variable, value);
                work.SaveChanged();
            }
            HelpMarker("Also sets the season and the nightly rotation, as going to bed does.");
        }

        if (Found(Stat.Steps) is [var millions, var rest])
        {
            const long most = PlayerLimits.MostInt * 1000000L + 999999;
            Number("Steps taken", NumberFits(0f, 0, most));
            double steps = save.Variable(millions) * 1000000d + save.Variable(rest);
            string? note = game.Runtime.Note(Measure.Variable, save.Variable(millions));
            BeginNote(note);
            bool typed = ImGui.InputDouble("##steps", ref steps, 0d, 0d, "%.0f");
            EndNote(note);
            if (typed)
            {
                long taken = (long)Math.Clamp(Math.Round(steps), 0d, most);
                save.SetVariable(millions, (int)(taken / 1000000));
                save.SetVariable(rest, (int)(taken % 1000000));
                work.SaveChanged();
            }
            HelpMarker("Counts up to 999999999999.");
        }

        if (Found(Stat.Kills) is [var kills])
        {
            Number("Kill count");
            int count = save.Variable(kills);
            if (NumberInput("##kills", ref count, game.Runtime.Note(Measure.Variable, count)))
            {
                save.SetVariable(kills, Math.Max(0, count));
                work.SaveChanged();
            }
            HelpMarker("The game never lowers it. A wallpaper needs 250; from 444 a chaser appears, and from 666 a clown that steals money.");
        }

        Number("Money");
        int gold = save.Gold;
        if (NumberInput("##gold", ref gold, game.Runtime.Note(Measure.Money, gold)))
        {
            save.SetGold(gold);
            work.SaveChanged();
        }
        HelpMarker("The wallet holds up to 999999.");

        if (Named(game, 2925, "銀行"))
        {
            Number("Dream bank");
            int bank = save.Variable(2925);
            if (NumberInput("##bank", ref bank, game.Runtime.Note(Measure.Variable, bank)))
            {
                save.SetVariable(2925, Math.Max(0, bank));
                work.SaveChanged();
            }
            HelpMarker("Money in the bank. From 100000 up, the vault shows every pile of gold.");
        }

        ImGui.Spacing();
        bool debug = save.ItemCount(Yume2kkiGame.Profile.DebugItem) > 0;
        var row = new OptionRow();
        bool wanted = debug;
        row.Checkbox("Debug item", ref wanted, "Also turns on the debug switch, which opens the debug menu and the debug room.");
        if (wanted != debug)
        {
            save.SetItem(Yume2kkiGame.Profile.DebugItem, wanted ? 1 : 0);
            save.SetSwitch(Yume2kkiGame.Profile.DebugSwitch, wanted);
            work.SaveChanged();
        }
        ImGui.EndDisabled();

        if (Named(game, Yume2kkiGame.Profile.ShortcutVariables.Map, "ショトカ"))
        {
            int map = save.Variable(Yume2kkiGame.Profile.ShortcutVariables.Map);
            FormLabel("Phone shortcut", LabelCol);
            if (map <= 0) ColoredText(Gray, "not set");
            else
            {
                int x = save.Variable(Yume2kkiGame.Profile.ShortcutVariables.X), y = save.Variable(Yume2kkiGame.Profile.ShortcutVariables.Y);
                TextFitted($"{work.Text!.MapName(map)} at ({x}, {y})", style.ItemSpacing.X + ButtonWidth("Show on map") + HelpMarkerWidth);
                ImGui.SameLine();
                if (ImGui.SmallButton("Show on map"))
                {
                    work.OpenMap(new MapTarget(map, x, y));
                }
            }
            HelpMarker("Where the phone in Urotsuki's Dream Apartments leads. To set it, right-click a square in the Editor.");
        }
        EndCard();
    }

    private void RefreshButton()
    {
        ImGui.BeginDisabled(Busy);
        if (Glyphs.Button("Refresh", Glyph.Refresh, name: false)) _refresh = true;
        ImGui.EndDisabled();
    }

    private void DrawFilter()
    {
        var style = ImGui.GetStyle();
        float ticks = (Viewing ? Glyphs.Width("Refresh", Glyph.Refresh, name: false) : OptionRow.ControlWidth("Only missing", null)) + OptionGap +
                      OptionRow.ControlWidth("Show where", null) + OptionGap;
        ImGui.SetNextItemWidth(MathF.Max(Em(8f), ImGui.GetContentRegionAvail().X - ClearButtonSize - style.ItemInnerSpacing.X - ticks));
        InputHint("##y2_filter", FittingHint("Filter by name or number", "Filter"), ref _filter, 128);
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        ClearButton("×##clear_y2_filter", "Clear the filter", ref _filter);
        if (!Viewing)
        {
            ImGui.SameLine(0, OptionGap);
            ImGui.Checkbox("Only missing", ref work.Settings.Yume2kkiOnlyMissing);
        }
        ImGui.SameLine(0, OptionGap);
        ImGui.Checkbox("Show where", ref work.Settings.Yume2kkiShowWhere);
        if (HelpHovered()) WrappedTooltip("Shows what each entry needs and where.");
        if (!Viewing) return;
        ImGui.SameLine(0, OptionGap);
        RefreshButton();
    }

    private void DrawPanes(Game game)
    {
        var style = ImGui.GetStyle();
        float height = MathF.Floor(MathF.Max(ImGui.GetContentRegionAvail().Y, ImGui.GetFrameHeightWithSpacing() * 10f));
        float name = TextWidth("Group"), count = TextWidth("Count");
        foreach (var line in _lines) (name, count) = (MathF.Max(name, TextWidth(line.Name)), MathF.Max(count, TextWidth(line.Count)));
        float natural = name + count + (Viewing ? 0f : TextWidth("100%")) + (Unlocking ? Toggle(named: false) : 0f) +
                        GroupColumns * (style.CellPadding.X * 2f + 1f) + style.ScrollbarSize;
        float most = MathF.Max(Em(10f), ImGui.GetContentRegionAvail().X - Em(24f));
        float width = Math.Clamp(natural + _wider, MathF.Min(natural, most), most);
        _wider = width - natural;
        ImGui.BeginGroup();
        DrawGroups(new Vector2(width, MathF.Max(ImGui.GetFrameHeightWithSpacing() * 4f, height - (Unlocking ? _quick + style.ItemSpacing.Y : 0f))), name);
        if (Unlocking && work.Save is { } save)
        {
            DrawQuick(game, save, width);
            _quick = ImGui.GetItemRectSize().Y;
        }
        ImGui.EndGroup();
        ImGui.SameLine();
        _wider += Splitter("##y2_split", new Vector2(6f, height), sideBySide: true, wholeLine: true);
        ImGui.SameLine();
        DrawEntries(game, height);
    }

    private int GroupColumns => Viewing ? 2 : Unlocking ? 4 : 3;

    private static float Toggle(bool named) => MathF.Max(Glyphs.Width("Unlock", Glyph.Unlock, named), Glyphs.Width("Lock", Glyph.Lock, named));

    private void DrawGroups(Vector2 size, float name)
    {
        if (!ImGui.BeginTable(Unlocking ? "##y2_groups_unlocker" : Viewing ? "##y2_groups_viewer" : "##y2_groups", GroupColumns, Grid | ImGuiTableFlags.ScrollY, size)) return;
        ImGui.TableSetupScrollFreeze(0, 1);
        TextColumn("Group", name);
        ImGui.TableSetupColumn("Count", ImGuiTableColumnFlags.WidthStretch);
        if (!Viewing) TextColumn("%", TextWidth("100%"), Unlocking ? ImGuiTableColumnFlags.NoResize : ImGuiTableColumnFlags.None);
        float toggle = Toggle(named: false);
        if (Unlocking) ControlColumn("##toggle", toggle);
        HeadersRow("yume2kki_groups", _lines, false, LineOrder);
        bool changeable = Changeable;
        for (int i = 0; i < _lines.Count; i++)
        {
            var line = _lines[i];
            var key = (line.Group.Kind, line.Group.Where);
            ImGui.PushID(i);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            if (RowSelectable("##group", _group == key, framed: true, overlap: true)) _group = _group == key ? null : key;
            ImGui.SameLine(0, 0);
            TextFitted(line.Name);
            ImGui.TableNextColumn();
            if (line.Group.Broken) TextFitted(Yellow, line.Count);
            else TextFitted(line.Count);
            if (!Viewing)
            {
                ImGui.TableNextColumn();
                TextFitted(line.Percent);
            }
            if (Unlocking)
            {
                ImGui.TableNextColumn();
                bool unlock = line.Missing.Count > 0;
                ImGui.BeginDisabled(!changeable || (!unlock && line.Earned.Count == 0));
                if (Glyphs.Button(unlock ? "Unlock" : "Lock", unlock ? Glyph.Unlock : Glyph.Lock, name: false, small: true, width: toggle))
                    Change(unlock ? line.Missing : line.Earned, locking: !unlock);
                ImGui.EndDisabled();
                if (line.Group.Kind == GroupKind.Other && HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                    WrappedTooltip("Hostile and out of reach entries are left out.");
            }
            ImGui.PopID();
        }
        EndGrid();
    }

    private void DrawEntries(Game game, float height)
    {
        var style = ImGui.GetStyle();
        var shown = Shown(out bool fresh);
        bool kinds = _group is not { } picked || picked.Kind == GroupKind.Other;
        float toggle = Toggle(named: true);
        float look = Glyphs.Width("Picture", Glyph.Show, name: false);
        float listen = MathF.Max(Glyphs.Width("Play", Glyph.Note, name: false), Glyphs.Width("Stop", Glyph.Note, name: false));
        float routes = Glyphs.Width("Show on map", Glyph.MapPin, name: false) + style.ItemSpacing.X + Glyphs.Width("Route", Glyph.Directions, name: false);
        bool where = work.Settings.Yume2kkiShowWhere, marks = Unlocking || (!Viewing && !work.Settings.Yume2kkiOnlyMissing);
        if (!ImGui.BeginTable(Id(kinds ? "##y2_entries_kinds" : "##y2_entries", where ? "_where" : "", Unlocking ? "_unlocker" : marks ? "" : "_plain"),
                              (kinds ? 3 : 2) + (marks ? 1 : 0) + (where ? 2 : 0), Grid | ImGuiTableFlags.ScrollY, new Vector2(0f, height)))
            return;
        ImGui.TableSetupScrollFreeze(0, 1);
        if (kinds) ImGui.TableSetupColumn(_group == null ? "Group" : "Kind", ImGuiTableColumnFlags.WidthFixed, LabelWidth("Map out of reach", "Worlds Visited", "PC Wallpapers"));
        ImGui.TableSetupColumn("No.", ImGuiTableColumnFlags.WidthFixed, LabelWidth("0000"));
        ControlColumn("Name", MathF.Max(look, listen), stretch: true, weight: 3f, flags: where ? ImGuiTableColumnFlags.None : ImGuiTableColumnFlags.NoResize);
        if (where)
        {
            ImGui.TableSetupColumn("Needs", ImGuiTableColumnFlags.WidthStretch, 3f);
            ControlColumn("Where", routes, stretch: true, weight: 2f, flags: ImGuiTableColumnFlags.NoResize);
        }
        if (marks) ControlColumn("##buttons", Unlocking ? toggle : Glyphs.Available ? Glyphs.MarkWidth : TextWidth("Done"));
        HeadersRow("yume2kki_entries", shown, fresh, column => EntryOrder(game, column));
        if (shown.Count == 0)
        {
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(kinds ? 2 : 1);
            ImGui.AlignTextToFramePadding();
            TextFitted(Gray, work.Settings.Yume2kkiOnlyMissing && _filter.Trim().Length == 0 ? "Nothing is missing." : "No row matches.");
        }
        bool changeable = Changeable;
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(shown.Count);
        while (clipper.Step())
            for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                var row = _rows[shown[i]];
                var entry = row.Entry;
                bool pictured = Pictured(game, entry);
                var tune = !pictured && entry.Tune is { } heard && game.FilePath(heard.Folder, heard.Name) != null ? heard : null;
                ImGui.PushID(i);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                RowSelectable("##entry", framed: true, overlap: true);
                bool doubled = ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
                if (doubled && ImGui.TableGetHoveredColumn() == (kinds ? 2 : 1) && (pictured || tune != null))
                {
                    if (tune != null) Play(tune);
                    else View(row);
                }
                else if (entry.Place is { } at && (doubled || EnterOnItem())) Show(at);
                ImGui.SameLine(0, 0);
                if (kinds)
                {
                    TextFitted(entry.Other == OtherKind.Hostile ? Red : Gray, row.Kind);
                    ImGui.TableNextColumn();
                }
                TextFitted(row.Number);
                ImGui.TableNextColumn();
                float start = ImGui.GetCursorPosX(), right = start + ImGui.GetContentRegionAvail().X;
                if (pictured)
                {
                    TextBefore(row.Name, start, right, look);
                    if (Glyphs.Button("Picture", Glyph.Show, name: false, small: true, tip: false)) View(row);
                    Peek(game, entry.Pictures);
                }
                else if (tune != null)
                {
                    TextBefore(row.Name, start, right, listen);
                    Listen(tune, listen);
                }
                else TextFitted(row.Name);
                if (where)
                {
                    ImGui.TableNextColumn();
                    TextFitted(NeedsText(game, row));
                    ImGui.TableNextColumn();
                    start = ImGui.GetCursorPosX();
                    right = start + ImGui.GetContentRegionAvail().X;
                    string at = WhereText(row);
                    if (entry.Place is { } place)
                    {
                        TextBefore(at, start, right, routes);
                        if (Glyphs.Button("Show on map", Glyph.MapPin, name: false, small: true, tip: false)) Show(place);
                        Spot(game, place);
                        ImGui.SameLine();
                        if (Glyphs.Button("Route", Glyph.Directions, name: false, small: true)) work.AskExplorer(select: place.Map, onlyRoutes: true, show: true);
                        if (HelpHovered()) WrappedTooltip("Shows the way there on the Explorer tab.");
                    }
                    else TextFitted(at);
                }
                if (Unlocking)
                {
                    ImGui.TableNextColumn();
                    bool can = entry.Done ? entry.Lockable : entry.Unlockable;
                    ImGui.BeginDisabled(!changeable || !can);
                    if (Glyphs.Button(entry.Done ? "Lock" : "Unlock", entry.Done ? Glyph.Lock : Glyph.Unlock, small: true, width: toggle))
                        Change(new HashSet<string> { entry.Key }, locking: entry.Done);
                    ImGui.EndDisabled();
                    if (!can && HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                        WrappedTooltip(entry.Done ? "Can't be locked." : entry.Needs.Count > 0 ? "Only Unlock all unlocks this." : "Can't be unlocked.");
                }
                else if (marks && entry.Done)
                {
                    ImGui.TableNextColumn();
                    if (Glyphs.Available) Glyphs.Mark(Glyph.Check, ImGui.GetColorU32(Green));
                    else ColoredText(Green, "Done");
                }
                ImGui.PopID();
            }
        clipper.End();
        clipper.Destroy();
        EndGrid();
    }

    private static bool Pictured(Game game, Entry entry) => entry.Pictures.Any(p => game.Asset(p.Folder, p.Name) != null);

    private void View(Row row) => (_viewing, _view) = (row.Entry.Key, true);

    private void Listen(Tune tune, float width)
    {
        bool file = work.IsPlaying(tune.Folder, tune.Name), exact = file && Exact(tune);
        if (file) ImGui.PushStyleColor(ImGuiCol.Button, exact ? Theme.Accent : SameFile);
        bool pressed = Glyphs.Button(exact ? "Stop###note" : "Play###note", Glyph.Note, name: false, small: true, width: width, tip: false);
        if (file) ImGui.PopStyleColor();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip)) WrappedTooltip(tune.Name);
        if (pressed) Play(tune);
    }

    private bool Exact(Tune tune) => work.IsPlaying(tune.Folder, tune.Name) && work.Player(tune.Folder).Playback == (tune.Volume, tune.Tempo, tune.Balance);

    private void Play(Tune tune)
    {
        if (Exact(tune)) work.Player(tune.Folder).Stop();
        else work.PlaySound(tune.Folder, tune.Name, tune.Volume, tune.Tempo, tune.Balance);
    }

    private List<Texture> Loaded(Game game, IReadOnlyList<Art> pictures) =>
        [.. pictures.Select(p => work.Previews.Get(game, p.Folder, p.Name, p.Keyed)).OfType<Texture>()];

    private void Peek(Game game, IReadOnlyList<Art> pictures)
    {
        if (!ImGui.IsItemHovered() || Loaded(game, pictures) is not { Count: > 0 } loaded) return;
        ImGui.BeginTooltip();
        var dl = ImGui.GetWindowDrawList();
        for (int i = 0; i < loaded.Count; i++)
        {
            if (i > 0) ImGui.SameLine();
            Vector2 at = Snap(ImGui.GetCursorScreenPos());
            ImGui.Dummy(GameArt.Screen);
            dl.AddRectFilled(at, at + GameArt.Screen, 0xFF000000);
            Previews.DrawFitted(dl, loaded[i], at, GameArt.Screen);
        }
        ImGui.EndTooltip();
    }

    private void DrawPicture(Game game)
    {
        bool opening = _view;
        if (_view)
        {
            ImGui.OpenPopup(PicturePopup);
            (_view, _viewOpen) = (false, true);
        }
        int index = -1;
        var row = _viewing != null && _rowAt.TryGetValue(_viewing, out index) ? _rows[index] : null;
        var style = ImGui.GetStyle();
        float under = style.ItemSpacing.Y * 2f + ImGui.GetFrameHeight();
        Vector2 Around(Vector2 box) => DialogAround(box + new Vector2(2f, 2f + under));
        string title = row != null ? Id(row.Kind, " ", row.Number) : "";
        if (!BeginResizable(Id(title, PicturePopup), "y2_picture", Around(GameArt.Screen * PixelZoom(2f)), Around(GameArt.Screen * style.FontScaleDpi), work.Settings.DialogSizes, ref _viewOpen))
        {
            if (!_viewOpen) _viewing = null;
            return;
        }
        bool outside = !opening && ImGui.IsMouseClicked(ImGuiMouseButton.Left) &&
                       !ImGui.IsWindowHovered(ImGuiHoveredFlags.RootAndChildWindows) && !ImGui.IsAnyItemActive();
        if (row == null || EscapePressed() || outside)
        {
            _viewing = null;
            ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
            return;
        }
        int at = _shown.IndexOf(index), back = Neighbor(game, at, -1), next = Neighbor(game, at, 1), step = 0;
        if (ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows))
        {
            uint keys = ImGui.GetID("##picture_keys");
            ImGuiP.SetKeyOwner(ImGuiKey.LeftArrow, keys);
            ImGuiP.SetKeyOwner(ImGuiKey.RightArrow, keys);
            step = GridCursor.Arrows().X;
        }
        var space = ImGui.GetContentRegionAvail();
        Vector2 box = new(space.X, space.Y - under), corner = GameArt.Box("##picture", box);
        var loaded = Loaded(game, row.Entry.Pictures);
        float part = (box.X - 2f) / Math.Max(1, loaded.Count);
        for (int i = 0; i < loaded.Count; i++)
            GameArt.Whole(ImGui.GetWindowDrawList(), loaded[i], corner + new Vector2(1f + i * part, 1f), new Vector2(part, box.Y - 2f));
        ImGui.Spacing();
        var (name, artist) = row.Group.Kind == GroupKind.Wallpapers
            ? (Translated(row.Group.TextMap, row.Entry.Name), Translated(row.Group.TextMap, row.Entry.Detail))
            : (row.Name, "");
        float left = ImGui.GetCursorPosX(), width = ImGui.GetContentRegionAvail().X;
        float buttons = Glyphs.Width("Previous", Glyph.Back, name: false) + style.ItemSpacing.X + Glyphs.Width("Next", Glyph.Forward, name: false);
        float middle = left + MathF.Floor((width - buttons) * 0.5f), room = middle - left - style.ItemSpacing.X;
        ImGui.AlignTextToFramePadding();
        if (name.Length > 0)
        {
            TextFitted("Name: " + name, width - room);
            ImGui.SameLine();
        }
        ImGui.SetCursorPosX(middle);
        ImGui.BeginDisabled(back < 0);
        if (Glyphs.Button("Previous", Glyph.Back, name: false)) step = -1;
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(next < 0);
        if (Glyphs.Button("Next", Glyph.Forward, name: false)) step = 1;
        ImGui.EndDisabled();
        if (artist.Length > 0)
        {
            string by = "Artist: " + artist;
            ImGui.SameLine();
            ImGui.SetCursorPosX(left + width - MathF.Min(TextWidth(by), room));
            TextFitted(by);
        }
        if (step != 0 && (step < 0 ? back : next) is >= 0 and var to) _viewing = _rows[_shown[to]].Entry.Key;
        ImGui.EndPopup();
    }

    private int Neighbor(Game game, int at, int step)
    {
        if (at < 0) return -1;
        var group = _rows[_shown[at]].Group;
        for (int i = at + step; i >= 0 && i < _shown.Count; i += step)
        {
            var row = _rows[_shown[i]];
            if (row.Group.Kind == group.Kind && row.Group.Where == group.Where && Pictured(game, row.Entry)) return i;
        }
        return -1;
    }

    private void Show(Place place) =>
        work.OpenMap(place.X >= 0 && place.Y >= 0 ? new MapTarget(place.Map, place.X, place.Y) : new MapTarget(place.Map, -1, -1, place.Event));

    private void Spot(Game game, Place place)
    {
        if (!ImGui.IsItemHovered()) return;
        _spot.Want(game, place.Map, work.MapInMemory, (place.X, place.Y));
        if (_spot.Scene() == null) return;
        ImGui.BeginTooltip();
        _spot.Draw(game, place.Map, place.X, place.Y, work.MapInMemory, game.Database.NewGame);
        ImGui.EndTooltip();
    }

    private void DrawAlso()
    {
        if (_ask)
        {
            ImGui.OpenPopup(AlsoPopup);
            _ask = false;
        }
        if (!BeginDialog(AlsoPopup)) return;
        if (_pending is not { } pending)
        {
            ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
            return;
        }
        ImGui.TextUnformatted("This also locks:");
        ImGui.Indent();
        for (int i = 0; i < Math.Min(pending.Also.Count, MostNamed); i++) ImGui.TextUnformatted(RowText(pending.Also[i]));
        if (pending.Also.Count > MostNamed) ImGui.TextUnformatted($"and {pending.Also.Count - MostNamed} more");
        ImGui.Unindent();
        ImGui.Spacing();
        if (Theme.PrimaryButton("Lock", DialogButton))
        {
            _pending = null;
            ImGui.CloseCurrentPopup();
            if (Stale() is { } why) work.Log.LogWarning(why);
            else Apply(pending, locking: true);
        }
        ImGui.SameLine();
        if (CancelButton()) _pending = null;
        ImGui.EndPopup();
    }

    private string RowText(string key)
    {
        if (!_rowAt.TryGetValue(key, out int at)) return key;
        var row = _rows[at];
        return string.Join(' ', ((string[])[row.Kind, row.Number, row.Name]).Where(part => part.Length > 0));
    }

    public void Frame()
    {
        if (!ReferenceEquals(_game, work.Game)) Reset(work.Game);
        if (_game == null) return;
        if (_building.TryTake(out var completion, out var failed))
        {
            work.EndProgress(_building);
            _builtFor = _buildingFor;
            if (completion != null) _completion = completion;
            else work.Log.LogError("Could not count Yume 2kki's progress: " + failed?.Message);
        }
        else if (_building.Progress is var (done, total)) work.ShowProgress(_building, done, total, "Counting progress");
        if (_counting.TryTake(out var tally, out failed))
        {
            if (tally != null) (_tally, _tallyFor) = (tally, _countFor);
            else work.Log.LogError("Could not count the save's progress: " + failed?.Message);
        }
        if (_changing.TryTake(out var changes, out failed)) Changed(changes, failed);
        if (_tally != null && !ReferenceEquals(_tallyFor.Save, work.Save)) Forget();
    }

    private void Build(Game game)
    {
        _refresh = false;
        _buildingFor = work.GameVersion;
        var snapshot = GameSnapshot.Take(game);
        _building.Start((cancel, progress) => Completion.Build(snapshot, progress, cancel));
    }

    private void Change(IReadOnlySet<string>? keys, bool locking)
    {
        if (_completion is not { } completion || work.Save is not { } save || work.Game is not { } game) return;
        IReadOnlyDictionary<int, int>? prefer = keys == null && Named(game, 3936, "きずつけた") ? new Dictionary<int, int> { [3936] = 263 } : null;
        var copy = completion.Copy(save);
        _changeFor = (completion, save, work.SaveVersion, locking);
        _changing.Start((cancel, _) => locking ? completion.Lock(copy, keys, cancel) : completion.Unlock(copy, keys, prefer, cancel));
    }

    private void Changed(Changes? changes, Exception? failed)
    {
        bool locking = _changeFor.Lock;
        if (changes == null)
        {
            work.Log.LogError((locking ? "Could not lock: " : "Could not unlock: ") + failed?.Message);
            return;
        }
        if (Stale() is { } why)
        {
            work.Log.LogWarning(why);
            return;
        }
        if (locking && changes.Also.Count > 0) (_pending, _ask) = (changes, true);
        else Apply(changes, locking);
    }

    private string? Stale()
    {
        bool locking = _changeFor.Lock;
        if (!ReferenceEquals(_completion, _changeFor.Completion) || _builtFor != work.GameVersion)
            return locking ? "Nothing was locked: the game changed in the meantime." : "Nothing was unlocked: the game changed in the meantime.";
        if (!ReferenceEquals(work.Save, _changeFor.Save) || work.SaveVersion != _changeFor.Version)
            return locking ? "Nothing was locked: the save changed in the meantime." : "Nothing was unlocked: the save changed in the meantime.";
        return null;
    }

    private void Apply(Changes changes, bool locking)
    {
        if (work.Save is not { } save) return;
        if (changes.Any)
        {
            changes.Apply(save, name => work.Translation?.Message(0, name) ?? name);
            work.SaveChanged();
            work.Log.Log(locking ? $"Locked {Entries(changes.Entries + changes.Also.Count)}." : $"Unlocked {Entries(changes.Entries)}.");
        }
        if (changes.Missed > 0) work.Log.LogWarning(locking ? $"{Entries(changes.Missed)} could not be locked." : $"{Entries(changes.Missed)} could not be unlocked.");
    }

    private static string Entries(int count) => count == 1 ? "1 entry" : $"{count} entries";

    private void Forget()
    {
        (_tally, _tallyFor, _rowsFor, _rowsFrom, _pending) = (null, default, default, null, null);
        _lines.Clear();
        _rows.Clear();
        _rowAt.Clear();
        _shown.Clear();
        _rowsVersion++;
    }

    private void Reset(Game? game)
    {
        _building.Cancel();
        _counting.Cancel();
        _changing.Cancel();
        work.EndProgress(_building);
        _spot.Dispose();
        Forget();
        (_game, _completion, _builtFor, _refresh, _group, _countFor, _changeFor) = (game, null, -1, false, null, default, default);
    }

    public void Dispose() => Reset(null);

    private void Refresh(Game game, Completion completion, Tally tally)
    {
        if (_rowsFor == (tally, work.TranslationVersion) && ReferenceEquals(_rowsFrom, completion)) return;
        bool same = _rowsFor.Translation == work.TranslationVersion && ReferenceEquals(_rowsFrom, completion) && Matches(tally);
        (_rowsFor, _rowsFrom) = ((tally, work.TranslationVersion), completion);
        _rowsVersion++;
        if (same)
        {
            int i = 0;
            foreach (var group in tally.Groups)
                foreach (var entry in group.Entries)
                {
                    var row = _rows[i++];
                    (row.Entry, row.Group, row.Needs, row.Where) = (entry, group, null, null);
                }
        }
        else
        {
            _rows.Clear();
            _rowAt.Clear();
            foreach (var group in tally.Groups)
            {
                string name = GroupName(group);
                foreach (var entry in group.Entries)
                {
                    _rowAt.TryAdd(entry.Key, _rows.Count);
                    _rows.Add(new Row(entry, group, group.Kind == GroupKind.Other ? KindName(entry.Other) : name, NumberOf(group, entry), NameOf(game, group, entry)));
                }
            }
        }
        Lines(tally);
    }

    private bool Matches(Tally tally)
    {
        int i = 0;
        foreach (var entry in tally.Groups.SelectMany(g => g.Entries))
            if (i >= _rows.Count || _rows[i++].Entry.Key != entry.Key) return false;
        return i == _rows.Count;
    }

    private void Lines(Tally tally)
    {
        _lines.Clear();
        var broken = new List<string>();
        foreach (var group in tally.Groups)
        {
            string name = GroupName(group);
            HashSet<string> missing = [], earned = [];
            bool open = false;
            foreach (var entry in group.Entries.Where(e => e.Wanted))
            {
                if (entry.Done)
                {
                    if (entry.Lockable) earned.Add(entry.Key);
                    continue;
                }
                if (entry.Unlockable) missing.Add(entry.Key);
                open |= entry.Needs.Count > 0;
            }
            if (group.Broken && group.Kind != GroupKind.Other) broken.Add(name);
            _lines.Add(new Line(group, name, CountOf(group, Viewing), PercentOf(group), missing, earned, open));
        }
        var counted = _lines.Where(l => l.Group.Kind != GroupKind.Other && !l.Group.Broken).ToList();
        _unlockAll = counted.Exists(l => l.Open);
        _canAll = _unlockAll || counted.Exists(l => l.Earned.Count > 0);
        _percent = broken.Count switch
        {
            0 => tally.Total > 0 ? $"{(long)tally.Got * 100 / tally.Total}%" : "",
            1 => $"{broken[0]} not counted",
            _ => $"{broken.Count} groups not counted",
        };
    }

    private List<int> Shown(out bool fresh)
    {
        string filter = _filter.Trim();
        bool missing = !Viewing && work.Settings.Yume2kkiOnlyMissing;
        fresh = _shownFor != (_rowsVersion, filter, _group, missing);
        if (!fresh) return _shown;
        _shownFor = (_rowsVersion, filter, _group, missing);
        _shown.Clear();
        for (int i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            if ((!missing || !row.Entry.Done) && (_group is not { } group || (row.Group.Kind, row.Group.Where) == group) &&
                (filter.Length == 0 || row.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) || row.Number.Contains(filter, StringComparison.Ordinal)))
                _shown.Add(i);
        }
        return _shown;
    }

    private static string GroupName(Group group) => group.Kind switch
    {
        GroupKind.Wallpapers => "PC Wallpapers",
        GroupKind.SoundRoom => "Sound Room",
        GroupKind.Puzzles => "Kura Puzzles",
        GroupKind.Worlds => "Worlds Visited",
        GroupKind.Effects => "Effects",
        GroupKind.MenuTypes => "Menu Type",
        GroupKind.SoundEffects => "Sound Effects",
        GroupKind.ScreenBgm => "PC Screen BGM",
        GroupKind.Endings => "Endings",
        GroupKind.Masks => "Masks",
        GroupKind.List => group.Where,
        _ => "Other progress",
    };

    private static string KindName(OtherKind kind) => kind switch
    {
        OtherKind.Event => "Event",
        OtherKind.PlaceReached => "Place reached",
        OtherKind.Item => "Item",
        OtherKind.MapRecorded => "Map recorded",
        OtherKind.MapVisited => "Map visited",
        OtherKind.Hostile => "Hostile",
        OtherKind.OutOfReach => "Out of reach",
        _ => "Map out of reach",
    };

    private static string CountOf(Group group, bool totals) =>
        group.Broken ? "Counted differently in this version"
        : totals ? group.Kind == GroupKind.SoundRoom ? $"Track {group.Tracks}, Variant {group.Total}" : $"{group.Total}"
        : group.Kind == GroupKind.SoundRoom ? $"Track {group.TracksGot} / {group.Tracks}, Variant {group.Got} / {group.Total}"
        : $"{group.Got} / {group.Total}";

    private static string PercentOf(Group group) => Share(group) < 0 ? "" : $"{(long)group.Got * 100 / group.Total}%";

    private static double Share(Group group) => group.Broken || group.Kind == GroupKind.Other || group.Total <= 0 ? -1 : (double)group.Got / group.Total;

    private int Counted(Group group) => group.Broken ? -1 : Viewing ? group.Total : group.Got;

    private Comparison<Line>? LineOrder(string column) => column switch
    {
        "Group" => (a, b) => Natural.Compare(a.Name, b.Name),
        "Count" => (a, b) => Counted(a.Group).CompareTo(Counted(b.Group)),
        "%" => (a, b) => Share(a.Group).CompareTo(Share(b.Group)),
        _ => null,
    };

    private string NeedsText(Game game, Row row) => row.Needs ??= NeedsOf(game, row.Group, row.Entry);

    private string WhereText(Row row) => row.Where ??= WhereOf(row.Entry);

    private Comparison<int>? EntryOrder(Game game, string column) => column switch
    {
        "Group" or "Kind" => (a, b) => Natural.Compare(_rows[a].Kind, _rows[b].Kind),
        "No." => (a, b) => Natural.Compare(_rows[a].Number, _rows[b].Number),
        "Name" => (a, b) => Natural.Compare(_rows[a].Name, _rows[b].Name),
        "Needs" => (a, b) => Natural.Compare(NeedsText(game, _rows[a]), NeedsText(game, _rows[b])),
        "Where" => (a, b) => Natural.Compare(WhereText(_rows[a]), WhereText(_rows[b])),
        _ => null,
    };

    private static string NumberOf(Group group, Entry entry) => group.Kind switch
    {
        GroupKind.Other or GroupKind.Effects => "",
        GroupKind.Worlds => entry.Number > 0 ? entry.Number.ToString("0000") : "",
        _ => entry.Number.ToString(),
    };

    private string NameOf(Game game, Group group, Entry entry) => group.Kind switch
    {
        GroupKind.Wallpapers => Titled(group.TextMap, entry),
        GroupKind.SoundRoom => entry.Name.Length > 0 ? $"Variant {Letters(entry.Variant)}: {entry.Name}" : $"Variant {Letters(entry.Variant)}",
        GroupKind.Puzzles or GroupKind.Effects => work.Term(entry.Name),
        GroupKind.Worlds => game.Tree.Name(entry.Number) is { Length: > 0 } map ? work.MapName(map) : entry.Name,
        GroupKind.Other => OtherName(entry),
        _ => entry.Name,
    };

    private string Titled(int map, Entry entry)
    {
        string title = Translated(map, entry.Name), author = Translated(map, entry.Detail);
        return author.Length == 0 ? title : $"{title} by {author}";
    }

    private string Translated(int map, string text) => work.Translation?.Message(map, text) ?? text;

    private string OtherName(Entry entry)
    {
        var kind = entry.Needs.Count > 0 ? entry.Needs[0].Kind : NeedKind.Other;
        string name = kind switch
        {
            NeedKind.Switch => $"Switch {work.Label(entry.Number, entry.Name)}",
            NeedKind.Item => $"Item {work.Label(entry.Number, entry.Name)}",
            _ when entry.Number > 0 => $"Map {work.MapLabel(entry.Number)}",
            NeedKind.Skill => $"Record {work.Label(entry.Variant, entry.Name)}",
            _ => $"Counter {work.Label(entry.Variant, entry.Name)}",
        };
        return name.TrimEnd();
    }

    private string NeedsOf(Game game, Group group, Entry entry) =>
        group.Broken || group.Kind == GroupKind.Other ? ""
        : entry.Needs.Count == 0 ? "Unknown"
        : string.Join(", ", entry.Needs.Select(need => Said(game, need)));

    private string Said(Game game, Need need)
    {
        var db = game.Database;
        return need.Kind switch
        {
            NeedKind.Switch => $"Switch {work.Label(need.Id, db.SwitchName(need.Id))}".TrimEnd() + (need.On ? "" : " off"),
            NeedKind.Variable => $"Variable {work.Label(need.Id, db.VariableName(need.Id))}".TrimEnd() + " " + Compared(need),
            NeedKind.Visit => $"Visit {work.MapLabel(need.Id)}".TrimEnd() + (need.Value > 1 ? $" {need.Value} times" : ""),
            NeedKind.Nights => Words.Counted(need.Value, "night") + " slept",
            NeedKind.Skill => $"Skill {work.Label(need.Value, db.SkillName(need.Value))}".TrimEnd(),
            NeedKind.Item => $"Item {work.Label(need.Id, db.ItemName(need.Id))}".TrimEnd(),
            NeedKind.Hp => $"HP {need.Value} or more",
            NeedKind.Effects => Words.Counted(need.Value, "effect"),
            NeedKind.AllEffects => "All effects",
            NeedKind.Puzzles => Words.Counted(need.Value, "Kura Puzzle"),
            NeedKind.Nothing => "Nothing",
            _ => "",
        };
    }

    private static string Compared(Need need) => need.Op switch
    {
        0 => $"is {need.Value}",
        1 or 3 => $"at least {need.Value}",
        2 or 4 => $"at most {need.Value}",
        _ => $"not {need.Value - 1}",
    };

    private static void TextBefore(string text, float start, float right, float buttons)
    {
        float gap = ImGui.GetStyle().ItemSpacing.X;
        if (right - start > buttons + gap)
        {
            TextFitted(text, buttons + gap);
            ImGui.SameLine();
        }
        ImGui.SetCursorPosX(MathF.Max(start, right - buttons));
    }

    private string WhereOf(Entry entry) => entry.Place is { } place ? work.MapLabel(place.Map).TrimEnd() : "";

    private static string Letters(int number)
    {
        string letters = "";
        for (int left = number; left > 0; left = (left - 1) / 26) letters = (char)('A' + (left - 1) % 26) + letters;
        return letters.Length > 0 ? letters : $"{number}";
    }
}
