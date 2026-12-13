namespace Ayumu_Yumeji.Lcf;

public static class MapArrangement
{
    public const float NodeWidth = 80f, NodeHeight = 60f;
    public const float CellWidth = 104f, CellHeight = 96f;

    private const float LinkLength = 190f;
    private const float Charge = -400f, Pull = 0.035f;
    private const float Lean = 1.5f;
    private const int Hub = 24;
    private const float ClearWidth = 128f, ClearHeight = 108f;
    private const float Gap = 260f;
    private const int ShownSettling = 400;
    private const float Wide = 1.45f;

    private sealed class Settling
    {
        public readonly int[] Nodes;
        public readonly float[] X, Y, Vx, Vy;
        public bool[]? Held;
        private readonly int[] _a, _b;
        private readonly float[] _moveA, _moveB;
        private readonly Quadtree _tree;
        private float _alpha = 1f;
        private readonly float _decay;
        public int Tick { get; private set; }
        public bool Done { get; private set; }
        public int Ticks { get; }
        private const int Clearing = 60;

        public Settling(MapGraph graph, int[] nodes, int ticks)
        {
            Nodes = nodes;
            int n = nodes.Length;
            (X, Y, Vx, Vy) = (new float[n], new float[n], new float[n], new float[n]);
            var body = new Dictionary<int, int>(n);
            for (int i = 0; i < n; i++) body[nodes[i]] = i;
            var links = new List<(int A, int B)>();
            var degree = new int[n];
            for (int i = 0; i < n; i++)
                foreach (int p in graph.PairsOf(nodes[i]))
                {
                    var pair = graph.Pairs[p];
                    if (pair.A != nodes[i] || !body.TryGetValue(pair.B, out int other)) continue;
                    links.Add((i, other));
                    degree[i]++;
                    degree[other]++;
                }
            (_a, _b, _moveA, _moveB) = (new int[links.Count], new int[links.Count], new float[links.Count], new float[links.Count]);
            var plain = new bool[n];
            foreach (var (a, b) in links)
                if (Math.Max(degree[a], degree[b]) <= Hub) plain[a] = plain[b] = true;
            for (int l = 0; l < links.Count; l++)
            {
                (_a[l], _b[l]) = links[l];
                int da = degree[_a[l]], db = degree[_b[l]];
                float strength = MathF.Min(1f, 2f / Math.Min(da, db)), bias = da / (float)(da + db), damp = MathF.Min(1f, Hub / (float)Math.Max(da, db));
                _moveA[l] = strength * (1f - bias) * (plain[_a[l]] ? damp : 1f);
                _moveB[l] = strength * bias * (plain[_b[l]] ? damp : 1f);
            }
            _tree = new Quadtree(n);
            Ticks = ticks;
            _decay = 1f - MathF.Pow(0.001f, 1f / ticks);
            for (int i = 0; i < n; i++)
            {
                float radius = LinkLength * 0.35f * MathF.Sqrt(0.5f + i), angle = i * 2.3999631f;
                (X[i], Y[i]) = (radius * MathF.Cos(angle), radius * MathF.Sin(angle));
            }
        }

