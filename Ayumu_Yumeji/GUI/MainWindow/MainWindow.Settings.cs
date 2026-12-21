using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MainWindow
{
    private string _settingsSection = "";

    private static readonly string[] SettingsSections = ["Interface", "Game files", "Performance", "Experimental", "Log", "Help", "About"];

    internal static readonly (string Key, string Name, string Help)[] Experiments =
    [
        ("contributions", "Collaboration tab", "Saves your changes to a folder of their own, merges other people's changes, compares another copy of the game, imports maps from it, and tracks each contributor's number ranges."),
        ("problems", "Problems tab", "Checks the game for broken teleports, doors with no way back, missing files, and unused switches and variables."),
        ("effects", "Effects tab", "Lists the game's effects, where each is given and checked, and creates new ones."),
        ("yume2kki", "Yume 2kki tab", "Shows an open Yume 2kki save's progress the way the game counts it, what is missing and where, and unlocks it."),
        ("dream_start", "Add a dream start", "A button on the Game tab that adds a bedroom, a dream room, a nexus, and a first world."),
        ("commands_as_text", "Commands as TKcode", "An As TKcode button and Add from TKcode... above every command list, to read, edit and write commands in TkoolBridge's TKcode."),
        ("changed_save", "Load savegame with changes", "A play mode that plays a copy of a save with some switches, variables, and the party's position changed."),
        ("rare_and_chaser", "Rare events and chasers", "Make the event rare... and Make the event a chaser... in the Editor's right-click menu."),
    ];

    internal static readonly (int Page, string Name)[] CodePages =
    [
        (0, "Pick from the game's text"), (932, "932 Japanese"), (1252, "1252 Western European"), (949, "949 Korean"),
        (936, "936 Chinese, simplified"), (950, "950 Chinese, traditional"), (1251, "1251 Cyrillic"),
        (1250, "1250 Central European"), (874, "874 Thai"), (1253, "1253 Greek"), (1254, "1254 Turkish"),
        (1255, "1255 Hebrew"), (1256, "1256 Arabic"), (1257, "1257 Baltic"), (65001, "65001 UTF-8"),
    ];

    private static readonly string[] GlyphNames = ["Auto", "On", "Glyphs only", "Off"], GlyphKeys = ["auto", "on", "only", "off"];
    private static readonly string[] PaneNames = ["Docked", "Floating"], PaneKeys = ["docked", "floating"];
    private static readonly string[] SideNames = ["Left", "Right"], SideKeys = [SidePane.Left, SidePane.Right];

    private void DrawSettingsTab()
    {
        if (Array.IndexOf(SettingsSections, _settingsSection) < 0) _settingsSection = SettingsSections[0];

        float listWidth = 0f;
        foreach (string name in SettingsSections) listWidth = MathF.Max(listWidth, ImGui.CalcTextSize(name).X);
        listWidth += ImGui.GetStyle().WindowPadding.X * 2f + ImGui.GetStyle().FramePadding.X * 2f;

        ImGui.BeginChild("##settings_sections", new Vector2(listWidth, 0), ImGuiChildFlags.Borders);
        foreach (string name in SettingsSections)
            if (ImGui.Selectable(name, name == _settingsSection))
            {
                _settingsSection = name;
                NoteInput();
            }
        ImGui.EndChild();
        ImGui.SameLine();

        ImGui.BeginChild("##settings_page");
        float width = ImGui.GetContentRegionAvail().X;
        switch (_settingsSection)
        {
            case "Interface": DrawInterfaceSettings(width); break;
            case "Game files": DrawFileSettings(width); break;
            case "Performance": DrawPerformanceSettings(width); break;
            case "Experimental": DrawExperimentalSettings(width); break;
            case "Log": DrawLogSettings(width); break;
            case "Help": DrawHelp(width); break;
            default: DrawAbout(width); break;
        }
        ImGui.EndChild();
    }

    private void DrawInterfaceSettings(float width)
    {
        BeginCard("##set_interface", width, "Interface");
        var row = new OptionRow();
        row.Checkbox("Help text and popups", ref _settings.HelpPopups, "Shows the (?) markers, the gray help text, and the tooltips that explain controls.");
        row.Checkbox("Rounded corners", ref _settings.RoundedCorners);
        row.Checkbox("Say Patch instead of Delta", ref _settings.SayPatch, "What the Collaboration tab calls the folder with someone's changes to a game.");

        float label = LabelWidth("Button glyphs", "Side panes", "Map Tree", "Properties", "Explorer", "Compared maps"), combo = MathF.Max(ComboWidth(GlyphNames), ComboWidth(PaneNames));
        FormLabel("Button glyphs", label);
        ImGui.BeginDisabled(!Glyphs.Available);
        Pick("##button_glyphs", ref _settings.ButtonGlyphs, GlyphNames, GlyphKeys, combo);
        ImGui.EndDisabled();
        HelpMarker("Auto shows a glyph before each name, and only the glyph on the Editor's toolbar when the names don't fit on one line. " +
                   "With Glyphs only, hover a button or move the keyboard to it to see its name.");

        FormLabel("Side panes", label);
        Pick("##side_panes", ref _settings.SidePanes, PaneNames, PaneKeys, combo);
        HelpMarker("Docked keeps the Editor's Map Tree and Properties, the Explorer's Properties, and the changes of compared maps beside the map. " +
                   "Floating puts them in windows over the map: drag one by its title bar to move it freely at its own size, or to the left or right side to dock it there. " +
                   "Right-click the title bar to do the same, or to reset the position and size.");

        Side("Map Tree", _settings.MapTree);
        Side("Properties", _settings.Inspector);
        Side("Explorer", _settings.ExplorerPane);
        HelpMarker("The side the Explorer's Properties are on.");
        Side("Compared maps", _settings.ComparePane);
        HelpMarker("The side the changes are on when you compare a map in Collaboration.");
        EndCard();

        void Side(string name, SidePane pane)
        {
            FormLabel(name, label);
            if (Pick(Id("##side_", name), ref pane.Side, SideNames, SideKeys, combo)) pane.Dock(pane.OnRight);
        }
    }

    private void DrawFileSettings(float width)
    {
        BeginCard("##set_files", width, "Game files");
        FieldRow("Text encoding", SettingsLabelCol);
        int current = Math.Max(0, Array.FindIndex(CodePages, c => c.Page == _settings.CodePage));
        if (ImGui.BeginCombo("##codepage", CodePages[current].Name))
        {
            for (int i = 0; i < CodePages.Length; i++)
                if (ComboRow(CodePages[i].Name, i == current)) _settings.CodePage = CodePages[i].Page;
            ImGui.EndCombo();
        }
        HelpMarker("The Windows code page of the game's text. Pick one if the text looks garbled. " +
                   "Takes effect the next time a game is opened.");

        FieldRow("Backups", SettingsLabelCol);
        SliderInt("##backups", ref _settings.SaveBackups, 0, 20);
        _settings.SaveBackups = Math.Clamp(_settings.SaveBackups, 0, 99);
        HelpMarker("How many backups to keep of each save, map, map tree, and database file. A backup is made each time a file is saved over. 0 keeps none.");

        FormLabel("Deleted files", SettingsLabelCol);
        ImGui.Checkbox("Keep in the game folder", ref _settings.KeepDeleted);
        HelpMarker("When on, deleting a map or a resource file keeps the file in the game folder with \".deleted\" added to its name. When off, the file is deleted.");

        FormLabel("Event names", SettingsLabelCol);
        ImGui.Checkbox("Follow the event's number", ref _settings.NamesFollowNumbers);
        HelpMarker("When on, an event that is renumbered or pasted gets its new number in its name too, so EV0001 becomes EV0007 and EV0001 door becomes EV0007 door. " +
                   "Names without the event's own number stay as they are.");

        RtpRow("2000 RTP", ref _settings.RtpFolder2000, is2003: false);
        RtpRow("2003 RTP", ref _settings.RtpFolder2003, is2003: true);

        FormLabel("EasyRPG Player", SettingsLabelCol);
        var style = ImGui.GetStyle();
        ImGui.SetNextItemWidth(-(Glyphs.Width("Browse...", Glyph.Browse) + style.ItemSpacing.X + HelpMarkerWidth));
        InputHint("##easyrpg_player", "Not chosen", ref _settings.EasyRpgPlayer, 1024);
        ImGui.SameLine();
        ImGui.PushID("easyrpg_player");
        if (Glyphs.Button("Browse...", Glyph.Browse) && NativeDialogs.PickFile(Path.GetDirectoryName(_settings.EasyRpgPlayer.Trim()), "EasyRPG Player", OperatingSystem.IsWindows() ? "*.exe" : "*", out string player))
            _settings.EasyRpgPlayer = player;
        ImGui.PopID();
        HelpMarker("Plays the games that don't have EasyRPG Player's Player.exe in their own folder. A game's own Player.exe is still used first.");
        string chosen = _settings.EasyRpgPlayer.Trim();
        if (chosen.Length > 0 && !File.Exists(chosen) && !(OperatingSystem.IsMacOS() && Directory.Exists(chosen) && chosen.EndsWith(".app", StringComparison.OrdinalIgnoreCase)))
            ColoredText(Yellow, "There is no such file.");

        ImGui.Spacing();
        ImGui.BeginDisabled(_work.Game == null);
        if (ImGui.Button("Reopen game") && _work.Game is { } game) _work.Guard(() => _work.OpenGame(game.Folder));
        ImGui.EndDisabled();
        EndCard();
    }

    private void DrawExperimentalSettings(float width)
    {
        BeginCard("##set_experimental", width, "Experimental");
        HelpLine("Features that are still being tried out.");
        foreach (var (key, name, help) in Experiments)
        {
            bool on = _settings.Experiment(key);
            if (ImGui.Checkbox(name + "##experiment_" + key, ref on))
            {
                _settings.SetExperiment(key, on);
                NoteInput();
            }
            HelpMarker(help);
        }
        EndCard();
    }

    private static void RtpRow(string label, ref string folder, bool is2003)
    {
        FormLabel(label, SettingsLabelCol);
        ImGui.SetNextItemWidth(-(Glyphs.Width("Browse...", Glyph.Browse) + ImGui.GetStyle().ItemSpacing.X + HelpMarkerWidth));
        ImGui.PushID(label);
        bool changed = InputHint("##rtp_folder", "Found automatically", ref folder, 1024);
        ImGui.SameLine();
        if (Glyphs.Button("Browse...", Glyph.Browse) && NativeDialogs.PickFolder(folder, out string picked)) (folder, changed) = (picked, true);
        ImGui.PopID();
        if (changed)
        {
            if (is2003) Lcf.Rtp.Override2003 = folder.Trim();
            else Lcf.Rtp.Override2000 = folder.Trim();
        }
        string engine = is2003 ? "2003" : "2000";
        HelpMarker($"The RPG Maker {engine} Runtime Package folder, where {engine} games find graphics, music, and sounds they don't include. " +
                   $"Leave empty to use the one installed with RPG Maker {engine}. Takes effect right away. Games with FullPackageFlag=1 in RPG_RT.ini don't use it.");
        string chosen = is2003 ? Lcf.Rtp.Override2003 : Lcf.Rtp.Override2000;
        if (chosen.Length > 0 && !Directory.Exists(chosen)) ColoredText(Yellow, "There is no such folder.");
    }

    private void DrawLogSettings(float width)
    {
        BeginCard("##set_log", width, "Log");
        FormLabel("Show log", SettingsLabelCol);
        ImGui.Checkbox("##show_log", ref _settings.ShowLog);
        HelpMarker("When off, only the status row shows at the bottom of the window.");

        Span<float> columns = stackalloc float[Math.Max(LogLevel.All.Length, DebugArea.All.Length)];
        static float Tick(string[] names, int i) => i < names.Length ? OptionRow.ControlWidth(Flag(names[i], ""), null) : 0f;
        for (int i = 0; i < columns.Length; i++) columns[i] = MathF.Max(Tick(LogLevel.All, i), Tick(DebugArea.All, i));
        int levels = FlagRow("Levels", "##level", LogLevel.All, LogLevel.Mask(_settings.LogLevels), LogLevel.Bit, columns);
        if (levels != LogLevel.Mask(_settings.LogLevels))
        {
            _settings.LogLevels = LogLevel.Values(levels);
            _runtime.Log.Levels = levels;
        }

        int areas = FlagRow("Debug areas", "##area", DebugArea.All, DebugArea.Mask(_settings.DebugAreas), DebugArea.Bit, columns);
        if (areas != DebugArea.Mask(_settings.DebugAreas))
        {
            _settings.DebugAreas = DebugArea.Values(areas);
            _runtime.Log.DebugAreas = areas;
        }
        HelpLine("Debug messages are logged only when the Debug level is on, and only from the areas ticked here.");
        EndCard();
    }

    private static int FlagRow(string label, string id, string[] names, int mask, Func<string, int> bit, ReadOnlySpan<float> columns)
    {
        FormLabel(label, SettingsLabelCol);
        var row = new OptionRow();
        for (int i = 0; i < names.Length; i++)
        {
            bool on = (mask & bit(names[i])) != 0;
            row.Checkbox(Flag(names[i], id), ref on, width: columns[i]);
            mask = on ? mask | bit(names[i]) : mask & ~bit(names[i]);
        }
        return mask;
    }

    private static string Flag(string name, string id) => Lcf.Words.Capital(name) + id;
}
