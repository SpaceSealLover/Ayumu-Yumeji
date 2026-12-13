using System.Numerics;
using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private readonly GridCursor _cursor = new();
    private int _cursorMap = -1;
    private double _cursorFlash = -1.0, _cursorMovedAt;
    private (Vector2 At, Vector2 Pivot)? _menuAt;
    private (int X, int Y)? _tileMenuAt;

    private bool CursorKeys(Map map, bool jumped)
    {
        bool toFlash = _flash is { } flash && flash.At != _cursorFlash;
        if (map.Id != _cursorMap || jumped || toFlash) PlaceCursor(map, toFlash);
        bool onTiles = _layer != EditLayer.Events;
        var shift = !onTiles ? GridCursor.Shift.Leaves
            : _tool is Tool.Select or Tool.Rectangle or Tool.Oval ? GridCursor.Shift.Stretches : GridCursor.Shift.Moves;
        bool keys = _cursor.Update(map.Width, map.Height, shift, escape: !onTiles && _chosen.Count > 0);
        var io = ImGui.GetIO();
        if (!keys || MouseBusy || _cursor.Step == (0, 0) || !io.KeyShift || io.KeyCtrl || io.KeyAlt) return keys;
        if (!onTiles) MoveSelected(map, _cursor.Step);
        else if (_tool == Tool.Select && _cursor.Stretched)
        {
            var (left, top, right, bottom) = _cursor.Area;
            Deselect();
            SelectArea(map, left, top, right - left + 1, bottom - top + 1);
        }
        return keys;
    }

    private bool MouseBusy => _stroking || _selecting || _selMoving || _dragEvent != 0;

    private void PlaceCursor(Map map, bool toFlash)
    {
        _cursorMap = map.Id;
        if (_flash is { } flash)
        {
            _cursorFlash = flash.At;
            if (toFlash)
            {
                _cursor.Place(flash.X, flash.Y);
                return;
            }
        }
        if (map.Events.TryGetValue(_selected, out var ev)) _cursor.Place(ev.X, ev.Y);
        else _cursor.Place((int)MathF.Floor(_center.X / 16f), (int)MathF.Floor(_center.Y / 16f));
    }

    private void MoveSelected(Map map, (int X, int Y) step)
    {
        if (Locked || _chosen.Count == 0)
        {
            _cursor.MoveBy(step.X, step.Y);
            return;
        }
        if (MoveEvents(map, Chosen(map), step.X, step.Y, merge: true) && map.Events.TryGetValue(_selected, out var ev)) _cursor.Place(ev.X, ev.Y, moved: true);
    }

    private void CursorActions(Map map, Vector2 topLeft, float tile, (int X, int Y)? hover)
    {
        if (MouseBusy || ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup)) return;
        var square = (_cursor.X, _cursor.Y);
        Vector2 min = topLeft + new Vector2(square.X, square.Y) * tile;
        var beside = GridCursor.Beside(min, min + new Vector2(tile));
        if (_layer == EditLayer.Events)
        {
            bool ends = work.Settings.ShowLinks && work.Settings.LinkDots && tile >= 6f;
            if (_cursor.Space) ClickSquare(map, square, ends, drags: false);
            else if (_cursor.Enter)
            {
                if (EventsAt(map, square).FirstOrDefault(e => e.Id == _selected) == null && EventsAt(map, square).FirstOrDefault() is { } first)
                    Select(first.Id);
                DoubleClickSquare(map, square, ends);
            }
            else if (_cursor.Menu) OpenSquareMenu(map, square, beside);
            else if (_cursor.Shown && ImGui.GetTime() - _cursorMovedAt >= ImGui.GetStyle().HoverDelayNormal)
                HoverTip(map, square, beside);
            return;
        }
        var io = ImGui.GetIO();
        if (_tool == Tool.Select)
        {
            if ((_cursor.Space || _cursor.Enter) && !InSelection(square)) Deselect();
            else if (_cursor.Menu)
            {
                if (!InSelection(square)) Deselect();
                (_menuAt, _tileMenuAt) = (beside, square);
                ImGui.OpenPopup("##tile_menu");
            }
            return;
        }
        if (ImGui.IsKeyPressed(ImGuiKey.I, false) && !io.KeyCtrl && !io.KeyAlt)
        {
            if ((_cursor.Shown ? square : hover) is { } at) PickTile(map, at.X, at.Y);
            else _cursor.Show();
        }
        if (!_cursor.Space && !_cursor.Enter) return;
        bool exact = io.KeyShift;
        var from = _cursor.Stretched && _tool is Tool.Rectangle or Tool.Oval ? (_cursor.FromX, _cursor.FromY) : square;
        (_stroking, _strokeUpper, _strokeStart, _strokeLast, _strokeSeed) = (true, _layer == EditLayer.Upper, from, square, Random.Shared.Next());
        _strokeOld.Clear();
        if (_tool == Tool.Pencil) Stamp(map, square.X, square.Y, exact);
        else if (_tool == Tool.Fill) FloodFill(map, square.X, square.Y, exact);
        else if (_tool == Tool.Rectangle) FillRectangle(map, from, square, exact);
        else FillOval(map, from, square, exact);
        EndStroke(map);
        Rebake();
        _cursor.Stretched = false;
    }

    private bool InSelection((int X, int Y) square) =>
        _selection is { } on && square.X >= on.X && square.Y >= on.Y && square.X < on.X + on.Tiles.Width && square.Y < on.Y + on.Tiles.Height;
}
