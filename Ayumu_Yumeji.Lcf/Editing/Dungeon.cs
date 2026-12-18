namespace Ayumu_Yumeji.Lcf;

public sealed record DungeonSettings(int Mode, int Passage, int RoomWidth, int RoomHeight, bool Surround, bool UpperWall,
                                     bool FloorB, bool FloorC, bool ObstacleB, bool ObstacleC, int[] Tiles)
{
    public const int Single = 0, Linked = 1, Maze = 2, OpenRoom = 3;
    public const int Ceiling = 0, LowerWall = 1, UpperWallTile = 2, FloorA = 3, FloorBTile = 4, FloorCTile = 5,
                     ObstacleA = 6, ObstacleBTile = 7, ObstacleCTile = 8;
    public const int Columns = 6, MostRoom = 50;

    public static DungeonSettings Default => new(Single, 0, 4, 1, true, true, true, true, true, true, [0, 1, 2, 3, 4, 5, 0, 2, 4]);
}

public static class Dungeon
{
    public static readonly int[] Fields = [0x28, 0x29, 0x30, 0x31, 0x32, 0x33, 0x34, 0x35, 0x36, 0x37, 0x38, 0x3C, 0x3D, 0x3E];

    public static int[] Block(int n)
    {
        int first = n % DungeonSettings.Columns == DungeonSettings.Columns - 1 ? n - 1 : n;
        if (first / DungeonSettings.Columns >= TileId.UpperCount / DungeonSettings.Columns - 1) first -= DungeonSettings.Columns;
        return [first, first + 1, first + DungeonSettings.Columns, first + DungeonSettings.Columns + 1];
    }

    public static DungeonSettings Read(ChunkList raw, out bool enabled)
    {
        var d = DungeonSettings.Default;
        enabled = raw.Flag(0x28);
        int[] tiles = [.. d.Tiles];
        short[] ids = LcfIO.Numbers<short>(raw.Get(0x3E));
        if (ids.Length >= 18)
        {
            bool fine = true;
            for (int slot = 0; slot < 9 && fine; slot++)
            {
                int id = ids[slot < 6 ? slot : 6 + (slot - 6) * 4];
                int baseId = slot < 6 ? TileId.Lower : TileId.Upper;
                fine = id >= baseId && id < baseId + TileId.UpperCount;
                if (fine) tiles[slot] = id - baseId;
            }
            if (!fine) tiles = [.. d.Tiles];
        }
        return new DungeonSettings(Math.Clamp(raw.Int(0x29), 0, 3), raw.Int(0x30) == 1 ? 1 : 0,
                                   Math.Clamp(raw.Int(0x31, d.RoomWidth), 1, DungeonSettings.MostRoom),
                                   Math.Clamp(raw.Int(0x32, d.RoomHeight), 1, DungeonSettings.MostRoom),
                                   raw.Flag(0x33, true), raw.Flag(0x34, true), raw.Flag(0x35, true), raw.Flag(0x36, true),
                                   raw.Flag(0x37, true), raw.Flag(0x38, true), tiles);
    }

    public static void Write(ChunkList raw, DungeonSettings s)
    {
        raw.SetInt(0x28, 1);
        raw.SetInt(0x29, s.Mode);
        raw.SetInt(0x30, s.Passage);
        raw.SetInt(0x31, s.RoomWidth);
        raw.SetInt(0x32, s.RoomHeight);
        raw.SetInt(0x33, s.Surround ? 1 : 0);
        raw.SetInt(0x34, s.UpperWall ? 1 : 0);
        raw.SetInt(0x35, s.FloorB ? 1 : 0);
        raw.SetInt(0x36, s.FloorC ? 1 : 0);
        raw.SetInt(0x37, s.ObstacleB ? 1 : 0);
        raw.SetInt(0x38, s.ObstacleC ? 1 : 0);
        raw.Set(0x3C, LcfIO.NumberBytes<int>([.. s.Tiles.Select(n => n % DungeonSettings.Columns)]));
        raw.Set(0x3D, LcfIO.NumberBytes<int>([.. s.Tiles.Select(n => n / DungeonSettings.Columns)]));
        var ids = new List<short>();
        for (int slot = 0; slot < 6; slot++) ids.Add((short)(TileId.Lower + s.Tiles[slot]));
        for (int slot = 6; slot < 9; slot++) ids.AddRange(Block(s.Tiles[slot]).Select(n => (short)(TileId.Upper + n)));
        raw.Set(0x3E, LcfIO.NumberBytes<short>([.. ids]));
    }

