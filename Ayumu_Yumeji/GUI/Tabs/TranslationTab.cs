using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class TranslationTab(Workspace work) : ITab
{
    public string Title => "Translation";

    private enum FileKind { Map, Common, Battle, Tree, Database, Other }

    private static readonly string[] ShowNames = ["All", "Untranslated and changed", "Untranslated", "Changed"];
    private static readonly string[] ShowKeys = ["all", "todo", "untranslated", "changed"];

    private readonly HashSet<PoFile> _edited = [];

    public int Unsaved
    {
        get
        {
            _edited.RemoveWhere(po => !po.Dirty);
            return _edited.Count;
        }
    }

    public IEnumerable<string> UnsavedFiles
    {
        get
        {
            string root = work.Game?.Folder ?? "";
            return _edited.Where(po => po.Dirty).Select(po => root.Length > 0 ? Path.GetRelativePath(root, po.Path) : po.Path).Order(StringComparer.OrdinalIgnoreCase);
        }
    }

    public void SaveAll()
    {
        foreach (var po in _edited.Where(po => po.Dirty).ToList()) Save(po);
    }

    public void Discard()
    {
        if (_language is not { } language) return;
        foreach (var po in _edited) language.Reread(Path.GetFileName(po.Path));
        _edited.Clear();
        _po = _file.Length > 0 ? language.File_(_file) : null;
        _editFor = -1;
        _filesListed = false;
        _version++;
        work.TranslationChanged();
    }

    private List<string> _folders = [];
    private int _gameVersion = -1;
    private Translation? _language;
    private sealed class FileRow
    {
        public string Name = "", Label = "", DoneText = "", Percent = "";
        public int Entries, Done, Spare, Changed, Found;
        public bool Stale;
        public Vector4 Color;

        public int Unfinished => Entries - Done;

        public float Share => Entries == 0 ? 1f : (float)Done / Entries;

        public void Count(PoFile po)
        {
            (Entries, Done, Changed) = (po.Wanted, po.Done, po.Entries.Count(e => e.Fuzzy));
            Spare = po.Entries.Count - Entries;
            float share = Share;
            DoneText = $"{Done}/{Entries}";
            Percent = Entries == 0 ? "-" : $"{share * 100f:0}";
            Color = Entries == 0 ? Gray : share >= 1f ? Green : share > 0f ? Yellow : Gray;
        }
    }

    private readonly List<FileRow> _files = [];
    private readonly List<FileRow> _listed = [];
    private bool _filesListed, _listedUnfinished, _reveal, _revealFile;
    private (string Query, int Version) _foundFor = ("\0", -1);
    private int _listedVersion = -1;
    private string _totals = "";
    private string _file = "";
    private PoFile? _po;
    private (Translation? Language, int Rereads) _rereadsOf;
    private string _search = "";
    private readonly List<int> _rows = [];
    private (string File, string Search, string Show, int Version) _rowsFor = ("\0", "", "", -1);
    private int _entry = -1;
    private bool _filesTyped, _entriesTyped;
    private const string EntrySort = "translation_entries";
    private string _edit = "", _kept = "";
    private bool _focusText;
    private int _editFor = -1;
    private int _version;
    private float _listWidth, _editorHeight;
    private (PoFile? File, bool Dirty, int Done) _stateFor;
    private (int Entry, string Text) _linesFor = (-1, "");
    private bool _faced, _linesWarn;
    private string _state = "", _lines = "";

    public void Draw()
    {
        var game = work.Game;
        if (game == null)
        {
            ColoredText(Gray, "Open a game on the Game tab first.");
            return;
        }
        TakeReading();
        if (_gameVersion != work.GameVersion)
        {
            _gameVersion = work.GameVersion;
            var folders = Translation.Folders(game);
            if (!folders.SequenceEqual(_folders) || _language == null || !folders.Contains(_language.Folder))
            {
                _folders = folders;
                Choose(work.Translation ?? (folders.Count > 0 ? Translation.Of(game, folders[0]) : null));
            }
        }
        if (_folders.Count == 0)
        {
            ImGui.BeginDisabled(work.ReadOnly || _reading.Running);
            if (Theme.PrimaryButton("New translation...")) AskNew();
            ImGui.EndDisabled();
            DrawDialogs(game);
            return;
        }
        DrawTop(game);
        DrawDialogs(game);
        if (_language is not { } language) return;
        if (work.Looking && !ReferenceEquals(language, work.Translation)) work.FollowTranslation(language);
        if (_rereadsOf != (language, language.Rereads))
        {
            _rereadsOf = (language, language.Rereads);
            if (_file.Length > 0 && !ReferenceEquals(_po, language.File_(_file))) (_po, _editFor) = (language.File_(_file), -1);
            _filesListed = false;
            _version++;
        }
        ListFiles(language);
        Find();

        float avail = ImGui.GetContentRegionAvail().X;
        if (_listWidth <= 0f) _listWidth = MathF.Max(Em(19f), avail * 0.32f);
        _listWidth = Math.Clamp(_listWidth, Em(12f), MathF.Max(Em(12f), avail - Em(19f)));
        ImGui.BeginChild("##tr_files", new Vector2(_listWidth, 0));
        DrawFiles(game);
        ImGui.EndChild();
        ImGui.SameLine();
        _listWidth += Splitter("##tr_split", new Vector2(6f, ImGui.GetContentRegionAvail().Y), sideBySide: true, wholeLine: true);
        ImGui.SameLine();
        ImGui.BeginChild("##tr_entries", new Vector2(0, 0), ImGuiChildFlags.None, ImGuiWindowFlags.NoScrollbar);
        DrawEntries();
        ImGui.EndChild();
    }

    private void Choose(Translation? language)
    {
        _language = language;
        _edited.Clear();
        _filesListed = false;
        _file = "";
        _po = null;
        _entry = -1;
        _editFor = -1;
        _version++;
    }

    private void DrawTop(Game game)
    {
        var style = ImGui.GetStyle();
        var row = new OptionRow();
        float comboWidth = ImGui.GetFontSize() * 14f;
        row.Place(TextWidth("Language") + style.ItemSpacing.X + comboWidth);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Language");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(comboWidth);
        string shown = _language == null ? "" : Label(_language);
        if (ImGui.BeginCombo("##language", shown))
        {
            foreach (string folder in _folders)
            {
                bool current = folder == _language?.Folder;
                if (ImGui.Selectable(Path.GetFileName(folder), current) && !current)
                {
                    string to = folder;
                    work.Guard(() =>
                    {
                        bool mounted = work.Translation?.Folder == _language?.Folder && work.Translation != null;
                        Choose(Translation.Of(game, to));
                        if (mounted) work.Mount(_language);
                    }, Title);
                }
            }
            ImGui.EndCombo();
        }
        bool shownElsewhere = work.Translation != null && work.Translation.Folder == _language?.Folder, mount = shownElsewhere;
        row.Checkbox("Show this language in the other tabs", ref mount,
                     "Shows names, messages and choices in this language on every tab, wherever a translation exists. Text boxes keep the game's own text.");
        if (mount != shownElsewhere) work.Mount(mount ? _language : null);

        float clear = ClearButtonSize + style.ItemInnerSpacing.X, field = Em(16f);
        row.Place(field + clear);
        ImGui.SetNextItemWidth(field);
        InputHint("##tr_search", FittingHint("Search original, translation and context", "Search"), ref _search, 128);
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        ClearButton("×##clear_tr_search", "Clear the search", ref _search);

        bool busy = _reading.Running;
        float inner = style.ItemInnerSpacing.X;
        row.Place(Glyphs.Width("New translation...", Glyph.Add) + Glyphs.Width("Details...", Glyph.Pencil) + Glyphs.Width("Update", Glyph.Refresh) + inner * 2f);
        ImGui.BeginDisabled(work.ReadOnly || busy);
        if (Glyphs.Button("New translation...", Glyph.Add)) AskNew();
        ImGui.EndDisabled();
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(work.ReadOnly || _language == null);
        if (Glyphs.Button("Details...", Glyph.Pencil)) AskDetails();
        ImGui.EndDisabled();
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(work.ReadOnly || busy || _language == null);
        bool update = Glyphs.Button("Update", Glyph.Refresh);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip(work.ReadOnly ? "The game is open read-only." : "Adds the game's new text to every file, keeps the translations that still fit, flags the ones whose original changed, and moves the ones the game no longer has to .stale.po files.");
        if (update) work.Guard(Update, Title);

        string progress = _reading.Progress is var (done, total) ? $"Reading maps {done} of {total}" : _filesListed ? _totals : "";
        if (progress.Length == 0) return;
        row.Place(TextWidth(progress));
        ImGui.AlignTextToFramePadding();
        ColoredText(Gray, progress);
    }

    private static string Label(Translation language) =>
        language.Name == language.Code ? language.Code : $"{language.Code} ({language.Name})";

    private void ListFiles(Translation language)
    {
        if (_filesListed) return;
        _filesListed = true;
        _files.Clear();
        _listedVersion = -1;
        _foundFor = ("\0", -1);
        foreach (string name in language.FileNames())
        {
            if (language.File_(name) is not { } po) continue;
            var file = new FileRow { Name = name, Stale = name.EndsWith(".stale.po", StringComparison.OrdinalIgnoreCase) };
            file.Count(po);
            _files.Add(file);
        }
        Total();
    }

    private void Total()
    {
        var counted = _files.Where(f => !f.Stale).ToList();
        int entries = counted.Sum(f => f.Entries), done = counted.Sum(f => f.Done), spare = counted.Sum(f => f.Spare), changed = counted.Sum(f => f.Changed);
        _totals = entries + spare == 0 ? "No entries"
            : $"{done} of {entries} entries translated ({(entries == 0 ? 100.0 : done * 100.0 / entries):0.#}%)" + (changed > 0 ? $", {changed} changed" : "")
              + (spare > 0 ? $", {spare} more need none" : "");
    }

    private void Find()
    {
        string query = _search.Trim();
        if (_foundFor == (query, _version) || _language is not { } language) return;
        _foundFor = (query, _version);
        _listedVersion = -1;
        foreach (var file in _files)
            file.Found = query.Length == 0 || language.File_(file.Name) is not { } po ? 0 : po.Entries.Count(e => Matches(e, query));
    }

    private bool Matches(PoEntry e, string query) =>
        e.Original.Contains(query, StringComparison.OrdinalIgnoreCase) || e.Text.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        Context(e).Contains(query, StringComparison.OrdinalIgnoreCase);

    private void DrawFiles(Game game)
    {
        ImGui.Checkbox("Only unfinished", ref work.Settings.TranslationOnlyUnfinished);
        bool searching = _search.Trim().Length > 0;
        bool fresh = _listedVersion != _version || _listedUnfinished != work.Settings.TranslationOnlyUnfinished;
        if (fresh)
        {
            (_listedVersion, _listedUnfinished) = (_version, work.Settings.TranslationOnlyUnfinished);
            _listed.Clear();
            foreach (var file in _files)
            {
                if (work.Settings.TranslationOnlyUnfinished && file.Unfinished <= 0 && file.Name != _file) continue;
                if (searching && file.Found == 0) continue;
                if (file.Label.Length == 0) file.Label = FileLabel(game, file.Name);
                _listed.Add(file);
            }
        }
        if (!ImGui.BeginTable(Id("##tr_file_table", searching ? "found" : ""), searching ? 4 : 3, Grid | ImGuiTableFlags.ScrollY)) return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("File", ImGuiTableColumnFlags.WidthStretch);
        if (searching) TextColumn("Found", TextWidth(_listed.Count == 0 ? "0" : _listed.Max(f => f.Found).ToString()));
        float done = 0f;
        foreach (var file in _files) done = MathF.Max(done, TextWidth(file.DoneText));
        TextColumn("Done", done);
        TextColumn("%", TextWidth("100"));
        HeadersRow("translation_files", _listed, fresh || _filesTyped, FileOrder);
        _filesTyped = false;
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(_listed.Count);
        int open = _revealFile ? _listed.FindIndex(f => f.Name == _file) : -1;
        if (open >= 0) clipper.IncludeItemByIndex(open);
        while (clipper.Step())
            for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                var file = _listed[i];
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                if (RowSelectable(Id("##file", file.Name), file.Name == _file)) Open(file.Name);
                if (i == open) ImGui.SetScrollHereY(0.5f);
                ImGui.SameLine(0, 0);
                TextFitted(file.Label);
                if (searching)
                {
                    ImGui.TableNextColumn();
                    TextFitted(file.Found.ToString());
                }
                ImGui.TableNextColumn();
                TextFitted(file.DoneText);
                ImGui.TableNextColumn();
                TextFitted(file.Color, file.Percent);
            }
        _revealFile = false;
        clipper.End();
        clipper.Destroy();
        EndGrid();
    }

    private static Comparison<FileRow>? FileOrder(string column) => column switch
    {
        "File" => (a, b) => Natural.Compare(a.Label, b.Label),
        "Found" => (a, b) => a.Found.CompareTo(b.Found),
        "Done" => (a, b) => a.Done.CompareTo(b.Done) is var c and not 0 ? c : a.Entries.CompareTo(b.Entries),
        "%" => (a, b) => a.Share.CompareTo(b.Share),
        _ => null,
    };

    private static string FileLabel(Game game, string name) =>
        KindOf(name) is (FileKind.Map, var id) ? $"{name}  {game.Tree.Name(id)}" : name;

    private static (FileKind Kind, int Id) KindOf(string file)
    {
        if (file.EndsWith(".stale.po", StringComparison.OrdinalIgnoreCase)) return (FileKind.Other, -1);
        if (string.Equals(file, Translation.CommonFile, StringComparison.OrdinalIgnoreCase)) return (FileKind.Common, 0);
        if (string.Equals(file, Translation.BattleFile, StringComparison.OrdinalIgnoreCase)) return (FileKind.Battle, -1);
        if (string.Equals(file, Translation.TreeFile, StringComparison.OrdinalIgnoreCase)) return (FileKind.Tree, -1);
        if (string.Equals(file, Translation.DatabaseFile, StringComparison.OrdinalIgnoreCase)) return (FileKind.Database, -1);
        return file.StartsWith("Map", StringComparison.OrdinalIgnoreCase) && file.Length >= 7 && int.TryParse(file.AsSpan(3, 4), out int id)
            ? (FileKind.Map, id) : (FileKind.Other, -1);
    }

    private void Open(string name)
    {
        if (_po is { Dirty: true }) work.Log.LogWarning($"{Path.GetFileName(_po.Path)} has unsaved changes; they are kept.");
        _file = name;
        _po = _language?.File_(name);
        _entry = -1;
        _editFor = -1;
        _version++;
    }

    private bool Shown(PoEntry e) => work.Settings.TranslationShow switch
    {
        "todo" => !e.Done && e.Wanted,
        "untranslated" => e.Wanted && !e.Translated,
        "changed" => e.Fuzzy,
        _ => true,
    };

    private void DrawEntries()
    {
        if (_po is not { } po)
        {
            ColoredText(Gray, "Pick a file on the left.");
            return;
        }
        var style = ImGui.GetStyle();
        var bar = new OptionRow();
        bar.Place(TextWidth("Show") + style.ItemSpacing.X + ComboWidth(ShowNames));
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Show");
        ImGui.SameLine();
        Pick("##tr_show", ref work.Settings.TranslationShow, ShowNames, ShowKeys, ComboWidth(ShowNames));
        bar.Place(Glyphs.Width("Save file", Glyph.Save));
        ImGui.BeginDisabled(!po.Dirty || work.ReadOnly);
        var io = ImGui.GetIO();
        bool keySave = io.KeyCtrl && !io.WantTextInput && ImGui.IsKeyPressed(ImGuiKey.S, false) && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup);
        if (Glyphs.Button("Save file", Glyph.Save, filled: true) || keySave && po.Dirty) Save(po);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip(work.ReadOnly ? "The game is open read-only." : "Saves this file's changed entries. The original file is kept as .bak.");
        if (_stateFor != (po, po.Dirty, po.Done))
        {
            _stateFor = (po, po.Dirty, po.Done);
            int spare = po.Entries.Count - po.Wanted, changed = po.Entries.Count(e => e.Fuzzy);
            _state = po.Dirty ? "Unsaved changes"
                : $"{po.Done} of {po.Wanted} translated" + (changed > 0 ? $", {changed} changed" : "") + (spare > 0 ? $", {spare} need none" : "");
        }
        bar.Place(TextWidth(_state));
        ImGui.AlignTextToFramePadding();
        ColoredText(po.Dirty ? Yellow : Gray, _state);

        string query = _search.Trim();
        var key = (_file, query, work.Settings.TranslationShow, _version);
        bool fresh = key != _rowsFor;
        if (fresh)
        {
            _rowsFor = key;
            _rows.Clear();
            for (int i = 0; i < po.Entries.Count; i++)
            {
                var e = po.Entries[i];
                if (i != _entry && (!Shown(e) || query.Length > 0 && !Matches(e, query))) continue;
                _rows.Add(i);
            }
        }

        float total = ImGui.GetContentRegionAvail().Y;
        if (_editorHeight <= 0f) _editorHeight = MathF.Max(Em(11f), total * 0.38f);
        _editorHeight = Math.Clamp(_editorHeight, Em(9f), MathF.Max(Em(9f), total - Em(7f)));
        if (ImGui.BeginTable("##tr_entry_table", 3, Grid | ImGuiTableFlags.ScrollY, new Vector2(0, total - _editorHeight - 6f - style.ItemSpacing.Y)))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Where", ImGuiTableColumnFlags.WidthFixed, Em(11f));
            ImGui.TableSetupColumn("Original", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Translation", ImGuiTableColumnFlags.WidthStretch);
            HeadersRow(EntrySort, _rows, fresh || _entriesTyped, column => EntryOrder(po, column));
            _entriesTyped = false;
            var clipper = ImGui.ImGuiListClipper();
            clipper.Begin(_rows.Count);
            int open = _reveal ? _rows.IndexOf(_entry) : -1;
            if (open >= 0) clipper.IncludeItemByIndex(open);
            while (clipper.Step())
                for (int r = clipper.DisplayStart; r < clipper.DisplayEnd; r++)
                {
                    int i = _rows[r];
                    var e = po.Entries[i];
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    ImGui.PushID(i);
                    if (RowSelectable("##entry", i == _entry)) _entry = i;
                    if (r == open) ImGui.SetScrollHereY(0.5f);
                    ImGui.SameLine(0, 0);
                    TextFitted(Where(e, _file));
                    ImGui.PopID();
                    ImGui.TableNextColumn();
                    TextFitted(OneLine(e.Original));
                    ImGui.TableNextColumn();
                    if (e.Translated) TextFitted(e.Fuzzy ? Yellow : Rgb(223, 226, 232), OneLine(e.Text));
                    else TextFitted(PrefixGray, e.Wanted ? "-" : "needs none");
                }
            _reveal = false;
            clipper.End();
            clipper.Destroy();
            EndGrid();
        }
        _editorHeight -= Splitter("##tr_editor_split", new Vector2(ImGui.GetContentRegionAvail().X, 6f), sideBySide: false, wholeLine: false);
        DrawEditor(po);
    }

    private Comparison<int>? EntryOrder(PoFile po, string column) => column switch
    {
        "Where" => ByText(po.Entries.Count, i => Where(po.Entries[i], po.Name)),
        "Original" => (a, b) => Natural.Compare(po.Entries[a].Original, po.Entries[b].Original),
        "Translation" => (a, b) => Natural.Compare(Translated(po.Entries[a]), Translated(po.Entries[b])),
        _ => null,
    };

    private static string Translated(PoEntry e) => e.Translated ? e.Text : "";

    private string Where(PoEntry e, string file)
    {
        var (ev, page, line) = e.Place;
        string more = e.Places.Count > 1 ? $" +{e.Places.Count - 1}" : "";
        if (e.Command == 0) return Context(e) + (ev > 0 ? $" {(KindOf(file).Kind == FileKind.Tree ? TreeMap(ev) : ev)}" : "") + more;
        return KindOf(file).Kind == FileKind.Map ? $"EV{ev:0000} p{page} l{line}{more}" : page > 0 ? $"{ev:0000} p{page} l{line}{more}" : $"{ev:0000} l{line}{more}";
    }

    private static int[] Guides(PoEntry e) => e.Command switch
    {
        Cmd.ShowMessage => TextGuides.Message,
        Cmd.ShowChoice => TextGuides.Choice,
        _ => e.Context is "items.description" or "skills.description" ? TextGuides.Description : [],
    };

    private bool Faced(PoEntry e)
    {
        if (e.Command is not (Cmd.ShowMessage or Cmd.ShowChoice)) return false;
        var game = work.Game!;
        var (kind, mapId) = KindOf(_file);
        Map? map = null;
        if (kind == FileKind.Map)
            try { map = game.LoadMap(mapId); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { return false; }
        foreach (var (id, page, line) in e.Places)
        {
            var commands = kind switch
            {
                FileKind.Map => map!.Events.GetValueOrDefault(id)?.Pages.Find(p => p.Number == page)?.Commands,
                FileKind.Common => game.Database.CommonEvents.GetValueOrDefault(id)?.Commands,
                FileKind.Battle => DatabaseView.TroopPage(game.Database.Record(DbSections.Troops, id), page),
                _ => null,
            };
            if (commands != null && line > 0 && line <= commands.Length && GameText.FaceShown(commands, line - 1)) return true;
        }
        return false;
    }

    private (string Note, bool Warns) LineNote(PoEntry e, int[] guides)
    {
        var boxes = e.Command is Cmd.ShowMessage or Cmd.ShowChoice ? GameText.Boxes(_edit) : [[.. _edit.Split('\n')]];
        for (int b = 0; b < boxes.Count && guides.Length > 0; b++)
        {
            int[] columns = e.Command == Cmd.ShowChoice && b < boxes.Count - 1 ? TextGuides.Message : guides;
            bool face = columns.Length == 2 && _faced;
            int limit = columns[face || columns.Length == 1 ? 0 : 1];
            for (int i = 0; i < boxes[b].Count; i++)
                if (GameText.Width(boxes[b][i]) > limit)
                    return ($"{(boxes.Count > 1 ? $"Box {b + 1}, line" : "Line")} {i + 1} runs past column {limit}{(face ? ", the limit with a face" : "")}.", true);
        }
        if (e.Command == Cmd.ShowMessage && boxes.Count > 1)
        {
            int over = boxes.FindIndex(box => box.Count > GameText.BoxLines);
            return over >= 0 ? ($"Box {over + 1} has {boxes[over].Count} lines; a message box fits four.", true)
                : ($"Message boxes of {string.Join(" + ", boxes.Select(box => box.Count))} lines", false);
        }
        int originalLines = 1 + e.Original.AsSpan().Count('\n'), textLines = _edit.Length == 0 || boxes.Count == 0 ? 0 : boxes[^1].Count;
        return textLines > originalLines && e.Context == null ? ($"{textLines} lines; the original has {originalLines}, and a message box fits four.", true)
            : ($"{originalLines} {(originalLines == 1 ? "line" : "lines")} in the original", false);
    }

    private int TreeMap(int position) => work.Game!.Tree.Maps.Keys.ElementAtOrDefault(position - 1);

    private string Context(PoEntry e)
    {
        if (e.Command != 0) return CommandEdit.Name(e.Command);
        string[] part = e.Context?.Split('.') ?? [];
        if (part.Length == 2 && DbSections.All.FirstOrDefault(s => s.Key == part[0]) is { } section)
            return $"{section.Label}: {LcfSchema.Struct(section.Struct).Field(part[1])?.Label ?? part[1]}";
        return e.Context ?? "Map name";
    }

    private static string OneLine(string text) => text.Contains('\n') ? text.Replace("\n", " / ") : text;

    private readonly record struct Spot(string Label, Action Open);

    private List<Spot> Spots(PoEntry e)
    {
        var spots = new List<Spot>();
        var (kind, map) = KindOf(_file);
        var db = work.Game!.Database;
        string[] part = e.Context?.Split('.') ?? [];
        var section = part.Length == 2 ? DbSections.All.FirstOrDefault(s => s.Key == part[0]) : null;
        foreach (var (id, page, line) in e.Places)
            switch (kind)
            {
                case FileKind.Map:
                    spots.Add(new($"EV{id:0000} page {page}, line {line}", () => work.OpenMap(new MapTarget(map, -1, -1, id, page, line - 1))));
                    break;
                case FileKind.Common:
                    spots.Add(new($"Common event {work.Label(id, db.CommonEventName(id))}, line {line}", () => work.OpenRecord(DbSections.CommonEvents, id)));
                    break;
                case FileKind.Battle:
                    spots.Add(new($"Troop {work.Label(id, db.Name(DbSections.Troops, id))}, page {page}, line {line}", () => work.OpenRecord(DbSections.Troops, id)));
                    break;
                case FileKind.Tree when TreeMap(id) is > 0 and int mapId:
                    spots.Add(new($"Map {work.Label(mapId, work.Game!.Tree.Name(mapId))}", () => work.OpenMap(new MapTarget(mapId, -1, -1))));
                    break;
                case FileKind.Database when section is { IsTable: true }:
                    spots.Add(new($"{section.Label} {work.Label(id, db.Name(section, id))}", () => work.OpenRecord(section, id)));
                    break;
            }
        if (kind == FileKind.Database && section is { IsTable: false }) spots.Add(new(section.Label, () => work.OpenRecord(section, 1)));
        return spots;
    }

    private void DrawEditor(PoFile po)
    {
        ImGui.BeginChild("##tr_editor", new Vector2(0, 0));
        if (_entry < 0 || _entry >= po.Entries.Count)
        {
            ColoredText(Gray, "Pick an entry to translate it.");
            ImGui.EndChild();
            return;
        }
        var e = po.Entries[_entry];
        if (_editFor != _entry)
        {
            _editFor = _entry;
            _edit = e.Text;
            _faced = Faced(e);
            _linesFor = (-1, "");
        }
        var style = ImGui.GetStyle();
        bool previous = e.Fuzzy && e.Previous.Length > 0;
        int columns = previous ? 3 : 2;
        float part = (ImGui.GetContentRegionAvail().X - style.ItemSpacing.X * (columns - 1)) / columns;
        var spots = Spots(e);
        float[] spotWidths = [.. spots.Select(s => ButtonWidth(s.Label))];
        int spotLines = spots.Count == 0 ? 0 : Math.Min(3, OptionRow.Lines(spotWidths, style.ItemSpacing.X));
        float spotHeight = spotLines * ImGui.GetFrameHeight() + Math.Max(0, spotLines - 1) * style.ItemSpacing.Y;
        int rows = OptionRow.Lines([ButtonWidth("Copy original"), ButtonWidth("Next untranslated"), OptionRow.ControlWidth("Changed", null), TextWidth(_lines)], style.ItemSpacing.X);
        float boxes = MathF.Max(60f, ImGui.GetContentRegionAvail().Y - ImGui.GetTextLineHeightWithSpacing() * 2f - (spotLines == 0 ? 0f : spotHeight + style.ItemSpacing.Y) - rows * ImGui.GetFrameHeightWithSpacing());

        TextFitted(Gray, Context(e));
        if (spotLines > 0)
        {
            ImGui.BeginChild("##tr_spots", new Vector2(0, spotHeight));
            var row = new OptionRow(style.ItemSpacing.X);
            for (int i = 0; i < spots.Count; i++)
            {
                row.Place(spotWidths[i]);
                ImGui.PushID(i);
                if (ImGui.Button(spots[i].Label)) spots[i].Open();
                ImGui.PopID();
            }
            ImGui.EndChild();
        }
        float left = ImGui.GetCursorPosX();
        string[] heads = previous ? ["Previous original", "Original", "Translation"] : ["Original", "Translation"];
        for (int i = 0; i < heads.Length; i++)
        {
            if (i > 0) ImGui.SameLine(0, 0);
            ImGui.SetCursorPosX(left + (part + style.ItemSpacing.X) * i);
            ColoredText(Gray, heads[i]);
        }
        int[] guides = Guides(e);
        if (previous)
        {
            string old = e.Previous;
            var oldGuides = TextGuides.Begin(old, guides);
            ImGui.InputTextMultiline("##tr_previous", ref old, (nuint)(old.Length * 4 + 16), new Vector2(part, boxes), ImGuiInputTextFlags.ReadOnly);
            oldGuides.End("##tr_previous");
            ImGui.SameLine();
        }
        string original = e.Original;
        var originalGuides = TextGuides.Begin(original, guides);
        ImGui.InputTextMultiline("##tr_original", ref original, (nuint)(original.Length * 4 + 16), new Vector2(part, boxes), ImGuiInputTextFlags.ReadOnly);
        originalGuides.End("##tr_original");
        ImGui.SameLine();
        if (_focusText) ImGui.SetKeyboardFocusHere();
        _focusText = false;
        var textGuides = TextGuides.Begin(_edit, guides);
        bool typed = ImGui.InputTextMultiline("##tr_text", ref _edit, 8192, new Vector2(part, boxes), work.ReadOnly ? ImGuiInputTextFlags.ReadOnly : ImGuiInputTextFlags.None);
        textGuides.End("##tr_text");
        if (typed)
        {
            e.SetText(_edit);
            Edited(po);
        }
        // ImGui puts the old text back on Escape. Keep what was typed instead.
        if (!work.ReadOnly && ImGui.IsItemDeactivated() && ImGui.IsKeyPressed(ImGuiKey.Escape, false) && _edit != _kept)
        {
            _edit = _kept;
            e.SetText(_edit);
            Edited(po);
        }
        else if (ImGui.IsItemActive()) _kept = _edit;
        bool next = ImGui.IsItemDeactivated() && ImGui.GetIO().KeyCtrl && EnterKey();

        var buttons = new OptionRow(style.ItemSpacing.X);
        buttons.Place(ButtonWidth("Copy original"));
        ImGui.BeginDisabled(work.ReadOnly);
        bool copyOriginal = ImGui.Button("Copy original");
        ImGui.EndDisabled();
        if (copyOriginal)
        {
            _edit = e.Original;
            e.SetText(_edit);
            Edited(po);
        }
        if (HelpHovered()) ImGui.SetTooltip("Copies the original text into the translation, useful for lines with only control codes.");
        buttons.Place(ButtonWidth("Next untranslated"));
        next |= ImGui.Button("Next untranslated");
        if (HelpHovered()) WrappedTooltip("Goes to the next untranslated or changed entry in the files listed, and starts typing there. Ctrl+Enter in the translation box does the same.");
        buttons.Place(OptionRow.ControlWidth("Changed", null));
        bool changed = e.Fuzzy;
        ImGui.BeginDisabled(work.ReadOnly);
        if (ImGui.Checkbox("Changed", ref changed))
        {
            e.SetChanged(changed);
            Edited(po);
        }
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("The original changed since this was translated. Untick it once the translation fits. Editing the text unticks it too.");
        if (_linesFor != (_entry, _edit))
        {
            _linesFor = (_entry, _edit);
            (_lines, _linesWarn) = LineNote(e, guides);
        }
        buttons.Place(TextWidth(_lines));
        ImGui.AlignTextToFramePadding();
        TextFitted(_linesWarn ? Yellow : Gray, _lines);
        ImGui.EndChild();
        if (next && Next()) _focusText = true;
    }

    private void Edited(PoFile po)
    {
        (_filesTyped, _entriesTyped) = (true, true);
        _edited.Add(po);
        po.Forget();
        _files.Find(f => f.Name == po.Name)?.Count(po);
        Total();
    }

    private bool Next()
    {
        if (_listed.Count == 0 || _language == null) return false;
        string query = _search.Trim();
        int start = Math.Max(0, _listed.FindIndex(f => f.Name == _file));
        for (int step = 0; step <= _listed.Count; step++)
        {
            var row = _listed[(start + step) % _listed.Count];
            bool current = row.Name == _file;
            if (row.Unfinished <= 0) continue;
            var po = current && _po != null ? _po : _language.File_(row.Name);
            if (po == null) continue;
            var order = Sorted(EntrySort, po.Entries.Count, column => EntryOrder(po, column));
            int at = current ? order.IndexOf(_entry) : -1;
            int from = current && step == 0 ? at + 1 : 0, to = current && step == _listed.Count ? Math.Min(at + 1, order.Count) : order.Count;
            for (int p = from; p < to; p++)
            {
                int i = order[p];
                var e = po.Entries[i];
                if (!e.Wanted || e.Done || query.Length > 0 && !Matches(e, query)) continue;
                if (!current) Open(row.Name);
                (_entry, _reveal, _revealFile) = (i, true, true);
                _version++;
                return true;
            }
        }
        return false;
    }

    private void Save(PoFile po, bool force = false)
    {
        if (work.ReadOnly) return;
        try
        {
            po.Save(force);
            work.Log.Log($"Saved {po.Name}: {po.Done} of {po.Wanted} entries translated.");
            _files.Find(f => f.Name == po.Name)?.Count(po);
            Total();
            _version++;
            work.TranslationChanged();
        }
        catch (FileChangedException ex) when (!force)
        {
            work.AskOverwrite(ex, () =>
            {
                if (_edited.Contains(po)) Save(po, force: true);
            }, backed: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogError($"Could not save {po.Name}: {ex.Message}");
        }
    }
}
