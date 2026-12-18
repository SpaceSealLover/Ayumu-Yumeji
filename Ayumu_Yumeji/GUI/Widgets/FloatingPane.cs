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
    private Vector2 _min, _max, _least, _at, _size, _shownAt, _grab;
    private bool _fits, _moving, _keyed;

    public (Vector2 Min, Vector2 Max) Rect => _fits ? (_at, _at + _size) : default;

    public void Place(ref PanePlace place, ref bool stuck, float width, Vector2 min, Vector2 max, Vector2 inside)
    {
        var style = ImGui.GetStyle();
        float em = Em(1f), bar = ImGui.GetFrameHeight();
        (_min, _max, _least, _window) = (min, max, inside + style.WindowPadding * 2f + new Vector2(0f, bar), ImGuiP.FindWindowByName(title));
        if (!place.Placed) place = PanePlace.Freed(right, width, min, max, em);
        var context = ImGui.GetCurrentContext();
        bool dragged = !_window.IsNull && context.MovingWindow == _window;
        _keyed = !_window.IsNull && context.NavWindowingTarget == _window && (_keyed || _window.Pos != _shownAt);
        bool moving = dragged || _keyed;
        Vector2 mouse = ImGui.GetIO().MousePos;
        if (dragged && !_moving) _grab = mouse;
        if (stuck && (_keyed || (dragged && Vector2.Distance(mouse, _grab) >= Em(2f))))
        {
            stuck = false;
            place = place.Moved(_window.Pos, place.In(min, max, em, _least).Size, min, max);
        }
        else if (!stuck && !_window.IsNull && _window.Pos != _shownAt) place = place.Moved(_window.Pos, _window.SizeFull, min, max);
        if (!stuck && _moving && !moving && !_window.IsNull &&
            (right ? _window.Pos.X + _window.SizeFull.X >= MathF.Floor(max.X) - em : _window.Pos.X <= MathF.Ceiling(min.X) + em)) stuck = true;
        _moving = moving;
        if (stuck)
        {
            Vector2 low = new(MathF.Ceiling(min.X), MathF.Ceiling(min.Y)), high = new(MathF.Floor(max.X), MathF.Floor(max.Y));
            float wide = MathF.Max(0f, MathF.Min(MathF.Max(MathF.Round(width), MathF.Ceiling(_least.X)), high.X - low.X));
            (_at, _size) = (new Vector2(right ? high.X - wide : low.X, low.Y), new Vector2(wide, MathF.Max(0f, high.Y - low.Y)));
        }
        else (_at, _size) = place.In(min, max, em, _least);
        _fits = _size.X >= style.WindowMinSize.X && _size.Y >= MathF.Max(style.WindowMinSize.Y, bar + MathF.Max(0f, style.WindowRounding - 1f));
    }

    public bool Begin(ref PanePlace place, bool stuck, ref float width)
    {
        if (!_fits) return false;
        var (least, most) = stuck ? (new Vector2(MathF.Ceiling(_least.X), _size.Y), new Vector2(MathF.Floor(_max.X) - MathF.Ceiling(_min.X), _size.Y))
                                  : PanePlace.Reach(_at, _size, _min, _max, _least, Pulled(_window));
        ImGui.SetNextWindowPos(_at);
        ImGui.SetNextWindowSize(_size);
        ImGui.SetNextWindowSizeConstraints(least, most);
        ImGui.Begin(title, Flags);
        Vector2 at = ImGui.GetWindowPos(), size = ImGui.GetWindowSize();
        bool pulled = Pulled(ImGuiP.GetCurrentWindow()) != Vector2.Zero;
        if (stuck && pulled && size.X != _size.X) width = size.X;
        else if (!stuck && pulled && (at != _at || size != _size)) place = place.Resized(at, size, _min, _max, Em(1f));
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
