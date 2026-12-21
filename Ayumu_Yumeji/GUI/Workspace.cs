using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Core;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal readonly record struct MapTarget(int Map, int X, int Y, int Event = 0, int Page = 0, int Line = -1);

internal sealed class Workspace(AppSettings settings, ILogger log)
{
    public AppSettings Settings { get; } = settings;
    public ILogger Log { get; } = log;

    public Game? Game { get; private set; }
    public CommandText? Text { get; private set; }
    public GameIndex? Index { get; private set; }
    public MapGraph? Graph { get; private set; }
    public GameIndex? GraphIndex { get; private set; }
    public bool GraphFailed { get; private set; }
    public SaveFile? Save { get; private set; }
    public Translation? Translation { get; private set; }
    public int TranslationVersion { get; private set; }

    public void Mount(Translation? translation)
    {
        Translation = translation;
        Settings.Language = translation?.Code ?? "";
        TranslationVersion++;
        if (Game is { } game) MakeText(game);
    }

    public void TranslationChanged() => TranslationVersion++;

    public string Term(string original) => Translation?.Term(original) ?? original;

    public string MapName(string original) => Translation?.MapName(original) ?? original;

    public string MapLabel(int id) => $"{id:0000} {MapName(Game!.Tree.Name(id))}";

    public string Label(int id, string name) => Term(name) is { Length: > 0 } shown ? $"{id:0000} {shown}" : $"{id:0000}";

    private void MakeText(Game game) => Text = new CommandText(game.Database, game.Tree, game.Encoding, Translation);

    public int GameVersion { get; private set; }
    public int SaveVersion { get; private set; }

    public Asks Asks { get; } = new();

    public void ShowTab(string title) => Asks.Put(new TabAsk(title));

    public void OpenMap(MapTarget target)
    {
        Asks.Put(target);
        ShowTab("Editor");
    }

    public void OpenRecord(DbSection section, int id)
    {
        Asks.Put(new RecordAsk(section, id));
        ShowTab("Database");
    }

    public void Open(CommandPlace at)
    {
        if (at.InCommonEvent) OpenRecord(DbSections.CommonEvents, at.Event);
        else if (at.InBattle) OpenRecord(DbSections.Troops, at.Event);
        else OpenMap(new MapTarget(at.Map, -1, -1, at.Event, at.Page, at.Line));
    }

    public string Place(CommandPlace at)
    {
        string line = at.Line >= 0 ? $", line {at.Line + 1}" : "";
        return at.InCommonEvent
            ? $"Common event {Label(at.Event, Game!.Database.CommonEventName(at.Event))}{line}"
            : at.InBattle ? $"Troop {Label(at.Event, Game!.Database.Name(DbSections.Troops, at.Event))}, page {at.Page}{line}"
            : $"{Text!.MapName(at.Map)}  EV{at.Event:0000} page {at.Page}{line}";
    }

    public void AskExplorer(int select = 0, int from = 0, bool onlyRoutes = false, bool show = false)
    {
        Asks.Peek(out ExplorerAsk was);
        Asks.Put(new ExplorerAsk(select != 0 ? select : was.Select, from != 0 ? from : was.From, onlyRoutes || was.OnlyRoutes));
        if (show) ShowTab("Explorer");
    }

    public Previews Previews { get; } = new();

    public SoundPlayer Sounds { get; } = new();

    public SoundPlayer Effects { get; } = new();

    public SoundPlayer Player(string folder) => folder == "Sound" ? Effects : Sounds;

    public bool AnySoundPlaying => Sounds.Playing || Effects.Playing;

    public void StopSounds()
    {
        Sounds.Stop();
        Effects.Stop();
    }

    public void PlaySound(string folder, string name, int volume = 100, int tempo = 100, int balance = 50, int fadeIn = 0)
    {
        var player = Player(folder);
        player.Stop();
        if (Game is not { } game || name.Length == 0 || name == "(OFF)") return;
        if (game.FilePath(folder, name) is not { } path) Log.LogError($"{folder}\\{name} is not in the game folder.");
        else if (player.Play(path, volume, tempo, balance, fadeIn, Loops(folder)) is { } why) Log.LogError($"Could not play {folder}\\{name}: {why}");
    }

