namespace Ayumu_Yumeji.Lcf;

public static class Autotile
{
    private static readonly Dictionary<int, int> Shapes = BuildShapes();

    private static int Key(bool l, bool t, bool r, bool b, int corners) =>
        (l ? 16 : 0) | (t ? 32 : 0) | (r ? 64 : 0) | (b ? 128 : 0) | corners;

    private static Dictionary<int, int> BuildShapes()
    {
        var shapes = new Dictionary<int, int>();
        for (int shape = 0; shape <= 46; shape++)
        {
            var (l, t, r, b, corners) = TileSet.Shape(shape);
            shapes[Key(l, t, r, b, corners)] = shape;
        }
        return shapes;
    }

    public static bool Joins(int id) => id < TileId.Lower;

    private static bool Water(int kind) => kind <= 2;
    private static bool Wet(int kind) => kind <= 5;

    public static ushort Bound(Map map, int x, int y)
    {
        ushort id = map.LowerAt(x, y);
        if (!Joins(id)) return id;
        int kind = TileId.LowerKind(id);
        int At(int dx, int dy)
        {
            int nx = x + dx, ny = y + dy;
            return nx < 0 || ny < 0 || nx >= map.Width || ny >= map.Height ? kind : TileId.LowerKind(map.LowerAt(nx, ny));
        }
        bool Apart(int other) => Wet(kind) ? !Wet(other) : other != kind;

        bool l = Apart(At(-1, 0)), t = Apart(At(0, -1)), r = Apart(At(1, 0)), b = Apart(At(0, 1));
        int corners = (!l && !t && Apart(At(-1, -1)) ? 1 : 0) | (!t && !r && Apart(At(1, -1)) ? 2 : 0) |
                      (!r && !b && Apart(At(1, 1)) ? 4 : 0) | (!b && !l && Apart(At(-1, 1)) ? 8 : 0);
        int shape = Shapes.GetValueOrDefault(Key(l, t, r, b, corners));

        if (kind >= 6) return (ushort)(TileId.Terrain + (kind - 6) * 50 + shape);
        if (kind >= 3) return (ushort)(TileId.Animated + (kind - 3) * 50 + shape);

        int Depth(int dx, int dy)
        {
            int side = At(dx, 0), level = At(0, dy), corner = At(dx, dy);
            if (kind == 2) return Water(side) && side != 2 && Water(level) && level != 2 && Water(corner) && corner != 2 ? 1 : 0;
            return side == 2 && level == 2 && Water(corner) ? 1 : 0;
        }
        int depth = Depth(-1, -1) | Depth(1, -1) << 1 | Depth(-1, 1) << 2 | Depth(1, 1) << 3;
        return (ushort)(kind * 1000 + depth * 50 + shape);
    }

    public static ushort Plain(int kind) => (ushort)(kind switch
    {
        <= 2 => kind * 1000,
        <= 5 => TileId.Animated + (kind - 3) * 50,
        <= 17 => TileId.Terrain + (kind - 6) * 50,
        _ => TileId.Lower + kind - 18,
    });
}
