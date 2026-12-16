using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;

namespace Ayumu_Yumeji.GUI;

internal sealed class FloatingPane(string title, string content, bool right, bool rows = false)
{
    private const ImGuiWindowFlags Flags = ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse |
                                           ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing;

    private static readonly Vector2[] Corners = [new(1f, 1f), new(-1f, 1f), new(-1f, -1f), new(1f, -1f)];

    private static readonly (ImGuiDir Side, Vector2 Pull)[] Borders =
        [(ImGuiDir.Left, new(-1f, 0f)), (ImGuiDir.Right, new(1f, 0f)), (ImGuiDir.Up, new(0f, -1f)), (ImGuiDir.Down, new(0f, 1f))];

    private ImGuiWindowPtr _window;
    private Vector2 _min, _max, _least, _at, _size, _shownAt;
    private bool _fits;

    public (Vector2 Min, Vector2 Max) Rect => _fits ? (_at, _at + _size) : default;

    public void Place(ref PanePlace place, Vector2 min, Vector2 max, Vector2 inside, float width)
    {
        var style = ImGui.GetStyle();
        float em = Em(1f), bar = ImGui.GetFrameHeight();
        (_min, _max, _least, _window) = (min, max, inside + style.WindowPadding * 2f + new Vector2(0f, bar), ImGuiP.FindWindowByName(title));
        if (!place.Placed) place = PanePlace.Beside(right, width, min, max, em);
        else if (!_window.IsNull && _window.Pos != _shownAt) place = place.Moved(_window.Pos, _window.SizeFull, min, max);
        (_at, _size) = place.In(min, max, em, _least);
        _fits = _size.X >= style.WindowMinSize.X && _size.Y >= MathF.Max(style.WindowMinSize.Y, bar + MathF.Max(0f, style.WindowRounding - 1f));
    }

    public bool Begin(ref PanePlace place)
    {
        if (!_fits) return false;
        var (least, most) = PanePlace.Reach(_at, _size, _min, _max, _least, Pulled(_window));
        ImGui.SetNextWindowPos(_at);
        ImGui.SetNextWindowSize(_size);
        ImGui.SetNextWindowSizeConstraints(least, most);
        ImGui.Begin(title, Flags);
        Vector2 at = ImGui.GetWindowPos(), size = ImGui.GetWindowSize();
        if ((at != _at || size != _size) && Pulled(ImGuiP.GetCurrentWindow()) != Vector2.Zero) place = place.Resized(at, size, _min, _max, Em(1f));
        _shownAt = at;
        if (rows) BeginRowChild(content, ImGuiWindowFlags.NoMove);
        else ImGui.BeginChild(content, ImGuiWindowFlags.NoMove);
        return true;
    }

    public void End()
    {
        ImGui.EndChild();
        ImGui.End();
    }

    private static Vector2 Pulled(ImGuiWindowPtr window)
    {
        if (window.IsNull) return Vector2.Zero;
        if (ImGui.GetCurrentContext().NavWindowingTarget == window) return Vector2.One;
        uint active = ImGuiP.GetActiveID();
        if (active == 0) return Vector2.Zero;
        for (int corner = 0; corner < Corners.Length; corner++)
            if (active == ImGuiP.GetWindowResizeCornerID(window, corner)) return Corners[corner];
        foreach (var (side, pull) in Borders)
            if (active == ImGuiP.GetWindowResizeBorderID(window, side)) return pull;
        return Vector2.Zero;
    }
}
