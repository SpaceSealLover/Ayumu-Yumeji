using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal interface ITab
{
    string Title { get; }
    void Draw();
    void Frame() { }
    bool Available => true;
    int Unsaved => 0;
    IEnumerable<string> UnsavedFiles => [];
    void SaveAll() { }
    void Discard() { }
    void Dispose() { }
}

internal sealed partial class MainWindow
{
    private readonly RuntimeContext _runtime;
    private readonly AppSettings _settings;
    private readonly string _configDir;
    private readonly Workspace _work;
    private readonly JumpTo _jumpTo = new();
    private readonly ITab[] _tabs;

    private int _activeTab;
    private readonly MapsTab _maps;
    private readonly MapMusic _mapMusic = new();

    private bool OnMaps => !_settingsOpen && !_explorerOpen && ReferenceEquals(_tabs[_activeTab], _maps);

    private bool OnYume2kki => !_settingsOpen && !_explorerOpen && _tabs[_activeTab] is Yume2kkiTab;
    private string _restoreTab = "";
    private bool _settingsOpen;
    private const string SettingsTab = "Settings";
    private readonly ExplorerTab _explorer;
    private bool _explorerOpen;
    private float _settingsTabWidth;
    private float _bottomPanelHeight;
    private readonly bool _keepState;

    internal bool Loading => _work.IndexBuilding;

    internal bool RoundedCorners => _settings.RoundedCorners;

    public MainWindow(RuntimeContext runtime, AppSettings settings, string configDir, bool keepState = true, bool readOnly = false)
    {
        _keepState = keepState;
        _runtime = runtime;
        _settings = settings;
        UI.DialogSizes = settings.DialogSizes;
        UI.Sorts = settings.TableSorts;
        _configDir = configDir;
        _work = new Workspace(settings, runtime.Log);
        Lcf.Rtp.Override2000 = settings.RtpFolder2000.Trim();
        Lcf.Rtp.Override2003 = settings.RtpFolder2003.Trim();
        ApplyPerformance();
        _tabs =
        [
            new GameTab(_work),
            _maps = new MapsTab(_work),
            new SearchTab(_work),
            new DatabaseTab(_work),
            new ContributionsTab(_work),
            new ProblemsTab(_work),
            new EffectsTab(_work),
            new SaveTab(_work),
            new TranslationTab(_work),
            new Yume2kkiTab(_work),
            _explorer = new ExplorerTab(_work, configDir),
        ];
        _work.UnsavedMaps = () =>
        {
            int unsaved = 0;
            foreach (var tab in _tabs) unsaved += tab.Unsaved;
            return unsaved;
        };
        _work.UnsavedIn = title => Array.Find(_tabs, tab => tab.Title == title)?.Unsaved ?? 0;
        _work.IsCenter = _explorer.IsCenter;
        _work.SetCenter = _explorer.SetCenter;
        _work.IsDebugRoom = _explorer.IsDebugRoom;
        _work.SetDebugRoom = _explorer.SetDebugRoom;
        _work.Marks = _explorer.Marks;
        _work.KeepingMarks = _explorer.KeepingMarks;

        _bottomPanelHeight = settings.BottomPanelHeight;
        int saved = Array.FindIndex(_tabs, tab => tab.Title == settings.ActiveTab);
        if (saved >= 0) _activeTab = saved;
        if (saved >= 0 || settings.ActiveTab == SettingsTab) _restoreTab = settings.ActiveTab;
        _settingsSection = settings.SettingsSection;
        _savedText = settings.ToToml();

        _runtime.Log.Levels = LogLevel.Mask(settings.LogLevels);
        _runtime.Log.DebugAreas = DebugArea.Mask(settings.DebugAreas);
        _runtime.Log.LineLogged += OnLineLogged;
        Logger.Log(LogText.Color(AppInfo.NameAndVersion, "#00C3FF"));
        foreach (string note in ConfigToml.TakeNotes()) _incoming.Enqueue((LogLevel.PrefixWarning, note));

        if (settings.GameFolder.Length > 0 && Lcf.Game.LooksLikeGame(settings.GameFolder))
        {
            if (_work.OpenGame(settings.GameFolder, readOnly) && settings.SaveFile.Length > 0 && File.Exists(settings.SaveFile) &&
                SameFolder(Path.GetDirectoryName(settings.SaveFile), settings.GameFolder))
                _work.OpenSave(settings.SaveFile);
        }
        else Logger.Log("Open the " + LogText.White("Game") + " tab and pick an RPG Maker 2000 or 2003 game folder.");
    }

