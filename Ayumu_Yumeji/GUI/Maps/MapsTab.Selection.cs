using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private sealed record TileBlock(int Width, int Height, ushort[] Lower, ushort[] Upper);

    private sealed class Selection(int x, int y, TileBlock tiles)
    {
        public int X = x, Y = y;
        public readonly TileBlock Tiles = tiles;
        public ushort[]? UnderLower, UnderUpper;
        public ushort[] WasLower = [], WasUpper = [];
        public (int X0, int Y0, int X1, int Y1) Written;
        public TileEdit? Edit;
    }

    private Selection? _selection;
    private TileBlock? _tileClip;
    private bool _selecting, _selMoving;
    private (int X, int Y) _selFrom;
    private readonly HashSet<int> _chosen = [];
    private int _eventAnchor;

    private void Deselect()
    {
        _selection = null;
        _selecting = _selMoving = false;
    }

    private void Choose(int id)
    {
        _chosen.Clear();
        if (id != 0) _chosen.Add(id);
        SetSelected(id);
        _eventAnchor = id;
    }

    private bool Toggle(int id)
    {
        _eventAnchor = id;
        if (_chosen.Remove(id))
        {
            KeepSelected();
            return false;
        }
        _chosen.Add(id);
        SetSelected(id);
        return true;
    }

    private void SetSelected(int id)
    {
        if (_selected != id) (_selected, _selectedPage) = (id, 0);
    }

    private void KeepSelected()
    {
        if (!_chosen.Contains(_selected)) SetSelected(_chosen.Count > 0 ? _chosen.Min() : 0);
    }

    private List<MapEvent> Chosen(Map map) => [.. map.Events.Values.Where(e => _chosen.Contains(e.Id))];

    private void ChooseIn(Map map, (int X, int Y, int Width, int Height) area)
    {
        foreach (var ev in map.Events.Values)
            if (ev.X >= area.X && ev.Y >= area.Y && ev.X < area.X + area.Width && ev.Y < area.Y + area.Height) _chosen.Add(ev.Id);
        KeepSelected();
    }

    private void SelectArea(Map map, int x, int y, int width, int height)
    {
        ushort[] lower = new ushort[width * height], upper = new ushort[width * height];
        for (int j = 0; j < height; j++)
        {
            map.Lower.AsSpan(x + (y + j) * map.Width, width).CopyTo(lower.AsSpan(j * width));
            map.Upper.AsSpan(x + (y + j) * map.Width, width).CopyTo(upper.AsSpan(j * width));
        }
        _selection = new Selection(x, y, new TileBlock(width, height, lower, upper));
    }

    private void SelectAll(Map map)
    {
        if (_layer == EditLayer.Events)
        {
            _chosen.UnionWith(map.Events.Keys);
            KeepSelected();
            return;
        }
        SetTool(Tool.Select);
        Deselect();
        SelectArea(map, 0, 0, map.Width, map.Height);
    }

    private ushort LeftBehind()
    {
        ushort tile = _lowerBrush.Tiles[0];
        return tile < TileId.Lower ? (ushort)(tile - tile % 50) : tile;
    }

    private void Put(Map map, Selection area, bool under)
    {
        var tiles = area.Tiles;
        int x0 = Math.Max(0, area.X), y0 = Math.Max(0, area.Y);
        int x1 = Math.Min(map.Width, area.X + tiles.Width) - 1, y1 = Math.Min(map.Height, area.Y + tiles.Height) - 1;
        if (x1 < x0 || y1 < y0) return;
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                int at = x + y * map.Width, of = x - area.X + (y - area.Y) * tiles.Width;
                ushort lower = under ? area.UnderLower![at] : tiles.Lower[of], upper = under ? area.UnderUpper![at] : tiles.Upper[of];
                if (map.Lower[at] == lower && map.Upper[at] == upper) continue;
                map.SetLower(x, y, lower);
                map.SetUpper(x, y, upper);
                _rebake.Add((x / MapScene.ChunkTiles, y / MapScene.ChunkTiles));
            }
        var written = area.Written;
        area.Written = (Math.Min(written.X0, x0), Math.Min(written.Y0, y0), Math.Max(written.X1, x1), Math.Max(written.Y1, y1));
    }

    private void MoveSelection(Map map, Selection area, int x, int y, bool keep = true)
    {
        if (Locked) return;
        if (_doc is not { } doc) return;
        if (area.UnderLower == null || area.UnderUpper == null)
        {
            (area.UnderLower, area.UnderUpper) = ([.. map.Lower], [.. map.Upper]);
            ushort left = LeftBehind();
            for (int j = Math.Max(0, area.Y); j < Math.Min(map.Height, area.Y + area.Tiles.Height); j++)
                for (int i = Math.Max(0, area.X); i < Math.Min(map.Width, area.X + area.Tiles.Width); i++)
                    (area.UnderLower[i + j * map.Width], area.UnderUpper[i + j * map.Width]) = (left, (ushort)TileId.Upper);
        }
        if (area.Edit == null || doc.Undo.Count == 0 || !ReferenceEquals(doc.Undo[^1], area.Edit) || ReferenceEquals(area.Edit, doc.SavedAt))
        {
            area.Edit = null;
            (area.WasLower, area.WasUpper) = ([.. map.Lower], [.. map.Upper]);
            area.Written = (int.MaxValue, int.MaxValue, -1, -1);
        }
        Put(map, area, under: true);
        if (keep)
        {
            (area.X, area.Y) = (x, y);
            Put(map, area, under: false);
        }

        var edit = area.Edit ?? new TileEdit();
        edit.Cells.Clear();
        for (int j = area.Written.Y0; j <= area.Written.Y1; j++)
            for (int i = area.Written.X0; i <= area.Written.X1; i++)
            {
                int at = i + j * map.Width;
                if (map.Lower[at] != area.WasLower[at]) edit.Cells.Add((at, false, area.WasLower[at], map.Lower[at]));
                if (map.Upper[at] != area.WasUpper[at]) edit.Cells.Add((at, true, area.WasUpper[at], map.Upper[at]));
            }
        if (edit.Cells.Count > 0)
        {
            if (area.Edit == null) Push(area.Edit = edit);
        }
        else
        {
            if (area.Edit != null) doc.Undo.RemoveAt(doc.Undo.Count - 1);
            area.Edit = null;
            Settle(doc);
        }
        Rebake();
    }

    private void CopyTiles()
    {
        if (_selection is not { } area) return;
        _tileClip = area.Tiles;
        Deselect();
    }

    private void ClearTiles(Map map)
    {
        if (Locked) return;
        if (_selection is not { } area) return;
        MoveSelection(map, area, area.X, area.Y, keep: false);
        Deselect();
    }

    private void CutTiles(Map map)
    {
        if (Locked) return;
        if (_selection is not { } area) return;
        _tileClip = area.Tiles;
        ClearTiles(map);
    }

    private void PasteTiles(Map map, (int X, int Y)? at = null)
    {
        if (Locked) return;
        if (_tileClip is not { } tiles || _layer == EditLayer.Events) return;
        SetTool(Tool.Select);
        Deselect();
        var (x, y) = PasteAt(map, at, tiles.Width, tiles.Height);
        var area = new Selection(x, y, tiles) { UnderLower = [.. map.Lower], UnderUpper = [.. map.Upper] };
        _selection = area;
        MoveSelection(map, area, x, y);
    }

    private (int X, int Y) PasteAt(Map map, (int X, int Y)? at, int width, int height) =>
        at ?? (Math.Clamp((int)MathF.Floor(_center.X / 16f), 0, map.Width - 1) - width / 2, Math.Clamp((int)MathF.Floor(_center.Y / 16f), 0, map.Height - 1) - height / 2);

    private static (int X, int Y) Corner(Map map, Vector2 topLeft, float tile)
    {
        Vector2 mouse = (ImGui.GetIO().MousePos - topLeft) / tile;
        return (Math.Clamp((int)MathF.Floor(mouse.X + 0.5f), 0, map.Width), Math.Clamp((int)MathF.Floor(mouse.Y + 0.5f), 0, map.Height));
    }

    private void StartArea(Map map, Vector2 topLeft, float tile) => (_selecting, _selFrom) = (true, Corner(map, topLeft, tile));

    private (int X, int Y, int Width, int Height)? DragArea(ImDrawListPtr dl, Map map, Vector2 topLeft, float tile, Vector2 viewMin, Vector2 viewMax)
    {
        if (!_selecting) return null;
        var corner = Corner(map, topLeft, tile);
        int x0 = Math.Min(_selFrom.X, corner.X), y0 = Math.Min(_selFrom.Y, corner.Y), x1 = Math.Max(_selFrom.X, corner.X), y1 = Math.Max(_selFrom.Y, corner.Y);
        bool any = x1 > x0 && y1 > y0;
        if (ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            if (any) DrawDashes(dl, topLeft + new Vector2(x0, y0) * tile, topLeft + new Vector2(x1, y1) * tile, viewMin, viewMax);
            return null;
        }
        _selecting = false;
        return any ? (x0, y0, x1 - x0, y1 - y0) : null;
    }

    private void SelectWithMouse(ImDrawListPtr dl, Map map, bool hovered, Vector2 topLeft, float tile, Vector2 viewMin, Vector2 viewMax)
    {
        Vector2 mouse = (ImGui.GetIO().MousePos - topLeft) / tile;
        (int X, int Y) square = ((int)MathF.Floor(mouse.X), (int)MathF.Floor(mouse.Y));
        bool Inside() => _selection is { } on && square.X >= on.X && square.Y >= on.Y && square.X < on.X + on.Tiles.Width && square.Y < on.Y + on.Tiles.Height;

        if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            if (Inside() && !Locked) (_selMoving, _selFrom) = (true, (square.X - _selection!.X, square.Y - _selection.Y));
            else
            {
                Deselect();
                StartArea(map, topLeft, tile);
            }
        }
        bool held = ImGui.IsMouseDown(ImGuiMouseButton.Left);
        if (_selMoving)
        {
            if (!held || _selection is not { } moved) _selMoving = false;
            else
            {
                int x = Math.Clamp(square.X - _selFrom.X, 1 - moved.Tiles.Width, map.Width - 1);
                int y = Math.Clamp(square.Y - _selFrom.Y, 1 - moved.Tiles.Height, map.Height - 1);
                if ((x, y) != (moved.X, moved.Y)) MoveSelection(map, moved, x, y);
            }
        }
        if (DragArea(dl, map, topLeft, tile, viewMin, viewMax) is { } dragged) SelectArea(map, dragged.X, dragged.Y, dragged.Width, dragged.Height);
        if (hovered && ImGui.IsMouseReleased(ImGuiMouseButton.Right) && !_panned)
        {
            if (!Inside()) Deselect();
            ImGui.OpenPopup("##tile_menu");
        }
        if (_selection is { } area)
        {
            if (hovered && Inside() && !Locked) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
            Vector2 min = topLeft + new Vector2(area.X, area.Y) * tile;
            DrawDashes(dl, min, min + new Vector2(area.Tiles.Width, area.Tiles.Height) * tile, viewMin, viewMax);
        }
    }

    private static void DrawDashes(ImDrawListPtr dl, Vector2 min, Vector2 max, Vector2 viewMin, Vector2 viewMax)
    {
        const float dash = 4f, step = dash * 2f;
        uint dark = Rgba(0, 0, 0, 220), light = Rgba(255, 255, 255, 240);
        dl.AddOutline(min - Vector2.One, max + Vector2.One, dark);
        dl.AddOutline(min, max, dark);
        for (float x = min.X + MathF.Max(0f, MathF.Floor((viewMin.X - min.X) / step)) * step; x < MathF.Min(max.X, viewMax.X); x += step)
        {
            float end = MathF.Min(x + dash, max.X);
            dl.AddRectFilled(new Vector2(x, min.Y), new Vector2(end, min.Y + 1f), light);
            dl.AddRectFilled(new Vector2(x, max.Y - 1f), new Vector2(end, max.Y), light);
        }
        for (float y = min.Y + MathF.Max(0f, MathF.Floor((viewMin.Y - min.Y) / step)) * step; y < MathF.Min(max.Y, viewMax.Y); y += step)
        {
            float end = MathF.Min(y + dash, max.Y);
            dl.AddRectFilled(new Vector2(min.X, y), new Vector2(min.X + 1f, end), light);
            dl.AddRectFilled(new Vector2(max.X - 1f, y), new Vector2(max.X, end), light);
        }
    }
}
