using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private readonly record struct ConditionLine(NeedKind Kind, int Id, string Type, string Number, string Name, bool Opens);

    private static readonly string[] ConditionTypes = ["Switch", "Variable", "Item", "Actor", "Timer"];

    private string _conditionFilter = "";
    private object? _conditionsOf;
    private (bool All, string Filter, PageOverlay? Pages) _conditionsShown;
    private readonly List<ConditionLine> _conditionList = [], _conditionRows = [];
    private readonly HashSet<(NeedKind Kind, int Id)> _mapConditions = [];
    private int _conditionMost = 1;
    private const int ValueColumn = 3;

    private void DrawConditions(Game game, Map map)
    {
        var settings = work.Settings;
        var style = ImGui.GetStyle();
        var pages = work.Pages;
        bool fresh = ListConditions(game, map, pages);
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

        var save = work.Save;
        bool fromSave = settings.PagesFromSave && save != null;
        float inner = style.ItemInnerSpacing.X, resets = ButtonWidth("Reset") + inner + ButtonWidth("Reset all");
        bool oneLine = OptionRow.ControlWidth("From the open save", null) + style.ItemSpacing.X + resets <= right - ImGui.GetCursorPosX();
        ImGui.BeginDisabled(save == null);
        if (ImGui.Checkbox("From the open save", ref fromSave)) settings.PagesFromSave = fromSave;
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip("When this is on, the values start as in the open save. Otherwise they start as in a new game. Your changes go on top either way.");
        ImGui.EndDisabled();
        if (oneLine) ImGui.SameLine(0, 0);
        ImGui.SetCursorPosX(right - resets);
        ImGui.BeginDisabled(!_mapConditions.Any(fact => pages.Value(fact.Kind, fact.Id) != pages.Beneath(fact.Kind, fact.Id)));
        if (ImGui.Button("Reset")) work.Pages = PageOverlay.From(pages.Under, pages.Facts.Where(fact => !_mapConditions.Contains((fact.Kind, fact.Id))));
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip("Undoes the changes to the values this map's event pages check, right-clicks on event pages included.");
        ImGui.EndDisabled();
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(!pages.Changed);
        if (ImGui.Button("Reset all")) work.Pages = new PageOverlay(pages.Under);
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip("Undoes every change on every map of this game, right-clicks on event pages included.");
        ImGui.EndDisabled();

        float all = OptionRow.ControlWidth("Show all", null) + style.ItemSpacing.X;
        ImGui.SetNextItemWidth(-(ClearButtonSize + style.ItemInnerSpacing.X + all));
        InputHint("##condition_filter", FittingHint("Filter by name or number", "Filter"), ref _conditionFilter, 128);
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        ClearButton("×##clear_condition_filter", "Clear the filter", ref _conditionFilter);
        ImGui.SameLine();
        ImGui.Checkbox("Show all", ref settings.ConditionsAll);
        if (HelpHovered()) WrappedTooltip("Lists every switch, variable, item, actor, and timer, not only the ones this map's event pages check.");

        if (_mapConditions.Count == 0 && !settings.ConditionsAll)
        {
            ImGui.PushTextWrapPos(0f);
            ColoredText(Gray, "No event page on this map has conditions.");
            ImGui.PopTextWrapPos();
            return;
        }
        if (!ImGui.BeginTable(NumberedTable("##condition_table", _conditionMost), 4, Grid | ImGuiTableFlags.ScrollY)) return;
        ImGui.TableSetupScrollFreeze(0, 1);
        TextColumn("Type", ConditionTypes.Max(TextWidth));
        NumberColumn("No.", _conditionMost);
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch);
        ControlColumn("Value", NumberWidth);
        HeadersRow("conditions", _conditionRows, fresh, column => ConditionOrder(column, pages));
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(_conditionRows.Count);
        while (clipper.Step())
            for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                var row = _conditionRows[i];
                ImGui.PushID((int)row.Kind);
                ImGui.PushID(row.Id);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                if (row.Opens && ConditionValue.Section(row.Kind) is { } section)
                {
                    RowSelectable("##row", framed: true, overlap: true);
                    if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left) && ImGui.TableGetHoveredColumn() != ValueColumn || EnterOnItem())
                        work.OpenRecord(section, row.Id);
                    ImGui.SameLine(0, 0);
                }
                else ImGui.AlignTextToFramePadding();
                TextFitted(row.Type);
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                TextFitted(row.Number);
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                TextFitted(row.Name);
                ImGui.TableNextColumn();
                ConditionValue.Draw(work, row.Kind, row.Id);
                ImGui.PopID();
                ImGui.PopID();
            }
        clipper.End();
        clipper.Destroy();
        EndGrid();
    }

    private bool ListConditions(Game game, Map map, PageOverlay pages)
    {
        var db = game.Database;
        bool all = work.Settings.ConditionsAll;
        var of = (map, all, db.Version, work.TranslationVersion);
        bool rebuilt = !Equals(_conditionsOf, of);
        if (rebuilt)
        {
            _conditionsOf = of;
            var facts = new SortedSet<(NeedKind Kind, int Id)>();
            foreach (var ev in map.Events.Values)
                foreach (var page in ev.Pages)
                    foreach (var (_, kind, id) in PageRules.Reads(page.Condition, db.Is2003)) facts.Add((kind, id));
            _mapConditions.Clear();
            _mapConditions.UnionWith(facts);
            if (all)
            {
                for (int id = 1; id <= db.SwitchCount; id++) facts.Add((NeedKind.Switch, id));
                for (int id = 1; id <= db.VariableCount; id++) facts.Add((NeedKind.Variable, id));
                foreach (int id in db.Items.Keys) facts.Add((NeedKind.Item, id));
                foreach (int id in db.Actors.Keys) facts.Add((NeedKind.Actor, id));
                for (int id = 1; id <= (db.Is2003 ? 2 : 1); id++) facts.Add((NeedKind.Other, id));
                foreach (var (kind, id, _) in pages.Facts) facts.Add((kind, id));
            }
            _conditionList.Clear();
            foreach (var (kind, id) in facts)
                _conditionList.Add(new ConditionLine(kind, id, ConditionTypes[(int)kind], kind == NeedKind.Other ? id.ToString() : id.ToString("0000"), kind switch
                {
                    NeedKind.Switch => _switchName(id),
                    NeedKind.Variable => _variableName(id),
                    NeedKind.Item => _itemName(id),
                    NeedKind.Actor => _actorName(id),
                    _ => "Seconds left",
                }, ConditionValue.Section(kind) is { } section && db.Table(section).ContainsKey(id)));
            _conditionMost = facts.Count == 0 ? 1 : facts.Max(fact => fact.Id);
        }
        string filter = _conditionFilter.Trim();
        var shown = (all, filter, pages);
        if (!rebuilt && shown == _conditionsShown) return false;
        _conditionsShown = shown;
        _conditionRows.Clear();
        foreach (var row in _conditionList)
            if (filter.Length == 0 || row.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) || row.Number.Contains(filter, StringComparison.Ordinal) ||
                row.Type.Contains(filter, StringComparison.OrdinalIgnoreCase))
                _conditionRows.Add(row);
        return true;
    }

    private static Comparison<ConditionLine>? ConditionOrder(string column, PageOverlay pages) => column switch
    {
        "Type" => (a, b) => a.Kind.CompareTo(b.Kind),
        "No." => (a, b) => a.Id.CompareTo(b.Id),
        "Name" => (a, b) => Natural.Compare(a.Name, b.Name),
        "Value" => (a, b) => pages.Value(a.Kind, a.Id).CompareTo(pages.Value(b.Kind, b.Id)),
        _ => null,
    };
}
