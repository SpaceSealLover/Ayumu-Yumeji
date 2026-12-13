using System.Numerics;
namespace Ayumu_Yumeji.Lcf;

public static class TileId
{
    public const int Animated = 3000, Terrain = 4000, Lower = 5000, Upper = 10000;
    public const int UpperCount = 144, LowerKinds = 162;

    public static bool IsWater(int id) => id < Animated;
    public static bool IsAnimated(int id) => id is >= Animated and < Terrain;

    public static int LowerKind(int id) => id switch
    {
        >= Lower => Math.Min(18 + id - Lower, LowerKinds - 1),
        >= Terrain => 6 + Math.Min((id - Terrain) / 50, 11),
        >= Animated => 3 + Math.Min((id - Animated) / 50, 2),
        _ => Math.Min(id / 1000, 2),
    };

    public static int UpperIndex(int id) => Math.Clamp(id - Upper, 0, UpperCount - 1);
}

public static class Pass
{
    public const int Down = 1, Left = 2, Right = 4, Up = 8, Above = 16, Wall = 32, Counter = 64;
    public const int Any = Down | Left | Right | Up;
}

public sealed class TileSet(Picture picture, Chipset chipset)
{
    public const int Size = 16;
    private const int Half = Size / 2;

    public Picture Picture { get; } = picture;
    public Chipset Chipset { get; } = chipset;

    public const int AnimatedFrames = 4;

    internal static (bool L, bool T, bool R, bool B, int Corners) Shape(int shape) => shape switch
    {
        < 16 => (false, false, false, false, shape),
        < 20 => (true, false, false, false, ((shape & 1) != 0 ? 2 : 0) | ((shape & 2) != 0 ? 4 : 0)),
        < 24 => (false, true, false, false, ((shape & 1) != 0 ? 4 : 0) | ((shape & 2) != 0 ? 8 : 0)),
        < 28 => (false, false, true, false, ((shape & 1) != 0 ? 8 : 0) | ((shape & 2) != 0 ? 1 : 0)),
        < 32 => (false, false, false, true, ((shape & 1) != 0 ? 1 : 0) | ((shape & 2) != 0 ? 2 : 0)),
        32 => (true, false, true, false, 0),
        33 => (false, true, false, true, 0),
        < 36 => (true, true, false, false, (shape & 1) != 0 ? 4 : 0),
        < 38 => (false, true, true, false, (shape & 1) != 0 ? 8 : 0),
        < 40 => (false, false, true, true, (shape & 1) != 0 ? 1 : 0),
        < 42 => (true, false, false, true, (shape & 1) != 0 ? 2 : 0),
        42 => (true, true, true, false, 0),
        43 => (true, true, false, true, 0),
        44 => (true, false, true, true, 0),
        45 => (false, true, true, true, 0),
        _ => (true, true, true, true, 0),
    };

    private static int CornerBit(int i, int j) => (i, j) switch { (0, 0) => 1, (1, 0) => 2, (1, 1) => 4, _ => 8 };

    public static (int Column, int Row) PlainCell(bool upper, int n) =>
        upper ? n < 48 ? (18 + n % 6, 8 + n / 6) : (24 + (n - 48) % 6, (n - 48) / 6)
              : n < 96 ? (12 + n % 6, n / 6) : (18 + (n - 96) % 6, (n - 96) / 6);

    public void Draw(uint[] canvas, int width, int dx, int dy, int id, int waterFrame, int animatedFrame)
    {
        if (id >= TileId.Upper)
        {
            var (col, row) = PlainCell(true, TileId.UpperIndex(id));
            Copy(canvas, width, dx, dy, col * Size, row * Size, Size, Size);
        }
        else if (id >= TileId.Lower)
        {
            var (col, row) = PlainCell(false, Math.Min(id - TileId.Lower, 143));
            Copy(canvas, width, dx, dy, col * Size, row * Size, Size, Size);
        }
        else if (id >= TileId.Terrain)
        {
            DrawTerrain(canvas, width, dx, dy, id);
        }
        else if (id >= TileId.Animated)
        {
            int col = 3 + Math.Min((id - TileId.Animated) / 50, 2);
            Copy(canvas, width, dx, dy, col * Size, (4 + animatedFrame) * Size, Size, Size);
        }
        else
        {
            DrawWater(canvas, width, dx, dy, id, waterFrame);
        }
    }

    private void DrawTerrain(uint[] canvas, int width, int dx, int dy, int id)
    {
        int block = Math.Min((id - TileId.Terrain) / 50, 11), shape = (id - TileId.Terrain) % 50;
        int blockX = block < 4 ? block % 2 * 3 : 6 + block % 2 * 3;
        int blockY = block < 4 ? 8 + block / 2 * 4 : (block - 4) / 2 * 4;
        if (shape >= 47)
        {
            var (col, row) = shape == 49 ? (0, 0) : (1, 2);
            Copy(canvas, width, dx, dy, (blockX + col) * Size, (blockY + row) * Size, Size, Size);
            return;
        }
        var (l, t, r, b, corners) = Shape(shape);
        for (int j = 0; j < 2; j++)
            for (int i = 0; i < 2; i++)
            {
                int col, row;
                if ((corners & CornerBit(i, j)) != 0) (col, row) = (2, 0);
                else
                {
                    col = l && r ? (i == 0 ? 0 : 2) : l ? 0 : r ? 2 : 1;
                    row = t && b ? (j == 0 ? 1 : 3) : t ? 1 : b ? 3 : 2;
                }
                Copy(canvas, width, dx + i * Half, dy + j * Half,
                     (blockX + col) * Size + i * Half, (blockY + row) * Size + j * Half, Half, Half);
            }
    }