    public static (ushort[] Lower, ushort[] Upper) Generate(DungeonSettings s, int width, int height, Random rng)
    {
        int g = s.Passage == 1 ? 2 : 1;
        int padTop = s.Surround && s.UpperWall ? 1 : 0;
        int cw = width / g, ch = Math.Max(0, height - padTop) / g;
        var cells = new bool[Math.Max(cw, 1), Math.Max(ch, 1)];
        var rooms = new bool[cells.GetLength(0), cells.GetLength(1)];
        int edge = s.Surround ? 1 : 0;
        if (cw > 0 && ch > 0)
        {
            switch (s.Mode)
            {
                case DungeonSettings.Maze: Maze(cells, edge, rng); break;
                case DungeonSettings.Single: Winding(cells, edge, rng); break;
                case DungeonSettings.Linked: LinkedRooms(cells, rooms, edge, (s.RoomWidth + g - 1) / g, (s.RoomHeight + g - 1) / g, rng); break;
                default: OpenRoom(cells, rooms, edge); break;
            }
        }

        bool[] open = new bool[width * height], inRoom = new bool[width * height];
        for (int y = padTop; y < padTop + ch * g; y++)
            for (int x = 0; x < cw * g; x++)
            {
                open[x + y * width] = cells[x / g, (y - padTop) / g];
                inRoom[x + y * width] = rooms[x / g, (y - padTop) / g];
            }

        ushort[] lower = new ushort[width * height], upper = new ushort[width * height];
        Array.Fill(upper, (ushort)TileId.Upper);
        ushort Low(int slot) => (ushort)(TileId.Lower + s.Tiles[slot]);
        bool Open(int x, int y) => x >= 0 && y >= 0 && x < width && y < height && open[x + y * width];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                ushort tile;
                if (open[x + y * width])
                {
                    double roll = rng.NextDouble();
                    tile = s.FloorC && roll < 0.05 ? Low(DungeonSettings.FloorCTile)
                         : s.FloorB && roll < 0.05 + 0.15 ? Low(DungeonSettings.FloorBTile) : Low(DungeonSettings.FloorA);
                }
                else if (Open(x, y + 1)) tile = Low(DungeonSettings.LowerWall);
                else if (s.UpperWall && y + 1 < height && !open[x + (y + 1) * width] && Open(x, y + 2)) tile = Low(DungeonSettings.UpperWallTile);
                else tile = Low(DungeonSettings.Ceiling);
                lower[x + y * width] = tile;
            }

