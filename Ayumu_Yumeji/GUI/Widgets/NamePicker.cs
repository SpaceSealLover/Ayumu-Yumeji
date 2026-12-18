using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal static class NamePicker
{
    private static string _filter = "", _applied = "\0";
    private static readonly List<int> Rows = [];
    private static bool _scroll;
    private static int _shown = -1, _focused = -1;

    private static bool Begin(string id, string preview)
    {
        if (!FittedCombo(id, preview, ImGuiComboFlags.HeightLargest)) return false;
        if (ImGui.IsWindowAppearing())
        {
            (_filter, _applied, _scroll) = ("", "\0", true);
            ImGui.SetKeyboardFocusHere();
        }
        return true;
    }

    private static int List(int count, Func<int, string> label, int current, Func<int, Texture?>? picture = null, int first = 1, int most = 0, int around = -1)
    {
        var style = ImGui.GetStyle();
        float rowHeight = ImGui.GetTextLineHeightWithSpacing();
        float width = picture == null ? MathF.Max(ImGui.GetContentRegionAvail().X, Em(20f)) : Em(20f);
        float pictureWidth = Em(28.5f);
        ImGui.SetNextItemWidth(picture == null ? width : width + style.ItemSpacing.X + pictureWidth);
        if (ImGui.IsWindowAppearing()) (_shown, _focused) = (current, -1);
        InputHint("##filter", "Filter by name or number", ref _filter, 128);
        bool entered = EnterPressed();
        bool intoRows = ImGui.IsItemFocused() && ImGui.GetCurrentContext().NavMoveDir == ImGuiDir.Down;
        if (intoRows) ImGuiP.NavMoveRequestCancel();
        string filter = _filter.Trim();
        if (filter != _applied)
        {
            _applied = filter;
            Rows.Clear();
            if (int.TryParse(filter, out int typed) && typed - first >= count && typed <= most) Rows.Add(typed - first);
            for (int i = 0; i < count; i++)
                if (filter.Length == 0 || label(i).Contains(filter, StringComparison.OrdinalIgnoreCase)) Rows.Add(i);
            if (!Rows.Contains(_shown)) _shown = Rows.Count > 0 ? Rows[0] : -1;
        }

        int picked = entered && filter.Length > 0 && Rows.Count > 0 ? Rows[0] : -1;
        float height = rowHeight * (picture == null ? Math.Clamp(Rows.Count, 1, 14) : 14);
        ImGui.BeginChild("##rows", new Vector2(width, height));
        if (_scroll && Rows.IndexOf(around >= 0 ? around : current) is >= 0 and int centered) CenterRow(centered, rowHeight);
        _scroll = false;
        if (Rows.Count == 0) ColoredText(Gray, "Nothing matches.");
        int jump = TypedRow(Rows.Count, row => Typed(label(Rows[row])), _focused);
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(Rows.Count, rowHeight);
        int target = intoRows && Rows.Count > 0 ? Math.Max(0, Rows.IndexOf(current)) : jump;
        if (target >= 0) clipper.IncludeItemByIndex(target);
        while (clipper.Step())
            for (int row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
            {
                int i = Rows[row];
                ImGui.PushID(i);
                if (ImGui.Selectable("##row", i == current)) picked = i;
                if (row == target) FocusRow();
                if (ImGui.IsItemFocused()) _focused = row;
                if (ImGui.IsItemHovered() || ImGui.IsItemFocused()) _shown = i;
                ImGui.SameLine(0, 0);
                TextFitted(label(i));
                ImGui.PopID();
            }
        clipper.End();
        clipper.Destroy();
        ImGui.EndChild();
        if (picture != null)
        {
            ImGui.SameLine();
            Vector2 at = ImGui.GetCursorScreenPos(), box = new(pictureWidth, height);
            ImGui.Dummy(box);
            var dl = ImGui.GetWindowDrawList();
            dl.AddRectFilled(at, at + box, ImGui.GetColorU32(ImGuiCol.FrameBg));
            if (_shown >= 0 && _shown < count && picture(_shown) is { } texture) Previews.DrawFitted(dl, texture, at, box);
        }
        if (picked >= 0)
        {
            PickedAt = ImGui.GetFrameCount();
            ImGui.CloseCurrentPopup();
        }
        return picked;
    }

    private static string Typed(string label) =>
        label.Length >= 6 && label[4] == ':' && label[5] == ' ' && !label.AsSpan(0, 4).ContainsAnyExceptInRange('0', '9') ? label[6..] : label;

    public static int PickedAt { get; private set; } = -10;

    public static int Inside(int count, Func<int, string> label, int current, Func<int, Texture?>? picture = null)
    {
        if (ImGui.IsWindowAppearing())
        {
            (_filter, _applied, _scroll) = ("", "\0", true);
            ImGui.SetKeyboardFocusHere();
        }
        return List(count, label, current, picture);
    }

    public static int Pick(string id, string preview, int count, Func<int, string> label, int current, Func<int, Texture?>? picture = null,
                           int first = 1, int most = 0, int around = -1)
    {
        if (!Begin(id, preview)) return -1;
        int picked = List(count, label, current, picture, first, most, around);
        ImGui.EndCombo();
        return picked;
    }

    public static bool Number(string id, ref int value, int count, Func<int, string> name, float width, Func<int, Texture?>? picture = null,
                              string zero = "", bool grows = false)
    {
        ImGui.PushID(id);
        count = Math.Max(1, count);
        int typed = value, before = value, least = zero.Length > 0 ? 0 : 1, most = grows ? Math.Max(count, FileLimits.Names) : count;
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        var row = new OptionRow(inner);
        row.Place(NumberWidth);
        ImGui.SetNextItemWidth(NumberWidth);
        if (ImGui.InputInt("##number", ref typed, 0, 0)) value = Math.Clamp(typed, least, most);
        if (width > 0f) ImGui.SameLine(0, inner);
        else row.Place(NumberWidth - width);
        ImGui.SetNextItemWidth(width);
        if (Begin("##name", value == 0 && least == 0 ? zero : name(value)))
        {
            var (named, pictured, none) = (name, picture, zero);
            int picked = least == 0
                ? List(count + 1, i => i == 0 ? none : $"{i:0000}: {named(i)}", value, pictured == null ? null : i => i == 0 ? null : pictured(i), 0,
                       grows ? most : 0)
                : List(count, i => $"{i + 1:0000}: {named(i + 1)}", value - 1, pictured == null ? null : i => pictured(i + 1), 1, grows ? most : 0);
            if (picked >= 0) value = picked + least;
            ImGui.EndCombo();
        }
        ImGui.PopID();
        return value != before;
    }

    public static bool Name(string id, ref string value, IReadOnlyList<string> names, string first, Func<string, Texture?>? picture = null)
    {
        if (!Begin(id, value.Length == 0 ? first : value)) return false;
        var (all, none, current, pictured) = (names, first, value, picture);
        int at = current.Length == 0 ? 0 : -1;
        for (int i = 0; i < all.Count && at < 0; i++)
            if (string.Equals(all[i], current, StringComparison.OrdinalIgnoreCase)) at = i + 1;
        int picked = List(all.Count + 1, i => i == 0 ? none : all is NameList marked ? marked.Label(all[i - 1]) : all[i - 1], at,
                          pictured == null ? null : i => i == 0 ? null : pictured(all[i - 1]));
        ImGui.EndCombo();
        if (picked < 0 || picked == at) return false;
        value = picked == 0 ? "" : all[picked - 1];
        return true;
    }
}