    public bool Loops(string folder) => folder == "Music" && Settings.LoopMusic;

    public bool IsPlaying(string folder, string name) =>
        Player(folder) is { Playing: true } player && Game?.FilePath(folder, name) is { } path && string.Equals(path, player.Path, StringComparison.OrdinalIgnoreCase);

    public string GameKey { get; private set; } = "";

    public NumberAllocator Numbers { get; private set; } = new();

    public GameProfile Profile { get; private set; } = GameProfile.Unknown;

    public bool IsYume2kki => ReferenceEquals(Profile, Yume2kki.Yume2kkiGame.Profile);

    public GameData Data { get; private set; } = new(AppContext.BaseDirectory, "none");

    public Func<int> UnsavedMaps = static () => 0;
    public Func<string, int> UnsavedIn = static _ => 0;
    public Func<int, bool> IsCenter = static _ => false;
    public Action<int, bool> SetCenter = static (_, _) => { };
    public Func<int, bool> IsDebugRoom = static _ => false;
    public Action<int, bool> SetDebugRoom = static (_, _) => { };
    public Func<ExplorerMarks> Marks = static () => new();
    public Action<Action> KeepingMarks = static change => change();
    public Action? AfterUnsaved;
    public string? UnsavedTab;

    public Func<int, Map?>? MapInMemory;

    public readonly Queue<(FileChangedException Change, Action Overwrite, bool Backed)> Changed = new();

    public void AskOverwrite(FileChangedException changed, Action overwrite, bool backed = true)
    {
        Log.LogWarning($"{changed.Message} It wasn't saved.");
        foreach (var (waiting, _, _) in Changed)
            if (string.Equals(waiting.FilePath, changed.FilePath, StringComparison.OrdinalIgnoreCase)) return;
        Changed.Enqueue((changed, overwrite, backed));
    }

    public bool Looking { get; private set; }

    private readonly Dictionary<string, (FileStamp Stamp, bool Dirty)> _told = new(StringComparer.OrdinalIgnoreCase);

    public bool ChangedOutside(string path, FileStamp stamp, FileStamp now, bool dirty)
    {
        if (now == stamp || (_told.TryGetValue(path, out var told) && told == (now, dirty))) return false;
        _told[path] = (now, dirty);
        if (now.Exists && !dirty) return true;
        string name = Path.GetFileName(path);
        Log.LogWarning(now.Exists ? $"{name} was changed by another program, and it has unsaved changes here. Saving it will ask whether to save over the other program's version."
                                  : $"{name} was deleted by another program.");
        return false;
    }

    public void LogPasted(string what, ICollection<string> lost, IReadOnlyList<string> lacks)
    {
        if (lost.Count > 0) Log.LogWarning($"Some pasted text can't be written in this game's code page: {string.Join(", ", lost.Distinct().Take(8))}.");
        if (lacks.Count == 0) return;
        Log.LogWarning($"The pasted {what} {(what.EndsWith('s') ? "use" : "uses")} {Words.Listed(lacks, 12)}, which this game doesn't have.");
    }

    public T Unpacked<T>(Game game, string what, Func<Game, ICollection<string>, ICollection<string>, T> read, out List<string> lost, out List<string> lacks)
    {
        (lost, lacks) = ([], []);
        var content = read(game, lost, lacks);
        if (content is null) Log.LogError($"The copied {what} can't be read, so nothing was pasted.");
        return content;
    }

    public void LogSaved(string path, string? backup) =>
        Log.Log($"Saved {Path.GetFileName(path)}" + (backup != null ? $"; the old file is kept as {Path.GetFileName(backup)}." : "."));

    public void LogReloaded(string path) => Log.Log($"{Path.GetFileName(path)} was changed by another program, so it was reloaded.");

