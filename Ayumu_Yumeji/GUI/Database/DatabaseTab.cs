using System.Numerics;
using System.Runtime.CompilerServices;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab(Workspace work) : ITab
{
    public string Title => "Database";

    private readonly RecordForm _form = new(work);
    private DbSection _section = DbSections.Actors;
    private DbSection? _showSection;
    private readonly Dictionary<string, int> _picked = [];
    private readonly Dictionary<string, string> _filters = [];
    private bool _onlySet, _scrollToPicked;
    private readonly List<int> _rows = [];
    private (DbSection? Section, string Filter, bool OnlySet, int Records, int Save, PageOverlay? Pages) _rowsFor = (null, "", false, -1, -1, null);
    private string[] _names = [], _shownNames = [];
    private (DbSection? Section, int Records) _namesFor;
    private readonly List<Use> _uses = [];
    private (DbSection? Section, int Id, int Game, bool Indexed) _usesFor;
    private string _usesFilter = "";
    private readonly List<int> _usesShown = [];
    private (DbSection? Section, int Id, int Game, bool Indexed, int Count, string Filter, int Translation) _usesShownFor;
    private (Database? Of, int Records, int Translation) _shownOf;
    private int _shownVersion;
    private float _listWidth;
    private Game? _game;
    private bool _openRecordMenu;
    private readonly HashSet<int> _chosen = [];
    private int _anchor;
    private DbSection? _chosenIn;

    public int Unsaved => work.Game is { Database.Dirty: true } ? 1 : 0;

    public IEnumerable<string> UnsavedFiles => work.Game is { Database.Dirty: true } game ? [Path.GetFileName(game.Database.Path)] : [];

    public void SaveAll() => Save();

    public void Discard()
    {
        if (work.Game is { Database.Dirty: true }) work.ReloadDatabase();
    }

    private void Save(bool force = false)
    {
        if (work.Game is not { } game || !game.Database.Dirty) return;
        var database = game.Database;
        try
        {
            work.LogSaved(database.Path, database.Save(work.Settings.SaveBackups, force));
            work.GameChanged();
            work.Reindex();
        }
        catch (FileChangedException ex) when (!force)
        {
            work.AskOverwrite(ex, () =>
            {
                if (ReferenceEquals(work.Game?.Database, database)) Save(force: true);
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogError($"Could not save {Path.GetFileName(game.Database.Path)}: {ex.Message}");
        }
    }

    private static bool HasValues(DbSection section) =>
        section == DbSections.Switches || section == DbSections.Variables || section == DbSections.Items;

    private float SaveWidth => _section == DbSections.Switches ? ImGui.GetFrameHeight() : NumberWidth;

    private static float ConditionWidth(NeedKind kind) => kind == NeedKind.Variable ? NumberWidth : ImGui.GetFrameHeight();

    private float ListLeast(Database db)
    {
        var style = ImGui.GetStyle();
        float cell = style.CellPadding.X * 2f;
        float least = MathF.Max(TextWidth(db.Count(_section).ToString("0000")), HeaderWidth("No.")) + Em(6f) + cell * 2f + style.ScrollbarSize;
        if (work.Save != null && HasValues(_section)) least += MathF.Max(SaveWidth, HeaderWidth("In save")) + cell;
        if (ConditionValue.Kind(_section) is { } kind) least += MathF.Max(ConditionWidth(kind), HeaderWidth("Conditions")) + cell;
        return least;
    }

    public void Draw()
    {
        var game = work.Game;
        if (game == null)
        {
            ColoredText(Gray, "Open a game on the Game tab first.");
            return;
        }
        var db = game.Database;
        if (work.ReadOnly && db.Dirty)
        {
            work.ReloadDatabase();
            return;
        }
        if (!ReferenceEquals(_game, game))
        {
            _game = game;
            _picked.Clear();
            _rowsFor = (null, "", false, -1, -1, null);
            _namesFor = (null, -1);
            _chosen.Clear();
        }
        Watch(db);
        DrawOpen(game, db);
        Settle(db);
    }

    private void DrawOpen(Game game, Database db)
    {
        _form.Bind(game);
        if (work.Asks.Take(out RecordAsk record)) Ask(record.Section, record.Id);
        if (work.Asks.Take(out SectionAsk asked))
            foreach (var section in DbSections.All)
                if (section.Key == asked.Key) (_showSection, _section) = (section, section);
        var io = ImGui.GetIO();
        if (!io.WantTextInput && db.Refresh()) work.GameChanged();
        if (io.KeyCtrl && !io.WantTextInput && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup))
        {
            if (ImGui.IsKeyPressed(ImGuiKey.S, false)) Save();
            else if (!work.ReadOnly && ImGui.IsKeyPressed(ImGuiKey.Z)) TakeBack(db, again: io.KeyShift);
            else if (!work.ReadOnly && ImGui.IsKeyPressed(ImGuiKey.Y)) TakeBack(db, again: true);
        }

        DrawSections(db);
        if (!_section.IsTable)
        {
            ImGui.BeginChild("##db_struct", Vector2.Zero, ImGuiChildFlags.None, ImGuiWindowFlags.HorizontalScrollbar);
            var single = db.Single(_section);
            _page = _section.Key;
            _form.Touched = false;
            if (_section == DbSections.System) DrawSystem(game, single);
            else if (_section == DbSections.Terms) DrawTerms(single);
            else if (_section == DbSections.Battle) DrawBattle(game, db, single);
            if (_form.Touched) db.Touch(_section);
            _graphics.Draw(game, work);
            ImGui.EndChild();
            return;
        }

        float avail = ImGui.GetContentRegionAvail().X;
        if (_listWidth <= 0f) _listWidth = Math.Clamp(avail * 0.17f, Em(14f), Em(19f));
        float buttons = MathF.Max(Glyphs.Width("Copy", Glyph.Copy), MathF.Max(Glyphs.Width("Paste", Glyph.Paste), Glyphs.Width("Clear", Glyph.Clear)));
        var style = ImGui.GetStyle();
        float least = MathF.Max(Em(13f), buttons * 3f + style.ItemInnerSpacing.X * 2f);
        float page = Em(WidestPage) + style.ScrollbarSize + Split + style.ItemSpacing.X * 2f;
        _listWidth = Math.Clamp(_listWidth, least, MathF.Max(least, avail - page));
        float fits = MathF.Max(least, ListLeast(db)), width = Math.Clamp(_listWidth, fits, MathF.Max(fits, avail - page));
        ImGui.BeginChild("##db_list", new Vector2(width, 0));
        DrawList(db);
        ImGui.EndChild();
        ImGui.SameLine();
        if (Splitter("##db_split", new Vector2(Split, ImGui.GetContentRegionAvail().Y), sideBySide: true, wholeLine: true) is var moved and not 0f) _listWidth = width + moved;
        ImGui.SameLine();
        ImGui.BeginChild("##db_detail", new Vector2(0, 0));
        DrawDetail(game, db);
        ImGui.EndChild();
    }

    private void Ask(DbSection section, int id)
    {
        (_showSection, _section) = (section, section);
        _filters[section.Key] = "";
        _picked[section.Key] = id;
        (_onlySet, _scrollToPicked, _focusPicked) = (false, true, section.IsTable);
    }

    private bool _focusPicked;

    private bool TabShown(DbSection section, Database db) =>
        !(section.Only2003 && !db.Is2003) && (section != DbSections.StringVariables || work.Game?.Runtime.Maniac == true || db.Table(section).Count > 0);

    private void DrawSections(Database db)
    {
        const string readOnly = "The game is open read-only.";
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X, files = Glyphs.Width("Save database", Glyph.Save) + inner + Glyphs.Width("Revert", Glyph.Revert);
        float steps = Glyphs.Width("Undo", Glyph.Undo) + inner + Glyphs.Width("Redo", Glyph.Redo), names = 0f;
        int tabs = 0;
        foreach (var section in DbSections.All)
        {
            if (!TabShown(section, db)) continue;
            names += TextWidth(section.Label);
            tabs++;
        }
        float needed = names + inner * (tabs - 1) + tabs * 2f * (style.FramePadding.X + 1f);
        float rest = ImGui.GetContentRegionAvail().X - files - style.ItemSpacing.X * 2f;
        bool nameSteps = rest - steps >= needed;
        float bar = rest - (nameSteps ? steps : Glyphs.Width("Undo", Glyph.Undo, name: false) + inner + Glyphs.Width("Redo", Glyph.Redo, name: false));
        float note = TextWidth(readOnly) + style.ItemSpacing.X;
        bool beside = work.ReadOnly && bar - note >= needed;
        if (beside) bar -= note;
        ImGui.BeginChild("##db_sections", new Vector2(MathF.Max(1f, bar), ImGui.GetFrameHeight()), ImGuiChildFlags.None,
                         ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        float room = (bar - names - inner * (tabs - 1)) / (tabs * 2f) - 1f;
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(Math.Clamp(MathF.Floor(room), 2f, style.FramePadding.X), style.FramePadding.Y));
        if (ImGui.BeginTabBar("##database_parts", ImGuiTabBarFlags.FittingPolicyScroll))
        {
            foreach (var section in DbSections.All)
            {
                if (!TabShown(section, db)) continue;
                var flags = _showSection == section ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
                string? beyond = section == DbSections.StringVariables ? work.Game?.Runtime.Uses(RuntimeSupport.StringVariables) : null;
                BeginNote(beyond);
                bool open = ImGui.BeginTabItem(section.Label, ref Unsafe.NullRef<bool>(), flags);
                EndNote(beyond);
                if (!open) continue;
                if (_showSection == null || _showSection == section) _section = section;
                ImGui.EndTabItem();
            }
            ImGui.EndTabBar();
        }
        ImGui.PopStyleVar();
        _showSection = null;
        ImGui.EndChild();
        ImGui.SameLine();
        if (beside)
        {
            ImGui.AlignTextToFramePadding();
            ColoredText(Gray, readOnly);
            ImGui.SameLine();
        }
        ImGui.BeginDisabled(work.ReadOnly || _undo.Count == 0 && !db.Recorded);
        if (Glyphs.Button("Undo", Glyph.Undo, name: nameSteps)) TakeBack(db, again: false);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("Ctrl+Z");
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(work.ReadOnly || _redo.Count == 0);
        if (Glyphs.Button("Redo", Glyph.Redo, name: nameSteps)) TakeBack(db, again: true);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("Ctrl+Y");
        ImGui.SameLine();
        ImGui.BeginDisabled(!db.Dirty || work.ReadOnly);
        if (Glyphs.Button("Save database", Glyph.Save, filled: db.Dirty)) Save();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip(work.ReadOnly ? readOnly : $"Saves {Path.GetFileName(db.Path)} and keeps a backup of the old file. Ctrl+S");
        ImGui.SameLine(0, inner);
        if (Glyphs.Button("Revert", Glyph.Revert)) ImGui.OpenPopup("Revert database");
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("Discards every change since the database was last saved.");
        ImGui.EndDisabled();
        if (work.ReadOnly && !beside)
        {
            ImGui.PushTextWrapPos(0f);
            ColoredText(Gray, readOnly);
            ImGui.PopTextWrapPos();
        }

        if (BeginDialog("Revert database"))
        {
            ImGui.TextUnformatted("Discard every change to the database since it was last saved?");
            ImGui.Spacing();
            if (Theme.DangerButton("Revert", DialogButton))
            {
                work.ReloadDatabase();
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            CancelButton();
            ImGui.SetItemDefaultFocus();
            ImGui.EndPopup();
        }
    }

    private int ShownVersion(Database db)
    {
        if (_shownOf != (db, db.Version, work.TranslationVersion)) (_shownOf, _shownVersion) = ((db, db.Version, work.TranslationVersion), _shownVersion + 1);
        return _shownVersion;
    }

    private string[] Names(Database db)
    {
        if (_namesFor == (_section, ShownVersion(db))) return _shownNames;
        _namesFor = (_section, ShownVersion(db));
        var table = db.Table(_section);
        _names = new string[db.Count(_section) + 1];
        Array.Fill(_names, "");
        foreach (var (id, record) in table)
            if (id >= 0 && id < _names.Length) _names[id] = record.Str(1, db.Encoding);
        _shownNames = Array.ConvertAll(_names, work.Term);
        return _shownNames;
    }

    private long Value(SaveFile save, int id) =>
        _section == DbSections.Switches ? save.Switch(id) ? 1 : 0 : _section == DbSections.Variables ? save.Variable(id) : save.ItemCount(id);

    private Comparison<int>? RecordOrder(string column, string[] names, SaveFile? save, NeedKind? kind, PageOverlay pages) => column switch
    {
        "No." => (a, b) => a.CompareTo(b),
        "Name" => (a, b) => Natural.Compare(names[a], names[b]),
        "In save" when save != null => (a, b) => Value(save, a).CompareTo(Value(save, b)),
        "Conditions" when kind != null => (a, b) => pages.Value(kind.Value, a).CompareTo(pages.Value(kind.Value, b)),
        _ => null,
    };

    private int _newCount;
    private const float WidestPage = 58f, Split = 6f;

    private void DrawList(Database db)
    {
        var style = ImGui.GetStyle();
        var save = work.Save;
        string key = _section.Key;
        string filter = _filters.GetValueOrDefault(key, "");
        bool values = save != null && HasValues(_section);
        var kind = ConditionValue.Kind(_section);
        var pages = work.Pages;
        bool framed = values || kind != null;
        float clear = ClearButtonSize + style.ItemInnerSpacing.X, only = values ? OptionRow.ControlWidth("Only set", null) + style.ItemSpacing.X : 0f;
        ImGui.SetNextItemWidth(-(clear + only));
        if (InputHint("##db_filter", FittingHint("Filter by name or number", "Filter"), ref filter, 128)) _filters[key] = filter;
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        if (ClearButton("×##clear_db_filter", "Clear the filter", ref filter)) _filters[key] = filter;
        if (values)
        {
            ImGui.SameLine();
            ImGui.Checkbox("Only set", ref _onlySet);
            if (HelpHovered()) ImGui.SetTooltip("List only switches that are on, variables that aren't 0, and items held in the open save.");
        }

        string[] names = Names(db);
        var listed = (_section, filter.Trim(), _onlySet && values, ShownVersion(db), values ? work.SaveVersion : 0, kind != null ? pages : null);
        bool fresh = listed != _rowsFor;
        if (fresh)
        {
            _rowsFor = listed;
            _rows.Clear();
            string text = listed.Item2;
            foreach (int id in db.Table(_section).Keys)
            {
                if (id < 1 || id >= names.Length) continue;
                if (text.Length > 0 && !names[id].Contains(text, StringComparison.OrdinalIgnoreCase) && !_names[id].Contains(text, StringComparison.OrdinalIgnoreCase) &&
                    !id.ToString("0000").Contains(text, StringComparison.Ordinal)) continue;
                if (listed.Item3 && Value(save!, id) == 0) continue;
                _rows.Add(id);
            }
        }
        int picked = _picked.GetValueOrDefault(key);
        if (!db.Table(_section).ContainsKey(picked) && _rows.Count > 0) _picked[key] = picked = _rows[0];
        int step = ImGui.IsKeyPressed(ImGuiKey.F5) ? 1 : ImGui.IsKeyPressed(ImGuiKey.F4) ? -1 : 0;
        if (step != 0 && _rows.Count > 0 && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup))
        {
            int at = _rows.IndexOf(picked);
            int to = at < 0 ? (step > 0 ? 0 : _rows.Count - 1) : Math.Clamp(at + step, 0, _rows.Count - 1);
            if (to != at)
            {
                _picked[key] = picked = _rows[to];
                (_focusPicked, _anchor) = (true, picked);
                _chosen.Clear();
            }
        }

        if (_chosenIn != _section || !_chosen.All(db.Table(_section).ContainsKey))
        {
            _chosen.Clear();
            (_chosenIn, _anchor) = (_section, picked);
        }
        if (fresh) _chosen.IntersectWith(_rows);
        picked = Chosen(picked);
        var io = ImGui.GetIO();
        bool free = !io.WantTextInput && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup);
        bool keys = ImGui.IsWindowFocused(ImGuiFocusedFlags.ChildWindows) && ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows) && free;
        float footer = ImGui.GetFrameHeightWithSpacing() * 2f;
        int columns = 2 + (values ? 1 : 0) + (kind != null ? 1 : 0);
        if (ImGui.BeginTable(NumberedTable("##db_table", names.Length - 1), columns, Grid | ImGuiTableFlags.ScrollY, new Vector2(0f, -footer)))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            NumberColumn("No.", names.Length - 1);
            ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch);
            if (values) ControlColumn("In save", SaveWidth);
            if (kind != null) ControlColumn("Conditions", ConditionWidth(kind.Value));
            HeadersRow("database", _rows, fresh, column => RecordOrder(column, names, save, kind, pages));
            if (_scrollToPicked)
            {
                int at = _rows.IndexOf(picked);
                float row = (framed ? ImGui.GetFrameHeight() : ImGui.GetTextLineHeight()) + style.CellPadding.Y * 2f;
                if (at >= 0) ImGui.SetScrollY(MathF.Max(0f, at * row - ImGui.GetWindowHeight() * 0.3f));
                _scrollToPicked = false;
            }
            var clipper = ImGui.ImGuiListClipper();
            clipper.Begin(_rows.Count);
            if (_focusPicked && _rows.IndexOf(picked) is >= 0 and int target) clipper.IncludeItemByIndex(target);
            while (clipper.Step())
                for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
                {
                    int id = _rows[i];
                    ImGui.PushID(id);
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    if (RowSelectable(Id(id.ToString("0000"), ""), _chosen.Count > 0 ? _chosen.Contains(id) : id == picked, framed: framed, overlap: true)) picked = ClickRecord(id);
                    if (_focusPicked && id == picked)
                    {
                        _focusPicked = false;
                        ImGuiP.FocusItem();
                    }
                    if (ImGui.IsItemHovered() && ImGui.IsMouseReleased(ImGuiMouseButton.Right))
                    {
                        if (!_chosen.Contains(id)) _chosen.Clear();
                        (_picked[key], picked, _openRecordMenu) = (id, id, true);
                    }
                    ImGui.TableNextColumn();
                    if (framed) ImGui.AlignTextToFramePadding();
                    TextFitted(names[id]);
                    if (values)
                    {
                        ImGui.TableNextColumn();
                        DrawValue(save!, id);
                    }
                    if (kind != null)
                    {
                        ImGui.TableNextColumn();
                        ConditionValue.Draw(work, kind.Value, id);
                    }
                    ImGui.PopID();
                }
            clipper.End();
            clipper.Destroy();
            if (free && ImGui.IsWindowFocused()) keys = true;
            EndGrid();
        }

        DrawRecordTools(db, picked, keys);

        int count = db.Count(_section);
        ImGui.BeginDisabled(work.ReadOnly);
        bool resizing = ImGui.Button("Maximum number...", new Vector2(Fill, 0f));
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled) && work.ReadOnly) WrappedTooltip("The game is open read-only.");
        if (resizing)
        {
            _newCount = count;
            ImGui.OpenPopup("Maximum number");
        }
        if (!BeginDialog("Maximum number")) return;
        CountBox(_section.Label, "##count", ref _newCount);
        _newCount = Math.Clamp(_newCount, 1, Math.Max(count, DbSections.Most(_section)));
        if (_newCount < count)
            ColoredText(Yellow, count == _newCount + 1 ? $"Record {count} is deleted." : $"Records {_newCount + 1} to {count} are deleted.");
        ImGui.Spacing();
        ImGui.BeginDisabled(_newCount == count || work.ReadOnly);
        if (Theme.PrimaryButton("OK", DialogButton) || _newCount != count && !work.ReadOnly && EnterInBox())
        {
            db.Resize(_section, _newCount);
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        CancelButton();
        ImGui.EndPopup();
    }

    private static void CountBox(string label, string id, ref int value)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(MathF.Max(NumberWidth, DialogButton.X * 2f - TextWidth(label)));
        if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
        ImGui.InputInt(id, ref value, 0, 0);
    }

    private enum RecordTool { None, Copy, Paste, Clear }

    private int ClickRecord(int id)
    {
        var io = ImGui.GetIO();
        int was = _picked.GetValueOrDefault(_section.Key);
        if (io.KeyShift && _rows.IndexOf(_anchor) is >= 0 and var from && _rows.IndexOf(id) is >= 0 and var to)
        {
            _chosen.Clear();
            for (int row = Math.Min(from, to); row <= Math.Max(from, to); row++) _chosen.Add(_rows[row]);
        }
        else if (io.KeyCtrl)
        {
            if (_chosen.Count == 0 && _rows.Contains(was)) _chosen.Add(was);
            if (!_chosen.Remove(id)) _chosen.Add(id);
            _anchor = id;
        }
        else
        {
            _chosen.Clear();
            _anchor = id;
        }
        return Chosen(id);
    }

    private int Chosen(int picked)
    {
        if (_chosen.Count == 1)
        {
            picked = _chosen.First();
            _chosen.Clear();
        }
        else if (_chosen.Count > 1 && !_chosen.Contains(picked)) picked = _rows.FirstOrDefault(_chosen.Contains, _chosen.Min());
        return _picked[_section.Key] = picked;
    }

    private IEnumerable<int> Selected(int picked) => _chosen.Count > 0 ? _chosen.Order() : [picked];

    private RecordClip? Pasteable() => Clips.Held(RecordClip.Kind, RecordClip.Of) is { } clip && clip.Section == _section ? clip : null;

    private void DrawRecordTools(Database db, int picked, bool keys)
    {
        var io = ImGui.GetIO();
        var table = db.Table(_section);
        var source = Pasteable();
        bool any = table.ContainsKey(picked), held = source != null;
        var tool = RecordTool.None;
        if (keys && any)
        {
            if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.A, false)) _chosen.UnionWith(_rows);
            else if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.C, false)) tool = RecordTool.Copy;
            else if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.V, false)) tool = RecordTool.Paste;
            else if (ImGui.IsKeyPressed(ImGuiKey.Delete, false)) tool = RecordTool.Clear;
        }

        float inner = ImGui.GetStyle().ItemInnerSpacing.X, third = MathF.Floor((ImGui.GetContentRegionAvail().X - inner * 2f) / 3f);
        ImGui.BeginDisabled(!any);
        if (Glyphs.Button("Copy", Glyph.Copy, width: third)) tool = RecordTool.Copy;
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("Copies the selected records. Ctrl+click or Shift+click records to select several, or press Ctrl+A for all. Ctrl+C");
        ImGui.EndDisabled();
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(!any || !held || work.ReadOnly);
        if (Glyphs.Button("Paste", Glyph.Paste, width: third)) tool = RecordTool.Paste;
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip("Replaces the selected record, or the first of the selected ones, with the copied one. Several copied records replace the ones that follow too, " +
                           "adding records at the end if needed. Records copied in another copy of the program paste here too. Ctrl+V");
        ImGui.EndDisabled();
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(!any || work.ReadOnly);
        if (Glyphs.Button("Clear", Glyph.Clear, width: Fill)) tool = RecordTool.Clear;
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("Resets every field of the selected records to a new record's defaults. Del");
        ImGui.EndDisabled();

        if (_openRecordMenu)
        {
            _openRecordMenu = false;
            ImGui.OpenPopup("##record_menu");
        }
        if (ImGui.BeginPopup("##record_menu"))
        {
            if (ImGui.MenuItem("Copy", "Ctrl+C", false, any)) tool = RecordTool.Copy;
            if (ImGui.MenuItem("Paste", "Ctrl+V", false, any && held && !work.ReadOnly)) tool = RecordTool.Paste;
            if (ImGui.MenuItem("Clear", "Del", false, any && !work.ReadOnly)) tool = RecordTool.Clear;
            ImGui.EndPopup();
        }

        if (tool == RecordTool.Copy) CopyRecords(db, picked);
        else if (tool == RecordTool.Paste && !work.ReadOnly && source != null && work.Game is { } game) PasteRecords(game, db, Selected(picked).First(), source);
        else if (tool == RecordTool.Clear && any && !work.ReadOnly)
        {
            foreach (int id in Selected(picked)) table[id] = [];
            db.Touch(_section);
        }
    }

    private static ChunkList Copy(ChunkList record)
    {
        var copy = new ChunkList();
        foreach (var field in record) copy.Add(new Chunk(field.Id, field.Data.ToArray()));
        return copy;
    }

    private void CopyRecords(Database db, int picked)
    {
        var table = db.Table(_section);
        var records = new List<ChunkList>();
        foreach (int id in Selected(picked))
            if (table.TryGetValue(id, out var record)) records.Add(record);
        if (records.Count > 0) Clips.Put(new RecordClip(_section, db.Encoding.CodePage, db.Is2003, records).ToClip());
    }

    private void PasteRecords(Game game, Database db, int first, RecordClip clip)
    {
        var (lost, lacks) = (new List<string>(), new List<string>());
        if (clip.For(game, lost, lacks) is not { } records)
        {
            work.LogUnpasted("records");
            return;
        }
        var table = db.Table(_section);
        int last = Math.Min(first + records.Count, DbSections.Most(_section) + 1);
        for (int id = first; id < last; id++) table[id] = records[id - first];
        db.Touch(_section);
        _chosen.Clear();
        if (last - first > 1) _chosen.UnionWith(Enumerable.Range(first, last - first));
        (_picked[_section.Key], _anchor) = (first, first);
        work.LogPasted(records.Count == 1 ? "record" : "records", lost, lacks);
    }

    private void DrawValue(SaveFile save, int id)
    {
        ImGui.BeginDisabled(work.ReadOnly);
        bool changed;
        if (_section == DbSections.Switches)
        {
            bool on = save.Switch(id);
            if (changed = ImGui.Checkbox("##on", ref on)) save.SetSwitch(id, on);
        }
        else if (_section == DbSections.Variables)
        {
            int value = save.Variable(id);
            ImGui.SetNextItemWidth(Fill);
            if (changed = NumberInput("##value", ref value, work.Game?.Runtime.Note(Measure.Variable, value))) save.SetVariable(id, value);
        }
        else
        {
            int count = save.ItemCount(id);
            ImGui.SetNextItemWidth(Fill);
            if (changed = NumberInput("##count", ref count, work.Game?.Runtime.Note(Measure.Items, count))) save.SetItem(id, count);
        }
        ImGui.EndDisabled();
        if (changed) work.SaveChanged();
    }

    private void DrawDetail(Game game, Database db)
    {
        int id = _picked.GetValueOrDefault(_section.Key);
        if (!db.Table(_section).TryGetValue(id, out var record))
        {
            ColoredText(Gray, "No records.");
            return;
        }
        var def = LcfSchema.Struct(_section.Struct);
        long path = HashCode.Combine(_section.Chunk, id);
        ImGui.PushID(id);
        bool changed = false;
        if (_section == DbSections.CommonEvents)
        {
            if (ImGui.BeginTabBar("##ce_tabs"))
            {
                if (ImGui.BeginTabItem("Common event"))
                {
                    ImGui.BeginChild("##fields", Vector2.Zero, ImGuiChildFlags.None, ImGuiWindowFlags.HorizontalScrollbar);
                    _form.Touched = false;
                    _page = _section.Key;
                    DrawCommonEvent(record, path);
                    changed |= _form.Touched;
                    ImGui.EndChild();
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem("Called from"))
                {
                    DrawUses(game, id);
                    ImGui.EndTabItem();
                }
                ImGui.EndTabBar();
            }
        }
        else
        {
            ImGui.BeginChild("##fields", Vector2.Zero, ImGuiChildFlags.None, ImGuiWindowFlags.HorizontalScrollbar);
            _form.Touched = false;
            _page = _section.Key;
            if (_section == DbSections.Actors) DrawActor(game, db, record);
            else if (_section == DbSections.Skills) DrawSkill(game, db, record);
            else if (_section == DbSections.Switches || _section == DbSections.Variables || _section == DbSections.StringVariables) DrawNamed(game, def, record);
            else if (_section == DbSections.Items) DrawItem(game, db, record);
            else if (_section == DbSections.Enemies) DrawEnemy(game, db, record, path);
            else if (_section == DbSections.Troops) DrawTroop(game, db, record, path);
            else if (_section == DbSections.Elements) DrawElement(game, record);
            else if (_section == DbSections.States) DrawState(game, db, record);
            else if (_section == DbSections.Animations) DrawAnimation(game, db, record);
            else if (_section == DbSections.Terrain) DrawTerrain(game, record);
            else if (_section == DbSections.Tilesets) DrawTileset(game, record);
            else if (_section == DbSections.Classes) DrawClass(game, db, record);
            else if (_section == DbSections.BattlerAnimations) DrawBattler(game, db, record, path);
            changed |= _form.Touched;
            _graphics.Draw(game, work);
            ImGui.EndChild();
        }
        ImGui.PopID();
        if (changed) db.Touch(_section);
    }

    private string UseText(Use use)
    {
        if (use.Kind == UseKind.PageCondition) return "page condition";
        if (use.Kind == UseKind.Pointer) return "points at another";
        if (_section == DbSections.Switches)
            return use.Kind == UseKind.Write ? use.Op switch { 0 => "turns ON", 1 => "turns OFF", _ => "toggles" } : use.Op == 0 ? "if ON" : "if OFF";
        if (_section == DbSections.Variables)
            return use.Kind == UseKind.Write
                ? (use.Op < 6 ? Writes[use.Op] : "writes") + (use.Value == int.MinValue ? " ..." : " " + use.Value)
                : use.Value == int.MinValue ? "reads" : "if " + (use.Op < 6 ? Compares[use.Op] : "?") + " " + use.Value;
        if (_section == DbSections.StringVariables) return use.Kind == UseKind.Write ? "writes" : "reads";
        if (_section == DbSections.Items) return use.Kind == UseKind.Write ? (use.Op == 0 ? "adds" : "removes") : "checks";
        if (_section == DbSections.Skills) return use.Kind == UseKind.Write ? (use.Op == 0 ? "learns" : "forgets") : "checks";
        if (_section == DbSections.Actors) return use.Kind == UseKind.Write ? use.Op switch { 1 => "joins the party", 2 => "leaves the party", _ => "changes" } : "checks";
        if (_section == DbSections.States) return use.Kind == UseKind.Write ? (use.Op == 0 ? "adds" : "removes") : "checks";
        return "calls";
    }

    private static readonly string[] Writes = ["=", "+=", "-=", "*=", "/=", "%="], Compares = ["==", ">=", "<=", ">", "<", "!="];

    private readonly List<(DbSection Section, int Id, string Where, string What)> _references = [];
    private (DbSection? Section, int Id, int Version) _referencesFor;

    private void References(Database db, int id)
    {
        if (_referencesFor == (_section, id, ShownVersion(db))) return;
        _referencesFor = (_section, id, ShownVersion(db));
        _references.Clear();
        void Add(DbSection section, string kind, int record, string what) =>
            _references.Add((section, record, $"{kind} {work.Label(record, db.Name(section, record))}", what));
        if (_section == DbSections.Switches) SwitchReferences(db, id, Add);
        bool element = _section == DbSections.Elements;
        if (!element && _section != DbSections.States) return;
        var skill = LcfSchema.Struct("Skill").Field(element ? "attribute_effects" : "state_effects")!;
        foreach (var (record, c) in db.Table(DbSections.Skills))
            if (c.Get(skill.Id) is { } set && id - 1 < set.Length && set.Span[id - 1] != 0) Add(DbSections.Skills, "Skill", record, element ? "attack element" : "inflicts");
        var itemDef = LcfSchema.Struct("Item");
        var item = itemDef.Field(element ? "attribute_set" : "state_set")!;
        var type = itemDef.Field("type")!;
        foreach (var (record, c) in db.Table(DbSections.Items))
            if (c.Get(item.Id) is { } set && id - 1 < set.Length && set.Span[id - 1] != 0)
                Add(DbSections.Items, "Item", record, LcfValue.Int(c, type, db.Is2003) switch
                {
                    1 => element ? "attack element" : "inflicts",
                    >= 2 and <= 5 => "resists",
                    6 when !element => "removes",
                    _ => element ? "element" : "state",
                });
        foreach (var (section, kind) in new[] { (DbSections.Actors, "Actor"), (DbSections.Enemies, "Enemy") })
        {
            var ranks = LcfSchema.Struct(section.Struct).Field(element ? "attribute_ranks" : "state_ranks")!;
            foreach (var (record, c) in db.Table(section))
            {
                int[] held = LcfValue.Numbers(c, ranks);
                if (id - 1 < held.Length && held[id - 1] != 2) Add(section, kind, record, "rate " + "ABCDE"[Math.Clamp(held[id - 1], 0, 4)]);
            }
        }
    }

    private static void SwitchReferences(Database db, int id, Action<DbSection, string, int, string> add)
    {
        foreach (var (section, kind, type) in new[] { (DbSections.Items, "Item", 10), (DbSections.Skills, "Skill", 3) })
        {
            var fields = LcfSchema.Struct(section.Struct);
            foreach (var (record, c) in db.Table(section))
                if (LcfValue.Int(c, fields.Field("type")!, db.Is2003) == type && LcfValue.Int(c, fields.Field("switch_id")!, db.Is2003) == id)
                    add(section, kind, record, "turns ON");
        }
        var actions = LcfSchema.Struct("Enemy").Field("actions")!;
        var action = LcfSchema.Struct("EnemyAction");
        foreach (var (record, c) in db.Table(DbSections.Enemies))
        {
            bool checks = false, on = false, off = false;
            foreach (var (_, held) in LcfIO.ReadItems(c.Get(actions.Id)))
            {
                int Read(string key) => LcfValue.Int(held, action.Field(key)!, db.Is2003);
                checks |= Read("condition_type") == 1 && Read("switch_id") == id;
                on |= Read("switch_on") != 0 && Read("switch_on_id") == id;
                off |= Read("switch_off") != 0 && Read("switch_off_id") == id;
            }
            if (checks) add(DbSections.Enemies, "Enemy", record, "if ON");
            if (on) add(DbSections.Enemies, "Enemy", record, "turns ON");
            if (off) add(DbSections.Enemies, "Enemy", record, "turns OFF");
        }
    }

    private void DrawUses(Game game, int id)
    {
        References(game.Database, id);
        var index = work.Index;
        bool events = _section != DbSections.Elements;
        if (events && index == null && _references.Count == 0)
        {
            ColoredText(Gray, work.IndexBuilding ? "Reading the game's maps; uses show when it's done." : "Uses are not known.");
            return;
        }
        if (_usesFor != (_section, id, work.GameVersion, index != null))
        {
            _usesFor = (_section, id, work.GameVersion, index != null);
            _uses.Clear();
            if (events && index != null)
                _uses.AddRange(_section == DbSections.Switches ? index.SwitchUses(id)
                    : _section == DbSections.Variables ? index.VariableUses(id)
                    : _section == DbSections.StringVariables ? index.StringUses(id)
                    : _section == DbSections.Items ? index.Items.GetValueOrDefault(id) ?? []
                    : _section == DbSections.Actors ? index.Actors.GetValueOrDefault(id) ?? []
                    : _section == DbSections.Skills ? index.Skills.GetValueOrDefault(id) ?? []
                    : _section == DbSections.States ? index.States.GetValueOrDefault(id) ?? []
                    : index.CommonEventCalls.GetValueOrDefault(id) ?? []);
        }
        int count = _references.Count + _uses.Count;
        if (count == 0)
        {
            ColoredText(Gray, "Nothing in the game uses it.");
            return;
        }
        var style = ImGui.GetStyle();
        ImGui.SetNextItemWidth(-(ClearButtonSize + style.ItemInnerSpacing.X));
        InputHint("##uses_filter", FittingHint("Filter by name or number", "Filter"), ref _usesFilter, 128);
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        ClearButton("×##clear_uses_filter", "Clear the filter", ref _usesFilter);
        var shown = ShownUses(out bool fresh);
        if (shown.Count == 0)
        {
            ColoredText(Gray, "No row matches.");
            return;
        }
        if (!ImGui.BeginTable("##uses", 2, Grid | ImGuiTableFlags.ScrollY)) return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Where", ImGuiTableColumnFlags.WidthFixed, MathF.Min(Em(26f), ImGui.GetContentRegionAvail().X - Em(9f)));
        ImGui.TableSetupColumn("What", ImGuiTableColumnFlags.WidthStretch);
        HeadersRow("used_in", shown, fresh, UseOrder);
        (DbSection Section, int Id)? open = null;
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(shown.Count);
        while (clipper.Step())
            for (int row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
            {
                int i = shown[row];
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.PushID(i);
                if (i < _references.Count)
                {
                    var reference = _references[i];
                    RowSelectable("##where");
                    if ((ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) || EnterOnItem()) open = (reference.Section, reference.Id);
                    ImGui.SameLine(0, 0);
                    TextFitted(reference.Where);
                    ImGui.PopID();
                    ImGui.TableNextColumn();
                    TextFitted(reference.What.StartsWith("turns", StringComparison.Ordinal) ? CommandListView.Color(CommandKind.Data) : Gray, reference.What);
                    continue;
                }
                var use = _uses[i - _references.Count];
                RowSelectable("##where");
                if ((ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) || EnterOnItem()) work.Open(use.At);
                ImGui.SameLine(0, 0);
                TextFitted(work.Place(use.At));
                ImGui.PopID();
                ImGui.TableNextColumn();
                TextFitted(use.Kind == UseKind.Write ? CommandListView.Color(CommandKind.Data) : Gray, UseText(use));
            }
        clipper.End();
        clipper.Destroy();
        EndGrid();
        if (open is { } to) Ask(to.Section, to.Id);
    }

    private List<int> ShownUses(out bool fresh)
    {
        string filter = _usesFilter.Trim();
        int count = _references.Count + _uses.Count;
        var key = (_usesFor.Section, _usesFor.Id, _usesFor.Game, _usesFor.Indexed, count, filter, work.TranslationVersion);
        fresh = key != _usesShownFor;
        if (!fresh) return _usesShown;
        _usesShownFor = key;
        _usesShown.Clear();
        for (int row = 0; row < count; row++)
            if (filter.Length == 0 || RowMatches(row, filter)) _usesShown.Add(row);
        return _usesShown;
    }

    private bool RowMatches(int row, string filter) =>
        UseWhere(row).Contains(filter, StringComparison.OrdinalIgnoreCase) || UseWhat(row).Contains(filter, StringComparison.OrdinalIgnoreCase);

    private string UseWhere(int row) => row < _references.Count ? _references[row].Where : work.Place(_uses[row - _references.Count].At);

    private string UseWhat(int row) => row < _references.Count ? _references[row].What : UseText(_uses[row - _references.Count]);

    private Comparison<int>? UseOrder(string column) => column switch
    {
        "Where" => ByText(_references.Count + _uses.Count, UseWhere),
        "What" => ByText(_references.Count + _uses.Count, UseWhat),
        _ => null,
    };
}
