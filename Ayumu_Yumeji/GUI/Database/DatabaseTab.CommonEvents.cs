using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private static readonly string[] CommonEventTriggers = ["Autorun", "Parallel process", "Call"];
    private static readonly int[] CommonEventTriggerValues = [3, 4, 5];

    private void DrawCommonEvent(ChunkList record, long path)
    {
        var def = LcfSchema.Struct("CommonEvent");
        var commonEvent = _form.On(def, record);
        var style = ImGui.GetStyle();
        BeginPage(46f, 762f);

        Panel([161f, 161f, 424f], [0f, 1f], 12f);
        Box("Name", 0, 0);
        commonEvent.TextBox("name");
        EndBox();
        Box("Trigger", 1, 0);
        int trigger = commonEvent.Int("trigger"), at = Array.IndexOf(CommonEventTriggerValues, trigger);
        ImGui.SetNextItemWidth(Fill);
        ImGui.BeginDisabled(work.ReadOnly);
        if (ImGui.BeginCombo("##trigger", at >= 0 ? CommonEventTriggers[at] : Id(trigger.ToString(), "")))
        {
            for (int i = 0; i < CommonEventTriggers.Length; i++)
                if (ImGui.Selectable(CommonEventTriggers[i], i == at) && i != at) commonEvent.Set("trigger", CommonEventTriggerValues[i]);
            ImGui.EndCombo();
        }
        ImGui.EndDisabled();
        EndBox();
        Box("Condition switch", 2, 0);
        commonEvent.Check("switch_flag", "");
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        ImGui.BeginDisabled(commonEvent.Int("switch_flag") == 0);
        commonEvent.Pick("switch_id");
        ImGui.EndDisabled();
        EndBox();
        Box("Event commands", 0, 1, 3);
        if (_form.DrawCommands(def.Field("event_commands")!, record, path, Rest(Em(6f), 1))) _form.Touched = true;
        EndBox();
        EndPage();
    }
}