    private void FollowOutside(Game game)
    {
        var (db, tree) = (game.Database, game.Tree);
        bool read = ChangedOutside(db.Path, db.Stamp, FileStamp.Of(db.Path, db.Under), db.Dirty) && Reloaded(game, game.ReloadDatabase, db.Path);
        read |= ChangedOutside(tree.Path, tree.Stamp, FileStamp.Of(tree.Path, tree.Under), tree.Dirty) && Reloaded(game, game.ReloadTree, tree.Path);
        if (read) Reindex([]);
        if (Translation is { } language) FollowTranslation(language);
        if (Save is not { } save || !ChangedOutside(save.Path, save.Stamp, FileStamp.Of(save.Path), save.Dirty) || ReadSave(save.Path) is not { } fresh) return;
        Save = fresh;
        SaveVersion++;
        LogReloaded(save.Path);
    }

    public void FollowTranslation(Translation language)
    {
        var loaded = language.Loaded();
        if (loaded.Count == 0) return;
        var stamps = language.Stamps();
        bool reread = false;
        foreach (var (name, po) in loaded)
        {
            var now = stamps.GetValueOrDefault(name, FileStamp.None);
            if (po == null ? !now.Exists : now == po.Stamp || !ChangedOutside(po.Path, po.Stamp, now, po.Dirty)) continue;
            language.Reread(name);
            LogReloaded(po?.Path ?? language.PathOf(name));
            reread = true;
        }
        if (reread) TranslationVersion++;
    }

    private bool Reloaded(Game game, Action read, string path)
    {
        if (!ReadAgain(game, read, path)) return false;
        LogReloaded(path);
        return true;
    }

    private bool ReadAgain(Game game, Action read, string path)
    {
        try
        {
            read();
            MakeText(game);
            GameVersion++;
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or IndexOutOfRangeException or ArgumentException)
        {
            Log.LogError($"Could not read {Path.GetFileName(path)} again: {ex.Message}");
            return false;
        }
    }

    public bool ReadOnly => Game?.ReadOnly == true;

    public void Guard(Action action, string? tab = null)
    {
        if ((tab == null ? UnsavedMaps() : UnsavedIn(tab)) == 0) action();
        else (AfterUnsaved, UnsavedTab) = (action, tab);
    }

    private readonly Background<GameIndex> _indexer = new();

    public bool IndexBuilding => _indexer.Running;

    public void Frame(bool look)
    {
        Looking = look && Game != null;
        if (Looking) FollowOutside(Game!);
        if (_indexer.TryTake(out var index, out var error)) IndexBuilt(index, error);
        else if (_indexer.Progress is var (done, total)) ShowProgress(_indexer, done, total, "Reading maps");
        if (Game is not { } game || Index is not { } indexed) return;
        if (!_indexer.Running && indexed.ManiacLoops != game.Runtime.ManiacLoops) Reindex([]);
        MakeGraph(game, indexed);
    }

    private readonly Background<MapGraph> _grapher = new();
    private (GameIndex Index, int Version)? _graphFor;

    private void MakeGraph(Game game, GameIndex index)
    {
        int version = GameVersion;
        if (_graphFor is not { } making || !ReferenceEquals(making.Index, index) || making.Version != version)
        {
            var snapshot = GameSnapshot.Take(game);
            (_graphFor, making, GraphFailed) = ((index, version), (index, version), false);
            _grapher.Start((cancel, _) => MapGraph.Build(snapshot, index, cancel));
        }
        if (!_grapher.TryTake(out var graph, out var error)) return;
        if (graph != null) (Graph, GraphIndex) = (graph, making.Index);
        else
        {
            GraphFailed = true;
            Log.LogError("Could not make the map graph: " + error);
        }
    }

    private object? _progressBy;
    private (int Done, int Total) _progressShown;

    public void ShowProgress(object by, int done, int total, string label)
    {
        if (ReferenceEquals(_progressBy, by) && _progressShown == (done, total)) return;
        (_progressBy, _progressShown) = (by, (done, total));
        Log.SetProgress(total == 0 ? 100 : done * 100.0 / total, done, total, 0, 0, label);
    }

    public void EndProgress(object by)
    {
        if (!ReferenceEquals(_progressBy, by)) return;
        _progressBy = null;
        Log.ClearProgress();
    }

    public void SaveChanged() => SaveVersion++;

    private PageOverlay? _pages;
    private int _pagesSave;