    internal void Ask(StartOptions options)
    {
        var asks = _work.Asks;
        if (options.Event > 0 && _settings.MapId > 0) asks.Put(new MapTarget(_settings.MapId, -1, -1, options.Event));
        if (options.Scan) asks.Put(new ScanAsk());
        if (options.Zoom > 0f) asks.Put(new ZoomAsk(Math.Clamp(options.Zoom, 0.125f, 8f)));
        if (options.Pane != null) asks.Put(new PaneAsk(options.Pane));
        if (options.Section != null) asks.Put(new SectionAsk(options.Section));
        if (options.Command > 0) asks.Put(new CommandAsk(options.Command - 1));
    }

    internal bool Closing { get; private set; }

    internal void AskToClose() => _work.Guard(() => Closing = true);

    private const string UnsavedPopup = "Unsaved changes";
    private readonly List<string> _unsavedFiles = [];
    private bool _saveFailed;

    private void DrawUnsavedMaps()
    {
        if (_work.AfterUnsaved != null && !ImGui.IsPopupOpen(UnsavedPopup))
        {
            _saveFailed = false;
            ImGui.OpenPopup(UnsavedPopup);
        }
        if (!UI.BeginDialog(UnsavedPopup)) return;
        if (_work.AfterUnsaved is not { } then)
        {
            ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
            return;
        }
        bool Asked(ITab tab) => _work.UnsavedTab == null || tab.Title == _work.UnsavedTab;
        FillUnsaved(Asked);
        int count = _unsavedFiles.Count;
        if (count == 0)
        {
            Go();
            ImGui.EndPopup();
            return;
        }
        ImGui.TextUnformatted(count == 1 ? "1 file has unsaved changes:" : $"{count} files have unsaved changes:");
        UI.DialogList(_unsavedFiles);
        if (_saveFailed) UI.ColoredText(UI.Red, "Some files could not be saved. The log says why.");
        ImGui.Spacing();
        void Go()
        {
            _work.AfterUnsaved = null;
            ImGui.CloseCurrentPopup();
            then();
        }
        if (!_work.ReadOnly && Theme.PrimaryButton(count == 1 ? "Save###save_unsaved" : "Save all###save_unsaved", UI.DialogButton))
        {
            int left = 0;
            foreach (var tab in _tabs)
            {
                if (!Asked(tab)) continue;
                tab.SaveAll();
                left += tab.Unsaved;
            }
            if (left == 0) Go();
            else _saveFailed = true;
        }
        if (!_work.ReadOnly) ImGui.SameLine();
        if (ImGui.Button("Discard changes"))
        {
            foreach (var tab in _tabs)
                if (Asked(tab)) tab.Discard();
            Go();
        }
        ImGui.SameLine();
        if (UI.CancelButton()) _work.AfterUnsaved = null;
        DrawChanged();
        ImGui.EndPopup();
    }

    private void FillUnsaved(Func<ITab, bool> asked)
    {
        _unsavedFiles.Clear();
        foreach (var tab in _tabs)
            if (asked(tab)) _unsavedFiles.AddRange(tab.UnsavedFiles);
    }

    private const string ChangedPopup = "File changed";
    private readonly List<string> _changedFiles = [];

