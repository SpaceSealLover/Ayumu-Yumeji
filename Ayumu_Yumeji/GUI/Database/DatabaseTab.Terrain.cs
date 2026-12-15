using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private static readonly (string Name, string Chance, int Bit)[] TerrainBattles =
    [
        ("Preemptive attack", "special_back_party", 0), ("Back attack", "special_back_enemies", 1),
        ("Pincer attack", "special_lateral_enemies", 3), ("Surprise attack", "special_lateral_party", 2),
    ];
    private static readonly string[] TerrainBackgrounds = ["Battle background", "Background"], TerrainGrids = ["Shallow", "Deep"];
    private static readonly (string Name, string Key)[] TerrainGrid =
        [("Top Y", "grid_top_y"), ("Elongation", "grid_elongation"), ("Inclination", "grid_inclination")];
    private static readonly (string Key, string Name)[] TerrainPassages =
        [("boat_pass", "Boat can pass"), ("ship_pass", "Ship can pass"), ("airship_pass", "Airship can pass"), ("airship_land", "Airship can land")];
    private static readonly string[] TerrainDisplays = ["Normal", "Lower third is transparent", "Lower half is transparent", "Semi-transparent"];

    private void DrawTerrain(Game game, ChunkList record)
    {
        var def = LcfSchema.Struct("Terrain");
        var terrain = _form.On(def, record);
        var style = ImGui.GetStyle();
        bool later = _form.Is2003;
        BeginPage(52f, 339f);

        if (later) Panel([137f, 89f, 113f], [0f, 0f, 0f, 0f, 1f], 15.5f);
        else Panel([137f, 89f, 113f], [0f, 0f, 1f], 10f);
        Box("Name", 0, 0);
        terrain.TextBox("name", EasyRest);
        DrawEasyButton(terrain, EasyTerrain);
        EndBox();
        Box("Damage", 1, 0);
        terrain.Number("damage", -PlayerLimits.MostInt, PlayerLimits.MostInt, Fill);
        EndBox();
        Box("Encounter rate", 2, 0);
        terrain.Number("encounter_rate", 0, PlayerLimits.MostInt, -(TextWidth("%") + style.ItemInnerSpacing.X));
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        ColoredText(Gray, "%");
        EndBox();

        Box("Vehicle passage settings", 0, 1);
        for (int first = 0; first < TerrainPassages.Length; first += 2)
        {
            ImGui.PushID(first);
            if (TerrainLine("##line"))
            {
                for (int i = first; i < first + 2; i++)
                {
                    ImGui.TableNextColumn();
                    terrain.Check(TerrainPassages[i].Key, TerrainPassages[i].Name);
                }
                EndTerrainLine();
            }
            ImGui.PopID();
        }
        EndBox();
        Box("Character display", 1, 1, 2);
        int display = terrain.Int("bush_depth");
        for (int first = 0; first < TerrainDisplays.Length; first += 2)
        {
            ImGui.PushID(first);
            if (TerrainLine("##line"))
            {
                for (int i = first; i < first + 2; i++)
                {
                    ImGui.TableNextColumn();
                    ImGui.BeginDisabled(terrain.Locked);
                    if (ImGui.RadioButton(TerrainDisplays[i], i == display) && i != display) terrain.Set("bush_depth", i);
                    ImGui.EndDisabled();
                }
                EndTerrainLine();
            }
            ImGui.PopID();
        }
        EndBox();

        if (later) DrawTerrain2003(game, terrain);
        else
        {
            Box("Battle background graphic", 0, 2, 3);
            PictureField(game, terrain, "Battle background graphic", "background_name", "Backdrop", Rest(Em(4f), 1));
            EndBox();
        }
        EndPage();
    }

    private void DrawTerrain2003(Game game, Bound terrain)
    {
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X;
        Box("Footsteps", 0, 2);
        terrain.Sound("footstep");
        terrain.Check("on_damage_se", "Only when damage is taken");
        EndBox();

        Box("Battle formation rate", 1, 2, 2);
        var flags = terrain.Def.Field("special_flags")!;
        float names = 0f;
        foreach (var (name, _, _) in TerrainBattles) names = MathF.Max(names, OptionRow.ControlWidth(name, null));
        for (int first = 0; first < TerrainBattles.Length; first += 2)
        {
            ImGui.PushID(first);
            if (TerrainLine("##line"))
            {
                for (int i = first; i < first + 2; i++)
                {
                    ImGui.TableNextColumn();
                    float from = ImGui.GetCursorPosX();
                    bool on = LcfValue.Bit(terrain.Record, flags, TerrainBattles[i].Bit);
                    ImGui.BeginDisabled(terrain.Locked);
                    bool ticked = ImGui.Checkbox(TerrainBattles[i].Name, ref on);
                    ImGui.EndDisabled();
                    if (ticked)
                    {
                        LcfValue.SetBit(terrain.Record, flags, TerrainBattles[i].Bit, on, TerrainBattles.Length);
                        _form.Touched = true;
                    }
                    ElementSkipTo(from + names + style.ItemSpacing.X);
                    ImGui.BeginDisabled(!on);
                    terrain.Number(TerrainBattles[i].Chance, 0, 100, ShortNumberWidth);
                    ImGui.SameLine(0, inner);
                    ColoredText(Gray, "%");
                    ImGui.EndDisabled();
                }
                EndTerrainLine();
            }
            ImGui.PopID();
        }
        EndBox();

        Box("Field depth", 0, 3, 3);
        terrain.Radios("grid_location", TerrainGrids);
        foreach (var (name, key) in TerrainGrid)
        {
            ImGui.SameLine(0, OptionGap);
            Labelled(name);
            terrain.Number(key, -PlayerLimits.MostInt, PlayerLimits.MostInt);
        }
        EndBox();

        Box("Battle background graphic", 0, 4, 3);
        terrain.Radios("background_type", TerrainBackgrounds);
        if (terrain.Int("background_type") == 0)
            PictureField(game, terrain, "Battle background graphic", "background_name", "Backdrop", Rest(Em(4f), 1));
        else if (TerrainLine("##frames"))
        {
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ColoredText(Gray, "Background (back)");
            DrawTerrainFrame(game, terrain, "Background (back)", "background_a_name", "background_a_scrollh", "background_a_scrollv");
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ColoredText(Gray, "Background (front)");
            ImGui.SameLine();
            terrain.Check("background_b", "Display");
            ImGui.BeginDisabled(terrain.Int("background_b") == 0);
            DrawTerrainFrame(game, terrain, "Background (front)", "background_b_name", "background_b_scrollh", "background_b_scrollv");
            ImGui.EndDisabled();
            EndTerrainLine();
        }
        EndBox();
    }

    private void DrawTerrainFrame(Game game, Bound terrain, string title, string key, string across, string down)
    {
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        PictureField(game, terrain, title, key, "Frame", Rest(Em(4f), 3), keyed: true);
        float names = MathF.Max(OptionRow.ControlWidth("Loop horizontally", null), OptionRow.ControlWidth("Loop vertically", null));
        float speed = ImGui.GetCursorPosX() + names + inner;
        foreach (var (name, scroll) in (ReadOnlySpan<(string, string)>)[("Loop horizontally", across), ("Loop vertically", down)])
        {
            terrain.Check(scroll, name);
            ElementSkipTo(speed);
            ImGui.BeginDisabled(terrain.Int(scroll) == 0);
            terrain.Number(Id(scroll, "_speed"), -PlayerLimits.BackgroundSpeed, PlayerLimits.BackgroundSpeed, ShortNumberWidth);
            ImGui.EndDisabled();
        }
    }

    private static bool TerrainLine(string id)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(ImGui.GetStyle().CellPadding.X, 0f));
        if (ImGui.BeginTable(id, 2, ImGuiTableFlags.SizingStretchSame)) return true;
        ImGui.PopStyleVar();
        return false;
    }

    private static void EndTerrainLine()
    {
        ImGui.EndTable();
        ImGui.PopStyleVar();
    }
}
