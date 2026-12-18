using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

namespace Ayumu_Yumeji.GUI;

internal sealed class ButtonStrip
{
    private int _first;
    private int _reveal = -1;

    public void Reveal(int index) => _reveal = index;

    public int RightClicked { get; private set; } = -1;

    public int Draw(string id, IReadOnlyList<string> labels, int selected, float width, Func<int, Vector4?>? color = null)
    {
        RightClicked = -1;
        var style = ImGui.GetStyle();
        float gap = style.ItemInnerSpacing.X, pad = style.FramePadding.X * 2f;
        int count = labels.Count, clicked = -1;
        if (count == 0) return -1;

        float all = gap * (count - 1);
        for (int i = 0; i < count; i++) all += TextWidth(labels[i]) + pad;
        bool arrows = all > width;
        float arrow = ImGui.GetFontSize();
        float room = arrows ? width - (arrow + gap) * 2f : width;

        int last = count - 1;
        if (!arrows) _first = 0;
        else
        {
            _first = Math.Clamp(_first, 0, count - 1);
            if (_reveal >= 0 && _reveal < count)
            {
                if (_reveal < _first) _first = _reveal;
                while (_first < _reveal && LastFitting(labels, _first, room, gap, pad) < _reveal) _first++;
            }
            while (_first > 0 && LastFitting(labels, _first - 1, room, gap, pad) == count - 1) _first--;
            last = LastFitting(labels, _first, room, gap, pad);
        }
        _reveal = -1;

        float start = ImGui.GetCursorPosX();
        ImGui.PushID(id);
        if (arrows)
        {
            if (Arrow("##left", ImGuiDir.Left, _first == 0)) _first--;
            ImGui.SameLine(0, gap);
        }
        for (int i = _first; i <= last; i++)
        {
            if (i > _first) ImGui.SameLine(0, gap);
            bool on = i == selected;
            var text = color?.Invoke(i);
            if (on) ImGui.PushStyleColor(ImGuiCol.Button, Theme.Accent);
            if (text is { } shown) ImGui.PushStyleColor(ImGuiCol.Text, shown);
            if (ImGui.SmallButton(labels[i])) clicked = i;
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) RightClicked = i;
            if (text != null) ImGui.PopStyleColor();
            if (on) ImGui.PopStyleColor();
        }
        if (arrows)
        {
            ImGui.SameLine(0, 0);
            ImGui.SetCursorPosX(start + width - arrow);
            if (Arrow("##right", ImGuiDir.Right, last == count - 1)) _first++;
        }
        ImGui.PopID();
        return clicked;
    }

    private static int LastFitting(IReadOnlyList<string> labels, int first, float room, float gap, float pad)
    {
        float used = 0f;
        int last = first;
        for (int i = first; i < labels.Count; i++)
        {
            used += (i > first ? gap : 0f) + TextWidth(labels[i]) + pad;
            if (used > room && i > first) break;
            last = i;
        }
        return last;
    }

    private static bool Arrow(string id, ImGuiDir direction, bool disabled)
    {
        ImGui.BeginDisabled(disabled);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(ImGui.GetStyle().FramePadding.X, 0f));
        ImGui.PushItemFlag(ImGuiItemFlags.ButtonRepeat, true);
        bool clicked = ImGui.ArrowButton(id, direction);
        ImGui.PopItemFlag();
        ImGui.PopStyleVar();
        ImGui.EndDisabled();
        return clicked && !disabled;
    }
}