    private void DrawChanged()
    {
        var changes = _work.Changed;
        if (changes.Count == 0) return;
        if (!ImGui.IsPopupOpen(ChangedPopup)) ImGui.OpenPopup(ChangedPopup);
        if (!UI.BeginDialog(ChangedPopup)) return;
        int over = 0;
        bool backed = _settings.SaveBackups > 0;
        _changedFiles.Clear();
        foreach (var (change, _, kept) in changes)
        {
            string name = Path.GetFileName(change.FilePath);
            _changedFiles.Add(change.Deleted ? $"{name} (deleted)" : name);
            if (change.Deleted) continue;
            over++;
            backed &= kept;
        }
        bool one = changes.Count == 1, deleted = over < changes.Count;
        if (one) ImGui.TextUnformatted(changes.Peek().Change.Message);
        else
        {
            ImGui.TextUnformatted($"{changes.Count} files were {(over == 0 ? "deleted" : deleted ? "changed or deleted" : "changed")} by another program after they were opened here:");
            UI.DialogList(_changedFiles);
        }
        ImGui.TextUnformatted(over == 0 ? (one ? "Save it again?" : "Save them again?") : !deleted ? (one ? "Save over it?" : "Save over them?") : "Save them anyway?");
        if (backed && over > 0) UI.ColoredText(UI.Gray, over == 1 ? "The other program's version is kept as a backup." : "The other program's versions are kept as backups.");
        ImGui.Spacing();
        Action[]? then = null;
        bool answered = false;
        string save = over == 0 ? "Save" : !deleted ? (one ? "Save over it" : "Save over them") : "Save anyway";
        if (Theme.DangerButton(save, new Vector2(MathF.Max(UI.DialogButton.X, UI.ButtonWidth(save)), 0f)))
            (then, answered) = ([.. changes.Select(change => change.Overwrite)], true);
        ImGui.SameLine();
        answered |= UI.CancelButton();
        ImGui.SetItemDefaultFocus();
        if (answered)
        {
            changes.Clear();
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndPopup();
        if (then != null)
            foreach (var overwrite in then) overwrite();
    }

    private static bool SameFolder(string? a, string b) =>
        a != null && string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'),
                                   StringComparison.OrdinalIgnoreCase);

    public void OnShutdown()
    {
        try
        {
            CaptureState();
            SaveSettings(wait: true);
        }
        catch (Exception ex) { Logger.LogWarning("Could not save window state: " + ex.Message); }
        _work.CloseGame();
        foreach (var tab in _tabs)
        {
            try { tab.Dispose(); }
            catch (Exception ex) { Logger.LogWarning($"Could not close the {tab.Title} tab: {ex.Message}"); }
        }
        _runtime.Log.LineLogged -= OnLineLogged;
    }

    private static bool BeginRestorableTab(string label, ref string restore)
    {
        var flags = label == restore ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
        bool open = ImGui.BeginTabItem(label, ref Unsafe.NullRef<bool>(), flags);
        if (flags != ImGuiTabItemFlags.None) restore = "";
        return open;
    }

    private void Advance(SoundPlayer player)
    {
        string heard = player.Path;
        if (player.Update(ImGui.GetTime()) is { } why) _runtime.Log.LogError($"Could not play {Path.GetFileName(heard)}: {why}");
    }

    private bool _refocused;
    private long _lookedAt;

    internal void Refocused() => _refocused = true;

