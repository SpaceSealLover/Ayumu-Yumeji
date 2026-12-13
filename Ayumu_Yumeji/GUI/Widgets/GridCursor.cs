using System.Numerics;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal sealed class GridCursor
{
    public enum Shift { Moves, Stretches, Leaves }

    public int X, Y;
    public int FromX, FromY;
    public bool Stretched;

    public bool Keyboard { get; private set; }
    public bool Shown { get; private set; }
    public bool Appeared { get; private set; }
    public bool Moved { get; private set; }
    public bool Acts { get; private set; }
    public (int X, int Y) Step { get; private set; }
    public bool Space { get; private set; }
    public bool Enter { get; private set; }
    public bool Menu { get; private set; }
    public bool Escape { get; private set; }
    public int Page { get; private set; }

    private bool _mouse;
    private int _frame = -1, _across = 1, _down = 1;

    private static readonly ImGuiKey[] Taken =
        [ImGuiKey.LeftArrow, ImGuiKey.RightArrow, ImGuiKey.UpArrow, ImGuiKey.DownArrow, ImGuiKey.Space, ImGuiKey.Enter, ImGuiKey.KeypadEnter];

    public bool Update(int across, int down, Shift shift = Shift.Moves, bool pages = false, bool escape = false)
    {
        int frame = ImGui.GetFrameCount();
        bool before = _frame == frame - 1, was = Shown && before, had = Keyboard && before;
        _frame = frame;
        (_across, _down) = (Math.Max(1, across), Math.Max(1, down));
        (X, Y) = (Math.Clamp(X, 0, _across - 1), Math.Clamp(Y, 0, _down - 1));
        (Appeared, Moved, Acts, Step, Space, Enter, Menu, Escape, Page) = (false, false, false, (0, 0), false, false, false, false, 0);

        var io = ImGui.GetIO();
        bool owned = escape && ImGuiP.GetKeyOwner(ImGuiKey.Escape) == ImGui.GetItemID();
        Keyboard = TakeKeys(pages, escape);
        Escape = owned && Keyboard && ImGui.IsKeyPressed(ImGuiKey.Escape, false);
        if (Keyboard && !had) _mouse = false;
        if (UI.MouseOver() && (io.MouseDelta != Vector2.Zero || ImGui.IsMouseClicked(ImGuiMouseButton.Left) ||
                               ImGui.IsMouseClicked(ImGuiMouseButton.Right) || ImGui.IsMouseClicked(ImGuiMouseButton.Middle)))
            (_mouse, Stretched) = (true, false);
        if (!Keyboard)
        {
            (Shown, Stretched) = (false, false);
            return false;
        }

        var context = ImGui.GetCurrentContext();
        Acts = context.NavCursorVisible && !_mouse;
        Step = Arrows();
        bool space = ImGui.IsKeyPressed(ImGuiKey.Space, false), enter = UI.EnterKey(), menu = UI.MenuKey();
        if (pages) Page = (ImGui.IsKeyPressed(ImGuiKey.PageDown) ? 1 : 0) - (ImGui.IsKeyPressed(ImGuiKey.PageUp) ? 1 : 0);
        if (Step != (0, 0) || space || enter || menu || Page != 0) Show();
        (Space, Enter, Menu) = (space && Acts, enter && Acts, menu && Acts);
        if (Step != (0, 0) && !io.KeyCtrl && !io.KeyAlt && !io.KeySuper && (!io.KeyShift || shift != Shift.Leaves))
        {
            if (!io.KeyShift || shift != Shift.Stretches) Stretched = false;
            else if (!Stretched) (FromX, FromY, Stretched) = (X, Y, true);
            MoveBy(Step.X, Step.Y);
        }
        Shown = context.NavCursorVisible && !_mouse;
        Appeared = Shown && !was;
        return Shown;
    }

    public void Show()
    {
        _mouse = false;
        ImGui.SetNavCursorVisible(true);
    }

    public void MoveBy(int dx, int dy) => Place(Math.Clamp(X + dx, 0, _across - 1), Math.Clamp(Y + dy, 0, _down - 1), moved: true);

    public void Place(int x, int y, bool moved = false)
    {
        if (moved && (x, y) != (X, Y)) Moved = true;
        (X, Y) = (x, y);
    }

    public (int Left, int Top, int Right, int Bottom) Area => Stretched
        ? (Math.Min(FromX, X), Math.Min(FromY, Y), Math.Max(FromX, X), Math.Max(FromY, Y))
        : (X, Y, X, Y);

    // While the item has keyboard focus, takes the arrow keys, Space and Enter away from ImGui's navigation so the canvas
    // can use them. pages adds Page Up and Page Down, escape adds Escape. ImGui.IsKeyPressed still reports them.
    public static bool TakeKeys(bool pages = false, bool escape = false)
    {
        if (!ImGui.IsItemFocused() || ImGui.GetIO().WantTextInput) return false;
        uint id = ImGui.GetItemID();
        foreach (var key in Taken) ImGuiP.SetKeyOwner(key, id);
        if (pages)
        {
            ImGuiP.SetKeyOwner(ImGuiKey.PageUp, id);
            ImGuiP.SetKeyOwner(ImGuiKey.PageDown, id);
        }
        if (escape) ImGuiP.SetKeyOwner(ImGuiKey.Escape, id);
        return true;
    }

    public static (int X, int Y) Arrows() =>
        (Pressed(ImGuiKey.RightArrow) - Pressed(ImGuiKey.LeftArrow), Pressed(ImGuiKey.DownArrow) - Pressed(ImGuiKey.UpArrow));

    private static int Pressed(ImGuiKey key) => ImGui.IsKeyPressed(key) ? 1 : 0;

    public void View(ref Vector2 center, Vector2 half)
    {
        if (!Shown) return;
        var io = ImGui.GetIO();
        if (Step != (0, 0) && io.KeyCtrl && !io.KeyAlt && !io.KeyShift)
        {
            Vector2 squares = Vector2.Max(Vector2.One, new Vector2(MathF.Round(half.X / 64f), MathF.Round(half.Y / 64f)));
            center += new Vector2(Step.X * squares.X, Step.Y * squares.Y) * 16f;
        }
        if (Moved)
        {
            Vector2 room = new(half.X >= 24f ? 16f : 0f, half.Y >= 24f ? 16f : 0f);
            Vector2 min = new Vector2(X, Y) * 16f - room, max = new Vector2(X + 1, Y + 1) * 16f + room;
            center = Vector2.Min(Vector2.Max(center, max - half), min + half);
            return;
        }
        var (x0, x1) = InSight((center.X - half.X) / 16f, (center.X + half.X) / 16f, _across);
        var (y0, y1) = InSight((center.Y - half.Y) / 16f, (center.Y + half.Y) / 16f, _down);
        (X, Y) = (Math.Clamp(X, x0, x1), Math.Clamp(Y, y0, y1));

        static (int First, int Last) InSight(float from, float to, int count)
        {
            int first = (int)MathF.Ceiling(from), last = (int)MathF.Floor(to) - 1;
            if (last < first) (first, last) = ((int)MathF.Floor(from), (int)MathF.Ceiling(to) - 1);
            return (Math.Clamp(first, 0, count - 1), Math.Clamp(last, 0, count - 1));
        }
    }

    public void Mark(ImDrawListPtr dl, Vector2 min, Vector2 max, bool inside = false)
    {
        Draw(dl, min, max, inside);
        if (Moved || Appeared) ScrollTo(min, max);
    }

    public static void ScrollTo(Vector2 min, Vector2 max) =>
        ImGuiP.ScrollToRect(ImGuiP.GetCurrentWindow(), new ImRect(min, max), ImGuiScrollFlags.KeepVisibleEdgeX | ImGuiScrollFlags.KeepVisibleEdgeY);

    public static (Vector2 At, Vector2 Pivot) Beside(Vector2 min, Vector2 max)
    {
        var viewport = ImGui.GetMainViewport();
        Vector2 middle = viewport.WorkPos + viewport.WorkSize * 0.5f;
        bool left = min.X + max.X > middle.X * 2f, up = min.Y + max.Y > middle.Y * 2f;
        return (new Vector2(left ? min.X : max.X, up ? min.Y : max.Y), new Vector2(left ? 1f : 0f, up ? 1f : 0f));
    }

    public static void Draw(ImDrawListPtr dl, Vector2 min, Vector2 max, bool inside = false)
    {
        (min, max) = (UI.Snap(min), UI.Snap(max));
        uint focus = ImGui.GetColorU32(Theme.Focus), dark = 0x96000000;
        if (inside && max.X - min.X >= 6f && max.Y - min.Y >= 6f)
        {
            dl.AddOutline(min, max, focus);
            dl.AddOutline(min + Vector2.One, max - Vector2.One, dark);
            return;
        }
        dl.AddOutline(min - new Vector2(2f), max + new Vector2(2f), focus);
        dl.AddOutline(min - Vector2.One, max + Vector2.One, dark);
    }
}
