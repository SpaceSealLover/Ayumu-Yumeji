using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class Playtest
{
    public const string Normal = "normal", NewGame = "new", LoadSave = "load", ChangedSave = "changed";
    private static readonly string[] ModeKeys = [Normal, NewGame, LoadSave, ChangedSave];
    private static readonly string[] ModeNames = ["Normal", "New game", "Load savegame", "Load savegame with changes"];

    private const string NeedsPlayer = "Needs EasyRPG Player. Put Player.exe in the game folder, or choose it in Settings under Game files.";
    private const string NotForSave = "A loaded save keeps its own position and party.";

    public static string? Player(Workspace work, Game game)
    {
        if (OperatingSystem.IsWindows())
        {
            string ownWin = Path.Combine(game.Folder, "Player.exe"), chosenWin = work.Settings.EasyRpgPlayer.Trim();
            return File.Exists(ownWin) ? ownWin : chosenWin.Length > 0 && File.Exists(chosenWin) ? chosenWin : null;
        }
        string[] ownNames = ["easyrpg-player", "EasyRPG Player.app", "Player.app", "Player.exe"];
        foreach (string name in ownNames)
            if (ResolvePlayer(Path.Combine(game.Folder, name)) is { } found) return found;
        string chosen = work.Settings.EasyRpgPlayer.Trim();
        if (chosen.Length > 0 && ResolvePlayer(chosen) is { } picked) return picked;
        if (OperatingSystem.IsMacOS())
        {
            string[] common = ["/Applications/EasyRPG Player.app", "/opt/homebrew/bin/easyrpg-player", "/usr/local/bin/easyrpg-player"];
            foreach (string path in common)
                if (ResolvePlayer(path) is { } found) return found;
        }
        return null;
    }

    private static string? ResolvePlayer(string path)
    {
        if (File.Exists(path)) return path;
        if (OperatingSystem.IsMacOS() && path.EndsWith(".app", StringComparison.OrdinalIgnoreCase) && Directory.Exists(path))
        {
            string macOsDir = Path.Combine(path, "Contents", "MacOS");
            if (Directory.Exists(macOsDir))
            {
                string preferred = Path.Combine(macOsDir, "EasyRPG Player");
                if (File.Exists(preferred)) return preferred;
                return Directory.EnumerateFiles(macOsDir).FirstOrDefault();
            }
        }
        return null;
    }

    private static (string Folder, string Chosen, bool Has, long At) _player = ("", "", false, 0);

    private static bool HasPlayer(Workspace work, Game game)
    {
        long now = Environment.TickCount64;
        if (_player.Folder != game.Folder || _player.Chosen != work.Settings.EasyRpgPlayer || now - _player.At > 1000)
            _player = (game.Folder, work.Settings.EasyRpgPlayer, Player(work, game) != null, now);
        return _player.Has;
    }

    public static List<string>? Arguments(Workspace work, Game game, bool easy, (int Map, int X, int Y)? at, bool testMode, string root, out string folder, out string problem)
    {
        var s = work.Settings;
        (problem, folder) = ("", root);
        if (!easy) return [testMode ? "TestPlay" : "NormalPlay", s.PlayTitle ? "ShowTitle" : "HideTitle", s.PlayFullscreen ? "FullScreen" : "Window"];

        var arguments = new List<string>();
        var starters = new List<Starter>();
        if (at == null && s.PlayMode == ChangedSave && work.Settings.Experiment("changed_save"))
        {
            if (Changed(work, game, out problem) is not { } saves) return null;
            arguments.AddRange(["--save-path", saves, "--load-game-id", "1"]);
        }
        else if (at == null && s.PlayMode is LoadSave or ChangedSave)
        {
            if (!Game.SaveFiles(work.SaveFolder(game)).Any(save => save.Slot == s.PlaySave))
            {
                problem = $"The game folder has no Save{s.PlaySave:00}.lsd to load.";
                return null;
            }
            arguments.AddRange(["--load-game-id", s.PlaySave.ToString()]);
        }
        else
        {
            if (at != null || s.PlayMode == NewGame) arguments.Add("--new-game");
            var start = at;
            if (start == null && s.PlayStart) start = (s.PlayStartMap, s.PlayStartX, s.PlayStartY);
            if (start is { } place)
            {
                if (!game.MapFiles.ContainsKey(place.Map))
                {
                    problem = $"The playtest's starting position is on map {place.Map:0000}, which {(game.HasMap(place.Map) ? "has no file" : "doesn't exist")}.";
                    return null;
                }
                arguments.AddRange(["--start-map-id", place.Map.ToString(), "--start-position", place.X.ToString(), place.Y.ToString()]);
            }
            int actors = game.Database.Count(DbSections.Actors);
            var party = s.PlayParty ? s.PlayPartyActors.Where(id => id >= 1 && id <= actors).ToList() : [];
            if (party.Count > 0)
            {
                arguments.Add("--start-party");
                arguments.AddRange(party.Select(id => id.ToString()));
                starters.AddRange(party.Select(id => Kit(game, s.PlayPartyKits, id)).Where(kit => kit.Changed).Select(kit => kit.Starter));
            }
        }
        if (testMode) arguments.Add("--test-play");
        if (!s.PlayTitle) arguments.Add("--hide-title");
        arguments.Add(s.PlayFullscreen ? "--fullscreen" : "--window");
        if (s.PlayNoMusic) arguments.AddRange(["--music-volume", "0"]);
        if (s.PlayNoSound) arguments.AddRange(["--sound-volume", "0"]);
        if (s.PlayNoRtp) arguments.Add("--no-rtp");
        if (work.Translation is { } language) arguments.AddRange(["--language", language.Code]);
        if (!s.PlayNoEncounters && starters.Count == 0) return arguments;
        try
        {
            PlaytestCopy.Make(root, work.Data.Copy, game.Encoding, s.PlayNoEncounters, starters);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            problem = $"Could not make the copy of the game for the playtest: {ex.Message}";
            return null;
        }
        folder = work.Data.Copy;
        if (!arguments.Contains("--save-path")) arguments.AddRange(["--save-path", root]);
        return arguments;
    }

    private static string? Changed(Workspace work, Game game, out string problem)
    {
        var s = work.Settings;
        problem = "";
        if (Game.SaveFiles(work.SaveFolder(game)).FirstOrDefault(save => save.Slot == s.PlaySave).Path is not { } path)
        {
            problem = $"The game folder has no Save{s.PlaySave:00}.lsd to start from.";
            return null;
        }
        string? badOn = Numbers(s.PlaySwitchesOn, out var on), badOff = Numbers(s.PlaySwitchesOff, out var off);
        if ((badOn ?? badOff) is { } bad)
        {
            problem = $"Can't read \"{bad}\" in the switches. Use numbers or ranges like 40-45.";
            return null;
        }
        var values = new List<(int Id, int Value)>();
        foreach (string part in s.PlayVariables.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] sides = part.Split('=', StringSplitOptions.TrimEntries);
            if (sides.Length != 2 || !int.TryParse(sides[0], out int id) || id < 1 || id > FileLimits.Names || !int.TryParse(sides[1], out int value))
            {
                problem = $"Can't read \"{part}\" in the variables. Use pairs like 3=10.";
                return null;
            }
            values.Add((id, value));
        }
        try
        {
            var save = SaveFile.Load(path, game.Encoding);
            foreach (int id in on) save.SetSwitch(id, true);
            foreach (int id in off) save.SetSwitch(id, false);
            foreach (var (id, value) in values) save.SetVariable(id, value);
            if (s.PlayStart && game.MapFiles.ContainsKey(s.PlayStartMap))
            {
                var size = work.Index?.MapSizes.GetValueOrDefault(s.PlayStartMap) ?? default;
                save.MoveParty(s.PlayStartMap, s.PlayStartX, s.PlayStartY, size.Width, size.Height);
            }
            string folder = work.Data.Playtest;
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "Save01.lsd"), save.ToBytes());
            return folder;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or IndexOutOfRangeException)
        {
            problem = $"Could not write the changed save: {ex.Message}";
            return null;
        }
    }

    private static string? Numbers(string text, out List<int> numbers)
    {
        numbers = [];
        foreach (string part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] ends = part.Split('-', StringSplitOptions.TrimEntries);
            if (ends.Length == 1 && int.TryParse(ends[0], out int one) && one >= 1 && one <= FileLimits.Names) numbers.Add(one);
            else if (ends.Length == 2 && int.TryParse(ends[0], out int from) && int.TryParse(ends[1], out int to) && from >= 1 && to >= from && to <= FileLimits.Names)
                for (int id = from; id <= to; id++) numbers.Add(id);
            else return part;
        }
        return null;
    }

    public static void Forget(Config.AppSettings s)
    {
        (s.PlayStart, s.PlayStartMap, s.PlayStartX, s.PlayStartY, s.PlayParty) = (false, 0, 0, 0, false);
        s.PlayPartyActors.Clear();
        s.PlayPartyKits.Clear();
    }

    private readonly PlacePicker _place = new();
    private const uint StartField = 1;
    private (int Map, int X, int Y, int Version, int Translation) _lineOf = (-1, 0, 0, -1, -1);
    private string _line = "";
    private readonly List<int> _slots = [];
    private (int Slot, string Text) _save = (0, "");

    public void Rows(Workspace work, Game game, bool wraps)
    {
        var s = work.Settings;
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        bool easy = HasPlayer(work, game);

        FactName("Playtest", framed: true);
        var screen = new OptionRow(OptionGap, wraps);
        screen.Checkbox("Fullscreen", ref s.PlayFullscreen);
        screen.Checkbox("Display title screen", ref s.PlayTitle);
        if (HelpHovered()) WrappedTooltip("When off, the title screen shows its menu without the title picture.");

        FactName("Play mode", framed: true);
        ImGui.BeginGroup();
        ImGui.BeginDisabled(!easy);
        int mode = Math.Max(0, Array.IndexOf(ModeKeys, s.PlayMode));
        ImGui.SetNextItemWidth(Em(11f));
        if (ImGui.BeginCombo("##play_mode", ModeNames[mode]))
        {
            for (int i = 0; i < ModeNames.Length; i++)
                if ((ModeKeys[i] != ChangedSave || s.Experiment("changed_save")) && ComboRow(ModeNames[i], i == mode)) s.PlayMode = ModeKeys[i];
            ImGui.EndCombo();
        }
        if (easy && HelpHovered())
            WrappedTooltip("Normal starts at the title screen.\nNew game starts a new game at once.\nLoad savegame loads the save picked beside it.\n" +
                           "Load savegame with changes loads a copy of that save with the changes below. The copy is kept outside the game folder.");
        ImGui.SameLine(0, OptionGap);
        ImGui.BeginDisabled(s.PlayMode is not (LoadSave or ChangedSave));
        ImGui.TextUnformatted("Save game");
        ImGui.SameLine(0, inner);
        ImGui.SetNextItemWidth(Em(5f));
        if (_save.Slot != s.PlaySave) _save = (s.PlaySave, s.PlaySave.ToString("00"));
        if (ImGui.BeginCombo("##play_save", _save.Text))
        {
            if (ImGui.IsWindowAppearing())
            {
                _slots.Clear();
                _slots.AddRange(Game.SaveFiles(work.SaveFolder(game)).Select(save => save.Slot));
            }
            if (_slots.Count == 0) ColoredText(Gray, "No saves");
            foreach (int slot in _slots)
                if (ComboRow(slot.ToString("00"), slot == s.PlaySave)) s.PlaySave = slot;
            ImGui.EndCombo();
        }
        ImGui.EndDisabled();
        ImGui.EndDisabled();
        ImGui.EndGroup();
        if (!easy && HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip(NeedsPlayer);

        FactName("Options", framed: true);
        ImGui.BeginGroup();
        ImGui.BeginDisabled(!easy);
        var options = new OptionRow(OptionGap, wraps);
        options.Checkbox("Disable music", ref s.PlayNoMusic);
        options.Checkbox("Disable sound effects", ref s.PlayNoSound);
        options.Checkbox("Disable RTP", ref s.PlayNoRtp);
        if (easy && HelpHovered()) WrappedTooltip("Plays without the pictures and sounds of the Runtime Package.");
        options.Checkbox("Disable encounters", ref s.PlayNoEncounters);
        if (easy && HelpHovered()) WrappedTooltip("Random battles never start. The game runs from a copy kept outside the game folder.");
        ImGui.EndDisabled();
        ImGui.EndGroup();
        if (!easy && HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip(NeedsPlayer);

        if (s.Experiment("changed_save"))
        {
            FactName("Changes", framed: true);
            ImGui.BeginGroup();
            ImGui.BeginDisabled(!easy || s.PlayMode != ChangedSave);
            float field = Em(8f);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Switches on");
            ImGui.SameLine(0, inner);
            ImGui.SetNextItemWidth(field);
            InputHint("##play_switches_on", "12, 40-45", ref s.PlaySwitchesOn, 512);
            ImGui.SameLine(0, OptionGap);
            ImGui.TextUnformatted("off");
            ImGui.SameLine(0, inner);
            ImGui.SetNextItemWidth(field);
            InputHint("##play_switches_off", "", ref s.PlaySwitchesOff, 512);
            ImGui.SameLine(0, OptionGap);
            ImGui.TextUnformatted("Variables");
            ImGui.SameLine(0, inner);
            ImGui.SetNextItemWidth(field);
            InputHint("##play_variables", "3=10, 7=2", ref s.PlayVariables, 512);
            ImGui.EndDisabled();
            ImGui.EndGroup();
            if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                WrappedTooltip("Switches to turn on and off, as numbers or ranges like 40-45, and variables to set, as pairs like 3=10.");
        }

        bool fresh = easy && s.PlayMode != LoadSave;
        string unmet = easy ? NotForSave : NeedsPlayer;
        FactName("", framed: true);
        ImGui.BeginGroup();
        ImGui.BeginDisabled(!fresh);
        if (Replace(StartTick, ref s.PlayStart, inner) && s.PlayStart &&
            !(game.Tree.Maps.TryGetValue(s.PlayStartMap, out var set) && set.IsMap))
            (s.PlayStartMap, s.PlayStartX, s.PlayStartY) = game.Tree.StartOf(0);
        var start = s.PlayStart ? (s.PlayStartMap, s.PlayStartX, s.PlayStartY) : game.Tree.StartOf(0);
        var of = (start.Item1, start.Item2, start.Item3, work.GameVersion, work.TranslationVersion);
        if (of != _lineOf) (_lineOf, _line) = (of, work.Text?.Place(start.Item1, start.Item2, start.Item3) ?? "");
        ImGui.BeginDisabled(!s.PlayStart);
        const string pick = "...##play_start_pick";
        ImGui.SetNextItemWidth(MemberWidth * ActorIds.Length + inner * (ActorIds.Length - 2) - ButtonWidth(pick));
        Input("##play_start", ref _line, 512, ImGuiInputTextFlags.ReadOnly);
        bool ask = ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
        ImGui.SameLine(0, inner);
        ask |= ImGui.Button(pick);
        if (ask) _place.Ask(StartField, "Party starting position", s.PlayStartMap, s.PlayStartX, s.PlayStartY);
        ImGui.EndDisabled();
        ImGui.EndDisabled();
        ImGui.EndGroup();
        if (!fresh && HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip(unmet);
        if (_place.Took(StartField, out int map, out int x, out int y)) (s.PlayStartMap, s.PlayStartX, s.PlayStartY) = (map, x, y);

        FactName("", framed: true);
        ImGui.BeginGroup();
        ImGui.BeginDisabled(!fresh || s.PlayMode == ChangedSave);
        if (Replace(PartyTick, ref s.PlayParty, inner) && s.PlayParty && s.PlayPartyActors.Count == 0)
            s.PlayPartyActors.AddRange(InitialParty(game));
        ImGui.BeginDisabled(!s.PlayParty);
        DrawParty(work, game, s.PlayParty ? s.PlayPartyActors : InitialParty(game), inner);
        ImGui.EndDisabled();
        if (s.PlayParty) DrawKits(work, game, s.PlayPartyActors, inner);
        ImGui.EndDisabled();
        ImGui.EndGroup();
        if ((!fresh || s.PlayMode == ChangedSave) && HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip(unmet);
        if (!fresh || s.PlayMode == ChangedSave) Reason(unmet);
    }

    private const string StartTick = "Replace party starting position", PartyTick = "Replace initial party";

    private static bool Replace(string label, ref bool value, float inner)
    {
        bool changed = ImGui.Checkbox(label, ref value);
        ImGui.SameLine(0, inner + TickColumn - OptionRow.ControlWidth(label, null));
        return changed;
    }

    private static float TickColumn => MathF.Max(OptionRow.ControlWidth(StartTick, null), OptionRow.ControlWidth(PartyTick, null));

    private static float MemberWidth => Em(8f);

    private static void Reason(string text)
    {
        ImGui.PushTextWrapPos(0f);
        ColoredText(Gray, text);
        ImGui.PopTextWrapPos();
    }

    public void Dialogs(Workspace work, Game game) => _place.Draw(game, work);

    public void Release() => _place.Release();

    private ReadOnlyMemory<byte>? _initialFrom;
    private List<int> _initial = [1];

    private List<int> InitialParty(Game game)
    {
        var held = game.Database.Single(DbSections.System).Get(0x16);
        if (Nullable.Equals(held, _initialFrom)) return _initial;
        (_initialFrom, _initial) = (held, [.. Database.InitialParty(held).Take(4)]);
        return _initial;
    }

    private static readonly string[] ActorIds = ["##play_actor1", "##play_actor2", "##play_actor3", "##play_actor4"];
    private readonly (int Member, string Name, string Text)[] _members = new (int, string, string)[4];
    private Database? _actorsOf;
    private Func<int, string> _actors = static _ => "", _actorsOrNone = static _ => "";

    private void DrawParty(Workspace work, Game game, List<int> party, float inner)
    {
        var db = game.Database;
        if (!ReferenceEquals(db, _actorsOf))
        {
            _actorsOf = db;
            _actors = entry => $"{entry + 1:0000}: {work.Term(db.ActorName(entry + 1))}";
            _actorsOrNone = entry => entry == 0 ? "(none)" : $"{entry:0000}: {work.Term(db.ActorName(entry))}";
        }
        int actors = db.Count(DbSections.Actors);
        for (int i = 0; i < ActorIds.Length; i++)
        {
            int member = i < party.Count ? party[i] : 0;
            string name = work.Term(db.ActorName(member));
            if (_members[i].Text == null || _members[i].Member != member || !ReferenceEquals(_members[i].Name, name))
                _members[i] = (member, name, member >= 1 ? $"{member:0000}: {name}" : "(none)");
            int none = i == 0 ? 0 : 1;
            if (i > 0) ImGui.SameLine(0, inner);
            ImGui.SetNextItemWidth(MemberWidth);
            ImGui.BeginDisabled(i > party.Count);
            int picked = NamePicker.Pick(ActorIds[i], _members[i].Text, actors + none, i == 0 ? _actors : _actorsOrNone, member - 1 + none);
            ImGui.EndDisabled();
            if (picked < 0) continue;
            int to = picked - none + 1;
            if (to == 0) party.RemoveRange(i, party.Count - i);
            else if (i < party.Count) party[i] = to;
            else party.Add(to);
        }
    }

    private const int KitSize = 2 + ActorStats.Slots;
    private static readonly string[] SlotNames = ["Weapon", "Shield", "Armor", "Helmet", "Accessory"];

    private static Starter Initial(Game game, int actor)
    {
        var worn = new int[ActorStats.Slots];
        if (!game.Database.Table(DbSections.Actors).TryGetValue(actor, out var record)) return new Starter(actor, 1, worn);
        var def = LcfSchema.Struct("Actor");
        var held = LcfIO.Numbers<short>(record.Get(def.Field("initial_equipment")!.Id));
        for (int slot = 0; slot < worn.Length && slot < held.Length; slot++) worn[slot] = held[slot];
        return new Starter(actor, LcfValue.Int(record, def.Field("initial_level")!, game.Database.Is2003), worn);
    }

    private static (Starter Starter, bool Changed) Kit(Game game, List<int> kits, int actor)
    {
        for (int at = 0; at + KitSize <= kits.Count; at += KitSize)
            if (kits[at] == actor) return (new Starter(actor, kits[at + 1], [.. kits.GetRange(at + 2, ActorStats.Slots)]), true);
        return (Initial(game, actor), false);
    }

    private static void SetKit(Game game, List<int> kits, List<int> party, Starter kit)
    {
        for (int at = kits.Count / KitSize * KitSize - KitSize; at >= 0; at -= KitSize)
            if (kits[at] == kit.Actor || !party.Contains(kits[at])) kits.RemoveRange(at, KitSize);
        var own = Initial(game, kit.Actor);
        if (kit.Level == own.Level && kit.Worn.AsSpan().SequenceEqual(own.Worn)) return;
        kits.Add(kit.Actor);
        kits.Add(kit.Level);
        kits.AddRange(kit.Worn);
    }

    private readonly (int Version, int Actor, List<int>[] Lists)[] _wearable = new (int, int, List<int>[])[4];
    private readonly (Starter Kit, int Version, int[] Values, string[] Texts)[] _stats = new (Starter, int, int[], string[])[4];
    private readonly Dictionary<int, string> _itemLines = [];
    private (int Game, int Translation, int Items) _itemLinesFor = (-1, -1, -1);

    private string ItemLine(Workspace work, Database db, int item)
    {
        if (_itemLinesFor != (work.GameVersion, work.TranslationVersion, db.Version))
        {
            _itemLines.Clear();
            _itemLinesFor = (work.GameVersion, work.TranslationVersion, db.Version);
        }
        if (item <= 0) return "(none)";
        if (!_itemLines.TryGetValue(item, out string? line)) _itemLines[item] = line = $"{item:0000}: {work.Term(db.ItemName(item))}";
        return line;
    }

    private string[] StatTexts(Game game, int slot, Starter kit)
    {
        int version = game.Database.Version;
        ref var held = ref _stats[slot];
        if (held.Texts == null || held.Version != version || held.Kit.Actor != kit.Actor || held.Kit.Level != kit.Level || !held.Kit.Worn.AsSpan().SequenceEqual(kit.Worn))
        {
            int[] values = ActorStats.Of(game, kit.Actor, kit.Level, kit.Worn);
            held = (kit with { Worn = [.. kit.Worn] }, version, values, [.. values.Select(value => value.ToString())]);
        }
        return held.Texts;
    }

    private void DrawKits(Workspace work, Game game, List<int> party, float inner)
    {
        var db = game.Database;
        var def = LcfSchema.Struct("Actor");
        var kits = party.Select(actor => Kit(game, work.Settings.PlayPartyKits, actor).Starter).ToArray();
        var edited = new bool[kits.Length];
        float least = ImGui.GetStyle().CellPadding.Y;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(0f, least));
        if (ImGui.BeginTable("##party_kits", 1 + kits.Length, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.NoPadOuterX))
        {
            ImGui.TableSetupColumn("##kit_label", ImGuiTableColumnFlags.WidthFixed, TickColumn + inner);
            for (int member = 0; member < kits.Length; member++) ImGui.TableSetupColumn(ActorIds[member], ImGuiTableColumnFlags.WidthFixed, MemberWidth + inner);

            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ColoredText(Gray, "Level");
            for (int member = 0; member < kits.Length; member++)
            {
                ImGui.TableNextColumn();
                int top = db.Table(DbSections.Actors).TryGetValue(kits[member].Actor, out var record)
                    ? Math.Max(1, Math.Min(LcfValue.Int(record, def.Field("final_level")!, db.Is2003), game.Runtime.Most(Measure.Level))) : 1;
                int level = kits[member].Level;
                ImGui.PushID(member);
                ImGui.SetNextItemWidth(MemberWidth);
                if (ImGui.InputInt("##kit_level", ref level, 0, 0) && Math.Clamp(level, 1, top) != kits[member].Level)
                {
                    kits[member] = kits[member] with { Level = Math.Clamp(level, 1, top) };
                    edited[member] = true;
                }
                ImGui.PopID();
            }
            for (int slot = 0; slot < ActorStats.Slots; slot++)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                ColoredText(Gray, SlotNames[slot]);
                for (int member = 0; member < kits.Length; member++)
                {
                    ImGui.TableNextColumn();
                    edited[member] |= DrawWorn(work, game, member, ref kits[member], slot);
                }
            }
            for (int stat = 0; stat < RuntimeLimits.Curves.Length; stat++)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ColoredText(Gray, CurveEditor.Names[stat]);
                for (int member = 0; member < kits.Length; member++)
                {
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(StatTexts(game, member, kits[member])[stat]);
                }
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
        for (int member = 0; member < kits.Length; member++)
            if (edited[member]) SetKit(game, work.Settings.PlayPartyKits, party, kits[member]);
    }

    private bool DrawWorn(Workspace work, Game game, int member, ref Starter kit, int slot)
    {
        var db = game.Database;
        ref var held = ref _wearable[member];
        if (held.Lists == null || held.Version != db.Version || held.Actor != kit.Actor) held = (db.Version, kit.Actor, ActorStats.Wearable(db, kit.Actor));
        var list = held.Lists[slot == 1 && db.Table(DbSections.Actors).TryGetValue(kit.Actor, out var record) && LcfValue.Int(record, LcfSchema.Struct("Actor").Field("two_weapon")!, db.Is2003) != 0 ? 0 : slot];
        int item = kit.Worn[slot], current = item <= 0 ? 0 : list.IndexOf(item) is var at and >= 0 ? at + 1 : -1;
        ImGui.PushID(member * ActorStats.Slots + slot);
        ImGui.SetNextItemWidth(MemberWidth);
        int picked = NamePicker.Pick("##kit_worn", ItemLine(work, db, item), list.Count + 1, line => line == 0 ? "(none)" : ItemLine(work, db, list[line - 1]), current);
        ImGui.PopID();
        if (picked < 0 || picked == current) return false;
        kit.Worn[slot] = picked == 0 ? 0 : list[picked - 1];
        return true;
    }
}
