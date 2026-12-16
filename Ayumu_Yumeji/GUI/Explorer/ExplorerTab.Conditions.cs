using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private readonly ConditionTable _conditionTable = new("explorer_conditions");
    private readonly HashSet<(NeedKind Kind, int Id)> _conditionFacts = [];
    private (MapGraph? Graph, int Selected, int Routes, int Ways, int Hidden, int Game, int Translation) _conditionsOf;

    private void DrawConditions(Game game, MapGraph graph)
    {
        var settings = work.Settings;
        float right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X, skip = OptionRow.ControlWidth("Skip closed routes", null);
        bool oneLine = OptionRow.ControlWidth("Use conditions", null) + ImGui.GetStyle().ItemSpacing.X + skip <= right - ImGui.GetCursorPosX();
        ImGui.Checkbox("Use conditions", ref settings.ExplorerUseConditions);
        if (HelpHovered())
            WrappedTooltip("Links and routes follow the values below, which are the Conditions tab's: a new game's or the open save's, with your changes on top. " +
                           "Routes only take the links they allow, and the links they don't allow are red and dashed.");
        if (oneLine) ImGui.SameLine(0, 0);
        ImGui.SetCursorPosX(right - skip);
        ImGui.BeginDisabled(!settings.ExplorerUseConditions);
        ImGui.Checkbox("Skip closed routes", ref settings.ExplorerSkipClosed);
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("When no route is open now, shows none instead of the closed routes and what stops them.");
        ImGui.EndDisabled();
        if (!settings.ExplorerUseConditions)
        {
            ImGui.PushTextWrapPos(0f);
            ColoredText(Gray, "Links and routes ignore the values until this is on.");
            ImGui.PopTextWrapPos();
            return;
        }
        int node = graph.NodeOf(_selected);
        if (node >= 0) ShownRoutes(graph);
        TickedWays(graph);
        var now = (graph, _selected, _routesVersion, _tickedVersion, _hiddenVersion, work.GameVersion, work.TranslationVersion);
        if (_conditionsOf != now)
        {
            _conditionsOf = now;
            ListConditions(game, graph, node);
        }
        ConditionTable.Controls(work, _conditionFacts, "Undoes the changes to the values listed here, right-clicks on event pages included.");
        _conditionTable.FilterRow(ref settings.ExplorerConditionsAll, "Lists every switch, variable, item, actor, and timer, not only the ones the selected map's links and the routes shown check.");
        bool fresh = _conditionTable.List(work, game.Database, _conditionFacts, settings.ExplorerConditionsAll, now);
        if (_conditionFacts.Count == 0 && !settings.ExplorerConditionsAll)
        {
            ImGui.PushTextWrapPos(0f);
            ColoredText(Gray, node < 0 ? "Select a map to list what its links and the routes check." : IsHidden(node) ? "Not reached yet." : "No link of this map and no route shown has conditions.");
            ImGui.PopTextWrapPos();
            return;
        }
        _conditionTable.Draw(work, fresh);
    }

    private void ListConditions(Game game, MapGraph graph, int node)
    {
        var guards = new HashSet<Guard>();
        if (node >= 0 && !IsHidden(node))
        {
            var ticked = TickedWays(graph);
            foreach (int p in graph.PairsOf(node))
            {
                var pair = graph.Pairs[p];
                foreach (int from in (ReadOnlySpan<int>)[node, pair.Other(node)])
                    if (Has(graph, ticked, p, from))
                        foreach (var teleport in pair.From(from).Teleports) guards.Add(graph.Guards[teleport.Guard]);
            }
            foreach (var route in _shownRoutes)
                for (int step = 0; step + 1 < route.Nodes.Length; step++) guards.Add(StepTeleport(game, graph, route.Nodes[step], route.Nodes[step + 1]).Guard);
        }
        _conditionFacts.Clear();
        _conditionFacts.UnionWith(guards.SelectMany(guard => guard.Reads()));
    }
}
