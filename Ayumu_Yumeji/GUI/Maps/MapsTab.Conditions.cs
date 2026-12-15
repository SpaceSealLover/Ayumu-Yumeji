using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private readonly ConditionTable _conditionTable = new("conditions");
    private readonly HashSet<(NeedKind Kind, int Id)> _mapConditions = [];
    private object? _mapConditionsOf;
    private int _mapConditionsVersion;

    private void DrawConditions(Game game, Map map)
    {
        var settings = work.Settings;
        var style = ImGui.GetStyle();
        var db = game.Database;
        var of = (map, db.Version, work.TranslationVersion);
        if (!Equals(_mapConditionsOf, of))
        {
            _mapConditionsOf = of;
            _mapConditionsVersion++;
            _mapConditions.Clear();
            foreach (var ev in map.Events.Values)
                foreach (var page in ev.Pages)
                    foreach (var (_, kind, id) in PageRules.Reads(page.Condition, db.Is2003)) _mapConditions.Add((kind, id));
        }
        float right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        if (settings.EditorView)
        {
            float button = ButtonWidth("Game view");
            ImGui.AlignTextToFramePadding();
            ImGui.PushTextWrapPos(right - button - style.ItemSpacing.X);
            ColoredText(Gray, "The Editor view shows first pages.");
            ImGui.PopTextWrapPos();
            ImGui.SameLine(0, 0);
            ImGui.SetCursorPosX(right - button);
            if (ImGui.Button("Game view")) settings.EditorView = false;
        }

        ConditionTable.Controls(work, _mapConditions, "Undoes the changes to the values this map's event pages check, right-clicks on event pages included.");
        _conditionTable.FilterRow(ref settings.ConditionsAll, "Lists every switch, variable, item, actor, and timer, not only the ones this map's event pages check.");
        bool fresh = _conditionTable.List(work, db, _mapConditions, settings.ConditionsAll, _mapConditionsVersion);

        if (_mapConditions.Count == 0 && !settings.ConditionsAll)
        {
            ImGui.PushTextWrapPos(0f);
            ColoredText(Gray, "No event page on this map has conditions.");
            ImGui.PopTextWrapPos();
            return;
        }
        _conditionTable.Draw(work, fresh);
    }
}
