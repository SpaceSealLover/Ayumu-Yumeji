using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal readonly record struct ConditionLine(NeedKind Kind, int Id, string Type, string Number, string Name, bool Opens);

internal sealed class ConditionTable(string id)
{
    private const int ValueColumn = 3;

    private static readonly string[] Types = ["Switch", "Variable", "Item", "Actor", "Timer"];

    private PageOverlay? _pages;
    private string _filter = "";
    private object? _listedOf;
    private (bool All, string Filter) _shown;
    private readonly List<ConditionLine> _list = [], _rows = [];
    private int _most = 1;

    public static ConditionLine Line(Workspace work, Database db, NeedKind kind, int id) =>
        new(kind, id, Types[(int)kind], kind == NeedKind.Other ? id.ToString() : id.ToString("0000"), kind switch
        {
            NeedKind.Switch => work.Term(db.SwitchName(id)),
            NeedKind.Variable => work.Term(db.VariableName(id)),
            NeedKind.Item => work.Term(db.ItemName(id)),
            NeedKind.Actor => work.Term(db.ActorName(id)),
            _ => "Seconds left",
        }, ConditionValue.Section(kind) is { } section && db.Table(section).ContainsKey(id));

    public static void Controls(Workspace work, HashSet<(NeedKind Kind, int Id)> listed, string resetHelp)
    {
        var settings = work.Settings;
        var style = ImGui.GetStyle();
        var pages = work.Pages;
        float right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        var save = work.Save;
        bool fromSave = settings.PagesFromSave && save != null;
        float inner = style.ItemInnerSpacing.X, resets = ButtonWidth("Reset") + inner + ButtonWidth("Reset all") + inner + ButtonWidth("Write");
        bool oneLine = OptionRow.ControlWidth("From the open save", null) + style.ItemSpacing.X + resets <= right - ImGui.GetCursorPosX();
        ImGui.BeginDisabled(save == null);
        if (ImGui.Checkbox("From the open save", ref fromSave)) settings.PagesFromSave = fromSave;
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip("When this is on, the values start as in the open save. Otherwise they start as in a new game. Your changes go on top either way.");
        ImGui.EndDisabled();
        if (oneLine) ImGui.SameLine(0, 0);
        ImGui.SetCursorPosX(right - resets);
        ImGui.BeginDisabled(!listed.Any(fact => pages.Value(fact.Kind, fact.Id) != pages.Beneath(fact.Kind, fact.Id)));
        if (ImGui.Button("Reset")) work.Pages = PageOverlay.From(pages.Under, pages.Facts.Where(fact => !listed.Contains((fact.Kind, fact.Id))));
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip(resetHelp);
        ImGui.EndDisabled();
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(!pages.Changed);
        if (ImGui.Button("Reset all")) work.Pages = new PageOverlay(pages.Under);
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip("Undoes every change on every map of this game, right-clicks on event pages included.");
        ImGui.EndDisabled();
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(save == null || work.ReadOnly || !pages.Changed);
        if (ImGui.Button("Write") && save != null) Write(work, save);
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip(save == null ? "Writes your changes into the open save. Open a save on the Save tab first."
                : work.ReadOnly ? "The game is open read-only."
                : "Writes your changes into the open save, so they stop being changes here. Save it on the Save tab to keep them.");
        ImGui.EndDisabled();
    }

    private static void Write(Workspace work, SaveFile save)
    {
        var pages = work.Pages;
        int written = 0, left = 0;
        foreach (var (kind, id, value) in pages.Facts.Where(fact => fact.Value != pages.Beneath(fact.Kind, fact.Id)).ToList())
            switch (kind)
            {
                case NeedKind.Switch: save.SetSwitch(id, value != 0); written++; break;
                case NeedKind.Variable: save.SetVariable(id, value); written++; break;
                case NeedKind.Item: save.SetItem(id, value == 0 ? 0 : Math.Max(1, save.ItemCount(id))); written++; break;
                case NeedKind.Actor when save.SetInParty(id, value != 0): written++; break;
                default: left++; break;
            }
        work.SaveChanged();
        var now = work.Pages;
        work.Pages = PageOverlay.From(now.Under, now.Facts.Where(fact => fact.Value != now.Beneath(fact.Kind, fact.Id)));
        work.Log.Log($"Wrote {Words.Counted(written, "change")} into {Path.GetFileName(save.Path)}; save it on the Save tab to keep them." +
                     (left > 0 ? $" {Words.Counted(left, "change")} couldn't be written (timers, or a party that's already full), so they stay here." : ""));
    }

