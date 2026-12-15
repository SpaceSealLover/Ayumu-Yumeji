using System.Globalization;
using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal static class ConditionValue
{
    private static readonly Vector4 Changed = Theme.Accent * new Vector4(0.4f, 0.4f, 0.4f, 1f);

    private static readonly (NeedKind Kind, DbSection Section)[] Sections =
        [(NeedKind.Switch, DbSections.Switches), (NeedKind.Variable, DbSections.Variables), (NeedKind.Item, DbSections.Items), (NeedKind.Actor, DbSections.Actors)];

    public static DbSection? Section(NeedKind kind) => Array.Find(Sections, pair => pair.Kind == kind).Section;

    public static NeedKind? Kind(DbSection section) => Array.FindIndex(Sections, pair => pair.Section == section) is var at and >= 0 ? Sections[at].Kind : null;

    public static void Draw(Workspace work, NeedKind kind, int id)
    {
        var pages = work.Pages;
        int value = pages.Value(kind, id), beneath = pages.Beneath(kind, id);
        bool changed = value != beneath, set;
        if (changed) ImGui.PushStyleColor(ImGuiCol.FrameBg, Changed);
        if (kind is NeedKind.Variable or NeedKind.Other)
        {
            ImGui.SetNextItemWidth(Fill);
            set = NumberInput("##condition", ref value, kind == NeedKind.Variable ? work.Game?.Runtime.Note(Measure.Variable, value) : null);
            if (kind == NeedKind.Other) value = Math.Max(0, value);
        }
        else
        {
            bool on = value != 0;
            set = ImGui.Checkbox("##condition", ref on);
            value = on ? 1 : 0;
        }
        if (changed)
        {
            ImGui.PopStyleColor();
            if (HelpHovered()) WrappedTooltip((pages.Under is SaveFile ? "In the open save: " : "In a new game: ") + Named(kind, beneath));
        }
        if (set) work.Pages = pages.With(kind, id, value);
    }

    private static string Named(NeedKind kind, int value) => kind switch
    {
        NeedKind.Switch => value != 0 ? "ON" : "OFF",
        NeedKind.Item => value != 0 ? "held" : "not held",
        NeedKind.Actor => value != 0 ? "in the party" : "not in the party",
        NeedKind.Other => Words.Counted(value, "second"),
        _ => value.ToString(CultureInfo.InvariantCulture),
    };
}
