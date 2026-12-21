using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private readonly Dictionary<int, ushort> _strokeOld = [];
    private bool _stroking, _strokeUpper;
    private (int X, int Y) _strokeStart, _strokeLast;

    private void SetTile(Map map, int x, int y, ushort tile)
    {
        if (Locked) return;
        if (!map.Holds(x, y)) return;
        int index = x + y * map.Width;
        ushort old = _strokeUpper ? map.Upper[index] : map.Lower[index];
        if (old == tile) return;
        _strokeOld.TryAdd(index, old);
        if (_strokeUpper) map.SetUpper(x, y, tile);
        else map.SetLower(x, y, tile);
        _rebake.Add((x / MapScene.ChunkTiles, y / MapScene.ChunkTiles));
    }

    private void Join(Map map, int x0, int y0, int x1, int y1)
    {
        if (_strokeUpper) return;
        for (int y = Math.Max(0, y0 - 1); y <= Math.Min(map.Height - 1, y1 + 1); y++)
            for (int x = Math.Max(0, x0 - 1); x <= Math.Min(map.Width - 1, x1 + 1); x++)
                SetTile(map, x, y, Autotile.Bound(map, x, y));
    }

    private void Stamp(Map map, int x, int y, bool exact)
    {
        var brush = Current;
        if (Scattered)
        {
            SetTile(map, x, y, BrushAt(x, y));
            if (!exact) Join(map, x, y, x, y);
            return;
        }
        int gx = _strokeStart.X + (int)MathF.Floor((float)(x - _strokeStart.X) / brush.Width) * brush.Width;
        int gy = _strokeStart.Y + (int)MathF.Floor((float)(y - _strokeStart.Y) / brush.Height) * brush.Height;
        for (int j = 0; j < brush.Height; j++)
            for (int i = 0; i < brush.Width; i++) SetTile(map, gx + i, gy + j, brush.Tiles[i + j * brush.Width]);
        if (!exact) Join(map, gx, gy, gx + brush.Width - 1, gy + brush.Height - 1);
    }

    private bool Scattered => work.Settings.RandomTiles && Current.Tiles.Length > 1;
    private int _strokeSeed;

    private ushort BrushAt(int x, int y)
    {
        var brush = Current;
        if (Scattered) return brush.Tiles[(int)((uint)HashCode.Combine(x, y, _strokeSeed) % (uint)brush.Tiles.Length)];
        int i = ((x - _strokeStart.X) % brush.Width + brush.Width) % brush.Width, j = ((y - _strokeStart.Y) % brush.Height + brush.Height) % brush.Height;
        return brush.Tiles[i + j * brush.Width];
    }

    private static void DrawPalette(ImDrawListPtr dl, Texture palette, Vector2 origin, Vector2 size)
    {
        dl.AddRectFilled(origin, origin + size, GameArt.Back);
        Sampling.Pixel(dl);
        dl.AddImage(palette.Ref, origin, origin + size);
        Sampling.Smooth(dl);
    }

    private static (int Left, int Top, int Right, int Bottom) Between((int X, int Y) from, (int X, int Y) to) =>
        (Math.Min(from.X, to.X), Math.Min(from.Y, to.Y), Math.Max(from.X, to.X), Math.Max(from.Y, to.Y));

    private void FillRectangle(Map map, (int X, int Y) from, (int X, int Y) to, bool exact)
    {
        var (x0, y0, x1, y1) = Between(from, to);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++) SetTile(map, x, y, BrushAt(x, y));
        if (!exact) Join(map, x0, y0, x1, y1);
    }

    private void FillOval(Map map, (int X, int Y) from, (int X, int Y) to, bool exact)
    {
        var (x0, y0, x1, y1) = Between(from, to);
        var rows = Oval(x1 - x0 + 1, y1 - y0 + 1);
        for (int j = 0; j < rows.Length; j++)
            for (int x = x0 + rows[j].First; x <= x0 + rows[j].Last; x++) SetTile(map, x, y0 + j, BrushAt(x, y0 + j));
        if (exact) return;
        for (int j = 0; j < rows.Length; j++)
            if (rows[j].First <= rows[j].Last) Join(map, x0 + rows[j].First, y0 + j, x0 + rows[j].Last, y0 + j);
    }

    private (int Width, int Height, (int First, int Last)[]? Rows) _oval;

    private (int First, int Last)[] Oval(int width, int height)
    {
        if (_oval.Rows == null || (_oval.Width, _oval.Height) != (width, height)) _oval = (width, height, OvalRows(width, height));
        return _oval.Rows!;
    }

    private static unsafe (int First, int Last)[] OvalRows(int width, int height)
    {
        var rows = new (int First, int Last)[height];
        if (width <= 2 || height <= 2)
        {
            Array.Fill(rows, (0, width - 1));
            return rows;
        }
        Array.Fill(rows, (0, -1));
        if (!OperatingSystem.IsWindows())
        {
            double rx = width / 2.0, ry = height / 2.0;
            for (int y = 0; y < height; y++)
            {
                double dy = (y + 0.5 - ry) / ry;
                double under = 1.0 - dy * dy;
                if (under < 0) continue;
                double half = rx * Math.Sqrt(under);
                int first = Math.Clamp((int)Math.Floor(rx - half + 0.5), 0, width - 1);
                int last = Math.Clamp((int)Math.Ceiling(rx + half - 0.5) - 1, first - 1, width - 1);
                if (first <= last) rows[y] = (first, last);
            }
            return rows;
        }
        nint dc = CreateCompatibleDC(0);
        if (dc == 0) return rows;
        var header = new BitmapInfoHeader { Size = (uint)sizeof(BitmapInfoHeader), Width = width, Height = -height, Planes = 1, BitCount = 32 };
        uint* pixels = null;
        nint picture = CreateDIBSection(dc, &header, 0, &pixels, 0, 0);
        if (picture != 0 && pixels != null)
        {
            nint before = SelectObject(dc, picture);
            SelectObject(dc, GetStockObject(WhiteBrush));
            SelectObject(dc, GetStockObject(WhitePen));
            Ellipse(dc, 0, 0, width, height);
            GdiFlush();
            for (int y = 0; y < height; y++)
            {
                int first = 0, last = width - 1;
                while (first < width && (pixels[first + y * width] & 0xFFFFFF) == 0) first++;
                while (last >= first && (pixels[last + y * width] & 0xFFFFFF) == 0) last--;
                rows[y] = (first, last);
            }
            SelectObject(dc, before);
        }
        if (picture != 0) DeleteObject(picture);
        DeleteDC(dc);
        return rows;
    }

    private int Kind(Map map, int index) => _strokeUpper ? map.Upper[index] : TileId.LowerKind(map.Lower[index]);

    private void FloodFill(Map map, int x, int y, bool exact)
    {
        int start = x + y * map.Width, kind = Kind(map, start);
        var brush = Current;
        if (brush.Width == 1 && brush.Height == 1 && (_strokeUpper ? brush.Tiles[0] : TileId.LowerKind(brush.Tiles[0])) == kind) return;
        var seen = new bool[map.Width * map.Height];
        var open = new Stack<int>();
        open.Push(start);
        seen[start] = true;
        var filled = new List<int>();
        while (open.Count > 0)
        {
            int at = open.Pop();
            filled.Add(at);
            int ax = at % map.Width, ay = at / map.Width;
            void Try(int nx, int ny)
            {
                if (!map.Holds(nx, ny)) return;
                int next = nx + ny * map.Width;
                if (seen[next] || Kind(map, next) != kind) return;
                seen[next] = true;
                open.Push(next);
            }
            Try(ax - 1, ay);
            Try(ax + 1, ay);
            Try(ax, ay - 1);
            Try(ax, ay + 1);
        }
        foreach (int at in filled) SetTile(map, at % map.Width, at / map.Width, BrushAt(at % map.Width, at / map.Width));
        if (exact || _strokeUpper) return;
        Array.Clear(seen);
        foreach (int at in filled)
        {
            int ax = at % map.Width, ay = at / map.Width;
            for (int ny = Math.Max(0, ay - 1); ny <= Math.Min(map.Height - 1, ay + 1); ny++)
                for (int nx = Math.Max(0, ax - 1); nx <= Math.Min(map.Width - 1, ax + 1); nx++)
                {
                    if (seen[nx + ny * map.Width]) continue;
                    seen[nx + ny * map.Width] = true;
                    SetTile(map, nx, ny, Autotile.Bound(map, nx, ny));
                }
        }
    }

    private void EndStroke(Map map)
    {
        _stroking = false;
        var edit = new TileEdit();
        foreach (var (index, old) in _strokeOld)
        {
            ushort now = _strokeUpper ? map.Upper[index] : map.Lower[index];
            if (now != old) edit.Cells.Add((index, _strokeUpper, old, now));
        }
        _strokeOld.Clear();
        if (edit.Cells.Count > 0) Push(edit);
        else if (_doc is { } doc) Settle(doc);
    }

    private void PickTile(Map map, int x, int y)
    {
        if (_layer == EditLayer.Upper)
        {
            ushort id = map.UpperAt(x, y);
            int n = TileId.UpperIndex(id);
            _upperBrush = new Brush(1, 1, [id], n % MapScene.PaletteColumns, n / MapScene.PaletteColumns);
        }
        else
        {
            ushort id = map.LowerAt(x, y);
            int kind = TileId.LowerKind(id);
            _lowerBrush = new Brush(1, 1, [id], kind % MapScene.PaletteColumns, kind / MapScene.PaletteColumns);
        }
    }

    private void PaintWithMouse(Map map, (int X, int Y)? hover, bool hovered)
    {
        if (Locked) return;
        bool exact = ImGui.GetIO().KeyShift;
        if (hover is { } at)
        {
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left) && hovered)
            {
                (_stroking, _strokeUpper, _strokeStart, _strokeLast, _strokeSeed) = (true, _layer == EditLayer.Upper, at, at, Random.Shared.Next());
                _strokeOld.Clear();
                if (_tool == Tool.Pencil) Stamp(map, at.X, at.Y, exact);
                else if (_tool == Tool.Fill)
                {
                    FloodFill(map, at.X, at.Y, exact);
                    EndStroke(map);
                }
            }
            else if (_stroking && at != _strokeLast)
            {
                if (_tool == Tool.Pencil)
                {
                    int steps = Math.Max(Math.Abs(at.X - _strokeLast.X), Math.Abs(at.Y - _strokeLast.Y));
                    for (int i = 1; i <= steps; i++)
                        Stamp(map, _strokeLast.X + (at.X - _strokeLast.X) * i / steps, _strokeLast.Y + (at.Y - _strokeLast.Y) * i / steps, exact);
                }
                _strokeLast = at;
            }
            if (ImGui.IsMouseReleased(ImGuiMouseButton.Right) && !_panned && hovered && !_stroking) PickTile(map, at.X, at.Y);
        }
        if (_stroking && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            if (_tool == Tool.Rectangle) FillRectangle(map, _strokeStart, _strokeLast, exact);
            else if (_tool == Tool.Oval) FillOval(map, _strokeStart, _strokeLast, exact);
            EndStroke(map);
        }
        Rebake();
    }

    private void DrawBrushOutline(ImDrawListPtr dl, Vector2 topLeft, float tile, (int X, int Y)? hover, (int X, int Y)? stretchedFrom = null)
    {
        if (hover is not { } at) return;
        var brush = Current;
        (int X, int Y)? from = _stroking ? _strokeStart : stretchedFrom;
        (int x0, int y0, int x1, int y1) = from is { } start && _tool is Tool.Rectangle or Tool.Oval
            ? Between(start, at)
            : _tool == Tool.Pencil && !Scattered ? (at.X, at.Y, at.X + brush.Width - 1, at.Y + brush.Height - 1)
            : (at.X, at.Y, at.X, at.Y);
        Vector2 min = topLeft + new Vector2(x0, y0) * tile, max = topLeft + new Vector2(x1 + 1, y1 + 1) * tile;
        if (from != null && _tool == Tool.Oval)
        {
            var rows = Oval(x1 - x0 + 1, y1 - y0 + 1);
            for (int j = 0, first = 0; j < rows.Length; j++)
            {
                if (j + 1 < rows.Length && rows[j + 1] == rows[first]) continue;
                if (rows[first].First <= rows[first].Last)
                    dl.AddRectFilled(min + new Vector2(rows[first].First, first) * tile, min + new Vector2(rows[first].Last + 1, j + 1) * tile, Rgba(255, 255, 255, 70));
                first = j + 1;
            }
        }
        dl.AddOutline(min - Vector2.One, max + Vector2.One, Rgba(0, 0, 0, 170));
        dl.AddOutline(min, max, Rgba(255, 255, 255, 230));
    }

    private (int X, int Y) _paletteFrom, _paletteTo;
    private bool _palettePicking;
    private readonly GridCursor _paletteCursor = new();

    private void DrawPalette(MapScene scene)
    {
        bool upper = _layer == EditLayer.Events ? _paletteUpper : _layer == EditLayer.Upper;
        if (scene.Palette(upper) is not { } palette)
        {
            ColoredText(Gray, scene.Problem ?? "The map's tileset has no picture.");
            return;
        }
        ImGui.BeginChild("##palette_scroll", new Vector2(0, 0), ImGuiChildFlags.None, ImGuiWindowFlags.AlwaysVerticalScrollbar);
        int scale = Math.Clamp((int)(ImGui.GetContentRegionAvail().X / palette.Width), 1, (int)PixelZoom(3f));
        float cell = TileSet.Size * scale;
        Vector2 origin = ImGui.GetCursorScreenPos(), size = new Vector2(palette.Width, palette.Height) * scale;
        ImGui.InvisibleButton("##palette", size, ImGuiButtonFlags.EnableNav);
        bool keys = _paletteCursor.Update(MapScene.PaletteColumns, palette.Height / TileSet.Size, GridCursor.Shift.Stretches);
        var dl = ImGui.GetWindowDrawList();
        DrawPalette(dl, palette, origin, size);

        int count = upper ? TileId.UpperCount : TileId.LowerKinds, rows = palette.Height / TileSet.Size;
        var mouse = ImGui.GetIO().MousePos;
        (int X, int Y) under = (Math.Clamp((int)((mouse.X - origin.X) / cell), 0, MapScene.PaletteColumns - 1),
                                Math.Clamp((int)((mouse.Y - origin.Y) / cell), 0, rows - 1));
        bool ctrl = ImGui.GetIO().KeyCtrl;
        if (MouseActivated())
        {
            if (ctrl) TogglePicked(upper, count, under);
            else (_palettePicking, _paletteFrom, _paletteTo) = (true, under, under);
        }
        if (_palettePicking && ImGui.IsItemActive()) _paletteTo = under;
        if (_palettePicking && ImGui.IsItemDeactivated())
        {
            _palettePicking = false;
            PickBlock(upper, count, _paletteFrom, _paletteTo);
        }
        var cursor = _paletteCursor;
        if (cursor.Space || cursor.Enter)
        {
            if (ctrl && !cursor.Stretched) TogglePicked(upper, count, (cursor.X, cursor.Y));
            else PickBlock(upper, count, cursor.Stretched ? (cursor.FromX, cursor.FromY) : (cursor.X, cursor.Y), (cursor.X, cursor.Y));
            cursor.Stretched = false;
        }

        var brush = upper ? _upperBrush : _lowerBrush;
        var (left, top, right, bottom) = cursor.Area;
        (int bx, int by, int bw, int bh) = _palettePicking
            ? (Math.Min(_paletteFrom.X, _paletteTo.X), Math.Min(_paletteFrom.Y, _paletteTo.Y),
               Math.Abs(_paletteFrom.X - _paletteTo.X) + 1, Math.Abs(_paletteFrom.Y - _paletteTo.Y) + 1)
            : keys && cursor.Stretched ? (left, top, right - left + 1, bottom - top + 1)
            : (brush.Column, brush.Row, brush.Width, brush.Height);
        uint accent = ImGui.GetColorU32(Theme.AccentActive);
        void Frame(int x, int y, int wide, int high)
        {
            Vector2 min = origin + new Vector2(x, y) * cell, max = min + new Vector2(wide, high) * cell;
            dl.AddOutline(min - Vector2.One, max + Vector2.One, Rgba(0, 0, 0, 200));
            dl.AddOutline(min, max, accent);
            dl.AddOutline(min + Vector2.One, max - Vector2.One, accent);
        }
        if (!_palettePicking && !(keys && cursor.Stretched) && brush.Cells is { } picked)
            foreach (var (px, py) in picked) Frame(px, py, 1, 1);
        else Frame(bx, by, bw, bh);
        if (keys) cursor.Mark(dl, origin + new Vector2(cursor.X, cursor.Y) * cell, origin + new Vector2(cursor.X + 1, cursor.Y + 1) * cell);
        else cursor.Place(brush.Column, brush.Row);
        ImGui.EndChild();
    }

    private void PickBlock(bool upper, int count, (int X, int Y) from, (int X, int Y) to)
    {
        bool block = upper || (Math.Min(from.Y, to.Y) * MapScene.PaletteColumns + Math.Min(from.X, to.X)) >= 18;
        if (!block) to = from;
        var (x0, y0, x1, y1) = Between(from, to);
        var tiles = new ushort[(x1 - x0 + 1) * (y1 - y0 + 1)];
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++) tiles[x - x0 + (y - y0) * (x1 - x0 + 1)] = TileAt(upper, count, (x, y));
        Pick(upper, new Brush(x1 - x0 + 1, y1 - y0 + 1, tiles, x0, y0));
    }

    private void TogglePicked(bool upper, int count, (int X, int Y) at)
    {
        if (at.X + at.Y * MapScene.PaletteColumns >= count) return;
        var brush = upper ? _upperBrush : _lowerBrush;
        List<(int X, int Y)> cells = brush.Cells is { } picked ? [.. picked] : [];
        if (brush.Cells == null)
            for (int y = brush.Row; y < brush.Row + brush.Height; y++)
                for (int x = brush.Column; x < brush.Column + brush.Width; x++)
                    if (x + y * MapScene.PaletteColumns < count) cells.Add((x, y));
        int index = cells.IndexOf(at);
        if (index < 0) cells.Add(at);
        else if (cells.Count > 1) cells.RemoveAt(index);
        else return;
        var tiles = new ushort[cells.Count];
        for (int i = 0; i < cells.Count; i++) tiles[i] = TileAt(upper, count, cells[i]);
        Pick(upper, new Brush(cells.Count, 1, tiles, cells[0].X, cells[0].Y, [.. cells]));
    }

    private static ushort TileAt(bool upper, int count, (int X, int Y) at)
    {
        int n = Math.Min(count - 1, at.X + at.Y * MapScene.PaletteColumns);
        return upper ? (ushort)(TileId.Upper + n) : Autotile.Plain(n);
    }

    private void Pick(bool upper, Brush picked)
    {
        if (upper) _upperBrush = picked;
        else _lowerBrush = picked;
        if (_layer == EditLayer.Events) SetLayer(upper ? EditLayer.Upper : EditLayer.Lower);
    }

    private const int WhiteBrush = 0, WhitePen = 6;

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, SizeImage;
        public int XPelsPerMeter, YPelsPerMeter;
        public uint ClrUsed, ClrImportant;
    }

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleDC(nint dc);

    [DllImport("gdi32.dll")]
    private static extern unsafe nint CreateDIBSection(nint dc, BitmapInfoHeader* info, uint usage, uint** bits, nint section, uint offset);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint dc, nint thing);

    [DllImport("gdi32.dll")]
    private static extern nint GetStockObject(int thing);

    [DllImport("gdi32.dll")]
    private static extern bool Ellipse(nint dc, int left, int top, int right, int bottom);

    [DllImport("gdi32.dll")]
    private static extern bool GdiFlush();

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint thing);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(nint dc);
}