        public void Step()
        {
            int n = X.Length;
            if (++Tick > Ticks)
            {
                Array.Clear(Vx);
                Array.Clear(Vy);
                bool clear = KeepClear(1f) == 0;
                for (int i = 0; i < n; i++)
                {
                    if (Held != null && Held[i]) continue;
                    X[i] += Vx[i];
                    Y[i] += Vy[i];
                }
                Array.Clear(Vx);
                Array.Clear(Vy);
                Done = clear || Tick >= Ticks + Clearing;
                return;
            }
            _alpha += -_alpha * _decay;
            float alpha = _alpha;

            for (int l = 0; l < _a.Length; l++)
            {
                int a = _a[l], b = _b[l];
                float dx = X[b] + Vx[b] - X[a] - Vx[a], dy = Y[b] + Vy[b] - Y[a] - Vy[a];
                if (dx == 0f && dy == 0f) (dx, dy) = (1e-3f * ((l & 1) * 2 - 1), 1e-3f * ((l >> 1 & 1) * 2 - 1));
                float length = MathF.Sqrt(dx * dx + dy * dy), pull = (length - LinkLength) / length * alpha;
                dx *= pull;
                dy *= pull;
                Vx[b] -= dx * _moveB[l];
                Vy[b] -= dy * _moveB[l];
                Vx[a] += dx * _moveA[l];
                Vy[a] += dy * _moveA[l];
            }

            _tree.Build(X, Y);
            float charge = Charge * alpha * Math.Clamp(MathF.Sqrt(1500f / n), 1f, 3f);
            if (n >= 256)
                Parallel.For(0, (n + 127) / 128, new ParallelOptions { MaxDegreeOfParallelism = Threads }, block =>
                {
                    Span<int> stack = stackalloc int[256];
                    for (int i = block * 128; i < Math.Min(n, block * 128 + 128); i++) _tree.Push(i, X, Y, Vx, Vy, charge, stack);
                });
            else
            {
                Span<int> stack = stackalloc int[256];
                for (int i = 0; i < n; i++) _tree.Push(i, X, Y, Vx, Vy, charge, stack);
            }

            if (Held == null)
            {
                float pullX = Pull * alpha, pullY = pullX * Lean;
                for (int i = 0; i < n; i++)
                {
                    Vx[i] -= X[i] * pullX;
                    Vy[i] -= Y[i] * pullY;
                }
            }

            KeepClear(MathF.Min(1f, 0.25f + (1f - alpha)));

            for (int i = 0; i < n; i++)
            {
                if (Held != null && Held[i])
                {
                    Vx[i] = Vy[i] = 0f;
                    continue;
                }
                X[i] += Vx[i] *= 0.6f;
                Y[i] += Vy[i] *= 0.6f;
            }
        }

        private int[] _cellStart = [], _cellOf = [], _sorted = [];

        private int KeepClear(float strength)
        {
            int n = X.Length, overlapping = 0;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                float x = X[i] + Vx[i], y = Y[i] + Vy[i];
                (minX, maxX, minY, maxY) = (MathF.Min(minX, x), MathF.Max(maxX, x), MathF.Min(minY, y), MathF.Max(maxY, y));
            }
            int across = Math.Min(1024, (int)((maxX - minX) / ClearWidth) + 1), down = Math.Min(1024, (int)((maxY - minY) / ClearHeight) + 1);
            float cellW = MathF.Max(ClearWidth, (maxX - minX) / across * 1.0001f), cellH = MathF.Max(ClearHeight, (maxY - minY) / down * 1.0001f);
            int cells = across * down;
            if (_cellStart.Length < cells + 2) _cellStart = new int[cells + 2];
            if (_cellOf.Length < n) (_cellOf, _sorted) = (new int[n], new int[n]);
            Array.Clear(_cellStart, 0, cells + 2);
            for (int i = 0; i < n; i++)
            {
                int cx = Math.Min(across - 1, (int)((X[i] + Vx[i] - minX) / cellW)), cy = Math.Min(down - 1, (int)((Y[i] + Vy[i] - minY) / cellH));
                _cellStart[(_cellOf[i] = cx + cy * across) + 2]++;
            }
            for (int c = 0; c < cells; c++) _cellStart[c + 2] += _cellStart[c + 1];
            for (int i = 0; i < n; i++) _sorted[_cellStart[_cellOf[i] + 1]++] = i;
            for (int i = 0; i < n; i++)
            {
                int cx = _cellOf[i] % across, cy = _cellOf[i] / across;
                for (int oy = cy; oy <= Math.Min(down - 1, cy + 1); oy++)
                    for (int ox = Math.Max(0, cx - 1); ox <= Math.Min(across - 1, cx + 1); ox++)
                    {
                        if (oy == cy && ox < cx) continue;
                        int cell = ox + oy * across;
                        for (int s = _cellStart[cell]; s < _cellStart[cell + 1]; s++)
                        {
                            int j = _sorted[s];
                            if (cell == _cellOf[i] && j <= i) continue;
                            float dx = X[j] + Vx[j] - X[i] - Vx[i], dy = Y[j] + Vy[j] - Y[i] - Vy[i];
                            float overX = ClearWidth - MathF.Abs(dx), overY = ClearHeight - MathF.Abs(dy);
                            if (overX <= 0f || overY <= 0f) continue;
                            if (overX > 0.5f && overY > 0.5f) overlapping++;
                            bool heldI = Held != null && Held[i], heldJ = Held != null && Held[j];
                            float shareI = heldI ? 0f : heldJ ? 1f : 0.5f, shareJ = heldJ ? 0f : heldI ? 1f : 0.5f;
                            if (overX / ClearWidth < overY / ClearHeight)
                            {
                                float push = overX * strength * (dx < 0f || (dx == 0f && j < i) ? -1f : 1f);
                                Vx[i] -= push * shareI;
                                Vx[j] += push * shareJ;
                            }
                            else
                            {
                                float push = overY * strength * (dy < 0f || (dy == 0f && j < i) ? -1f : 1f);
                                Vy[i] -= push * shareI;
                                Vy[j] += push * shareJ;
                            }
                        }
                    }
            }
            return overlapping;
        }

