using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

namespace Ayumu_Yumeji.GUI;

internal struct OptionRow
{
    private readonly float _start;
    private readonly float _limit;
    private readonly float _gap;
    private readonly bool _lines;
    private float _next, _pad;
    private bool _any;

    public OptionRow() : this(OptionGap) { }

    public OptionRow(float gap, bool wraps = true, bool lines = false)
    {
        _start = ImGui.GetCursorPosX();
        _limit = wraps ? _start + ImGui.GetContentRegionAvail().X : float.MaxValue;
        _gap = gap;
        _lines = lines;
        _next = _start;
        _pad = 0f;
        _any = false;
    }

    public void Checkbox(string label, ref bool value, string? help = null, bool disabled = false, float width = 0f)
    {
        float own = ControlWidth(label, help);
        Place(MathF.Max(width, own));
        ImGui.BeginDisabled(disabled);
        ImGui.Checkbox(label, ref value);
        ImGui.EndDisabled();
        if (help != null) HelpMarker(help);
        _pad = MathF.Max(0f, width - own);
    }

    public bool Radio(string label, bool active, string? help = null)
    {
        Place(ControlWidth(label, help));
        bool clicked = ImGui.RadioButton(label, active);
        if (help != null) HelpMarker(help);
        return clicked;
    }

    public void Place(float width)
    {
        if (_any)
        {
            if (_next + _gap + width <= _limit)
            {
                if (_lines) Divide(_pad + _gap * 0.5f);
                ImGui.SameLine(0, _pad + _gap);
                _next += _gap;
            }
            else
            {
                ImGui.SetCursorPosX(_start);
                _next = _start;
            }
        }
        _next += width;
        _pad = 0f;
        _any = true;
    }

    private static void Divide(float after)
    {
        var (min, max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        uint color = ImGui.ColorConvertFloat4ToU32(ImGui.GetStyle().Colors[(int)ImGuiCol.Separator]);
        ImGui.GetWindowDrawList().AddVLine(Whole(max.X + after), min.Y, max.Y, color);
    }

    public void Right(float width)
    {
        float at = MathF.Max(_start, _limit - width);
        if (_any && _next + _gap + width <= _limit) ImGui.SameLine(at);
        else ImGui.SetCursorPosX(at);
        (_next, _any) = (at, false);
    }

    internal static int Lines(ReadOnlySpan<float> widths, float gap)
    {
        float start = ImGui.GetCursorPosX(), limit = start + ImGui.GetContentRegionAvail().X, next = start;
        int lines = 1;
        for (int i = 0; i < widths.Length; i++)
        {
            if (i > 0)
            {
                if (next + gap + widths[i] <= limit) next += gap;
                else (next, lines) = (start, lines + 1);
            }
            next += widths[i];
        }
        return lines;
    }

    internal static float ControlWidth(string label, string? help) =>
        ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X + TextWidth(label) +
        (help == null ? 0f : HelpMarkerWidth);
}
