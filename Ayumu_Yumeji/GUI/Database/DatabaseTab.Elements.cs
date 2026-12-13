using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private static readonly string[] ElementTypes = ["Physical", "Magical"];
    private static readonly string[] ElementRanks = ["A", "B", "C", "D", "E"], ElementRates = ["a_rate", "b_rate", "c_rate", "d_rate", "e_rate"];

    private void DrawElement(Game game, ChunkList record)
    {
        var element = _form.On(LcfSchema.Struct("Attribute"), record);
        BeginPage(40f, 1f);

        Panel([1f, 1f], [0f, 0f, 1f], 8f);
        Box("Name", 0, 0);
        element.TextBox("name");
        EndBox();
        Box("Attribute type", 1, 0);
        element.Radios("type", ElementTypes);
        EndBox();
        Box("Damage multiplier", 0, 1, 2);
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(Em(0.75f), ImGui.GetStyle().CellPadding.Y));
        if (ImGui.BeginTable("##rates", ElementRanks.Length, ImGuiTableFlags.SizingStretchSame))
        {
            for (int rank = 0; rank < ElementRanks.Length; rank++)
            {
                ImGui.TableNextColumn();
                Labelled(ElementRanks[rank]);
                ElementNumber(element, ElementRates[rank], -PlayerLimits.MostInt, PlayerLimits.MostInt, "%");
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
        EndBox();
        UsesBox(game, 0, 2, 2);
        EndPage();
    }

    private static void ElementNumber(Bound of, string key, int least, int most, string unit)
    {
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        of.Number(key, least, most, -(TextWidth(unit) + inner));
        ImGui.SameLine(0, inner);
        ColoredText(Gray, unit);
    }

    private static void ElementSkipTo(float at)
    {
        ImGui.SameLine(0, 0);
        ImGui.SetCursorPosX(at);
    }
}