        public (float MinX, float MinY, float MaxX, float MaxY) Bounds()
        {
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < X.Length; i++)
                (minX, maxX, minY, maxY) = (MathF.Min(minX, X[i]), MathF.Max(maxX, X[i]), MathF.Min(minY, Y[i]), MathF.Max(maxY, Y[i]));
            return (minX - NodeWidth * 0.5f, minY - NodeHeight * 0.5f, maxX + NodeWidth * 0.5f, maxY + NodeHeight * 0.5f);
        }
    }

    private static int Threads => Math.Min(Workers.Count, Math.Clamp(Environment.ProcessorCount / 2, 1, 6));

    private sealed class Quadtree(int bodies)
    {
        private float[] _x = new float[bodies * 3 + 16], _y = new float[bodies * 3 + 16], _weight = new float[bodies * 3 + 16], _side = new float[bodies * 3 + 16];
        private int[] _quarters = new int[bodies * 3 + 16], _body = new int[bodies * 3 + 16];
        private readonly int[] _next = new int[bodies];
        private int _count;
        private const float Smallest = 1f;
        private const float Opening = 0.9f;

        private int Add(float side)
        {
            if (_count == _x.Length)
            {
                int size = _count * 2;
                Array.Resize(ref _x, size);
                Array.Resize(ref _y, size);
                Array.Resize(ref _weight, size);
                Array.Resize(ref _side, size);
                Array.Resize(ref _quarters, size);
                Array.Resize(ref _body, size);
            }
            (_quarters[_count], _body[_count], _side[_count], _weight[_count]) = (-1, -1, side, 0f);
            return _count++;
        }

        public void Build(float[] x, float[] y)
        {
            int n = x.Length;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < n; i++)
                (minX, maxX, minY, maxY) = (MathF.Min(minX, x[i]), MathF.Max(maxX, x[i]), MathF.Min(minY, y[i]), MathF.Max(maxY, y[i]));
            float side = MathF.Max(MathF.Max(maxX - minX, maxY - minY), Smallest) * 1.0001f;
            _count = 0;
            Add(side);
            for (int i = 0; i < n; i++)
            {
                int cell = 0;
                float left = minX, top = minY, size = side;
                while (true)
                {
                    if (_quarters[cell] >= 0)
                    {
                        size *= 0.5f;
                        int quarter = 0;
                        if (x[i] >= left + size) (quarter, left) = (1, left + size);
                        if (y[i] >= top + size) (quarter, top) = (quarter + 2, top + size);
                        cell = _quarters[cell] + quarter;
                        continue;
                    }
                    int held = _body[cell];
                    if (held < 0 || size <= Smallest || (x[held] == x[i] && y[held] == y[i]))
                    {
                        _next[i] = held;
                        _body[cell] = i;
                        break;
                    }
                    int first = Add(size * 0.5f);
                    for (int q = 1; q < 4; q++) Add(size * 0.5f);
                    _quarters[cell] = first;
                    _body[cell] = -1;
                    _body[first + (x[held] >= left + size * 0.5f ? 1 : 0) + (y[held] >= top + size * 0.5f ? 2 : 0)] = held;
                }
            }
            for (int cell = _count - 1; cell >= 0; cell--)
            {
                float sumX = 0f, sumY = 0f, weight = 0f;
                if (_quarters[cell] >= 0)
                    for (int q = _quarters[cell]; q < _quarters[cell] + 4; q++)
                    {
                        sumX += _x[q] * _weight[q];
                        sumY += _y[q] * _weight[q];
                        weight += _weight[q];
                    }
                else
                    for (int body = _body[cell]; body >= 0; body = _next[body])
                    {
                        sumX += x[body];
                        sumY += y[body];
                        weight += 1f;
                    }
                (_x[cell], _y[cell], _weight[cell]) = weight > 0f ? (sumX / weight, sumY / weight, weight) : (0f, 0f, 0f);
            }
        }

        public void Push(int i, float[] x, float[] y, float[] vx, float[] vy, float charge, Span<int> stack)
        {
            float px = x[i], py = y[i], ax = 0f, ay = 0f;
            int depth = 0;
            stack[depth++] = 0;
            while (depth > 0)
            {
                int cell = stack[--depth];
                if (_weight[cell] == 0f) continue;
                float dx = _x[cell] - px, dy = _y[cell] - py, distance = dx * dx + dy * dy;
                if (_quarters[cell] >= 0)
                {
                    if (_side[cell] * _side[cell] < distance * (Opening * Opening))
                    {
                        float pull = charge * _weight[cell] / distance;
                        ax += dx * pull;
                        ay += dy * pull;
                    }
                    else if (depth + 4 <= stack.Length)
                    {
                        int first = _quarters[cell];
                        stack[depth++] = first;
                        stack[depth++] = first + 1;
                        stack[depth++] = first + 2;
                        stack[depth++] = first + 3;
                    }
                    continue;
                }
                for (int body = _body[cell]; body >= 0; body = _next[body])
                {
                    if (body == i) continue;
                    dx = x[body] - px;
                    dy = y[body] - py;
                    if (dx == 0f && dy == 0f) (dx, dy) = (body < i ? -0.01f : 0.01f, ((body ^ i) & 1) == 0 ? 0.01f : -0.01f);
                    float pull = charge / MathF.Max(dx * dx + dy * dy, 400f);
                    ax += dx * pull;
                    ay += dy * pull;
                }
            }
            vx[i] += ax;
            vy[i] += ay;
        }
    }

    private static int[] Outward(MapGraph graph, List<int> nodes)
    {
        int seed = nodes[0];
        foreach (int node in nodes)
            if (graph.Degree(node) > graph.Degree(seed)) seed = node;
        var order = new List<int>(nodes.Count) { seed };
        var seen = new HashSet<int> { seed };
        for (int at = 0; at < order.Count; at++)
            foreach (int p in graph.PairsOf(order[at]))
            {
                int other = graph.Pairs[p].Other(order[at]);
                if (seen.Add(other)) order.Add(other);
            }
        return [.. order];
    }

    private static List<int>[] Members(MapGraph graph)
    {
        var members = new List<int>[graph.GroupSizes.Length];
        for (int g = 0; g < members.Length; g++) members[g] = new List<int>(graph.GroupSizes[g]);
        for (int node = 0; node < graph.Count; node++)
            if (graph.Groups[node] >= 0) members[graph.Groups[node]].Add(node);
        return members;
    }

    private static int TicksFor(int nodes) => nodes < 40 ? 200 : nodes < ShownSettling ? 300 : nodes < 1500 ? 400 : 520;

    private static int Across(int maps, float height)
    {
        if (maps == 0) return 1;
        float area = maps * CellWidth * CellHeight;
        if (height <= 0f) height = MathF.Sqrt(area / Wide);
        return Math.Clamp((int)MathF.Ceiling(area / height / CellWidth), 1, Math.Max(1, maps));
    }

    public static void ByLinks(MapGraph graph, Action<float[], float[], float> shown, CancellationToken cancel = default)
    {
        int count = graph.Count;
        var members = Members(graph);
        var groups = new Settling[members.Length];
        var large = new List<Settling>();
        long work = 0, done = 0;
        for (int g = 0; g < groups.Length; g++)
        {
            groups[g] = new Settling(graph, Outward(graph, members[g]), TicksFor(members[g].Count));
            if (members[g].Count >= ShownSettling)
            {
                large.Add(groups[g]);
                work += (long)groups[g].Ticks * members[g].Count;
            }
            else
                while (!groups[g].Done) groups[g].Step();
        }

        var small = groups.Where(g => g.Nodes.Length < ShownSettling).ToArray();
        var bounds = small.Select(g => g.Bounds()).ToArray();
        float smallArea = 0f, widest = 0f;
        foreach (var (minX, minY, maxX, maxY) in bounds)
        {
            smallArea += (maxX - minX + Gap) * (maxY - minY + Gap);
            widest = MathF.Max(widest, maxX - minX);
        }
        float columnArea = smallArea * 1.2f + graph.Unlinked * CellWidth * CellHeight;
        float expected = large.Count == 0 ? 0f : 0.8f * LinkLength * MathF.Sqrt(large[0].Nodes.Length);
        float height = MathF.Max(expected, MathF.Sqrt(columnArea / Wide));
        float width = MathF.Max(MathF.Max(widest, CellWidth), columnArea / MathF.Max(height, 1f));
        int across = Math.Max(1, (int)(width / CellWidth));

        var smallAt = new (float X, float Y)[small.Length];
        float rowX = 0f, rowY = 0f, rowHeight = 0f;
        for (int g = 0; g < small.Length; g++)
        {
            var (minX, minY, maxX, maxY) = bounds[g];
            if (rowX > 0f && rowX + maxX - minX > width) (rowX, rowY, rowHeight) = (0f, rowY + rowHeight + Gap, 0f);
            smallAt[g] = (rowX - minX, rowY - minY);
            rowX += maxX - minX + Gap;
            rowHeight = MathF.Max(rowHeight, maxY - minY);
        }
        float blockTop = small.Length == 0 ? 0f : rowY + rowHeight + Gap;
        int[] unlinked = [.. Enumerable.Range(0, count).Where(node => graph.Groups[node] < 0)];
        float columnHeight = blockTop + (unlinked.Length + across - 1) / across * CellHeight - (unlinked.Length > 0 ? CellHeight - NodeHeight : small.Length > 0 ? Gap : 0f);

        void Show(float progress)
        {
            var (x, y) = (new float[count], new float[count]);
            float left = 0f;
            foreach (var group in large)
            {
                var (minX, minY, maxX, maxY) = group.Bounds();
                float middle = (minY + maxY) * 0.5f;
                for (int i = 0; i < group.Nodes.Length; i++) (x[group.Nodes[i]], y[group.Nodes[i]]) = (left + group.X[i] - minX, group.Y[i] - middle);
                left += maxX - minX + Gap;
            }
            float top = -columnHeight * 0.5f;
            for (int g = 0; g < small.Length; g++)
                for (int i = 0; i < small[g].Nodes.Length; i++)
                    (x[small[g].Nodes[i]], y[small[g].Nodes[i]]) = (left + smallAt[g].X + small[g].X[i], top + smallAt[g].Y + small[g].Y[i]);
            Block(unlinked, across, left, top + blockTop, x, y);
            shown(x, y, progress);
        }

        long last = 0;
        while (large.Exists(g => !g.Done))
        {
            foreach (var group in large)
            {
                if (group.Done) continue;
                cancel.ThrowIfCancellationRequested();
                group.Step();
                done += group.Nodes.Length;
            }
            long now = Environment.TickCount64;
            if (now - last < 15) continue;
            last = now;
            Show(MathF.Min(0.99f, done / (float)work));
        }
        Show(1f);
    }

    private static void Block(IReadOnlyList<int> nodes, int across, float left, float top, float[] x, float[] y)
    {
        for (int i = 0; i < nodes.Count; i++)
            (x[nodes[i]], y[nodes[i]]) = (left + i % across * CellWidth + NodeWidth * 0.5f, top + i / across * CellHeight + NodeHeight * 0.5f);
    }

    public static (float[] X, float[] Y)? Kept(MapGraph graph, Func<int, (float X, float Y, bool Linked)?> saved)
    {
        int count = graph.Count;
        var (x, y) = (new float[count], new float[count]);
        var kept = new bool[count];
        bool any = false;
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        float blockX = float.MaxValue, blockY = float.MaxValue;
        var columns = new HashSet<float>();
        for (int node = 0; node < count; node++)
        {
            if (saved(graph.Ids[node]) is not { } was) continue;
            any = true;
            (minX, maxX, minY, maxY) = (MathF.Min(minX, was.X), MathF.Max(maxX, was.X), MathF.Min(minY, was.Y), MathF.Max(maxY, was.Y));
            bool linked = graph.Groups[node] >= 0;
            if (linked && was.Linked) (x[node], y[node], kept[node]) = (was.X, was.Y, true);
            else if (!linked && !was.Linked)
            {
                (blockX, blockY) = (MathF.Min(blockX, was.X), MathF.Min(blockY, was.Y));
                columns.Add(was.X);
            }
        }
        if (!any) return null;

        int[] unlinked = [.. Enumerable.Range(0, count).Where(node => graph.Groups[node] < 0)];
        float floor = maxY + NodeHeight * 0.5f;
        if (unlinked.Length > 0)
        {
            int across = columns.Count > 0 ? columns.Count : Across(unlinked.Length, 0f);
            (float left, float top) = columns.Count > 0 ? (blockX - NodeWidth * 0.5f, blockY - NodeHeight * 0.5f) : (minX - NodeWidth * 0.5f, floor + Gap);
            Block(unlinked, across, left, top, x, y);
            floor = MathF.Max(floor, top + (unlinked.Length + across - 1) / across * CellHeight);
        }

        var members = Members(graph);
        float nextX = minX - NodeWidth * 0.5f;
        foreach (var group in members)
        {
            if (group.TrueForAll(node => kept[node])) continue;
            if (!group.Exists(node => kept[node]))
            {
                var alone = new Settling(graph, Outward(graph, group), TicksFor(group.Count));
                while (!alone.Done) alone.Step();
                var (left, top, right, bottom) = alone.Bounds();
                for (int i = 0; i < alone.Nodes.Length; i++)
                    (x[alone.Nodes[i]], y[alone.Nodes[i]]) = (nextX + alone.X[i] - left, floor + Gap + alone.Y[i] - top);
                nextX += right - left + Gap;
                continue;
            }
            int[] nodes = [.. group];
            var body = new Dictionary<int, int>(nodes.Length);
            for (int i = 0; i < nodes.Length; i++) body[nodes[i]] = i;
            var settling = new Settling(graph, nodes, 140) { Held = new bool[nodes.Length] };
            var placed = new Queue<int>();
            for (int i = 0; i < nodes.Length; i++)
            {
                if (!(settling.Held[i] = kept[nodes[i]])) continue;
                (settling.X[i], settling.Y[i]) = (x[nodes[i]], y[nodes[i]]);
                placed.Enqueue(i);
            }
            var has = (bool[])settling.Held.Clone();
            while (placed.Count > 0)
            {
                int from = placed.Dequeue();
                foreach (int p in graph.PairsOf(nodes[from]))
                {
                    int other = body[graph.Pairs[p].Other(nodes[from])];
                    if (has[other]) continue;
                    has[other] = true;
                    float angle = graph.Ids[nodes[other]] * 2.3999631f;
                    (settling.X[other], settling.Y[other]) = (settling.X[from] + LinkLength * MathF.Cos(angle), settling.Y[from] + LinkLength * MathF.Sin(angle));
                    placed.Enqueue(other);
                }
            }
            while (!settling.Done) settling.Step();
            for (int i = 0; i < nodes.Length; i++) (x[nodes[i]], y[nodes[i]]) = (settling.X[i], settling.Y[i]);
        }
        return (x, y);
    }

    public readonly record struct Ring(int Distance, float Inner, float Outer);

    private const float RowGap = 100f, RingGap = 170f;

    public static (float[] X, float[] Y, Ring[] Rings) ByDistance(MapGraph graph)
    {
        int count = graph.Count;
        var (x, y) = (new float[count], new float[count]);
        var levels = new List<int>[graph.Farthest + 1];
        for (int d = 0; d < levels.Length; d++) levels[d] = [];
        for (int node = 0; node < count; node++)
            if (graph.Distances[node] >= 0) levels[graph.Distances[node]].Add(node);

        var through = new int[count];
        var (from, share) = (new float[count], new float[count]);
        for (int d = levels.Length - 1; d >= 0; d--)
            foreach (int node in levels[d])
            {
                through[node]++;
                if (d > 0) through[graph.Before[node]] += through[node];
            }
        var given = new float[count];
        if (graph.Center >= 0) share[graph.Center] = MathF.Tau;
        for (int d = 1; d < levels.Length; d++)
            foreach (int node in levels[d])
            {
                int before = graph.Before[node];
                share[node] = share[before] * through[node] / (through[before] - 1);
                from[node] = from[before] + given[before];
                given[before] += share[node];
            }

        var rings = new List<Ring>();
        float outer = 0f;
        for (int d = 1; d < levels.Length; d++)
        {
            var nodes = levels[d];
            nodes.Sort((a, b) => (from[a] + share[a] * 0.5f, a).CompareTo((from[b] + share[b] * 0.5f, b)));
            float inner = d == 1 ? CellWidth * 2.2f : outer + RingGap;
            int rows = Math.Max(1, (int)MathF.Ceiling(nodes.Count * CellWidth / (MathF.Tau * inner)));
            while ((nodes.Count + rows - 1) / rows * CellWidth > MathF.Tau * inner) rows++;
            int slots = (nodes.Count + rows - 1) / rows;
            var wanted = new float[slots];
            for (int s = 0; s < slots; s++)
            {
                float sum = 0f;
                int held = Math.Min(rows, nodes.Count - s * rows);
                for (int i = s * rows; i < s * rows + held; i++) sum += from[nodes[i]] + share[nodes[i]] * 0.5f;
                wanted[s] = sum / held;
            }
            float[] at = Spread(wanted, CellWidth / inner);
            for (int i = 0; i < nodes.Count; i++)
            {
                float angle = at[i / rows], radius = inner + i % rows * RowGap;
                (x[nodes[i]], y[nodes[i]]) = (radius * MathF.Sin(angle), -radius * MathF.Cos(angle));
            }
            outer = inner + (rows - 1) * RowGap;
            rings.Add(new Ring(d, inner, outer));
        }

        int[] cut = [.. Enumerable.Range(0, count).Where(node => graph.Distances[node] < 0 && graph.Groups[node] >= 0).OrderBy(node => graph.Groups[node]).ThenBy(node => node)];
        int[] unlinked = [.. Enumerable.Range(0, count).Where(node => graph.Distances[node] < 0 && graph.Groups[node] < 0)];
        bool none = graph.Reached == 0;
        int apart = cut.Length + unlinked.Length;
        float reach = outer + NodeWidth * 0.5f, tall = reach * 2f, side = MathF.Sqrt(apart * CellWidth * CellHeight), beside = tall * (Wide - 1f);
        int across = none ? Across(apart, 0f)
            : side <= MathF.Max(beside, CellWidth * 3f) ? Math.Max(1, (int)MathF.Ceiling(side / CellWidth))
            : Math.Max((int)(beside / CellWidth), Across(apart, tall));
        float left = none ? 0f : reach + Gap;
        int cutRows = (cut.Length + across - 1) / across, rowsInAll = cutRows + (unlinked.Length + across - 1) / across;
        float between = cut.Length > 0 && unlinked.Length > 0 ? Gap : 0f, top = -(rowsInAll * CellHeight + between) * 0.5f;
        Block(cut, across, left, top, x, y);
        Block(unlinked, across, left, top + cutRows * CellHeight + between, x, y);
        return (x, y, [.. rings]);
    }

    private static float[] Spread(float[] wanted, float least)
    {
        int count = wanted.Length;
        var at = new float[count];
        if (count == 0) return at;
        if (count * least < MathF.Tau * 0.98f)
        {
            int start = 0;
            float widest = wanted[0] + MathF.Tau - wanted[count - 1];
            for (int i = 1; i < count; i++)
                if (wanted[i] - wanted[i - 1] > widest) (widest, start) = (wanted[i] - wanted[i - 1], i);
            var sums = new double[count];
            var sizes = new int[count];
            int runs = 0;
            for (int k = 0; k < count; k++)
            {
                int i = (start + k) % count;
                (sums[runs], sizes[runs]) = (wanted[i] + (i < start ? MathF.Tau : 0f) - k * least, 1);
                runs++;
                while (runs > 1 && sums[runs - 2] / sizes[runs - 2] > sums[runs - 1] / sizes[runs - 1])
                {
                    sums[runs - 2] += sums[runs - 1];
                    sizes[runs - 2] += sizes[runs - 1];
                    runs--;
                }
            }
            for (int run = 0, k = 0; run < runs; run++)
                for (int i = 0; i < sizes[run]; i++, k++) at[(start + k) % count] = (float)(sums[run] / sizes[run]) + k * least;
            float first = at[start], last = at[(start + count - 1) % count];
            if (first + MathF.Tau - last >= least) return at;
        }
        double sine = 0, cosine = 0;
        for (int i = 0; i < count; i++)
        {
            sine += Math.Sin(wanted[i] - MathF.Tau * i / count);
            cosine += Math.Cos(wanted[i] - MathF.Tau * i / count);
        }
        float turn = (float)Math.Atan2(sine, cosine);
        for (int i = 0; i < count; i++) at[i] = turn + MathF.Tau * i / count;
        return at;
    }

    private const float BlockColumn = 110f, BlockRow = 100f, BlockGap = 260f;

    public static (float[] X, float[] Y) ByLevels(MapGraph graph)
    {
        int count = graph.Count;
        var (x, y) = (new float[count], new float[count]);
        var levels = new List<int>[graph.Farthest + 1];
        for (int d = 0; d < levels.Length; d++) levels[d] = [];
        var apart = new List<int>();
        for (int node = 0; node < count; node++)
            if (graph.Distances[node] >= 0) levels[graph.Distances[node]].Add(node);
            else apart.Add(node);
        int rows = Math.Max(8, (int)MathF.Ceiling(MathF.Sqrt(count)));
        var rank = new float[count];
        float left = 0f;
        foreach (var level in levels)
        {
            level.Sort((a, b) => graph.Before[a] < 0 || graph.Before[b] < 0 ? a.CompareTo(b)
                : rank[graph.Before[a]] != rank[graph.Before[b]] ? rank[graph.Before[a]].CompareTo(rank[graph.Before[b]]) : a.CompareTo(b));
            int down = Math.Min(rows, level.Count);
            for (int i = 0; i < level.Count; i++)
            {
                rank[level[i]] = i;
                (x[level[i]], y[level[i]]) = (left + i / rows * BlockColumn, ((i % rows) - (down - 1) * 0.5f) * BlockRow);
            }
            left += ((level.Count - 1) / rows + 1) * BlockColumn + BlockGap;
        }
        Grid(apart, left, -(Math.Min(rows, apart.Count) - 1) * 0.5f * BlockRow, rows, x, y);
        return (x, y);
    }

    public static (float[] X, float[] Y) ByGroups(MapGraph graph, Func<int, int> keyOf, Func<int, int>? within = null)
    {
        int count = graph.Count;
        var (x, y) = (new float[count], new float[count]);
        var groups = Enumerable.Range(0, count).GroupBy(keyOf).OrderBy(g => g.Key).Select(g => g.OrderBy(within ?? (node => 0)).ToList()).ToList();
        float width = MathF.Sqrt(count) * BlockColumn * 2.6f, left = 0f, top = 0f, tallest = 0f;
        foreach (var group in groups)
        {
            int across = Math.Max(1, (int)MathF.Ceiling(MathF.Sqrt(group.Count * 1.4f)));
            float wide = across * BlockColumn, tall = ((group.Count - 1) / across + 1) * BlockRow;
            if (left > 0f && left + wide > width) (left, top, tallest) = (0f, top + tallest + BlockGap, 0f);
            for (int i = 0; i < group.Count; i++) (x[group[i]], y[group[i]]) = (left + i % across * BlockColumn, top + i / across * BlockRow);
            (left, tallest) = (left + wide + BlockGap, MathF.Max(tallest, tall));
        }
        return (x, y);
    }

    private const float TreeIndent = 36f;
    private const int DeepestIndent = 8;

    public static (float[] X, float[] Y) ByTree(MapGraph graph)
    {
        int count = graph.Count;
        var (x, y) = (new float[count], new float[count]);
        var order = Enumerable.Range(0, count).OrderBy(node => graph.TreeOrder[node]).ThenBy(node => graph.Ids[node]).ToList();
        int deepest = count == 0 ? 0 : Math.Min(DeepestIndent, order.Max(node => graph.TreeDepth[node]));
        float column = BlockColumn + deepest * TreeIndent + BlockGap * 0.5f;
        int rows = Math.Max(8, (int)MathF.Ceiling(MathF.Sqrt(count * column / BlockRow)));
        for (int i = 0; i < count; i++)
            (x[order[i]], y[order[i]]) = (i / rows * column + Math.Min(DeepestIndent, graph.TreeDepth[order[i]]) * TreeIndent, i % rows * BlockRow);
        return (x, y);
    }

    public static (float[] X, float[] Y) ByBranches(MapGraph graph)
    {
        int count = graph.Count, center = graph.Center;
        var branch = new int[count];
        for (int node = 0; node < count; node++)
        {
            int at = node;
            for (int guard = 0; guard < count && graph.Before[at] >= 0 && graph.Before[at] != center; guard++) at = graph.Before[at];
            branch[node] = node == center ? -1 : graph.Distances[node] < 0 ? -2 : at;
        }
        var rank = branch.Where(b => b >= 0).GroupBy(b => b).OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Select((g, i) => (g.Key, i)).ToDictionary(g => g.Key, g => g.i);
        return ByGroups(graph, node => branch[node] switch { -1 => -1, -2 => int.MaxValue, int b => rank[b] }, node => graph.Distances[node]);
    }

    private static void Grid(List<int> nodes, float left, float top, int rows, float[] x, float[] y)
    {
        for (int i = 0; i < nodes.Count; i++) (x[nodes[i]], y[nodes[i]]) = (left + i / rows * BlockColumn, top + i % rows * BlockRow);
    }
}