    private bool LooksOutside()
    {
        long now = Environment.TickCount64;
        if (ImGui.IsAnyItemActive() || ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel) ||
            !(_refocused || (now - _lookedAt >= LookEveryMs && !ImGui.IsAnyMouseDown()))) return false;
        (_refocused, _lookedAt) = (false, now);
        return true;
    }

    private const long LookEveryMs = 1000;

    public void Draw()
    {
        _work.Frame(LooksOutside());
        foreach (var tab in _tabs) tab.Frame();
        DrainLog();
        Texture.Collect();
        SoundPlayer.Master = _settings.Volume;
        Advance(_work.Sounds);
        Advance(_work.Effects);
        _mapMusic.Update(_work, OnMaps ? _maps.OpenMap : null, _settings.PlayMapMusic);
        UI.ShowHelp = _settings.HelpPopups;
        Lcf.Words.SaysPatch = _settings.SayPatch;
        Glyphs.Use(_settings.ButtonGlyphs);

        if (_work.Asks.Take(out TabAsk asked))
        {
            string wanted = asked.Title;
            int index = Array.FindIndex(_tabs, tab => tab.Title == wanted);
            if (index >= 0)
            {
                _restoreTab = wanted;
                if (_tabs[index] != _explorer) _activeTab = index;
                (_settingsOpen, _explorerOpen) = (false, false);
            }
        }
        if (!ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel))
        {
            if (ImGuiP.IsKeyChordPressed((int)(ImGuiKey.ModCtrl | ImGuiKey.PageDown), ImGuiInputFlags.Repeat)) StepTab(1);
            else if (ImGuiP.IsKeyChordPressed((int)(ImGuiKey.ModCtrl | ImGuiKey.PageUp), ImGuiInputFlags.Repeat)) StepTab(-1);
        }

        var vp = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(vp.WorkPos);
        ImGui.SetNextWindowSize(vp.WorkSize);
        ImGui.Begin("##main",
            ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoBringToFrontOnFocus | ImGuiWindowFlags.NoSavedSettings);

        var avail = ImGui.GetContentRegionAvail();

        const float minTop = 160f;
        const float minBottom = 96f;
        float maxBottom = MathF.Max(minBottom, avail.Y - minTop);
        if (_bottomPanelHeight <= 0f)
            _bottomPanelHeight = MathF.Max(120f, vp.WorkSize.Y * 0.18f);
        _bottomPanelHeight = Math.Clamp(_bottomPanelHeight, minBottom, maxBottom);
        bool showLog = _settings.ShowLog;
        var progress = _runtime.Log.GetProgress();
        float row = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.Y;
        float bottom = showLog ? _bottomPanelHeight : row * (progress.visible ? 2 : 1);

        ImGui.BeginChild("##tabs_container", new Vector2(0, avail.Y - bottom), ImGuiChildFlags.None,
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        DrawTabRow();
        DrawOpenTab();
        ImGui.EndChild();

        if (showLog) DrawBottomSplitter(minBottom, maxBottom);
        DrawBottomPanel(showLog, progress);
        DrawUnsavedMaps();
        if (!ImGui.IsPopupOpen(UnsavedPopup)) DrawChanged();
        _jumpTo.Draw(_work);
        ImGui.End();
        DrawFocusFrame();
        DrawSwitcher();
        SaveStateWhenChanged();
    }

    private string ShownTitle => _settingsOpen ? SettingsTab : _explorerOpen ? _explorer.Title : _tabs[_activeTab].Title;

    private const float SwitcherListDelay = 0.15f;

    private unsafe void DrawSwitcher()
    {
        var context = ImGui.GetCurrentContext();
        var list = ImGui.GetForegroundDrawList();
        var shown = context.NavWindowingTargetAnim;
        if (!shown.IsNull && shown.Active && context.NavWindowingHighlightAlpha > 0f)
            list.AddOutline(shown.Pos, shown.Pos + shown.Size, ImGui.GetColorU32(Theme.Focus with { W = context.NavWindowingHighlightAlpha }), 2f, shown.WindowRounding);
        var target = context.NavWindowingTarget;
        if (target.IsNull) return;
        var overlay = ImGuiP.FindWindowByName("##NavWindowingOverlay");
        if (!overlay.IsNull) overlay.HiddenFramesForRenderOnly = 2;
        if (context.NavWindowingTimer < SwitcherListDelay) return;
        var rows = new List<(string Label, bool Picked)>();
        var order = context.WindowsFocusOrder;
        for (int i = order.Size - 1; i >= 0; i--)
        {
            var window = order[i];
            if (!ImGuiP.IsWindowNavFocusable(window)) continue;
            string name = Marshal.PtrToStringUTF8((nint)window.Name) ?? "";
            if (name.IndexOf("##", StringComparison.Ordinal) is >= 0 and int hidden) name = name[..hidden];
            rows.Add((name.Length > 0 ? name : ShownTitle, window.Handle == target.Handle));
        }
        if (rows.Count == 0) return;
        var style = ImGui.GetStyle();
        float line = ImGui.GetTextLineHeightWithSpacing(), pad = style.WindowPadding.X, inner = style.FramePadding.X, gap = style.ItemSpacing.Y;
        Vector2 size = new(MathF.Round(rows.Max(row => ImGui.CalcTextSize(row.Label).X) + (pad + inner) * 2f), MathF.Round(rows.Count * line + pad * 2f - gap));
        var viewport = ImGui.GetMainViewport();
        Vector2 center = viewport.Pos + viewport.Size * 0.5f, min = new(MathF.Round(center.X - size.X * 0.5f), MathF.Round(center.Y - size.Y * 0.5f)), max = min + size;
        list.AddRectFilled(min, max, ImGui.GetColorU32(ImGuiCol.PopupBg), style.PopupRounding);
        list.AddOutline(min, max, ImGui.GetColorU32(ImGuiCol.Border), 1f, style.PopupRounding);
        float top = min.Y + pad - gap * 0.5f;
        foreach (var (label, picked) in rows)
        {
            if (picked) list.AddRectFilled(new Vector2(min.X + 1f, MathF.Round(top)), new Vector2(max.X - 1f, MathF.Round(top + line)), ImGui.GetColorU32(ImGuiCol.Header));
            list.AddText(new Vector2(min.X + pad + inner, MathF.Round(top + gap * 0.5f)), ImGui.GetColorU32(ImGuiCol.Text), label);
            top += line;
        }
    }

    private static void DrawFocusFrame()
    {
        var context = ImGui.GetCurrentContext();
        if (!context.NavCursorVisible || !context.NavWindowingTarget.IsNull) return;
        var window = context.NavWindow;
        if (window.IsNull) return;
        var list = ImGui.GetForegroundDrawList();
        uint color = ImGui.GetColorU32(Theme.Focus);
        if (context.NavId == 0)
        {
            var pane = window.OuterRectClipped;
            if ((window.Flags & ImGuiWindowFlags.ChildWindow) != 0) list.AddOutline(pane.Min, pane.Max, color);
            return;
        }
        if (!context.NavIdIsAlive) return;
        var rect = ImGuiP.WindowRectRelToAbs(window, window.NavRectRel[context.NavLayer == ImGuiNavLayer.Main ? 0 : 1]);
        var clip = window.InnerClipRect;
        list.PushClipRect(clip.Min - Vector2.One, clip.Max + Vector2.One, false);
        Vector2 min = new(MathF.Floor(rect.Min.X) - 1f, MathF.Floor(rect.Min.Y) - 1f), max = new(MathF.Ceiling(rect.Max.X) + 1f, MathF.Ceiling(rect.Max.Y) + 1f);
        list.AddOutline(min, max, color, rounding: ImGui.GetStyle().FrameRounding);
        list.PopClipRect();
    }

    private void DrawTabRow()
    {
        var style = ImGui.GetStyle();
        var rowStart = ImGui.GetCursorPos();
        var rowScreen = ImGui.GetCursorScreenPos();
        float full = ImGui.GetContentRegionAvail().X;

        uint separator = ImGui.GetColorU32(ImGuiCol.TabSelected);
        float settingsWidth = _settingsTabWidth > 0f
            ? _settingsTabWidth
            : ImGui.CalcTextSize(SettingsTab).X + ImGui.CalcTextSize(_explorer.Title).X + style.FramePadding.X * 4f + style.ItemInnerSpacing.X + 2f;

        string restoreRight = "";
        if (_restoreTab == SettingsTab || _restoreTab == _explorer.Title)
        {
            (_settingsOpen, _explorerOpen) = (_restoreTab == SettingsTab, _restoreTab != SettingsTab);
            (restoreRight, _restoreTab) = (_restoreTab, "");
        }

        bool showing = _settingsOpen || _explorerOpen;
        if (showing) PushUnselected();

        float barWidth = MathF.Max(1f, full - settingsWidth);
        float lineY = rowScreen.Y + ImGui.GetFrameHeight() - 1f;

        ImGui.BeginChild("##page_tabs", new Vector2(barWidth, ImGui.GetFrameHeight()),
            ImGuiChildFlags.NavFlattened, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (ImGui.BeginTabBar("##pages"))
        {
            bool restoring = _restoreTab.Length > 0;
            int shown = -1, pressed = -1;
            for (int i = 0; i < _tabs.Length; i++)
            {
                if (!_tabs[i].Available || _tabs[i] == _explorer) continue;
                bool open = BeginRestorableTab(_tabs[i].Title, ref _restoreTab);
                if (ImGui.IsItemActivated()) (_settingsOpen, _explorerOpen, pressed) = (false, false, i);
                if (!open) continue;
                shown = i;
                ImGui.EndTabItem();
            }
            ImGui.EndTabBar();
            if (pressed >= 0) _activeTab = pressed;
            else if (shown >= 0 && !(restoring && _restoreTab.Length == 0)) _activeTab = shown;
        }
        Underline(rowScreen.X, barWidth, lineY, separator);
        ImGui.EndChild();
        if (showing) ImGui.PopStyleColor(2);
        float rowEnd = ImGui.GetCursorPosY();

        ImGui.SetCursorPos(new Vector2(rowStart.X + full - settingsWidth, rowStart.Y));

        if (!showing) PushUnselected();
        if (ImGui.BeginTabBar("##settings_bar"))
        {
            float barLeft = ImGui.GetCursorScreenPos().X;
            bool open = BeginRestorableTab(_explorer.Title, ref restoreRight);
            if (ImGui.IsItemActivated()) (_settingsOpen, _explorerOpen) = (false, true);
            if (open) ImGui.EndTabItem();
            open = BeginRestorableTab(SettingsTab, ref restoreRight);
            _settingsTabWidth = ImGui.GetItemRectMax().X - barLeft;
            if (ImGui.IsItemActivated()) (_settingsOpen, _explorerOpen) = (true, false);
            if (open) ImGui.EndTabItem();
            ImGui.EndTabBar();
        }
        if (!showing) ImGui.PopStyleColor(2);

        Underline(rowScreen.X, full, lineY, separator);

        ImGui.SetCursorPos(new Vector2(rowStart.X, rowEnd));
    }

    private static void Underline(float x, float width, float y, uint color) =>
        ImGui.GetWindowDrawList().AddHLine(y, x, x + width, color, MathF.Max(1f, ImGui.GetStyle().TabBarBorderSize));

    private void DrawOpenTab()
    {
        if (_settingsOpen)
        {
            ImGui.BeginChild("##scroll_settings");
            DrawSettingsTab();
            ImGui.EndChild();
            return;
        }
        var tab = _explorerOpen ? _explorer : _tabs[Math.Clamp(_activeTab, 0, _tabs.Length - 1)];
        if (!tab.Available) tab = _tabs[0];
        tab.Draw();
    }

    private static void PushUnselected()
    {
        ImGui.PushStyleColor(ImGuiCol.TabSelected, ImGui.GetColorU32(ImGuiCol.Tab));
        ImGui.PushStyleColor(ImGuiCol.TabSelectedOverline, 0u);
    }

    private void StepTab(int by)
    {
        var row = new List<string>(_tabs.Length + 1);
        foreach (var tab in _tabs)
            if (tab.Available && tab != _explorer) row.Add(tab.Title);
        row.Add(_explorer.Title);
        row.Add(SettingsTab);
        string shown = _settingsOpen ? SettingsTab : _explorerOpen ? _explorer.Title : _tabs[_activeTab].Title;
        string wanted = row[((Math.Max(0, row.IndexOf(shown)) + by) % row.Count + row.Count) % row.Count];
        _restoreTab = wanted;
        int index = Array.FindIndex(_tabs, tab => tab.Title == wanted);
        if (index >= 0 && _tabs[index] != _explorer) _activeTab = index;
        (_settingsOpen, _explorerOpen) = (false, false);
    }

    private void DrawBottomSplitter(float minBottom, float maxBottom)
    {
        const float thickness = 6f;
        float moved = UI.Splitter("##bottom_splitter", new Vector2(ImGui.GetContentRegionAvail().X, thickness), sideBySide: false, wholeLine: false);
        _bottomPanelHeight = Math.Clamp(_bottomPanelHeight - moved, minBottom, maxBottom);
    }

    private void DrawBottomPanel(bool showLog,
        (double pct, int done, int total, int failed, int active, string stage, bool visible) p)
    {
        var style = ImGui.GetStyle();
        float apart = style.ItemSpacing.X * 2f;
        var game = _work.Game;
        var save = _work.Save;
        string saved = save == null ? "" : Path.GetFileName(save.Path) + (save.Dirty ? " (unsaved changes)" : "");
        int unsaved = _work.UnsavedMaps();
        if (unsaved > 0 && unsaved != _unsavedShown) (_unsavedShown, _unsavedText) = (unsaved, unsaved == 1 ? "1 file not saved" : $"{unsaved} files not saved");

        const string playBgm = "Play BGM";
        bool music = OnMaps, volume = music || OnYume2kki, playing = _work.AnySoundPlaying;
        string tune = Line(_work.Sounds, ref _musicShown), effect = Line(_work.Effects, ref _effectShown);
        string played = tune.Length > 0 && effect.Length > 0 ? $"{tune}  {effect}" : tune + effect;
        string heard = music ? _mapMusic.FileName : "";

        float sliderW = UI.Em(16f);
        float musicW = !volume ? 0f : sliderW + (playing ? SongWidth(played) : 0f) +
                                      (!music ? 0f : (heard.Length > 0 ? SongWidth(heard) : 0f) +
                                                     ImGui.GetFrameHeight() + style.ItemInnerSpacing.X + ImGui.CalcTextSize(playBgm).X + style.ItemSpacing.X);
        string status = p.visible ? $"{p.stage}  {p.done}/{p.total}" : _work.IndexBuilding ? "Reading maps..." : "";
        float after = (saved.Length > 0 ? apart + UI.TextWidth(saved) : 0f) + (unsaved > 0 ? apart + UI.TextWidth(_unsavedText) : 0f) +
                      (playing ? apart + UI.ButtonWidth(StopLabel) + (volume ? 0f : style.ItemInnerSpacing.X + SongWidth(played)) : 0f) +
                      (status.Length > 0 ? style.ItemSpacing.X + UI.TextWidth(status) : 0f) + (volume ? apart + musicW : 0f);

        ImGui.AlignTextToFramePadding();
        if (game == null) UI.ColoredText(UI.Gray, "No game open");
        else
        {
            ImGui.TextUnformatted(game.Title);
            if (game.ReadOnly)
            {
                ImGui.SameLine();
                UI.ColoredText(UI.Gray, "(read-only)");
            }
            ImGui.SameLine(0, apart);
            if (OnMaps && _maps.Status is { } open)
            {
                ImGui.TextUnformatted(open.Title);
                ImGui.SameLine();
                UI.TextFitted(UI.Gray, open.Facts, after);
            }
            else UI.TextFitted(UI.Gray, game.Delta is { } delta ? $"{game.Folder} + {delta}" : game.Folder, after);
        }
        if (save != null)
        {
            ImGui.SameLine(0, apart);
            UI.ColoredText(save.Dirty ? UI.Yellow : UI.Gray, saved);
        }
        if (unsaved > 0)
        {
            ImGui.SameLine(0, apart);
            UI.ColoredText(UI.Yellow, _unsavedText);
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip))
            {
                FillUnsaved(static _ => true);
                ImGui.BeginTooltip();
                UI.NameLines(_unsavedFiles);
                ImGui.EndTooltip();
            }
        }
        if (playing)
        {
            ImGui.SameLine(0, apart);
            StopSounds();
            if (!volume)
            {
                ImGui.SameLine(0, style.ItemInnerSpacing.X);
                Song(played, ImGui.GetColorU32(ImGuiCol.Text));
            }
        }

        if (status.Length > 0)
        {
            float statusW = ImGui.CalcTextSize(status).X;
            ImGui.SameLine();
            float statusX = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - statusW - (volume ? musicW + style.ItemSpacing.X * 2f : 0f);
            if (statusX > ImGui.GetCursorPosX()) ImGui.SetCursorPosX(statusX);
            if (p.visible) ImGui.TextUnformatted(status);
            else UI.ColoredText(UI.Gray, status);
        }
        if (volume)
        {
            ImGui.SameLine();
            float musicX = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - musicW;
            if (musicX > ImGui.GetCursorPosX()) ImGui.SetCursorPosX(musicX);
            if (playing)
            {
                Song(played, ImGui.GetColorU32(ImGuiCol.Text));
                ImGui.SameLine();
            }
            if (music)
            {
                if (heard.Length > 0)
                {
                    Song(heard, _mapMusic.Heard ? ImGui.GetColorU32(ImGuiCol.Text) : ImGui.GetColorU32(UI.Gray));
                    ImGui.SameLine();
                }
                ImGui.Checkbox(playBgm, ref _settings.PlayMapMusic);
                ImGui.SameLine();
            }
            ImGui.SetNextItemWidth(sliderW);
            ImGui.SliderInt("##map_bgm_volume", ref _settings.Volume, 0, 100, "Volume %d%%");
        }

        if (p.visible) ImGui.ProgressBar((float)(p.pct / 100.0), new Vector2(-1f, 0f));
        if (!showLog)
        {
            _logWasHidden = true;
            return;
        }
        DrawLogPanel();
    }

    private const string StopLabel = "Stop sounds";

    private void StopSounds()
    {
        var style = ImGui.GetStyle();
        if (!ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel))
        {
            if (ImGui.Button(StopLabel)) _work.StopSounds();
            return;
        }
        Vector2 size = new(UI.ButtonWidth(StopLabel), ImGui.GetFrameHeight()), min = ImGui.GetCursorScreenPos(), mouse = ImGui.GetIO().MousePos;
        ImGui.Dummy(size);
        bool over = UI.Inside(mouse, min, min + size);
        var front = ImGui.GetForegroundDrawList();
        front.AddRectFilled(min, min + size, ImGui.GetColorU32(over ? ImGuiCol.ButtonHovered : ImGuiCol.Button), style.FrameRounding);
        front.AddText(min + style.FramePadding, ImGui.GetColorU32(ImGuiCol.Text), StopLabel);
        if (over && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) _work.StopSounds();
    }

    private static void Song(string text, uint color)
    {
        Glyphs.Mark(Glyph.Note, color);
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        ImGui.TextUnformatted(text);
        ImGui.PopStyleColor();
    }

    private static float SongWidth(string text) => Glyphs.MarkWidth + ImGui.CalcTextSize(text).X + ImGui.GetStyle().ItemSpacing.X;

    private static string Line(SoundPlayer player, ref (string Path, string Name) shown)
    {
        if (!player.Playing) return "";
        if (player.Path != shown.Path) shown = (player.Path, Path.GetFileName(player.Path));
        return Timed(shown.Name, player.Time);
    }

    private static string Timed(string name, (TimeSpan At, TimeSpan Length) time) =>
        time.Length > TimeSpan.Zero ? $"{name} {Clock(time.At < time.Length ? time.At : time.Length)}/{Clock(time.Length)}" : name;

    private static string Clock(TimeSpan time) =>
        time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{time.Minutes}:{time.Seconds:00}";

    private int _unsavedShown;
    private string _unsavedText = "";
    private (string Path, string Name) _musicShown = ("", ""), _effectShown = ("", "");

    private string _savedText;
    private long _inputAt;
    private const long SaveDelayMs = 1500;

    internal void NoteInput() => _inputAt = Environment.TickCount64;

    private void CaptureState()
    {
        _settings.BottomPanelHeight = _bottomPanelHeight;
        _settings.ActiveTab = _restoreTab.Length > 0 ? _restoreTab : _settingsOpen ? SettingsTab : _explorerOpen ? _explorer.Title : _tabs[_activeTab].Title;
        _settings.SettingsSection = _settingsSection;
    }

    private void SaveStateWhenChanged()
    {
        if (_inputAt == 0 || Environment.TickCount64 - _inputAt < SaveDelayMs) return;
        _inputAt = 0;
        CaptureState();
        SaveSettings(wait: false);
    }

    private void SaveSettings(bool wait)
    {
        string text = _settings.ToToml();
        if (!_keepState || (text == _savedText && !_settings.StartedOver)) return;
        _savedText = text;
        _settings.StartedOver = false;
        void Write()
        {
            try { AppSettings.Write(_configDir, text); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Logger.LogWarning("Could not save settings.toml: " + ex.Message);
            }
        }
        if (wait) Write();
        else _ = Task.Run(Write);
    }
}
