using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private static readonly string[] SystemMenu = ["(none)", "Items", "Skills", "Equipment", "Save", "Status", "Row", "Order", "Wait"];
    private static readonly string[] SystemOptions = ["(none)", "Fight", "Autobattle", "Escape", "Win", "Lose"];
    private static readonly string[] SystemOptionIds = ["##option1", "##option2", "##option3", "##option4", "##option5"];
    private static readonly string[] SystemMenuIds =
        ["##menu1", "##menu2", "##menu3", "##menu4", "##menu5", "##menu6", "##menu7", "##menu8"];
    private static readonly float[] SystemColumns = [156f, 78f, 117f, 117f, 117f, 117f, 117f, 117f];
    private static readonly float[] SystemColumns2003 = [4f, 3.25f, 4.75f, 1f, 4f, 1f, 2f, 5f];
    private static readonly (int Column, int Line, int Columns)[] SystemCells =
        [(0, 0, 1), (1, 0, 3), (4, 0, 4), (0, 1, 4), (4, 1, 2), (6, 1, 2), (0, 2, 2), (2, 2, 2), (4, 2, 2), (6, 2, 2)];
    private static readonly (int Column, int Line, int Columns)[] SystemCells2003 =
        [(0, 0, 1), (1, 0, 2), (3, 0, 5), (0, 1, 3), (3, 1, 3), (6, 1, 2), (0, 3, 1), (1, 3, 1), (2, 3, 2), (4, 3, 1)];
    private ReadOnlyMemory<byte>? _systemMenuFrom, _systemOptionsFrom;
    private int[]? _systemMenu, _systemOptions;

    private static readonly string[] SystemFadeouts =
    [
        "Fadeout screen", "Random blocks across screen", "Random blocks from above", "Random blocks from below", "Close blinds",
        "Horizontal blinds", "Vertical blinds", "Inwards", "Center outwards", "Scroll up", "Scroll down", "Scroll left", "Scroll right",
        "Horizontal split", "Vertical split", "Quadrisection", "Zoom in", "Mosaic", "Raster scroll", "Cut out", "Instantaneous",
    ];

    private static readonly string[] SystemFadeins =
    [
        "Fade in", "Random blocks across screen", "Random blocks from above", "Random blocks from below", "Open blinds",
        "Horizontal blinds", "Vertical blinds", "Inwards", "Center outwards", "Scroll from bottom", "Scroll up", "Scroll right", "Scroll left",
        "Join horizontally", "Join vertically", "Omnidirectional", "Zoom out", "Mosaic", "Raster scroll", "Cut in",
    ];

    private static readonly string[] SystemBattleFadeins =
        [.. SystemFadeins.Select((name, i) => i switch { 9 => "Scroll down", 14 => "Vertical join", _ => name })];

    private static readonly (string Key, string Name)[] SystemMusic =
    [
        ("title_music", "Title screen"), ("boat_music", "Boat"),
        ("battle_music", "Battle"), ("ship_music", "Ship"),
        ("battle_end_music", "Battle end"), ("airship_music", "Airship"),
        ("inn_music", "Inn"), ("gameover_music", "Game over"),
    ];

    private static readonly (string Key, string Name)[] SystemSounds =
    [
        ("cursor_se", "Cursor SE"), ("battle_se", "Battle start"), ("actor_damaged_se", "Actor damage"),
        ("decision_se", "Select"), ("escape_se", "Escape"), ("dodge_se", "Evasion"),
        ("cancel_se", "Cancel"), ("enemy_attack_se", "Enemy attack"), ("enemy_death_se", "Enemy collapse"),
        ("buzzer_se", "Buzzer"), ("enemy_damaged_se", "Enemy damage"), ("item_se", "Use item"),
    ];

    private static readonly (string Name, string Key, string Index)[] SystemVehicles =
        [("Boat", "boat_name", "boat_index"), ("Ship", "ship_name", "ship_index"), ("Airship", "airship_name", "airship_index")];

    private static readonly string[] SystemMembers = ["Member 1", "Member 2", "Member 3", "Member 4"];
    private static readonly string[] SystemMemberIds = ["##member1", "##member2", "##member3", "##member4"];
    private static readonly string[] SystemBackgrounds = ["Stretch to fit", "Tiled pattern"], SystemFonts = ["RPG2000", "RPG2000G"];

    private ReadOnlyMemory<byte>? _systemPartyFrom;
    private int[]? _systemParty;

    private void DrawSystem(Game game, ChunkList record)
    {
        var def = LcfSchema.Struct("System");
        var system = _form.On(def, record);
        bool later = _form.Is2003;
        var cells = later ? SystemCells2003 : SystemCells;
        int next = 0;
        void NextBox(string title)
        {
            var (column, line, columns) = cells[next++];
            Box(title, column, line, columns);
        }

        BeginPage(later ? 75f : 72f, 936f);
        if (later) Panel(SystemColumns2003, [0f, 0f, 0f, 1f], 15f);
        else Panel(SystemColumns, [0f, 0f, 1f], 16f);
        NextBox("Initial party");
        DrawSystemParty(record, def.Field("party")!);
        EndBox();
        NextBox("Music");
        DrawSystemSounds(system, SystemMusic, 2);
        EndBox();
        NextBox("Sound effects");
        DrawSystemSounds(system, SystemSounds, 3);
        EndBox();
        NextBox("Transfer player");
        DrawSystemFades(system, "transition_out", "transition_in", SystemFadeins, easy: true);
        EndBox();
        NextBox("Battle start");
        DrawSystemFades(system, "battle_start_fadeout", "battle_start_fadein", later ? SystemBattleFadeins : SystemFadeins);
        EndBox();
        NextBox("Battle end");
        DrawSystemFades(system, "battle_end_fadeout", "battle_end_fadein", later ? SystemBattleFadeins : SystemFadeins);
        EndBox();
        if (later)
        {
            Box("Menu commands", 0, 2, 8);
            DrawOrdered("##menu", record, def.Field("menu_commands")!, SystemMenu, SystemMenuIds, 0, ref _systemMenuFrom, ref _systemMenu);
            EndBox();
        }

        NextBox("Title graphic");
        PictureField(game, system, "Title graphic", "title_name", "Title", Rest(Em(4f), later ? 2 : 1));
        if (later) system.Check("show_title", "Use");
        EndBox();
        NextBox("Game over graphic");
        PictureField(game, system, "Game over graphic", "gameover_name", "GameOver", Rest(Em(4f), 1));
        EndBox();
        NextBox("Window graphic");
        DrawSystemWindow(game, system);
        EndBox();
        NextBox("Vehicle graphic");
        DrawSystemVehicles(game, system);
        EndBox();
        if (later)
        {
            Box("Screen graphic", 5, 3, 3);
            if (SystemLine("##screen_graphic", 2))
            {
                ImGui.TableNextColumn();
                SystemName("Screen frame");
                PictureField(game, system, "Screen frame", "frame_name", "Frame", Rest(Em(4f), 3), keyed: true);
                system.Check("show_frame", "Display");
                ImGui.TableNextColumn();
                SystemName("Battle UI skin");
                PictureField(game, system, "Battle UI skin", "system2_name", "System2", Rest(Em(4f), 3));
                EndSystemLine();
            }
            system.Check("invert_animations", "Flip assets if facing the other direction");
            if (HelpHovered()) WrappedTooltip("Mirrors the battle animations of a back attack.");
            EndBox();
        }
        EndPage();
    }

    private void DrawOrdered(string table, ChunkList record, FieldDef field, string[] labels, string[] ids, int shift,
                             ref ReadOnlyMemory<byte>? from, ref int[]? shown)
    {
        var held = record.Get(field.Id);
        if (shown == null || !Nullable.Equals(held, from))
            (from, shown) = (held, [.. LcfValue.Numbers(record, field).Select(value => value + shift).Where(command => command > 0 && command < labels.Length)]);
        int[] list = shown;
        if (!SystemLine(table, ids.Length)) return;
        for (int place = 0; place < ids.Length; place++)
        {
            ImGui.TableNextColumn();
            int command = place < list.Length ? list[place] : 0, to = command;
            ImGui.BeginDisabled(place > list.Length || work.ReadOnly);
            ImGui.SetNextItemWidth(Fill);
            if (ImGui.BeginCombo(ids[place], labels[command]))
            {
                for (int i = 0; i < labels.Length; i++)
                    if (ImGui.Selectable(labels[i], i == command)) to = i;
                ImGui.EndCombo();
            }
            ImGui.EndDisabled();
            if (to == command) continue;
            int[] next = to == 0 ? [.. list[..place], .. list[(place + 1)..]] : place < list.Length ? [.. list] : [.. list, to];
            if (to != 0) next[place] = to;
            LcfValue.SetNumbers(record, field, [.. next.Select(value => value - shift)]);
            _form.Touched = true;
        }
        EndSystemLine();
    }

    private void DrawSystemWindow(Game game, Bound system)
    {
        bool extra = !_form.Is2003 || system.Int("message_stretch") != 0 || system.Int("font_id") != 0;
        float settings = extra ? ImGui.GetFrameHeightWithSpacing() * 3f + ImGui.GetTextLineHeightWithSpacing() * 2f : ImGui.GetFrameHeightWithSpacing();
        PictureField(game, system, "Window graphic", "system_name", "System", MathF.Max(Em(4f), ImGui.GetContentRegionAvail().Y - settings));
        if (!extra) return;
        SystemName("Window background");
        DrawSystemChoices(system, "message_stretch", SystemBackgrounds);
        SystemName("Font");
        DrawSystemChoices(system, "font_id", SystemFonts);
    }

    private void DrawSystemVehicles(Game game, Bound system)
    {
        if (!SystemLine("##vehicles", SystemVehicles.Length)) return;
        foreach (var (name, key, index) in SystemVehicles)
        {
            ImGui.TableNextColumn();
            SystemName(name);
            PartField(game, system, "Vehicle graphic", key, index, GraphicKind.Character, Rest(Em(4f), 1));
        }
        EndSystemLine();
    }

    private static bool SystemLine(string id, int fields)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(ImGui.GetStyle().CellPadding.X, 0f));
        if (ImGui.BeginTable(id, fields, ImGuiTableFlags.SizingStretchSame)) return true;
        ImGui.PopStyleVar();
        return false;
    }

    private static void EndSystemLine()
    {
        ImGui.EndTable();
        ImGui.PopStyleVar();
    }

    private static void SystemName(string name)
    {
        Vector2 at = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(TextWidth(name), ImGui.GetTextLineHeight()));
        ImGui.GetWindowDrawList().AddText(at, ImGui.GetColorU32(Gray), name);
    }

    private static void DrawSystemChoices(Bound system, string key, string[] labels)
    {
        int value = system.Int(key);
        if (!SystemLine(Id("##", key), labels.Length)) return;
        for (int i = 0; i < labels.Length; i++)
        {
            ImGui.TableNextColumn();
            ImGui.BeginDisabled(system.Locked);
            if (ImGui.RadioButton(labels[i], i == value) && i != value) system.Set(key, i);
            ImGui.EndDisabled();
        }
        EndSystemLine();
    }

    private void DrawSystemParty(ChunkList record, FieldDef field)
    {
        var held = record.Get(field.Id);
        if (_systemParty == null || !Nullable.Equals(held, _systemPartyFrom)) (_systemPartyFrom, _systemParty) = (held, LcfValue.Numbers(record, field));
        int[] party = _systemParty;
        for (int i = 0; i < SystemMembers.Length; i++)
        {
            SystemName(SystemMembers[i]);
            int member = i < party.Length ? party[i] : 0;
            ImGui.BeginDisabled(i > party.Length);
            bool picked = _form.Pick(SystemMemberIds[i], "Actor", ref member, Fill, none: true);
            ImGui.EndDisabled();
            if (!picked) continue;
            int[] to = member == 0 ? party[..i] : i < party.Length ? [.. party] : [.. party, member];
            if (member != 0) to[i] = member;
            LcfValue.SetNumbers(record, field, to);
            _form.Touched = true;
        }
    }

    private static void DrawSystemSounds(Bound system, (string Key, string Name)[] sounds, int across)
    {
        for (int first = 0; first < sounds.Length; first += across)
        {
            ImGui.PushID(first);
            if (SystemLine("##line", across))
            {
                for (int i = first; i < first + across && i < sounds.Length; i++)
                {
                    ImGui.TableNextColumn();
                    SystemName(sounds[i].Name);
                    system.Sound(sounds[i].Key);
                }
                EndSystemLine();
            }
            ImGui.PopID();
        }
    }

    private void DrawSystemFades(Bound system, string fadeout, string fadein, string[] fadeins, bool easy = false)
    {
        SystemName("Fadeout screen");
        system.Choice(fadeout, SystemFadeouts);
        SystemName("Fadein screen");
        system.Choice(fadein, fadeins, easy ? EasyRest : Fill);
        if (easy) DrawEasyButton(system, EasySystem);
    }
}
