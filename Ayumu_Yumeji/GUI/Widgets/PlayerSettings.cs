using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class PlayerSettings
{
    private const string Title = "Player settings", RuntimeFile = "RPG_RT.ini", PlayerFile = RuntimeLimits.PlayerFile, PatchSection = RuntimeLimits.PatchSection,
                         DestinyFile = "Destiny.dll";
    private const int DefaultWidth = 320, DefaultHeight = 240, MostSize = PlayerLimits.MostShort;

    private enum Kind { Tick, Switch, Variable }

    private sealed record Entry(string File, string Section, string Key, string Label, Kind Kind, string Note = "")
    {
        public string Id => $"{Section}.{Key}";
    }

    private static readonly Entry NewGame = new(PlayerFile, "Game", "NewGame", "Start new game", Kind.Tick, "Skips the title screen and starts a new game directly."),
        FakeResolution = new(PlayerFile, "Game", "FakeResolution", "Fake resolution", Kind.Tick, "Makes games run on higher resolutions, with some success."),
        ScreenWidth = new(RuntimeFile, "RPG_RT", "WinW", "Screen width", Kind.Tick), ScreenHeight = new(RuntimeFile, "RPG_RT", "WinH", "Screen height", Kind.Tick);

    private static Entry Patch(string key, string label, Kind kind, string note = "") => new(PlayerFile, PatchSection, key, label, kind, note);

    private static readonly Entry[] Ticks =
    [
        Patch("EasyRPG", "EasyRPG extensions", Kind.Tick, "Turns on the EasyRPG engine extensions."),
        Patch("DynRPG", "DynRPG", Kind.Tick),
        Patch("Maniac", "Maniac Patch", Kind.Tick),
        Patch("CommonThisEvent", "This Event in common events", Kind.Tick, "Supports This Event in common events."),
        Patch("PicUnlock", "Pictures during messages", Kind.Tick, "Allows picture commands while a message is shown."),
        Patch("KeyPatch", "Ineluki Key Patch", Kind.Tick),
        Patch("RPG2k3Commands", "RPG Maker 2003 commands", Kind.Tick, "Turns on the RPG Maker 2003 event commands."),
        Patch("PowerMode2003", "Power Mode 2003", Kind.Tick),
    ];

    private static readonly Entry[] Pickers =
    [
        Patch("AntiLagSwitch", "Anti-lag switch", Kind.Switch, "Event pages are not refreshed while this switch is on."),
        Patch("EncounterAlert.Switch", "Encounter alert switch", Kind.Switch, "Turns on for a random battle, which is then skipped. The troop is stored in the variable beside it."),
        Patch("EncounterAlert.Var", "Encounter alert variable", Kind.Variable, "Holds the troop of a random battle, which is then skipped."),
        Patch("DirectMenu", "Direct menu", Kind.Variable, "Opens the menu at a subscreen. This variable holds the subscreen and the next one the actor."),
        Patch("BetterAEP", "BetterAEP", Kind.Variable, "Emulates BetterAEP, often used for custom title screens."),
        Patch("MonSca.MaxHP", "Monster HP", Kind.Variable, "Scales enemy HP by the value of this variable."),
        Patch("MonSca.MaxSP", "Monster MP", Kind.Variable, "Scales enemy MP by the value of this variable."),
        Patch("MonSca.Attack", "Monster attack", Kind.Variable, "Scales enemy attack by the value of this variable."),
        Patch("MonSca.Defense", "Monster defense", Kind.Variable, "Scales enemy defense by the value of this variable."),
        Patch("MonSca.Spirit", "Monster spirit", Kind.Variable, "Scales enemy spirit by the value of this variable."),
        Patch("MonSca.Agility", "Monster agility", Kind.Variable, "Scales enemy agility by the value of this variable."),
        Patch("MonSca.Experience", "Monster EXP", Kind.Variable, "Scales the EXP an enemy gives by the value of this variable."),
        Patch("MonSca.Money", "Monster money", Kind.Variable, "Scales the money an enemy gives by the value of this variable."),
        Patch("MonSca.ItemId", "Monster item", Kind.Variable, "Scales the item an enemy gives by the value of this variable."),
        Patch("MonSca.ItemDropRate", "Monster item drop rate", Kind.Variable, "Scales the item drop rate by the value of this variable."),
        Patch("MonSca.LevelScaling", "Monster level scaling", Kind.Variable, "Scales enemies with the alternate formula."),
        Patch("MonSca.Plus", "Monster scaling by position", Kind.Variable, "Scales enemies individually, by their place in the troop."),
        Patch("EXPlus.VarExpBoost", "EXP boost", Kind.Variable, "Boosts the EXP of the party by the percentage in this variable."),
        Patch("EXPlus.VarActorInParty", "Actor in party", Kind.Variable, "Sets the party place of the actors given to this variable."),
        Patch("GuardRevamp.NormalDefense", "Normal defense", Kind.Variable, "Changes the damage calculation for a normal defense."),
        Patch("GuardRevamp.StrongDefense", "Strong defense", Kind.Variable, "Changes the damage calculation for a strong defense."),
    ];

    private static readonly (string Value, string Name)[] Engines = [("", "Automatic"), .. RuntimeLimits.Engines];

    private bool _open;
    private string _failed = "";
    private readonly Dictionary<string, int> _values = [], _was = [];
    private string _engine = "", _enginePath = "", _wasEngine = "", _wasEnginePath = "";
    private Players _players, _wasPlayers;
    private bool _overridden;

    public void Ask() => _open = true;

    private static int Parse(string? text) =>
        text == null ? 0 : int.TryParse(text, out int number) ? number : text.ToLowerInvariant() is "true" or "yes" or "on" ? 1 : 0;

    private void Load(Game game)
    {
        var (runtime, player, encoding) = (game.Ini(RuntimeFile), game.Ini(PlayerFile), game.IniEncoding);
        string? Read(Entry entry) => (entry.File == RuntimeFile ? runtime : player).Get(entry.Section, entry.Key, encoding);
        _values.Clear();
        _was.Clear();
        foreach (var entry in (Entry[])[NewGame, FakeResolution, .. Ticks, .. Pickers])
            _was[entry.Id] = _values[entry.Id] = Parse(Read(entry));
        _was[ScreenWidth.Id] = _values[ScreenWidth.Id] = Read(ScreenWidth) is { } width ? Parse(width) : DefaultWidth;
        _was[ScreenHeight.Id] = _values[ScreenHeight.Id] = Read(ScreenHeight) is { } height ? Parse(height) : DefaultHeight;
        _engine = _wasEngine = player.Get("Game", "Engine", encoding) ?? "";
        _enginePath = _wasEnginePath = player.Get("Game", "EnginePath", encoding) ?? "";
        _overridden = Array.Exists(RuntimeLimits.PatchKeys, key => player.Get(PatchSection, key, encoding) != null);
        if (!_overridden)
            foreach (var (key, _) in game.Runtime.Detected)
                if (Array.Find(Ticks, entry => entry.Key == key) is { } found) _was[found.Id] = _values[found.Id] = 1;
        _players = _wasPlayers = game.Runtime.Targets;
        _failed = "";
    }

    private bool Changed(Entry entry) => _values[entry.Id] != _was[entry.Id];

    private bool PatchEdited => Array.Exists(Ticks, Changed) || Array.Exists(Pickers, Changed);

    private bool EngineAdded => _engine.Length > 0 && _wasEngine.Length == 0;

    private bool DestinyKept(Game game) =>
        !_overridden && !PatchEdited && !(EngineAdded && game.Runtime.Detected.Keys.Any(key => _values.GetValueOrDefault($"{PatchSection}.{key}") != 0));

    private static Players Toggle(Players players, Players one, bool on) =>
        (on ? players | one : players & ~one) is var next && next != Players.None ? next : players;

    private string? Apply(Workspace work, Game game)
    {
        if (_players != _wasPlayers)
        {
            try { work.Data.WritePlayers(_players); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                work.Log.LogError($"Could not save which players the game runs on: {ex.Message}");
                return ex.Message;
            }
            game.Players = _wasPlayers = _players;
            work.GameChanged();
            work.Log.Log("Changed which players the game runs on.");
        }
        var edits = new List<(string File, string Section, string Key, string Value)>();
        foreach (var entry in (Entry[])[NewGame, FakeResolution, .. Ticks, .. Pickers])
            if (Changed(entry)) edits.Add((entry.File, entry.Section, entry.Key, entry.Kind == Kind.Tick ? (_values[entry.Id] != 0 ? "1" : "0") : _values[entry.Id].ToString()));
        if (_engine != _wasEngine) edits.Add((PlayerFile, "Game", "Engine", _engine));
        if (_enginePath != _wasEnginePath) edits.Add((PlayerFile, "Game", "EnginePath", _enginePath));
        if (_values[ScreenWidth.Id] != _was[ScreenWidth.Id] || _values[ScreenHeight.Id] != _was[ScreenHeight.Id])
            foreach (var entry in (Entry[])[ScreenWidth, ScreenHeight]) edits.Add((entry.File, entry.Section, entry.Key, _values[entry.Id].ToString()));
        if (!_overridden && (PatchEdited || EngineAdded))
            foreach (var (key, value) in game.Runtime.Detected)
                if (!edits.Exists(edit => edit.Section == PatchSection && edit.Key == key) && _values.GetValueOrDefault($"{PatchSection}.{key}") != 0)
                    edits.Add((PlayerFile, PatchSection, key, value.ToString()));
        if (edits.Count == 0 || work.ReadOnly) return null;
        try
        {
            foreach (var file in edits.Select(edit => edit.File).Distinct())
                game.EditIni(file, ini =>
                {
                    foreach (var (_, section, key, value) in edits.Where(edit => edit.File == file)) ini.Set(section, key, game.IniEncoding.GetBytes(value));
                }, work.Settings.SaveBackups);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogError($"Could not write the player settings: {ex.Message}");
            return ex.Message;
        }
        work.GameChanged();
        work.Log.Log("Changed the player settings.");
        return null;
    }

    public void Draw(Game game, Workspace work)
    {
        bool appearing = _open;
        if (_open)
        {
            _open = false;
            Load(game);
            ImGui.OpenPopup(Title);
        }
        if (!BeginDialog(Title)) return;
        var db = game.Database;
        var runtime = game.Runtime;
        bool destiny = game.FileOf(DestinyFile) != null;
        float inner = ImGui.GetStyle().ItemInnerSpacing.X, gap = ImGui.GetStyle().ItemSpacing.X * 2f;

        Label("Runs on");
        if (HelpHovered()) WrappedTooltip("The players the game is meant to run on. Lavender notes in the editor name the ones that won't run something.");
        ImGui.BeginDisabled(!runtime.HasRpgRt);
        bool own = (_players & Players.RpgRt) != 0;
        if (ImGui.Checkbox("This game's RPG_RT", ref own)) _players = Toggle(_players, Players.RpgRt, own);
        ImGui.EndDisabled();
        ImGui.SameLine(0, inner);
        ColoredText(Gray, runtime.HasRpgRt ? runtime.RpgRtName : game.FileOf("RPG_RT.exe") != null ? "Its RPG_RT.exe is EasyRPG Player" : "No RPG_RT.exe in the game folder");
        ImGui.SameLine(0, gap);
        bool easy = (_players & Players.EasyRpg) != 0;
        if (ImGui.Checkbox("EasyRPG Player", ref easy)) _players = Toggle(_players, Players.EasyRpg, easy);
        if (HelpHovered()) WrappedTooltip("With the engine and patches below. Without a patch setting in EasyRPG.ini, EasyRPG Player finds the patches itself, as ticked.");

        ImGui.BeginDisabled(work.ReadOnly);
        Label("Screen size");
        DrawSize(ScreenWidth);
        ImGui.SameLine(0, inner);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("x");
        ImGui.SameLine(0, inner);
        DrawSize(ScreenHeight);

        ImGui.SameLine(0, gap);
        Label("Engine");
        int engine = Array.FindIndex(Engines, known => known.Value.Equals(_engine, StringComparison.OrdinalIgnoreCase));
        ImGui.SetNextItemWidth(Em(14f));
        if (ImGui.BeginCombo("##player_engine", engine >= 0 ? Engines[engine].Name : _engine))
        {
            foreach (var (value, name) in Engines)
                if (ImGui.Selectable(name, value.Equals(_engine, StringComparison.OrdinalIgnoreCase))) _engine = value;
            ImGui.EndCombo();
        }
        if (HelpHovered()) WrappedTooltip("The engine the game was made with. Automatic reads it from the game's RPG_RT.exe.");

        ImGui.SameLine(0, gap);
        Label("Engine path");
        ImGui.SetNextItemWidth(Fill);
        if (appearing) ImGui.SetKeyboardFocusHere();
        InputHint("##player_engine_path", "RPG_RT.exe", ref _enginePath, 255);
        if (HelpHovered()) WrappedTooltip("The program the engine is detected from, instead of the game's RPG_RT.exe.");

        ImGui.Spacing();
        ImGui.SeparatorText("Patches");
        if (ImGui.BeginTable("##player_ticks", 3, ImGuiTableFlags.SizingFixedFit))
        {
            foreach (var entry in (Entry[])[NewGame, FakeResolution, .. Ticks])
            {
                ImGui.TableNextColumn();
                DrawTick(entry);
            }
            if (destiny)
            {
                ImGui.TableNextColumn();
                bool kept = DestinyKept(game);
                ImGui.BeginDisabled();
                ImGui.Checkbox("Destiny Patch", ref kept);
                ImGui.EndDisabled();
                if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("EasyRPG Player uses the game's Destiny.dll only while EasyRPG.ini sets no patch.");
            }
            ImGui.EndTable();
        }

        ImGui.SeparatorText("Switches and variables");
        if (ImGui.BeginTable("##player_pickers", 4, ImGuiTableFlags.SizingFixedFit))
        {
            foreach (var entry in Pickers)
            {
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(entry.Label);
                if (HelpHovered()) WrappedTooltip(entry.Note);
                ImGui.TableNextColumn();
                int value = _values[entry.Id];
                bool picked = entry.Kind == Kind.Switch
                    ? NamePicker.Number(entry.Id, ref value, db.SwitchCount, id => work.Term(db.SwitchName(id)), Em(9f), zero: "(none)", grows: true)
                    : NamePicker.Number(entry.Id, ref value, db.VariableCount, id => work.Term(db.VariableName(id)), Em(9f), zero: "(none)", grows: true);
                if (picked) _values[entry.Id] = value;
            }
            ImGui.EndTable();
        }

        ImGui.EndDisabled();

        if (destiny && !_overridden && !DestinyKept(game)) ColoredText(Yellow, "EasyRPG Player stops using Destiny.dll once EasyRPG.ini sets a patch.");
        if (_failed.Length > 0) ColoredText(Red, _failed);
        ImGui.Spacing();
        bool ok = Theme.PrimaryButton("OK", DialogButton);
        if (ok)
        {
            _failed = Apply(work, game) ?? "";
            if (_failed.Length == 0) ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        CancelButton();
        ImGui.EndPopup();
    }

    private static void Label(string text)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(text);
        ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
    }

    private void DrawSize(Entry entry)
    {
        int value = _values[entry.Id];
        ImGui.SetNextItemWidth(ShortNumberWidth);
        ImGui.PushID(entry.Id);
        if (ImGui.InputInt("##size", ref value, 0, 0)) _values[entry.Id] = Math.Clamp(value, 1, MostSize);
        ImGui.PopID();
    }

    private void DrawTick(Entry entry)
    {
        bool on = _values[entry.Id] != 0;
        if (ImGui.Checkbox(entry.Label, ref on)) _values[entry.Id] = on ? 1 : 0;
        if (entry.Note.Length > 0 && HelpHovered()) WrappedTooltip(entry.Note);
    }
}
