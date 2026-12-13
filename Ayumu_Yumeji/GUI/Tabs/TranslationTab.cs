using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class TranslationTab(Workspace work) : ITab
{
    public string Title => "Translation";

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
        _version++;
        work.TranslationChanged();
    }

    private List<string> _folders = [];
    private int _gameVersion = -1;
    private Translation? _language;
    private sealed class FileRow
    {
        public string Name = "", Label = "", DoneText = "", Percent = "";
        public int Entries, Done, Spare;
        public Vector4 Color;

        public void Count(PoFile po)
        {
            (Entries, Done) = (po.Wanted, po.Done);
            Spare = po.Entries.Count - Entries;
            float share = Entries == 0 ? 1f : (float)Done / Entries;
            DoneText = $"{Done}/{Entries}";
            Percent = Entries == 0 ? "-" : $"{share * 100f:0}";
            Color = Entries == 0 ? Gray : share >= 1f ? Green : share > 0f ? Yellow : Gray;
        }
    }

    private readonly List<FileRow> _files = [];
    private readonly List<FileRow> _listed = [];
    private bool _filesListed, _onlyUnfinished, _onlyUntranslated, _listedUnfinished;
    private int _listedVersion = -1;
    private string _totals = "";
    private string _file = "";
    private PoFile? _po;
    private string _filter = "";
    private readonly List<int> _rows = [];
    private (string File, string Filter, bool Only, int Version) _rowsFor = ("\0", "", false, -1);
    private int _entry = -1;
    private string _edit = "", _kept = "";
    private bool _focusText;
    private int _editFor = -1;
    private int _version;
    private float _listWidth, _editorHeight;
    private string _newCode = "";
    private (PoFile? File, bool Dirty, int Done) _stateFor;
    private (int Entry, int Original, int Text) _linesFor = (-1, 0, 0);
    private string _state = "", _lines = "";

    public void Draw()
    {
        var game = work.Game;
        if (game == null)
        {
            ColoredText(Gray, "Open a game on the Game tab first.");
            return;
        }
        if (_gameVersion != work.GameVersion)
        {
            _gameVersion = work.GameVersion;
            var folders = Translation.Folders(game);
            if (!folders.SequenceEqual(_folders) || _language == null || !folders.Contains(_language.Folder))
            {
                _folders = folders;
                Pick(work.Translation ?? (folders.Count > 0 ? Translation.Of(game, folders[0]) : null));
            }
        }
        if (_folders.Count == 0)
        {
            ColoredText(Gray, "The game folder has no language folder with .po files in it.");
            HelpLine("EasyRPG Player reads translations from language\\<code>\\, one .po file per map, as its translation tool writes them.");
            return;
        }
        DrawTop(game);
        if (_language is not { } language) return;
        ListFiles(language);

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

    private void Pick(Translation? language)
    {
        _language = language;
        _edited.Clear();
        _filesListed = false;
        _file = "";
        _po = null;
        _entry = -1;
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
                        Pick(Translation.Of(game, to));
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

        if (_filesListed)
        {
            row.Place(TextWidth(_totals));
            ImGui.AlignTextToFramePadding();
            ColoredText(Gray, _totals);
        }
        row.Place(ButtonWidth("New language..."));
        ImGui.BeginDisabled(work.ReadOnly);
        if (ImGui.Button("New language...")) ImGui.OpenPopup("##new_language");
        ImGui.EndDisabled();
        if (ImGui.BeginPopup("##new_language"))
        {
            ImGui.TextUnformatted("Folder name, such as de or pt_br");
            ImGui.SetNextItemWidth(Em(10f));
            if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
            Input("##new_code", ref _newCode, 32);
            ImGui.SameLine();
            bool valid = _newCode.Trim().Length > 0 && _newCode.Trim().All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') &&
                         !_folders.Any(f => string.Equals(Path.GetFileName(f), _newCode.Trim(), StringComparison.OrdinalIgnoreCase));
            ImGui.BeginDisabled(!valid || _language == null);
            if (Theme.PrimaryButton("Create") || valid && _language != null && EnterInBox())
            {
                string code = _newCode.Trim();
                work.Guard(() => Create(game, code), Title);
                ImGui.CloseCurrentPopup();
            }
            ImGui.EndDisabled();
            HelpLine($"Copies every entry of {(_language == null ? "the language picked" : Label(_language))} with no translations.");
            ImGui.EndPopup();
        }
    }

    private static string Label(Translation language) =>
        language.Name == language.Code ? language.Code : $"{language.Code} ({language.Name})";

    private void Create(Game game, string code)
    {
        if (work.ReadOnly) return;
        if (_language is not { } from) return;
        string folder = Path.Combine(Path.GetDirectoryName(from.Folder)!, code);
        try
        {
            Directory.CreateDirectory(folder);
            foreach (string name in from.FileNames())
            {
                var po = PoFile.Load(from.PathOf(name));
                File.Copy(po.Path, Path.Combine(folder, name), overwrite: false);
                var copy = PoFile.Load(Path.Combine(folder, name));
                foreach (var entry in copy.Entries) entry.SetText("");
                copy.Save();
                File.Delete(copy.Path + ".bak");
            }
            File.WriteAllText(Path.Combine(folder, "meta.ini"), $"[Language]\nName={code}\nCode={code}\n");
            work.Log.Log($"Created the language folder {folder}.");
            _folders = Translation.Folders(game);
            Pick(Translation.Of(game, folder));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogError($"Could not create {folder}: {ex.Message}");
        }
    }

    private void ListFiles(Translation language)
    {
        if (_filesListed) return;
        _filesListed = true;
        _files.Clear();
        _listedVersion = -1;
        foreach (string name in language.FileNames())
        {
            if (language.File_(name) is not { } po) continue;
            var file = new FileRow { Name = name };
            file.Count(po);
            _files.Add(file);
        }
        Total();
    }

    private void Total()
    {
        int entries = _files.Sum(f => f.Entries), done = _files.Sum(f => f.Done), spare = _files.Sum(f => f.Spare);
        _totals = entries + spare == 0 ? "No entries"
            : $"{done} of {entries} entries translated ({(entries == 0 ? 100.0 : done * 100.0 / entries):0.#}%)" + (spare > 0 ? $", {spare} more need none" : "");
    }

    private void DrawFiles(Game game)
    {
        ImGui.Checkbox("Only unfinished", ref _onlyUnfinished);
        if (_listedVersion != _version || _listedUnfinished != _onlyUnfinished)
        {
            (_listedVersion, _listedUnfinished) = (_version, _onlyUnfinished);
            _listed.Clear();
            foreach (var file in _files)
            {
                if (_onlyUnfinished && file.Done >= file.Entries) continue;
                if (file.Label.Length == 0) file.Label = FileLabel(game, file.Name);
                _listed.Add(file);
            }
        }
        if (!ImGui.BeginTable("##tr_file_table", 3, Grid | ImGuiTableFlags.ScrollY)) return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("File", ImGuiTableColumnFlags.WidthStretch);
        float done = 0f;
        foreach (var file in _files) done = MathF.Max(done, TextWidth(file.DoneText));
        TextColumn("Done", done);
        TextColumn("%", TextWidth("100"));
        ImGui.TableHeadersRow();
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(_listed.Count);
        while (clipper.Step())
            for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                var file = _listed[i];
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                if (RowSelectable(Id("##file", file.Name), file.Name == _file)) Open(file.Name);
                ImGui.SameLine(0, 0);
                TextFitted(file.Label);
                ImGui.TableNextColumn();
                TextFitted(file.DoneText);
                ImGui.TableNextColumn();
                TextFitted(file.Color, file.Percent);
            }
        clipper.End();
        clipper.Destroy();
        EndGrid();
    }

    private static string FileLabel(Game game, string name) =>
        name.StartsWith("Map", StringComparison.OrdinalIgnoreCase) && int.TryParse(name.AsSpan(3, Math.Min(4, name.Length - 3)), out int id)
            ? $"{name}  {game.Tree.Name(id)}" : name;

    private void Open(string name)
    {
        if (_po is { Dirty: true }) work.Log.LogWarning($"{Path.GetFileName(_po.Path)} has unsaved changes; they are kept.");
        _file = name;
        _po = _language?.File_(name);
        _entry = -1;
        _editFor = -1;
        _version++;
    }

    private static int MapOf(string file) =>
        file.StartsWith("Map", StringComparison.OrdinalIgnoreCase) && file.Length >= 7 && int.TryParse(file.AsSpan(3, 4), out int id) ? id
        : string.Equals(file, Translation.CommonFile, StringComparison.OrdinalIgnoreCase) ? 0 : -1;

    private void DrawEntries()
    {
        if (_po is not { } po)
        {
            ColoredText(Gray, "Pick a file on the left.");
            return;
        }
        var style = ImGui.GetStyle();
        float clear = ClearButtonSize + style.ItemInnerSpacing.X;
        var bar = new OptionRow();
        float field = MathF.Max(ImGui.GetFontSize() * 10f, ImGui.GetContentRegionAvail().X * 0.4f - clear);
        bar.Place(field + clear);
        ImGui.SetNextItemWidth(field);
        InputHint("##tr_filter", FittingHint("Filter by text in either language", "Filter"), ref _filter, 128);
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        ClearButton("×##clear_tr_filter", "Clear the filter", ref _filter);
        bar.Checkbox("Only untranslated", ref _onlyUntranslated);
        bar.Place(Glyphs.Width("Save file", Glyph.Save));
        ImGui.BeginDisabled(!po.Dirty || work.ReadOnly);
        var io = ImGui.GetIO();
        bool keySave = io.KeyCtrl && !io.WantTextInput && ImGui.IsKeyPressed(ImGuiKey.S, false) && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup);
        if (Glyphs.Button("Save file", Glyph.Save, filled: true) || keySave && po.Dirty) Save(po);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip(work.ReadOnly ? "The game is open read-only." : "Saves this file's changed entries. The original file is kept as .bak.");
        if (_stateFor != (po, po.Dirty, po.Translated))
        {
            _stateFor = (po, po.Dirty, po.Translated);
            int spare = po.Entries.Count - po.Wanted;
            _state = po.Dirty ? "Unsaved changes" : $"{po.Done} of {po.Wanted} translated" + (spare > 0 ? $", {spare} need none" : "");
        }
        bar.Place(TextWidth(_state));
        ImGui.AlignTextToFramePadding();
        ColoredText(po.Dirty ? Yellow : Gray, _state);

        var key = (_file, _filter.Trim(), _onlyUntranslated, _version);
        if (key != _rowsFor)
        {
            _rowsFor = key;
            _rows.Clear();
            for (int i = 0; i < po.Entries.Count; i++)
            {
                var e = po.Entries[i];
                if (_onlyUntranslated && (e.Translated || !e.Wanted) && i != _entry) continue;
                if (key.Item2.Length > 0 && !e.Original.Contains(key.Item2, StringComparison.OrdinalIgnoreCase) &&
                    !e.Text.Contains(key.Item2, StringComparison.OrdinalIgnoreCase)) continue;
                _rows.Add(i);
            }
        }

        float total = ImGui.GetContentRegionAvail().Y;
        if (_editorHeight <= 0f) _editorHeight = MathF.Max(Em(11f), total * 0.38f);
        _editorHeight = Math.Clamp(_editorHeight, Em(9f), MathF.Max(Em(9f), total - Em(7f)));
        if (ImGui.BeginTable("##tr_entry_table", 3, Grid | ImGuiTableFlags.ScrollY, new Vector2(0, total - _editorHeight - 6f - style.ItemSpacing.Y)))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Where", ImGuiTableColumnFlags.WidthFixed, Em(9f));
            ImGui.TableSetupColumn("Original", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Translation", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableHeadersRow();
            var clipper = ImGui.ImGuiListClipper();
            clipper.Begin(_rows.Count);
            while (clipper.Step())
                for (int r = clipper.DisplayStart; r < clipper.DisplayEnd; r++)
                {
                    int i = _rows[r];
                    var e = po.Entries[i];
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    ImGui.PushID(i);
                    if (RowSelectable("##entry", i == _entry)) _entry = i;
                    ImGui.SameLine(0, 0);
                    TextFitted(Where(e));
                    ImGui.PopID();
                    ImGui.TableNextColumn();
                    TextFitted(OneLine(e.Original));
                    ImGui.TableNextColumn();
                    if (e.Translated) TextFitted(e.Changed ? Yellow : Rgb(223, 226, 232), OneLine(e.Text));
                    else TextFitted(PrefixGray, e.Wanted ? "-" : "needs none");
                }
            clipper.End();
            clipper.Destroy();
            EndGrid();
        }
        _editorHeight -= Splitter("##tr_editor_split", new Vector2(ImGui.GetContentRegionAvail().X, 6f), sideBySide: false, wholeLine: false);
        DrawEditor(po);
    }

    private static string Where(PoEntry e)
    {
        var (ev, page, line) = e.Place;
        if (e.Context != null) return ev > 0 ? $"{e.Context} {ev}" : e.Context;
        return ev == 0 ? "" : page > 0 ? $"EV{ev:0000} p{page} l{line}" : $"CE{ev:0000} l{line}";
    }

    private static string OneLine(string text) => text.Contains('\n') ? text.Replace("\n", " / ") : text;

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
        }
        var style = ImGui.GetStyle();
        float half = (ImGui.GetContentRegionAvail().X - style.ItemSpacing.X) * 0.5f;
        int map = MapOf(_file);
        string show = map == 0 ? "Show common event" : "Show on map";
        int rows = OptionRow.Lines([ButtonWidth("Copy original"), ButtonWidth("Next untranslated"), ButtonWidth(show), TextWidth(_lines)], style.ItemSpacing.X);
        float boxes = MathF.Max(60f, ImGui.GetContentRegionAvail().Y - ImGui.GetTextLineHeightWithSpacing() - rows * ImGui.GetFrameHeightWithSpacing());

        TextFitted(Gray, string.Join("   ", e.Notes.Take(3)) + (e.Notes.Count > 3 ? $"   and {e.Notes.Count - 3} more" : ""));
        string original = e.Original;
        ImGui.InputTextMultiline("##tr_original", ref original, (nuint)(original.Length * 4 + 16), new Vector2(half, boxes), ImGuiInputTextFlags.ReadOnly);
        ImGui.SameLine();
        if (_focusText) ImGui.SetKeyboardFocusHere();
        _focusText = false;
        if (ImGui.InputTextMultiline("##tr_text", ref _edit, 8192, new Vector2(half, boxes), work.ReadOnly ? ImGuiInputTextFlags.ReadOnly : ImGuiInputTextFlags.None))
        {
            e.SetText(_edit);
            _edited.Add(po);
            _language?.File_(_file)?.Forget();
        }
        // ImGui puts the old text back on Escape. Keep what was typed instead.
        if (!work.ReadOnly && ImGui.IsItemDeactivated() && ImGui.IsKeyPressed(ImGuiKey.Escape, false) && _edit != _kept)
        {
            _edit = _kept;
            e.SetText(_edit);
            _edited.Add(po);
            _language?.File_(_file)?.Forget();
        }
        else if (ImGui.IsItemActive()) _kept = _edit;

        var buttons = new OptionRow(style.ItemSpacing.X);
        buttons.Place(ButtonWidth("Copy original"));
        ImGui.BeginDisabled(work.ReadOnly);
        bool copyOriginal = ImGui.Button("Copy original");
        ImGui.EndDisabled();
        if (copyOriginal)
        {
            _edit = e.Original;
            e.SetText(_edit);
            _edited.Add(po);
        }
        if (HelpHovered()) ImGui.SetTooltip("Copies the original text into the translation, useful for lines with only control codes.");
        buttons.Place(ButtonWidth("Next untranslated"));
        if (ImGui.Button("Next untranslated"))
        {
            Step(po, 1);
            _focusText = true;
        }
        var (ev, page, line) = e.Place;
        buttons.Place(ButtonWidth(show));
        ImGui.BeginDisabled(map < 0 || ev == 0);
        if (ImGui.Button(show))
        {
            if (map == 0)
            {
                work.OpenRecord(DbSections.CommonEvents, ev);
            }
            else
            {
                work.OpenMap(new MapTarget(map, -1, -1, ev, page, line - 1));
            }
        }
        ImGui.EndDisabled();
        int originalLines = 1 + e.Original.AsSpan().Count('\n'), textLines = _edit.Length == 0 ? 0 : 1 + _edit.AsSpan().Count('\n');
        bool tooMany = textLines > originalLines && e.Context == null;
        if (_linesFor != (_entry, originalLines, textLines))
        {
            _linesFor = (_entry, originalLines, textLines);
            _lines = tooMany ? $"{textLines} lines; the original has {originalLines}, and a message box fits four."
                             : $"{originalLines} {(originalLines == 1 ? "line" : "lines")} in the original";
        }
        buttons.Place(TextWidth(_lines));
        ImGui.AlignTextToFramePadding();
        TextFitted(tooMany ? Yellow : Gray, _lines);
        ImGui.EndChild();
    }

    private void Step(PoFile po, int direction)
    {
        for (int n = 1; n <= po.Entries.Count; n++)
        {
            int i = ((_entry + n * direction) % po.Entries.Count + po.Entries.Count) % po.Entries.Count;
            if (po.Entries[i].Translated || !po.Entries[i].Wanted) continue;
            _entry = i;
            _version++;
            return;
        }
    }

    private void Save(PoFile po)
    {
        if (work.ReadOnly) return;
        try
        {
            po.Save();
            work.Log.Log($"Saved {Path.GetFileName(po.Path)}: {po.Done} of {po.Wanted} entries translated.");
            _files.Find(f => f.Name == Path.GetFileName(po.Path))?.Count(po);
            Total();
            _version++;
            work.TranslationChanged();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogError($"Could not save {Path.GetFileName(po.Path)}: {ex.Message}");
        }
    }
}
