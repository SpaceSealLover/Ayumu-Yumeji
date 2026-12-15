using System.Numerics;
using System.Text;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class GameTab(Workspace work) : ITab
{
    public string Title => "Game";

    private string _folder = work.Settings.GameFolder;
    private (int Save, int Game, int Translation) _savesFor = (-1, -1, -1);
    private readonly List<SaveRow> _saves = [];

    private sealed record SaveRow(int Slot, string Path, string Hero, int Level, string Written, string Place, string Size);

    private static Comparison<SaveRow>? SaveOrder(string column) => column switch
    {
        "Slot" => (a, b) => a.Slot.CompareTo(b.Slot),
        "Name" => (a, b) => Natural.Compare(a.Hero, b.Hero),
        "Level" => (a, b) => a.Level.CompareTo(b.Level),
        "Written" => (a, b) => Natural.Compare(a.Written, b.Written),
        "On map" => (a, b) => Natural.Compare(a.Place, b.Place),
        "Size" => (a, b) => Natural.Compare(a.Size, b.Size),
        _ => null,
    };

    private bool _readOnly;

    public void Draw()
    {
        ImGui.BeginChild("##game_scroll");
        float width = ImGui.GetContentRegionAvail().X;

        BeginCard("##game_folder", width, "Game folder");
        var style = ImGui.GetStyle();
        FormLabel("Game folder", LabelCol);
        float buttons = Glyphs.Width("Open...", Glyph.Open) + OptionRow.ControlWidth("Read-only", null) + style.ItemSpacing.X * 2f;
        ImGui.SetNextItemWidth(-buttons);
        InputHint("##game_folder", "Folder with RPG_RT.ldb or EASY_RT.edb", ref _folder, 1024);
        bool entered = EnterPressed();
        ImGui.SameLine();
        if (Glyphs.Button("Open...", Glyph.Open, filled: true) && NativeDialogs.PickFolder(_folder, out string picked))
        {
            _folder = picked;
            entered = true;
        }
        if (HelpHovered()) WrappedTooltip("Pick the game's folder to open it. A folder typed or pasted in the box opens with Enter.");
        bool looks = Game.LooksLikeGame(_folder);
        if (entered && looks)
        {
            (string folder, bool readOnly) = (_folder, _readOnly);
            work.Guard(() => work.OpenGame(folder, readOnly));
        }
        ImGui.SameLine();
        var current = work.Game;
        if (current != null) _readOnly = current.ReadOnly;
        if (ImGui.Checkbox("Read-only", ref _readOnly) && current != null) current.ReadOnly = _readOnly;
        if (HelpHovered()) WrappedTooltip("While this is on, nothing in the game can be saved.");
        if (_folder.Length > 0 && !looks) ColoredText(Yellow, "Not a game folder: it has neither RPG_RT.ldb and RPG_RT.lmt nor EASY_RT.edb and EASY_RT.emt.");

        if (work.Settings.RecentGames.Count > 0)
        {
            FormLabel("Recent", LabelCol);
            ImGui.SetNextItemWidth(Fill);
            if (ImGui.BeginCombo("##recent", work.Game?.Folder ?? "Pick a recent folder"))
            {
                foreach (string recent in work.Settings.RecentGames.ToArray())
                    if (ImGui.Selectable(recent, recent == work.Game?.Folder))
                    {
                        (_folder, bool readOnly) = (recent, _readOnly);
                        work.Guard(() => work.OpenGame(recent, readOnly));
                    }
                ImGui.EndCombo();
            }
        }
        ImGui.Spacing();
        if (Glyphs.Button("New game...", Glyph.Add)) AskNewGame();
        if (HelpHovered()) WrappedTooltip("Creates an empty RPG Maker 2000 or 2003 game in a new folder and opens it.");
        ImGui.SameLine();
        if (ImGui.Button("Import project...")) AskImport();
        if (HelpHovered()) WrappedTooltip("Creates an EasyRPG Editor project from an RPG Maker game in a new folder and opens it.");
        ImGui.SameLine();
        ImGui.BeginDisabled(work.Game == null || work.ReadOnly);
        if (ImGui.Button("Rename...") && work.Game is { } named) AskRename(named);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("Changes the open game's title and the name of its folder.");
        if (work.Settings.Experiment("dream_start"))
        {
            ImGui.SameLine();
            ImGui.BeginDisabled(work.Game == null || work.ReadOnly);
            if (ImGui.Button("Add a dream start...")) ImGui.OpenPopup("Add a dream start");
            ImGui.EndDisabled();
            if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                WrappedTooltip("Adds a bedroom, a dream room, a nexus, and a first world, connected by doors, like the start of Yume Nikki.");
        }
        if (BeginDialog("Add a dream start"))
        {
            ImGui.PushTextWrapPos(Em(30f));
            ImGui.TextUnformatted("Adds four maps to the top of the map tree: a bedroom with a bed to fall asleep in and a diary to save with, " +
                                  "a dream room whose bed wakes the player up, a nexus, and a first world, connected by doors. New games will start in the bedroom.");
            ImGui.PopTextWrapPos();
            ImGui.Spacing();
            if (Theme.PrimaryButton("Add", DialogButton) && work.Game is { } dreaming)
            {
                work.Guard(() => DreamStart.Add(work, dreaming));
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            CancelButton();
            ImGui.EndPopup();
        }
        DrawNewGame();
        DrawImport();
        DrawRename();
        EndCard();

        if (work.Game is { } game)
        {
            DrawInfo(game, width);
            DrawSaves(game, width);
        }
        ImGui.EndChild();
    }

    private string _newTitle = "", _newParent = "", _newPath = "", _newProblem = "";
    private int _newCodePage = 1252;
    private bool _openNew, _new2003, _newFromInstall;

    private void AskNewGame()
    {
        string beside = work.Game is { } open ? Path.GetDirectoryName(open.Folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? "" : "";
        (_newTitle, _newParent, _openNew) = ("New game", beside.Length > 0 ? beside : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), true);
        if (work.Game is { } game) (_newCodePage, _new2003) = (game.Encoding.CodePage, game.Database.Is2003);
    }

    private void CheckNewGame()
    {
        string name = string.Concat(_newTitle.Trim().Select(c => Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 ? '_' : c)).TrimEnd('.', ' ');
        _newPath = name.Length == 0 || _newParent.Trim().Length == 0 ? "" : Path.Combine(_newParent.Trim().Trim('"'), name);
        _newProblem = _newTitle.Trim().Length == 0 ? "The game needs a title."
            : _newPath.Length == 0 ? "Pick where to create the game's folder."
            : !Transcode.Fits(_newTitle.Trim(), Encoding.GetEncoding(_newCodePage)) ? "The title cannot be written in this text encoding."
            : !Directory.Exists(_newParent.Trim().Trim('"')) ? "That folder does not exist."
            : Directory.Exists(_newPath) && Directory.EnumerateFileSystemEntries(_newPath).Any() ? "A folder with this name already exists and isn't empty."
            : "";
        _newFromInstall = RpgMakerInstall.Folder(_new2003) != null;
    }

    private void DrawNewGame()
    {
        var style = ImGui.GetStyle();
        if (_openNew)
        {
            ImGui.OpenPopup("New game");
            CheckNewGame();
        }
        bool appearing = _openNew;
        _openNew = false;
        if (!BeginDialog("New game")) return;
        float label = LabelWidth("Text encoding", "In folder", "Title", "Engine"), field = Em(30f);
        bool edited = false;

        FormLabel("Title", label);
        ImGui.SetNextItemWidth(field);
        if (appearing) ImGui.SetKeyboardFocusHere();
        edited |= Input("##new_title", ref _newTitle, 128);

        FormLabel("In folder", label);
        ImGui.SetNextItemWidth(field - Glyphs.Width("Browse...", Glyph.Browse) - style.ItemInnerSpacing.X);
        edited |= Input("##new_parent", ref _newParent, 1024);
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        if (Glyphs.Button("Browse...", Glyph.Browse) && NativeDialogs.PickFolder(_newParent, out string picked))
        {
            _newParent = picked;
            edited = true;
        }

        FormLabel("Text encoding", label);
        var pages = MainWindow.CodePages;
        int current = Math.Max(1, Array.FindIndex(pages, c => c.Page == _newCodePage));
        ImGui.SetNextItemWidth(field);
        if (ImGui.BeginCombo("##new_codepage", pages[current].Name))
        {
            for (int i = 1; i < pages.Length; i++)
                if (ImGui.Selectable(pages[i].Name, i == current))
                {
                    _newCodePage = pages[i].Page;
                    edited = true;
                }
            ImGui.EndCombo();
        }

        FormLabel("Engine", label);
        if (ImGui.RadioButton("RPG Maker 2000", !_new2003)) (_new2003, edited) = (false, true);
        ImGui.SameLine(0, OptionGap);
        if (ImGui.RadioButton("RPG Maker 2003", _new2003)) (_new2003, edited) = (true, true);
        if (edited) CheckNewGame();

        ImGui.Spacing();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + label + field);
        if (_newProblem.Length > 0) ColoredText(Yellow, _newProblem);
        else ColoredText(Gray, _newPath);
        string engine = _new2003 ? "2003" : "2000";
        ColoredText(Gray, _newFromInstall ? $"Made from the files of RPG Maker {engine}'s New Project."
            : $"RPG Maker {engine} is not installed: one entry in each database table, one map, and empty graphics and sound folders.");
        ImGui.PopTextWrapPos();
        ImGui.Spacing();
        ImGui.BeginDisabled(_newProblem.Length > 0);
        if (Theme.PrimaryButton("Create", DialogButton) || _newProblem.Length == 0 && EnterInBox())
        {
            string path = _newPath, title = _newTitle.Trim();
            int page = _newCodePage;
            bool is2003 = _new2003;
            work.Guard(() => CreateGame(path, title, page, is2003));
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        CancelButton();
        ImGui.EndPopup();
    }

    private void CreateGame(string path, string title, int codePage, bool is2003)
    {
        try
        {
            Game.Create(path, title, codePage, is2003);
            work.Log.Log($"Made a new RPG Maker {(is2003 ? "2003" : "2000")} game in {path}.");
            _folder = path;
            work.OpenGame(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            work.Log.LogError($"Could not make the game: {ex.Message}");
        }
    }

    private string _impSource = "", _impParent = "", _impName = "", _impPath = "", _impProblem = "";
    private bool _impConvert, _impNameFollows, _openImport, _openImportRun;
    private Task<EasyProject.Result>? _impTask;
    private volatile string _impStatus = "";

    private void AskImport()
    {
        string beside = work.Game is { } open ? Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(open.Folder)) ?? "" : "";
        (_impSource, _impName, _impNameFollows, _openImport) = ("", "", true, true);
        _impParent = beside.Length > 0 ? beside : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    }

    private void CheckImport()
    {
        string source = _impSource.Trim().Trim('"'), parent = _impParent.Trim().Trim('"');
        if (_impNameFollows) _impName = source.Length == 0 ? "" : FolderName(source);
        string name = string.Concat(_impName.Trim().Select(c => Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 ? '_' : c)).TrimEnd('.', ' ');
        _impPath = name.Length == 0 || parent.Length == 0 ? "" : Path.Combine(parent, name);
        _impProblem = source.Length == 0 ? "Pick the folder of the game to import."
            : !Game.IsRpgMakerGame(source) ? "This folder does not contain a valid RPG Maker project."
            : parent.Length == 0 ? "Pick where to create the project's folder."
            : !Directory.Exists(parent) ? "That folder does not exist."
            : name.Length == 0 ? "The project needs a folder name."
            : Directory.Exists(_impPath) && Directory.EnumerateFileSystemEntries(_impPath).Any() ? "A folder with that name already exists and isn't empty."
            : "";
    }

    private void DrawImport()
    {
        var style = ImGui.GetStyle();
        if (_openImport || _openImportRun)
        {
            ImGui.OpenPopup("Import project");
            if (_openImport) CheckImport();
        }
        bool appearing = _openImport;
        (_openImport, _openImportRun) = (false, false);
        if (!BeginDialog("Import project")) return;
        float label = LabelWidth("Path to source project", "Path to games folder", "Game folder"), field = Em(30f);
        if (_impTask != null)
        {
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + label + field);
            ColoredText(Gray, _impStatus);
            ImGui.PopTextWrapPos();
            if (_impTask.IsCompleted)
            {
                FinishImport(_impTask);
                _impTask = null;
                ImGui.CloseCurrentPopup();
            }
            ImGui.EndPopup();
            return;
        }
        bool edited = false;
        float browse = Glyphs.Width("Browse...", Glyph.Browse) + style.ItemInnerSpacing.X;

        FormLabel("Path to source project", label);
        ImGui.SetNextItemWidth(field - browse);
        if (appearing) ImGui.SetKeyboardFocusHere();
        edited |= Input("##imp_source", ref _impSource, 1024);
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        if (Glyphs.Button("Browse...##imp_source", Glyph.Browse) && NativeDialogs.PickFolder(_impSource, out string source))
        {
            _impSource = source;
            edited = true;
        }

        FormLabel("Path to games folder", label);
        ImGui.SetNextItemWidth(field - browse);
        edited |= Input("##imp_parent", ref _impParent, 1024);
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        if (Glyphs.Button("Browse...##imp_parent", Glyph.Browse) && NativeDialogs.PickFolder(_impParent, out string parent))
        {
            _impParent = parent;
            edited = true;
        }

        FormLabel("Game folder", label);
        ImGui.SetNextItemWidth(field);
        if (Input("##imp_name", ref _impName, 255))
        {
            _impNameFollows = false;
            edited = true;
        }
        ImGui.Checkbox("Convert XYZ images to PNG", ref _impConvert);
        if (edited) CheckImport();

        ImGui.Spacing();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + label + field);
        if (_impProblem.Length > 0) ColoredText(Yellow, _impProblem);
        else ColoredText(Gray, _impPath);
        ImGui.PopTextWrapPos();
        ImGui.Spacing();
        ImGui.BeginDisabled(_impProblem.Length > 0);
        if (Theme.PrimaryButton("OK", DialogButton) || _impProblem.Length == 0 && EnterInBox())
        {
            string from = _impSource.Trim().Trim('"'), to = _impPath;
            bool convert = _impConvert;
            ImGui.CloseCurrentPopup();
            work.Guard(() => StartImport(from, to, convert));
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        CancelButton();
        ImGui.EndPopup();
    }

    private void StartImport(string source, string target, bool convert)
    {
        int page = work.Settings.CodePage;
        _impStatus = "Importing database and map tree...";
        _impTask = Task.Run(() => EasyProject.Import(source, target, convert, page, text => _impStatus = text));
        _impSource = source;
        _impPath = target;
        _openImportRun = true;
    }

    private void FinishImport(Task<EasyProject.Result> task)
    {
        if (task.IsFaulted)
        {
            work.Log.LogError($"Could not import {_impSource}: {task.Exception?.GetBaseException().Message}");
            return;
        }
        var result = task.Result;
        string pictures = result.Pictures > 0 ? $", {Words.Counted(result.Pictures, "picture")} turned into PNG" : "";
        work.Log.Log($"Imported {_impSource} to {_impPath}: {Words.Counted(result.Maps, "map")}, {Words.Counted(result.Files, "other file")}{pictures}.");
        foreach (string name in result.Failed) work.Log.LogWarning($"Could not turn {name} to PNG, so it was copied unchanged.");
        _folder = _impPath;
        work.OpenGame(_impPath);
    }

    private string _renameFolder = "", _renameTitle = "", _renamePath = "", _renameProblem = "", _renameFailed = "";
    private bool _openRename;

    private static string FolderName(string folder) => Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));

    private void AskRename(Game game) =>
        (_renameFolder, _renameTitle, _renameFailed, _openRename) = (FolderName(game.Folder), game.Title, "", true);

    private void CheckRename(Game game)
    {
        string name = _renameFolder.Trim(), title = _renameTitle.Trim();
        string parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(game.Folder)) ?? "";
        bool renamed = name != FolderName(game.Folder);
        _renamePath = name.Length == 0 || parent.Length == 0 ? game.Folder : Path.Combine(parent, name);
        bool taken = renamed && !string.Equals(name, FolderName(game.Folder), StringComparison.OrdinalIgnoreCase) &&
                     (Directory.Exists(_renamePath) || File.Exists(_renamePath));
        _renameProblem = name.Length == 0 ? "The folder needs a name."
            : name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.EndsWith('.') ? "A folder name can't contain \\ / : * ? \" < > | or end with a period."
            : renamed && parent.Length == 0 ? "The game is at the root of a drive, so there is no folder to rename."
            : taken ? "A folder or file with that name already exists."
            : title.Length == 0 ? "The game needs a title."
            : game.Encoding.GetString(game.Encoding.GetBytes(title)) != title ? $"The title has characters that the game's code page ({game.Encoding.CodePage}) can't store."
            : "";
    }

    private void DrawRename()
    {
        if (work.Game is not { } game) return;
        bool appearing = _openRename;
        if (_openRename)
        {
            _openRename = false;
            ImGui.OpenPopup("Change name");
            CheckRename(game);
        }
        if (!BeginDialog("Change name")) return;
        float label = LabelWidth("Folder name", "Game title"), field = Em(30f);
        bool edited = false, entered = false;

        FormLabel("Folder name", label);
        ImGui.SetNextItemWidth(field);
        if (appearing) ImGui.SetKeyboardFocusHere();
        edited |= Input("##rename_folder", ref _renameFolder, 255);
        entered |= EnterPressed();

        FormLabel("Game title", label);
        ImGui.SetNextItemWidth(field);
        edited |= Input("##rename_title", ref _renameTitle, 128);
        entered |= EnterPressed();
        if (edited)
        {
            _renameFailed = "";
            CheckRename(game);
        }

        ImGui.Spacing();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + label + field);
        if (_renameProblem.Length > 0) ColoredText(Yellow, _renameProblem);
        else if (_renameFailed.Length > 0) ColoredText(Red, _renameFailed);
        else ColoredText(Gray, _renamePath);
        ImGui.PopTextWrapPos();
        ImGui.Spacing();
        bool can = _renameProblem.Length == 0;
        ImGui.BeginDisabled(!can);
        bool ok = Theme.PrimaryButton("OK", DialogButton);
        ImGui.EndDisabled();
        if (ok || (entered && can))
        {
            ImGui.CloseCurrentPopup();
            Rename(game, _renameFolder.Trim(), _renameTitle.Trim());
        }
        ImGui.SameLine();
        CancelButton();
        ImGui.EndPopup();
    }

    private void Rename(Game game, string name, string title)
    {
        if (work.ReadOnly) return;
        if (title != game.Title)
        {
            try
            {
                game.SetTitle(title, work.Settings.SaveBackups);
                work.WriteTree(game);
                work.Log.Log($"Changed the game's title to {title}.");
            }
            catch (FileChangedException ex)
            {
                work.Log.LogError($"Could not write the title to RPG_RT.ini: {ex.Message}");
                (_renameFailed, _openRename) = ($"Could not save the title: {ex.Message} Try again.", true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                work.Log.LogError($"Could not write the title to RPG_RT.ini: {ex.Message}");
                (_renameFailed, _openRename) = ($"Could not save the title: {ex.Message}", true);
                return;
            }
        }
        if (name != FolderName(game.Folder)) work.Guard(() => MoveGame(game, name));
    }

    private void MoveGame(Game game, string name)
    {
        if (!ReferenceEquals(work.Game, game)) return;
        string from = game.Folder, to = Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(from)) ?? "", name);
        string? save = work.Save?.Path;
        work.WriteTree(game);
        work.CloseGame();
        Exception? failed = null;
        try
        {
            if (Under(Environment.CurrentDirectory, from)) Environment.CurrentDirectory = AppContext.BaseDirectory;
            MoveFolder(from, to);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failed = ex;
        }

        var settings = work.Settings;
        if (failed == null)
        {
            settings.RecentGames.RemoveAll(recent => string.Equals(recent, from, StringComparison.OrdinalIgnoreCase));
            settings.GameFolder = to;
            GameIdentity.Moved(AppContext.BaseDirectory, from, to);
            work.Log.Log($"Renamed the game folder to {to}.");
        }
        else
        {
            work.Log.LogError($"Could not rename {from} to {name}: {failed.Message}");
            bool inUse = (failed.HResult & 0xFFFF) is 5 or 32;
            _renameFailed = inUse ? "Could not rename the folder: it or a file in it is open in another program." : $"Could not rename the folder: {failed.Message}";
            _openRename = true;
        }
        string now = failed == null ? to : from;
        _folder = now;
        if (!work.OpenGame(now) || save == null || !Under(save, from)) return;
        string moved = Path.Combine(now, Path.GetRelativePath(from, save));
        if (File.Exists(moved)) work.OpenSave(moved);
    }

    private static bool Under(string path, string folder)
    {
        string inside = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)), outer = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        return inside.StartsWith(outer, StringComparison.OrdinalIgnoreCase) &&
               (inside.Length == outer.Length || inside[outer.Length] is '\\' or '/');
    }

    private static void MoveFolder(string from, string to)
    {
        for (int tries = 0; ; tries++)
        {
            try
            {
                Directory.Move(from, to);
                return;
            }
            catch (IOException) when (tries < 5)
            {
                Thread.Sleep(60);
            }
        }
    }

    private void DrawInfo(Game game, float width)
    {
        BeginCard("##game_info", width, game.Title);
        if (_infoFor != (work.GameVersion, work.TranslationVersion))
        {
            _infoFor = (work.GameVersion, work.TranslationVersion);
            var db = game.Database;
            _info.Clear();
            _info.Add(("Engine", db.Is2003 ? "RPG Maker 2003" : "RPG Maker 2000"));
            _info.Add(("Text encoding", $"code page {game.Encoding.CodePage} ({game.Encoding.EncodingName})"));
            _info.Add(("Maps", $"{Words.Counted(game.MapFiles.Count, "file")}, {Words.Counted(game.Tree.Maps.Values.Count(m => m.Type == 2), "area")}"));
            _info.Add(("Database", $"{Words.Counted(db.SwitchCount, "switch")}, {Words.Counted(db.VariableCount, "variable")}, " +
                                   $"{Words.Counted(db.Items.Count, "item")}, {Words.Counted(db.CommonEvents.Count, "common event")}, {Words.Counted(db.Chipsets.Count, "tileset")}"));
            _info.Add(("Events", work.Index is { } index ? $"{Words.Counted(index.EventCount, "event")} with {Words.Counted(index.CommandCount, "command")}, {Words.Counted(index.Links.Count, "teleport")}"
                                 : work.IndexBuilding ? "being read..." : "could not be read"));
            for (int who = 0; who < _starts.Length; who++)
            {
                var (map, x, y) = game.Tree.StartOf(who);
                _starts[who] = map > 0 ? $"map {work.MapLabel(map)} at ({x}, {y})" : "(none)";
            }
        }
        if (BeginFacts("##game_facts"))
        {
            foreach (var (name, value) in _info) Fact(name, value);
            for (int who = 0; who < _starts.Length; who++)
            {
                var (map, x, y) = game.Tree.StartOf(who);
                FactName(StartRows[who]);
                ImGui.TextUnformatted(_starts[who]);
                ImGui.PushID(who);
                if (map > 0)
                {
                    ImGui.SameLine();
                    if (ImGui.SmallButton("Show on map"))
                    {
                        work.OpenMap(new MapTarget(map, x, y));
                    }
                }
                ImGui.SameLine();
                if (ImGui.SmallButton("Set...")) _places.Ask((uint)who + 1, StartTitles[who], map, x, y);
                ImGui.PopID();
                if (_places.Took((uint)who + 1, out int toMap, out int toX, out int toY)) work.SetStart(who, toMap, toX, toY);
            }
            ImGui.TableNextRow(ImGuiTableRowFlags.None, ImGui.GetStyle().ItemSpacing.Y);
            _playtest.Rows(work, game, wraps: true);
            EndFacts();
        }
        _places.Draw(game, work);
        _playtest.Dialogs(work, game);
        ImGui.Spacing();
        if (Glyphs.Button("Play", Glyph.Play)) work.Play(null, testMode: false);
        if (HelpHovered()) WrappedTooltip("Starts the game with the options above, using EasyRPG Player if the game folder has it or one is chosen in Settings.");
        ImGui.SameLine();
        if (Glyphs.Button("Play in test mode", Glyph.TestPlay)) work.Play(null, testMode: true);
        if (HelpHovered()) WrappedTooltip("Plays like RPG Maker's test play: F9 shows the switches and variables, and holding Ctrl walks through walls.");
        ImGui.SameLine();
        if (ImGui.Button("BGM test...")) _bgm.Ask();
        ImGui.SameLine();
        if (ImGui.Button("Resource manager...")) _resources.Ask();
        ImGui.SameLine();
        ImGui.BeginDisabled(work.ReadOnly);
        if (ImGui.Button("Player settings...")) _playerSettings.Ask();
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("Screen size, engine and patches that EasyRPG Player reads from RPG_RT.ini and EasyRPG.ini in the game folder.");
        _bgm.Draw(game, work);
        _playerSettings.Draw(game, work);
        _resources.Draw(game, work);
        EndCard();
    }

    private readonly Playtest _playtest = new();
    private readonly BgmTest _bgm = new();
    private readonly ResourceManager _resources = new();
    private readonly PlayerSettings _playerSettings = new();

    private readonly List<(string Name, string Value)> _info = [];
    private (int Game, int Translation) _infoFor = (-1, -1);
    private readonly string[] _starts = ["", "", "", ""];
    private const string CloseHelp = "Closes the save, so maps show the game as a new game starts it.";
    private static readonly string[] StartRows = ["New game starts on", "Boat starts on", "Ship starts on", "Airship starts on"];
    private static readonly string[] StartTitles =
        ["Player starting position", "Boat starting position", "Ship starting position", "Airship starting position"];
    private readonly PlacePicker _places = new();

    private void CloseSave()
    {
        if (work.Save is not { } save) return;
        work.Log.Log($"Closed {Path.GetFileName(save.Path)}.");
        work.CloseSave();
        work.Settings.SaveFile = "";
    }

    private void DrawSaves(Game game, float width)
    {
        bool fresh = _savesFor != (work.SaveVersion, work.GameVersion, work.TranslationVersion);
        if (fresh)
        {
            _savesFor = (work.SaveVersion, work.GameVersion, work.TranslationVersion);
            _saves.Clear();
            foreach (var (slot, path) in Game.SaveFiles(work.SaveFolder(game)))
            {
                try
                {
                    var save = SaveFile.Load(path, game.Encoding);
                    _saves.Add(new SaveRow(slot, path, work.Term(save.HeroName), save.HeroLevel,
                        save.Written?.ToString("yyyy-MM-dd HH:mm") ?? "", work.Text!.MapName(save.MapId),
                        $"{new FileInfo(path).Length / 1024} KB"));
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException)
                {
                    _saves.Add(new SaveRow(slot, path, "(unreadable)", 0, "", ex.Message, ""));
                }
            }
        }

        const string another = "Open another save file...", close = "Close save";
        string state = work.Save is { } current ? $"{Path.GetFileName(current.Path)} is open." : "";
        float gap = ImGui.GetStyle().ItemSpacing.X;
        bool listed = _saves.Exists(row => row.Path == work.Save?.Path);
        BeginCardTitle("##game_saves", width, "Saves", ButtonWidth(another) + (state.Length > 0 ? TextWidth(state) + gap + (listed ? 0f : ButtonWidth(close) + gap) : 0f));
        if (state.Length > 0)
        {
            ColoredText(Green, state);
            ImGui.SameLine();
            if (!listed)
            {
                if (ImGui.SmallButton(close)) work.Guard(CloseSave, SaveTab.Name);
                if (HelpHovered()) ImGui.SetTooltip(CloseHelp);
                ImGui.SameLine();
            }
        }
        if (ImGui.SmallButton(another) && NativeDialogs.PickFile(work.SaveFolder(game), "RPG Maker save", "*.lsd", out string other))
            work.Guard(() => work.OpenSave(other), SaveTab.Name);
        EndCardTitle();
        if (_saves.Count == 0)
        {
            ColoredText(Gray, "The game folder has no Save01.lsd to Save15.lsd.");
        }
        else if (ImGui.BeginTable("##saves", 7, Grid))
        {
            var button = new Vector2(MathF.Max(ButtonWidth("Open"), ButtonWidth("Close")), 0f);
            float level = 0f, written = 0f;
            foreach (var row in _saves) (level, written) = (MathF.Max(level, TextWidth(row.Level.ToString())), MathF.Max(written, TextWidth(row.Written)));
            ControlColumn("##open", button.X);
            TextColumn("Slot", TextWidth("00"));
            ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthFixed, Em(10f));
            TextColumn("Level", level);
            TextColumn("Written", written);
            ImGui.TableSetupColumn("On map", ImGuiTableColumnFlags.WidthFixed, Em(22f));
            ImGui.TableSetupColumn("Size", ImGuiTableColumnFlags.WidthStretch);
            HeadersRow("saves", _saves, fresh, SaveOrder);
            foreach (var row in _saves)
            {
                ImGui.TableNextRow();
                bool open = work.Save?.Path == row.Path;
                ImGui.TableNextColumn();
                if (open)
                {
                    if (ImGui.Button(Id("Close##save", row.Path), button)) work.Guard(CloseSave, SaveTab.Name);
                    if (HelpHovered()) ImGui.SetTooltip(CloseHelp);
                }
                else if (ImGui.Button(Id("Open##save", row.Path), button))
                {
                    string path = row.Path;
                    work.Guard(() => work.OpenSave(path), SaveTab.Name);
                }
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                TextFitted(row.Slot.ToString("00"));
                ImGui.TableNextColumn(); TextFitted(row.Hero);
                ImGui.TableNextColumn(); TextFitted(row.Level.ToString());
                ImGui.TableNextColumn(); TextFitted(row.Written);
                ImGui.TableNextColumn(); TextFitted(row.Place);
                ImGui.TableNextColumn(); TextFitted(row.Size);
            }
            EndGrid();
        }
        EndCard();
    }
}