    public void FilterRow(ref bool all, string allHelp)
    {
        var style = ImGui.GetStyle();
        float width = OptionRow.ControlWidth("Show all", null) + style.ItemSpacing.X;
        ImGui.SetNextItemWidth(-(ClearButtonSize + style.ItemInnerSpacing.X + width));
        InputHint("##condition_filter", FittingHint("Filter by name or number", "Filter"), ref _filter, 128);
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        ClearButton("×##clear_condition_filter", "Clear the filter", ref _filter);
        ImGui.SameLine();
        ImGui.Checkbox("Show all", ref all);
        if (HelpHovered()) WrappedTooltip(allHelp);
    }

    public bool List(Workspace work, Database db, IEnumerable<(NeedKind Kind, int Id)> own, bool all, object of)
    {
        bool rebuilt = !Equals(_listedOf, (of, all));
        if (rebuilt)
        {
            _listedOf = (of, all);
            var facts = new SortedSet<(NeedKind Kind, int Id)>(own);
            if (all)
            {
                for (int id = 1; id <= db.SwitchCount; id++) facts.Add((NeedKind.Switch, id));
                for (int id = 1; id <= db.VariableCount; id++) facts.Add((NeedKind.Variable, id));
                foreach (int id in db.Items.Keys) facts.Add((NeedKind.Item, id));
                foreach (int id in db.Actors.Keys) facts.Add((NeedKind.Actor, id));
                for (int id = 1; id <= (db.Is2003 ? 2 : 1); id++) facts.Add((NeedKind.Other, id));
                foreach (var (kind, id, _) in work.Pages.Facts) facts.Add((kind, id));
            }
            _list.Clear();
            foreach (var (kind, id) in facts) _list.Add(Line(work, db, kind, id));
            _most = facts.Count == 0 ? 1 : facts.Max(fact => fact.Id);
        }
        string filter = _filter.Trim();
        if (!rebuilt && (all, filter) == _shown) return false;
        _shown = (all, filter);
        _rows.Clear();
        foreach (var row in _list)
            if (filter.Length == 0 || row.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) || row.Number.Contains(filter, StringComparison.Ordinal) ||
                row.Type.Contains(filter, StringComparison.OrdinalIgnoreCase))
                _rows.Add(row);
        return true;
    }

    public void Draw(Workspace work, bool rebuilt)
    {
        var pages = work.Pages;
        bool fresh = rebuilt || !ReferenceEquals(_pages, pages);
        _pages = pages;
        if (!ImGui.BeginTable(NumberedTable("##" + id, _most), 4, Grid | ImGuiTableFlags.ScrollY)) return;
        ImGui.TableSetupScrollFreeze(0, 1);
        TextColumn("Type", Types.Max(TextWidth));
        NumberColumn("No.", _most);
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch);
        ControlColumn("Value", NumberWidth);
        HeadersRow(id, _rows, fresh, column => Order(column, pages));
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(_rows.Count);
        while (clipper.Step())
            for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                var row = _rows[i];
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

    private static Comparison<ConditionLine>? Order(string column, PageOverlay pages) => column switch
    {
        "Type" => (a, b) => a.Kind.CompareTo(b.Kind),
        "No." => (a, b) => a.Id.CompareTo(b.Id),
        "Name" => (a, b) => Natural.Compare(a.Name, b.Name),
        "Value" => (a, b) => pages.Value(a.Kind, a.Id).CompareTo(pages.Value(b.Kind, b.Id)),
        _ => null,
    };
}