    public PageOverlay Pages
    {
        get
        {
            IPageState under = Settings.PagesFromSave && Save is { } save ? save : Game!.Database.NewGame;
            if (_pages == null || !ReferenceEquals(_pages.Under, under) || _pagesSave != SaveVersion)
                (_pages, _pagesSave) = (_pages?.On(under) ?? new PageOverlay(under), SaveVersion);
            return _pages;
        }
        set
        {
            _pages = value;
            try { Data.WriteConditions(value.Facts); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.LogError($"Could not save the conditions: {ex.Message}"); }
        }
    }

    public bool OpenGame(string folder, bool readOnly = false)
    {
        folder = folder.Trim().Trim('"');
        if (folder.Length == 0) return false;
        try
        {
            var game = Lcf.Game.Open(folder, Settings.CodePage, readOnly);
            string key = GameIdentity.KeyOf(game, AppContext.BaseDirectory);
            var data = new GameData(AppContext.BaseDirectory, key);
            if (Settings.Experiment("contributions") && ContributionsTab.DeltaOf(data) is { } delta)
            {
                if (Directory.Exists(delta)) game = Lcf.Game.Open(folder, Settings.CodePage, readOnly, [delta]);
                else Log.LogWarning($"The {Words.Delta} folder {delta} is missing, so the game opened without collaboration mode.");
            }
            CloseGame();
            Game = game;
            GameKey = key;
            Data = data;
            data.Use(game);
            game.Players = data.ReadPlayers();
            _pages = PageOverlay.From(game.Database.NewGame, data.ReadConditions());
            Numbers = new NumberAllocator();
            if (game.Delta != null)
                try { PlayFolder.Seed(game, data.Play(game.Folder)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.LogWarning($"Could not copy the saves to play with: {ex.Message}"); }
            Profile = GameProfiles.Of(game);
            Translation = null;
            if (Settings.Language.Length > 0 &&
                Lcf.Translation.Folders(game).FirstOrDefault(f => Path.GetFileName(f) == Settings.Language) is { } language)
                Translation = Lcf.Translation.Of(game, language);
            MakeText(game);
            TranslationVersion++;
            if (!string.Equals(Settings.GameFolder, game.Folder, StringComparison.OrdinalIgnoreCase))
            {
                Playtest.Forget(Settings);
                MapsTab.Forget(Settings);
            }
            Settings.GameFolder = game.Folder;
            Settings.Remember(game.Folder);
            GameVersion++;
            Log.Log($"Opened {LogText.White(game.Title)}: {Words.Counted(game.MapFiles.Count, "map")}, {Words.Counted(game.Database.SwitchCount, "switch")}, " +
                    $"{Words.Counted(game.Database.VariableCount, "variable")}, {Words.Counted(game.Database.CommonEvents.Count, "common event")}, " +
                    $"code page {game.Encoding.CodePage}, RPG Maker {(game.Database.Is2003 ? "2003" : "2000")}" +
                    (readOnly ? ", read-only" : "") + (game.Delta is not { } layer ? "." : readOnly ? $", with the {Words.Delta} folder {layer} on top." : $", saving changes to the {Words.Delta} folder {layer}."));
            _readAll = true;
            BuildIndex(game);
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException
                                       or NotSupportedException)
        {
            Log.LogError($"Could not open {folder}: {ex.Message}");
            return false;
        }
    }

    public void CloseGame()
    {
        _indexer.Cancel();
        _grapher.Cancel();
        EndProgress(_indexer);
        (Graph, GraphIndex, _graphFor, GraphFailed) = (null, null, null, false);
        Game = null;
        GameKey = "";
        _readAll = true;
        _changedMaps.Clear();
        _told.Clear();
        Asks.Clear();
        Text = null;
        Index = null;
        Save = null;
        _pages = null;
        Translation = null;
        Profile = GameProfile.Unknown;
        Previews.Clear();
        StopSounds();
        GameVersion++;
        SaveVersion++;
    }

    public void ReloadDatabase()
    {
        if (Game is { } game && ReadAgain(game, game.ReloadDatabase, game.Database.Path)) Log.Log("Reverted the database to its saved file.");
    }

    public void GameChanged() => GameVersion++;

    public void SetStart(int who, int map, int x, int y)
    {
        if (ReadOnly || Game is not { } game || game.Tree.StartOf(who) == (map, x, y)) return;
        game.Tree.SetStartOf(who, map, x, y);
        Log.Log(who == 0 ? $"New games now start on map {map:0000} at ({x}, {y})."
                         : $"The {MapTree.VehicleNames[who - 1].ToLowerInvariant()} now starts on map {map:0000} at ({x}, {y}).");
        WriteTree(game);
    }

    public void WriteTree(Game game, bool force = false)
    {
        if (!game.Tree.Dirty) return;
        try
        {
            LogSaved(game.Tree.Path, game.Tree.Save(Settings.SaveBackups, force));
            GameChanged();
        }
        catch (FileChangedException ex) when (!force)
        {
            AskOverwrite(ex, () =>
            {
                if (ReferenceEquals(Game, game)) WriteTree(game, force: true);
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.LogError($"Could not save the map tree: {ex.Message}");
        }
    }

    public string SaveFolder(Game game) => game.Delta == null ? game.Folder : Data.Play(game.Folder);

    private string? Root(Game game)
    {
        if (game.Delta == null) return game.Folder;
        string folder = Data.Play(game.Folder);
        try
        {
            PlayFolder.Sync(game, folder);
            return folder;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.LogError($"Could not put the game and its {Words.Delta} folder together to play: {ex.Message}");
            return null;
        }
    }

    public void Play((int Map, int X, int Y)? at, bool testMode)
    {
        if (Playing() is not var (game, root, player, own)) return;
        bool easy = player != null;
        if (!easy && (at != null || !File.Exists(own)))
        {
            Log.LogWarning(at != null ? "Starting on a chosen square needs EasyRPG Player. Put Player.exe in the game folder, or choose it in Settings under Game files."
                                      : "There is no EasyRPG Player or RPG_RT.exe to start the game with. Put Player.exe in the game folder, or choose it in Settings under Game files.");
            return;
        }
        if (Playtest.Arguments(this, game, easy, at, testMode, root, out string folder, out string problem) is not { } arguments)
        {
            Log.LogWarning(problem);
            return;
        }
        if (UnsavedMaps() > 0) Log.LogWarning("The game runs from its saved files, so unsaved changes aren't included.");
        Launch(player, own, root, folder, arguments, command => $"Started {command}");
    }

    private (Game Game, string Root, string? Player, string Own)? Playing() =>
        Game is { } game && Root(game) is { } root ? (game, root, Playtest.Player(this, game), Path.Combine(root, "RPG_RT.exe")) : null;

    private void Launch(string? player, string own, string root, string project, IEnumerable<string> arguments, Func<string, string> started)
    {
        var start = new System.Diagnostics.ProcessStartInfo(player ?? own)
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            RedirectStandardError = true
        };
        bool beside = player == null || string.Equals(Path.GetDirectoryName(player), Path.TrimEndingDirectorySeparator(project), StringComparison.Ordinal);
        foreach (string argument in beside ? arguments : ["--project-path", project, .. arguments])
            start.ArgumentList.Add(argument);

        try
        {
            var proc = System.Diagnostics.Process.Start(start);
            if (proc is null)
            {
                Log.LogError($"Could not start {start.FileName}: process handle was null.");
                return;
            }

            string cmd = $"{Path.GetFileName(start.FileName)} {string.Join(' ', start.ArgumentList)}";
            Log.Log(started(cmd));

            _ = Task.Run(async () =>
            {
                using (proc)
                {
                    string stderr = await proc.StandardError.ReadToEndAsync();
                    await proc.WaitForExitAsync();
                    if (proc.ExitCode != 0)
                        Log.LogError($"{Path.GetFileName(start.FileName)} exited with code {proc.ExitCode}.{(string.IsNullOrWhiteSpace(stderr) ? "" : $" {stderr.Trim()}")}");
                }
            });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            Log.LogError($"Could not start {start.FileName}: {ex.Message}");
        }
    }

    public void BattleTest(int troop)
    {
        if (Playing() is not var (game, root, player, own)) return;
        bool easy = player != null;
        if (!easy && !File.Exists(own))
        {
            Log.LogWarning("There is no EasyRPG Player or RPG_RT.exe to run the battle test with. Put Player.exe in the game folder, or choose it in Settings under Game files.");
            return;
        }
        List<string> arguments = easy ? ["--battle-test", troop.ToString()] : ["BattleTest", "HideTitle", Settings.PlayFullscreen ? "FullScreen" : "Window", troop.ToString()];
        if (game.Database.Is2003)
        {
            var system = game.Database.Single(DbSections.System);
            var def = LcfSchema.Struct("System");
            if (LcfValue.Int(system, def.Field("battletest_terrain")!, true) > 0)
                foreach (string key in (string[])["battletest_formation", "battletest_condition", "battletest_terrain"])
                    arguments.Add(LcfValue.Int(system, def.Field(key)!, true).ToString());
        }
        if (easy) arguments.Add(Settings.PlayFullscreen ? "--fullscreen" : "--window");
        if (easy && Translation is { } language) arguments.AddRange(["--language", language.Code]);
        Launch(player, own, root, root, arguments,
               command => $"Started a battle test with troop {troop:0000} {LogText.White(Term(game.Database.Name(DbSections.Troops, troop)))} ({command}).");
    }

    private readonly HashSet<int> _changedMaps = [];
    private bool _readAll = true;

    public void Reindex()
    {
        _readAll = true;
        if (Game is { } game) BuildIndex(game);
    }

    public void Reindex(IEnumerable<int> maps)
    {
        _changedMaps.UnionWith(maps);
        if (Game is { } game) BuildIndex(game);
    }

    private void BuildIndex(Game game)
    {
        var snapshot = GameSnapshot.Take(game);
        var before = _readAll ? null : Index;
        int[] changed = [.. _changedMaps];
        _indexer.Start((cancel, progress) =>
        {
            var index = GameIndex.Update(snapshot, before, changed, (done, total) => progress(done, total), cancel);
            Helper.ReclaimMemory();
            return index;
        });
    }

    private void IndexBuilt(GameIndex? index, Exception? error)
    {
        EndProgress(_indexer);
        if (error != null)
        {
            Log.LogError("Could not read the maps: " + error);
            return;
        }
        if (index == null || Game == null) return;
        (_readAll, Index) = (false, index);
        _changedMaps.Clear();
        GameVersion++;
        Log.Log($"Read {Words.Counted(index.MapCount, "map")}: {Words.Counted(index.EventCount, "event")}, {Words.Counted(index.CommandCount, "command")}.");
        if (index.Failed.Count > 0)
            Log.LogWarning($"{index.Failed.Count} maps could not be read: {string.Join(", ", index.Failed.Take(8).Select(f => f.ToString("0000")))}" +
                           (index.Failed.Count > 8 ? "..." : ""));
    }

    public bool OpenSave(string path)
    {
        if (Game == null || ReadSave(path) is not { } save) return false;
        Save = save;
        Settings.SaveFile = path;
        SaveVersion++;
        Log.Log($"Opened {LogText.White(Path.GetFileName(path))}: {Term(save.HeroName)} level {save.HeroLevel}, " +
                $"{save.Switches.Count(on => on)} switches on, on map {save.MapId:0000} at ({save.X}, {save.Y}).");
        return true;
    }

    private SaveFile? ReadSave(string path)
    {
        try { return SaveFile.Load(path, Game!.Encoding); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or IndexOutOfRangeException)
        {
            Log.LogError($"Could not open {Path.GetFileName(path)}: {ex.Message}");
            return null;
        }
    }

    public void CloseSave()
    {
        Save = null;
        SaveVersion++;
    }

    public bool WriteSave(string? path = null, bool force = false)
    {
        if (Save is not { } save) return false;
        path ??= save.Path;
        try
        {
            if (ReadOnly) throw new ReadOnlyGameException();
            LogSaved(path, save.Write(path, Settings.SaveBackups, force));
            SaveVersion++;
            return true;
        }
        catch (FileChangedException ex) when (!force)
        {
            AskOverwrite(ex, () =>
            {
                if (ReferenceEquals(Save, save)) WriteSave(path, force: true);
            });
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.LogError($"Could not save {Path.GetFileName(path)}: {ex.Message}");
            return false;
        }
    }
}