    private void DrawWater(uint[] canvas, int width, int dx, int dy, int id, int frame)
    {
        int kind = id / 1000, depth = id % 1000 / 50, shape = id % 50;
        if (depth >= 16) depth = 0;
        if (shape >= 47) shape = 0;
        var (l, t, r, b, corners) = Shape(shape);
        for (int j = 0; j < 2; j++)
            for (int i = 0; i < 2; i++)
            {
                bool side = i == 0 ? l : r, level = j == 0 ? t : b;
                bool deepBit = (depth >> (j * 2 + i) & 1) != 0;
                int coast = side && level ? 0 : side ? 1 : level ? 2 : (corners & CornerBit(i, j)) != 0 ? 3 : -1;
                int col, row;
                if (coast >= 0 && !(deepBit && shape != 0))
                {
                    col = frame + (kind == 1 ? 3 : 0);
                    row = coast;
                }
                else if (coast >= 0)
                {
                    col = frame;
                    row = kind == 2 ? 6 : 5;
                }
                else
                {
                    col = frame;
                    row = 4 + (kind == 2 ? (deepBit ? 2 : 3) : (deepBit ? 1 : 0));
                }
                Copy(canvas, width, dx + i * Half, dy + j * Half, col * Size + i * Half, row * Size + j * Half, Half, Half);
            }
    }

    private void Copy(uint[] canvas, int width, int dx, int dy, int sx, int sy, int w, int h)
    {
        var src = Picture.Pixels;
        int n = Math.Min(w, Picture.Width - sx);
        for (int y = 0; y < h; y++)
        {
            int srcY = sy + y;
            if (srcY >= Picture.Height) break;
            int from = srcY * Picture.Width + sx, to = (dy + y) * width + dx;
            if (n > 0 && sx >= 0 && from >= 0 && to >= 0 && to + n <= canvas.Length)
            {
                CopyOpaque(src.AsSpan(from, n), canvas.AsSpan(to, n));
                continue;
            }
            for (int x = 0; x < w; x++)
            {
                if (sx + x >= Picture.Width) break;
                uint pixel = src[from + x];
                if (pixel >> 24 != 0) canvas[to + x] = pixel;
            }
        }
    }

    private static void CopyOpaque(ReadOnlySpan<uint> from, Span<uint> to)
    {
        int i = 0;
        if (Vector.IsHardwareAccelerated)
            for (; i <= from.Length - Vector<uint>.Count; i += Vector<uint>.Count)
            {
                var pixels = new Vector<uint>(from[i..]);
                var clear = Vector.Equals(Vector.ShiftRightLogical(pixels, 24), Vector<uint>.Zero);
                Vector.ConditionalSelect(clear, new Vector<uint>(to[i..]), pixels).CopyTo(to[i..]);
            }
        for (; i < from.Length; i++)
            if (from[i] >> 24 != 0) to[i] = from[i];
    }

    public Picture Palette(bool upper, int columns)
    {
        int count = upper ? TileId.UpperCount : TileId.LowerKinds, rows = (count + columns - 1) / columns, width = columns * Size;
        var canvas = new uint[width * rows * Size];
        for (int n = 0; n < count; n++)
            Draw(canvas, width, n % columns * Size, n / columns * Size, upper ? TileId.Upper + n : Autotile.Plain(n), 0, 0);
        return new Picture(width, rows * Size, canvas);
    }

    public bool LowerAbove(int id) => (Chipset.PassLower[TileId.LowerKind(id)] & Pass.Above) != 0;

    public bool UpperAbove(int id) => (Chipset.PassUpper[TileId.UpperIndex(id)] & Pass.Above) != 0;

    public bool Passable(int lower, int upper) => Passable(Chipset, lower, upper);

    public static bool Passable(Chipset chipset, int lower, int upper)
    {
        int up = chipset.PassUpper[TileId.UpperIndex(upper)];
        if ((up & Pass.Any) == 0) return false;
        if ((up & Pass.Above) == 0) return true;
        return (chipset.PassLower[TileId.LowerKind(lower)] & Pass.Any) != 0;
    }

    public int WaterFrame(long ticks) => WaterFrame(Chipset.AnimationType, Chipset.AnimationSpeed, ticks);

    public static int WaterFrame(int type, int speed, long ticks)
    {
        long step = ticks / (speed != 0 ? 12 : 24);
        if (type != 0) return (int)(step % 3);
        int cycle = (int)(step % 4);
        return cycle == 3 ? 1 : cycle;
    }

    public Picture WaterFrames()
    {
        var canvas = new uint[3 * Size * Size];
        for (int frame = 0; frame < 3; frame++) Draw(canvas, 3 * Size, frame * Size, 0, Autotile.Plain(0), frame, 0);
        return new Picture(3 * Size, Size, canvas);
    }

    public static int AnimatedFrame(long ticks) => (int)(ticks / 6 % AnimatedFrames);
}