        if (s.Mode is DungeonSettings.Linked or DungeonSettings.OpenRoom) Obstacles(s, width, height, open, inRoom, upper, rng);
        return (lower, upper);
    }

    private static void Obstacles(DungeonSettings s, int width, int height, bool[] open, bool[] inRoom, ushort[] upper, Random rng)
    {
        var kinds = new List<int> { DungeonSettings.ObstacleA };
        if (s.ObstacleB) kinds.Add(DungeonSettings.ObstacleBTile);
        if (s.ObstacleC) kinds.Add(DungeonSettings.ObstacleCTile);
        var taken = new bool[width * height];
        int floor = inRoom.Count(r => r);
        for (int attempt = 0; attempt < floor / 3; attempt++)
        {
            int x = rng.Next(1, Math.Max(2, width - 2)), y = rng.Next(1, Math.Max(2, height - 2));
            bool fits = true;
            for (int dy = -1; dy <= 2 && fits; dy++)
                for (int dx = -1; dx <= 2 && fits; dx++)
                {
                    int px = x + dx, py = y + dy;
                    fits = px >= 0 && py >= 0 && px < width && py < height && open[px + py * width] && inRoom[px + py * width] && !taken[px + py * width];
                }
            if (!fits) continue;
            int[] block = Block(s.Tiles[kinds[rng.Next(kinds.Count)]]);
            for (int i = 0; i < 4; i++)
            {
                int at = x + i % 2 + (y + i / 2) * width;
                upper[at] = (ushort)(TileId.Upper + block[i]);
                taken[at] = true;
            }
        }
    }

    private static readonly (int X, int Y)[] Steps = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    private static (int Across, int Down) Nodes(bool[,] cells, int edge) =>
        ((cells.GetLength(0) - 2 * edge + 1) / 2, (cells.GetLength(1) - 2 * edge + 1) / 2);

    private static void OpenNode(bool[,] cells, int edge, int i, int j) => cells[edge + 2 * i, edge + 2 * j] = true;

    private static void Join(bool[,] cells, int edge, int i, int j, int ni, int nj) =>
        cells[edge + i + ni, edge + j + nj] = true;

    private static bool Fits(bool[,] cells, int edge, out int across, out int down)
    {
        (across, down) = Nodes(cells, edge);
        if (across >= 1 && down >= 1) return true;
        OpenRoom(cells, new bool[cells.GetLength(0), cells.GetLength(1)], edge);
        return false;
    }

    private static void Maze(bool[,] cells, int edge, Random rng)
    {
        if (!Fits(cells, edge, out int across, out int down)) return;
        var seen = new bool[across, down];
        var stack = new Stack<(int I, int J)>();
        (int I, int J) at = (rng.Next(across), rng.Next(down));
        seen[at.I, at.J] = true;
        OpenNode(cells, edge, at.I, at.J);
        stack.Push(at);
        (int X, int Y) last = (0, 0);
        while (stack.Count > 0)
        {
            at = stack.Peek();
            var options = new List<(int X, int Y)>();
            foreach (var step in Steps)
            {
                int ni = at.I + step.X, nj = at.J + step.Y;
                if (ni >= 0 && nj >= 0 && ni < across && nj < down && !seen[ni, nj]) options.Add(step);
            }
            if (options.Count == 0)
            {
                stack.Pop();
                continue;
            }
            var pick = options.Contains(last) && rng.Next(3) == 0 ? last : options[rng.Next(options.Count)];
            int ti = at.I + pick.X, tj = at.J + pick.Y;
            seen[ti, tj] = true;
            OpenNode(cells, edge, ti, tj);
            Join(cells, edge, 2 * at.I, 2 * at.J, pick.X, pick.Y);
            stack.Push((ti, tj));
            last = pick;
        }
    }

    private static void Winding(bool[,] cells, int edge, Random rng)
    {
        if (!Fits(cells, edge, out int across, out int down)) return;
        List<(int I, int J)> best = [];
        for (int attempt = 0; attempt < 40; attempt++)
        {
            var seen = new bool[across, down];
            var walk = new List<(int I, int J)>();
            (int I, int J) at = attempt % 2 == 0 ? (rng.Next(2) * (across - 1), rng.Next(2) * (down - 1)) : (rng.Next(across), rng.Next(down));
            while (true)
            {
                seen[at.I, at.J] = true;
                walk.Add(at);
                (int I, int J)[] next = [.. Steps.Select(s => (I: at.I + s.X, J: at.J + s.Y))
                    .Where(n => n.I >= 0 && n.J >= 0 && n.I < across && n.J < down && !seen[n.I, n.J])];
                if (next.Length == 0) break;
                int Onward((int I, int J) n) => Steps.Count(s => n.I + s.X >= 0 && n.J + s.Y >= 0 && n.I + s.X < across && n.J + s.Y < down && !seen[n.I + s.X, n.J + s.Y]);
                if (rng.Next(5) == 0) at = next[rng.Next(next.Length)];
                else
                {
                    int least = next.Min(Onward);
                    var tied = next.Where(n => Onward(n) == least).ToArray();
                    at = tied[rng.Next(tied.Length)];
                }
            }
            if (walk.Count > best.Count) best = walk;
        }
        for (int k = 0; k < best.Count; k++)
        {
            OpenNode(cells, edge, best[k].I, best[k].J);
            if (k > 0) Join(cells, edge, 2 * best[k - 1].I, 2 * best[k - 1].J, best[k].I - best[k - 1].I, best[k].J - best[k - 1].J);
        }
    }

    private static void OpenRoom(bool[,] cells, bool[,] rooms, int edge)
    {
        for (int x = edge; x < cells.GetLength(0) - edge; x++)
            for (int y = edge; y < cells.GetLength(1) - edge; y++) cells[x, y] = rooms[x, y] = true;
    }

    private const int LeastRoom = 2;

    private static (int Start, int End)[] RoomStretches(int first, int usable, int largest, out int between)
    {
        between = (usable + 5) / (largest + 5) >= 2 ? 5 : 3;
        int count = Math.Max(1, (usable + between) / (largest + between));
        int spare = usable - count * largest - (count - 1) * between;
        var stretches = new (int Start, int End)[count];
        for (int i = 0, at = first; i < count; i++)
        {
            int length = largest + spare / count + (i < spare % count ? 1 : 0);
            stretches[i] = (at, at + length);
            at += length + between;
        }
        return stretches;
    }

    private static void LinkedRooms(bool[,] cells, bool[,] rooms, int edge, int roomWidth, int roomHeight, Random rng)
    {
        int usableW = cells.GetLength(0) - 2 * edge, usableH = cells.GetLength(1) - 2 * edge;
        if (usableW < LeastRoom || usableH < LeastRoom)
        {
            OpenRoom(cells, rooms, edge);
            return;
        }
        int largestW = Math.Clamp(roomWidth, LeastRoom, usableW), largestH = Math.Clamp(roomHeight, LeastRoom, usableH);
        var columns = RoomStretches(edge, usableW, largestW, out int betweenColumns);
        var rows = RoomStretches(edge, usableH, largestH, out int betweenRows);
        int across = columns.Length, down = rows.Length;
        var place = new (int X, int Y, int W, int H)[across, down];
        for (int a = 0; a < across; a++)
            for (int b = 0; b < down; b++)
            {
                int w = rng.Next(Math.Max(LeastRoom, (largestW + 1) / 2), largestW + 1), h = rng.Next(Math.Max(LeastRoom, (largestH + 1) / 2), largestH + 1);
                int x = columns[a].Start + rng.Next(columns[a].End - columns[a].Start - w + 1);
                int y = rows[b].Start + rng.Next(rows[b].End - rows[b].Start - h + 1);
                place[a, b] = (x, y, w, h);
                for (int px = x; px < x + w; px++)
                    for (int py = y; py < y + h; py++) cells[px, py] = rooms[px, py] = true;
            }

        var linked = new bool[across, down];
        var joined = new HashSet<((int, int), (int, int))>();
        var stack = new Stack<(int A, int B)>();
        stack.Push((rng.Next(across), rng.Next(down)));
        linked[stack.Peek().A, stack.Peek().B] = true;
        while (stack.Count > 0)
        {
            var at = stack.Peek();
            var options = Steps.Select(s => (A: at.A + s.X, B: at.B + s.Y))
                .Where(n => n.A >= 0 && n.B >= 0 && n.A < across && n.B < down && !linked[n.A, n.B]).ToList();
            if (options.Count == 0)
            {
                stack.Pop();
                continue;
            }
            var to = options[rng.Next(options.Count)];
            linked[to.A, to.B] = true;
            joined.Add((at, to));
            stack.Push(to);
        }
        for (int a = 0; a < across; a++)
            for (int b = 0; b < down; b++)
                foreach (var (dx, dy) in new[] { (1, 0), (0, 1) })
                {
                    var from = (a, b);
                    var to = (a + dx, b + dy);
                    if (to.Item1 >= across || to.Item2 >= down || joined.Contains((from, to)) || joined.Contains((to, from)) || rng.Next(4) != 0) continue;
                    joined.Add((from, to));
                }

        foreach (var ((a1, b1), (a2, b2)) in joined)
        {
            var (x1, y1, w1, h1) = place[a1, b1];
            var (x2, y2, w2, h2) = place[a2, b2];
            int fromX = x1 + rng.Next(w1), fromY = y1 + rng.Next(h1), toX = x2 + rng.Next(w2), toY = y2 + rng.Next(h2);
            if (a2 != a1)
            {
                int lane = columns[Math.Max(a1, a2)].Start - (betweenColumns + 1) / 2;
                Line(cells, Math.Min(fromX, lane), Math.Max(fromX, lane), fromY, fromY);
                Line(cells, lane, lane, Math.Min(fromY, toY), Math.Max(fromY, toY));
                Line(cells, Math.Min(toX, lane), Math.Max(toX, lane), toY, toY);
            }
            else
            {
                int lane = rows[Math.Max(b1, b2)].Start - (betweenRows + 1) / 2;
                Line(cells, fromX, fromX, Math.Min(fromY, lane), Math.Max(fromY, lane));
                Line(cells, Math.Min(fromX, toX), Math.Max(fromX, toX), lane, lane);
                Line(cells, toX, toX, Math.Min(toY, lane), Math.Max(toY, lane));
            }
        }
    }

    private static void Line(bool[,] cells, int x1, int x2, int y1, int y2)
    {
        for (int x = x1; x <= x2; x++)
            for (int y = y1; y <= y2; y++) cells[x, y] = true;
    }
}
