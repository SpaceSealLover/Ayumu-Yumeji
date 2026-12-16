using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private const float LeastZoom = 0.012f, MostZoom = 8f;
    private const int ManyLinks = 40;
    private const float FarNode = 9f;
    private const float ThumbnailNode = 12f, LargeNode = 56f;

    private static uint Hex(int rgb, float alpha = 1f) =>
        (uint)(rgb >> 16 & 0xFF | (rgb >> 8 & 0xFF) << 8 | (rgb & 0xFF) << 16) | (uint)MathF.Round(Math.Clamp(alpha, 0f, 1f) * 255f) << 24;

    private static uint Faded(uint color, float alpha) => color & 0x00FFFFFF | (uint)MathF.Round((color >> 24) * alpha) << 24;

    private static readonly uint Ground = Hex(0x0C0D11), Plain = Hex(0x9AA3B2), Apart = Hex(0x6B7280), Empty = Hex(0x1A1C23),
                                 Line = Hex(0x8C95A6), Lit = Hex(0xFFFFFF), NameText = Hex(0xD0D5DE), Backing = Hex(0x0C0D11, 0.82f);
    private static readonly uint[] RouteColours = [Hex(0xFFFD00), Hex(0xFF4FD8), Hex(0x2FE6FF), Hex(0xFF6A3D), Hex(0xA98BFF), Hex(0x9BFF4A)];
    private static readonly uint[] Hues = [Hex(0x338CED), Hex(0xE76624), Hex(0x00A888)];

    private uint RouteColour(int number)
    {
        if (number < RouteColours.Length) return RouteColours[number];
        float hue = (0.13f + number * 0.618034f) % 1f * 6f, fall = hue - MathF.Floor(hue);
        float high = 1f, low = 0.35f, down = high - (high - low) * fall, up = low + (high - low) * fall;
        var (r, g, b) = (int)hue switch
        {
            0 => (high, up, low),
            1 => (down, high, low),
            2 => (low, high, up),
            3 => (low, down, high),
            4 => (up, low, high),
            _ => (high, low, down),
        };
        return Hex((int)(r * 255f) << 16 | (int)(g * 255f) << 8 | (int)(b * 255f));
    }
    private string[] _paletteOf = [];
    private int _paletteVersion;
    private uint[] _stops = [];
    private uint _unreached;

    private void ReadPalette()
    {
        var settings = work.Settings;
        string[] now = [.. settings.ExplorerGradient, settings.ExplorerUnreachedColour];
        if (_paletteOf.AsSpan().SequenceEqual(now)) return;
        (_paletteOf, _paletteVersion) = (now, _paletteVersion + 1);
        _stops = [.. settings.ExplorerGradient.Select(c => Hex(Convert.ToInt32(c[1..], 16)))];
        _unreached = Hex(Convert.ToInt32(settings.ExplorerUnreachedColour[1..], 16));
    }

    private uint Shade(float along)
    {
        if (_stops.Length < 2) return _stops.Length == 1 ? _stops[0] : Plain;
        float at = Math.Clamp(along, 0f, 1f) * (_stops.Length - 1);
        int from = Math.Min((int)at, _stops.Length - 2);
        float mix = at - from;
        uint a = _stops[from], b = _stops[from + 1];
        uint Channel(int shift) => (uint)MathF.Round((a >> shift & 0xFF) * (1f - mix) + (b >> shift & 0xFF) * mix) << shift;
        return Channel(0) | Channel(8) | Channel(16) | 0xFF000000u;
    }

    private float[] _x = [], _y = [];
    private (float[] X, float[] Y, double At)? _glide;
    private float[] _glideX = [], _glideY = [];
    private const double GlideSeconds = 0.35, MoveSeconds = 0.25;

    private float[] _wayX = [], _wayY = [];
    private (int Version, float[]? Base) _laidFor;
    private readonly HashSet<int> _laid = [];
    private bool _wasAlone;
    private (Vector2 Center, float Zoom)? _viewBefore;
    private const float RouteColumn = 180f, RouteRow = 150f, RoutesZoom = 1.5f;
    private const int OutRoute = 0, InRoute = 2;

    private bool RoutesAlone => _onlyRoutes && _shownRoutes.Count > 0;
    private bool ConnectionsAlone => _onlyConnections && !RoutesAlone && _graph is { } graph && graph.NodeOf(_selected) >= 0;

    private static readonly List<FoundRoute> NoRoutes = [];
    private float[] _nearX = [], _nearY = [];
    private bool[] _connected = [];
    private int[] _outLook = [], _inLook = [];
    private readonly List<int> _into = [], _both = [], _away = [];
    private (MapGraph? Graph, int Node, bool Out, bool In, int Debug, int Ways, bool Skip) _connectedOf;
    private int _connectedVersion;
    private (int Version, float[]? Base) _nearFor;
    private bool _crowded;
    private const float Corridor = RouteColumn * 2f, RingSlot = 120f, MostRing = RouteColumn * 6f, ThinLine = 1.5f;

    private static int LookOf(MapGraph graph, int from, int to, bool[]? open)
    {
        var (dash, dim) = StepLook(graph, from, to, open);
        return (int)dash * 2 + (dim ? 1 : 0);
    }

    private void Connect(MapGraph graph, int node)
    {
        var open = OpenWays(graph);
        var ticked = TickedWays(graph);
        bool skip = open != null && work.Settings.ExplorerSkipClosed;
        var now = (graph, node, _connectionsOut, _connectionsIn, _marks.DebugRoomsVersion, _tickedVersion, skip);
        if (_connectedOf == now) return;
        _connectedOf = now;
        _connectedVersion++;
        int count = graph.Count;
        if (_connected.Length != count) (_connected, _outLook, _inLook) = (new bool[count], new int[count], new int[count]);
        else Array.Clear(_connected);
        _into.Clear();
        _both.Clear();
        _away.Clear();
        _connected[node] = true;
        foreach (int p in graph.PairsOf(node))
        {
            var pair = graph.Pairs[p];
            int other = pair.Other(node);
            if (_marks.IsDebugRoom(graph.Ids[other])) continue;
            int outLook = _connectionsOut && Has(graph, ticked, p, node) ? LookOf(graph, node, other, open) : -1;
            int inLook = _connectionsIn && Has(graph, ticked, p, other) ? LookOf(graph, other, node, open) : -1;
            if (skip) (outLook, inLook) = (outLook % 2 == 1 ? -1 : outLook, inLook % 2 == 1 ? -1 : inLook);
            if (outLook < 0 && inLook < 0) continue;
            (_outLook[other], _inLook[other]) = (outLook, inLook);
            (outLook >= 0 && inLook >= 0 ? _both : outLook >= 0 ? _away : _into).Add(other);
            _connected[other] = true;
        }
        Comparison<int> order = (a, b) => (_outLook[a], _inLook[a], a).CompareTo((_outLook[b], _inLook[b], b));
        _into.Sort(order);
        _both.Sort(order);
        _away.Sort(order);
    }

    private static float RingStep(List<int>[] sides)
    {
        int[] filled = [.. Enumerable.Range(0, sides.Length).Where(side => sides[side].Count > 0)];
        float step = MathF.PI / 3f;
        if (filled.Length == 1) step = MathF.Min(step, 2f * MathF.PI / sides[filled[0]].Count);
        for (int i = 0; i < filled.Length && filled.Length > 1; i++)
        {
            int a = filled[i], b = filled[(i + 1) % filled.Length];
            step = MathF.Min(step, (b - a + sides.Length) % sides.Length * MathF.PI / (sides[a].Count + sides[b].Count));
        }
        return step;
    }

    private bool LayConnections(MapGraph graph, float[] baseX, float[] baseY)
    {
        int node = graph.NodeOf(_selected);
        Connect(graph, node);
        if (_nearFor == (_connectedVersion, baseX)) return false;
        _nearFor = (_connectedVersion, baseX);
        if (_nearX.Length != baseX.Length) (_nearX, _nearY) = (new float[baseX.Length], new float[baseX.Length]);
        baseX.CopyTo(_nearX, 0);
        baseY.CopyTo(_nearY, 0);
        (_nearX[node], _nearY[node]) = (0f, 0f);
        int upper = (_both.Count + 1) / 2;
        List<int>[] sides = [_away, _both.GetRange(upper, _both.Count - upper), _into, _both.GetRange(0, upper)];
        float radius = MathF.Max(Corridor, RouteColumn / RingStep(sides));
        _crowded = radius > MostRing;
        if (_crowded)
        {
            LayDisc(sides);
            return true;
        }
        float step = RouteColumn / radius;
        for (int side = 0; side < sides.Length; side++)
            for (int k = 0; k < sides[side].Count; k++)
            {
                float angle = side * MathF.PI / 2f + (k - (sides[side].Count - 1) * 0.5f) * step;
                (_nearX[sides[side][k]], _nearY[sides[side][k]]) = (radius * MathF.Cos(angle), radius * MathF.Sin(angle));
            }
        return true;
    }

    private void LayDisc(List<int>[] sides)
    {
        var order = sides.SelectMany(side => side).ToList();
        var capacity = new List<int>();
        for (int room = 0; room < order.Count; room += capacity[^1])
            capacity.Add((int)(2f * MathF.PI * (Corridor + capacity.Count * RouteRow) / RingSlot));
        int total = capacity.Sum();
        int[] counts = [.. capacity.Select(c => order.Count * c / total)];
        for (int k = 0, left = order.Count - counts.Sum(); left > 0; k = (k + 1) % counts.Length)
            if (counts[k] < capacity[k]) (counts[k], left) = (counts[k] + 1, left - 1);
        var slots = new List<(float Angle, float Radius)>(order.Count);
        for (int k = 0; k < counts.Length; k++)
            for (int i = 0; i < counts[k]; i++)
                slots.Add((2f * MathF.PI * (i + (k % 2 == 0 ? 0.25f : 0.75f)) / counts[k], Corridor + k * RouteRow));
        slots.Sort((a, b) => a.Angle.CompareTo(b.Angle));
        int first = 0, start = 0;
        while (sides[first].Count == 0) first++;
        for (int side = 0; side < first; side++) start += sides[side].Count;
        float turn = first * MathF.PI / 2f - slots[start + sides[first].Count / 2].Angle;
        for (int j = 0; j < order.Count; j++)
        {
            float angle = slots[j].Angle + turn;
            (_nearX[order[j]], _nearY[order[j]]) = (slots[j].Radius * MathF.Cos(angle), slots[j].Radius * MathF.Sin(angle));
        }
    }

    private void DrawConnections(int node, Func<int, Vector2> at, Func<int, Vector2, Vector2, Vector2> leave)
    {
        Vector2 here = at(node);
        float wide = _crowded ? ThinLine : RouteWide;
        Draw(_both);
        Draw(_away);
        Draw(_into);

        void Draw(List<int> others)
        {
            foreach (int other in others)
            {
                Vector2 there = at(other);
                if ((there - here).LengthSquared() < 1f) continue;
                Vector2 near = leave(node, here, there), far = leave(other, there, here);
                if (Vector2.Dot(far - near, there - here) <= 0f) continue;
                int outLook = _outLook[other], inLook = _inLook[other];
                if (outLook == 0 && inLook == 0)
                {
                    Vector2 middle = (near + far) * 0.5f;
                    _routeLines.Add((middle, far, Lit, ExportDash.Solid, node, other, Lit, wide));
                    _routeLines.Add((middle, near, Lit, ExportDash.Solid, other, node, Lit, wide));
                    continue;
                }
                Vector2 side = outLook >= 0 && inLook >= 0 ? Vector2.Normalize(new Vector2(near.Y - far.Y, far.X - near.X)) * LaneStep : Vector2.Zero;
                if (outLook >= 0) _routeLines.Add((near + side, far + side, Shaded(OutRoute, outLook), (ExportDash)(outLook / 2), node, other, Rail(OutRoute, outLook), wide));
                if (inLook >= 0) _routeLines.Add((far - side, near - side, Shaded(InRoute, inLook), (ExportDash)(inLook / 2), other, node, Rail(InRoute, inLook), wide));
            }
        }
    }

    private uint Shaded(int route, int look) => look % 2 == 1 ? Closed(RouteColour(route)) : RouteColour(route);

    private uint Rail(int route, int look) => look % 2 == 1 ? ClosedRed : RouteColour(route);

    private (MapGraph? Graph, string Kind, float[] X, float[] Y) _blocks;

    private (float[] X, float[] Y) Blocks(MapGraph graph, string kind)
    {
        if (!ReferenceEquals(_blocks.Graph, graph) || _blocks.Kind != kind)
        {
            var (x, y) = kind switch
            {
                "levels" => MapArrangement.ByLevels(graph),
                "branches" => MapArrangement.ByBranches(graph),
                "tree" => MapArrangement.ByTree(graph),
                _ => MapArrangement.ByGroups(graph, node => graph.Folders[node]),
            };
            _blocks = (graph, kind, x, y);
        }
        return (_blocks.X, _blocks.Y);
    }

    private bool LayRoutes(float[] baseX, float[] baseY)
    {
        bool changed = _laidFor.Version != _routesVersion;
        if (!changed && ReferenceEquals(_laidFor.Base, baseX)) return false;
        _laidFor = (_routesVersion, baseX);
        if (_wayX.Length != baseX.Length) (_wayX, _wayY) = (new float[baseX.Length], new float[baseX.Length]);
        baseX.CopyTo(_wayX, 0);
        baseY.CopyTo(_wayY, 0);
        int longest = 1;
        foreach (var shown in _shownRoutes) longest = Math.Max(longest, shown.Nodes.Length - 1);
        float wide = longest * RouteColumn;
        _laid.Clear();
        for (int k = 0; k < _shownRoutes.Count; k++)
        {
            var route = _shownRoutes[k].Nodes;
            float row = (k + 1) / 2 * (k % 2 == 1 ? -RouteRow : RouteRow);
            for (int i = 0; i < route.Length; i++)
            {
                int node = route[i];
                if (!_laid.Add(node)) continue;
                bool end = i == 0 || i == route.Length - 1;
                (_wayX[node], _wayY[node]) = (wide * i / (route.Length - 1), end ? 0f : row);
            }
        }
        return changed;
    }

    private Vector2 _center;
    private float _zoom = 0.1f;
    private (Vector2 Center, float Zoom, Vector2 ToCenter, float ToZoom, double At)? _move;
    private bool _fit = true, _fitGlides, _follow;
    private bool _dragged;
    private Vector2 _canvasMin, _canvasSize;
    private int _hover = -1;

    private (MapGraph Graph, int Center, string Colour, string Unreached, bool Unlinked, int Depth, int Found, int Selected, int Routes, (int Preview, int From) Marked, bool Only, int Connected, int Ticked)? _styled;
    private bool[] _shown = [], _faint = [], _onRoute = [];
    private uint[] _tint = [];
    private bool[] _drawn = [], _hasPicture = [];
    private Vector2[] _drawnMin = [], _drawnMax = [];
    private Thumbnail[] _picture = [];
    private float[] _linkStrength = [];
    private readonly List<(int Folder, int Maps, uint Colour)> _folders = [];
    private int _otherFolders, _otherMaps;

    private void Style(MapGraph graph, bool only, bool links)
    {
        var settings = work.Settings;
        int depth = settings.ExplorerDepthLimit ? settings.ExplorerDepth : -1;
        if (links) Connect(graph, graph.NodeOf(_selected));
        var ticked = TickedWays(graph);
        var now = (graph, graph.Center + _paletteVersion * 100000, settings.ExplorerColour, settings.ExplorerUnreached, settings.ExplorerUnlinked, depth, _foundVersion, _selected, _routesVersion,
                   (_previewRoute?.Number ?? -1, _routeFrom), only, links ? _connectedVersion : -1, _tickedVersion);
        if (_styled == now) return;
        bool another = _styled?.Graph != graph;
        _styled = now;
        int count = graph.Count;
        if (_shown.Length != count) (_shown, _faint, _tint, _onRoute) = (new bool[count], new bool[count], new uint[count], new bool[count]);
        Array.Clear(_onRoute);
        foreach (var route in _shownRoutes)
            foreach (int node in route.Nodes) _onRoute[node] = true;
        if (!only && _previewRoute != null)
            foreach (int node in _previewRoute.Nodes) _onRoute[node] = true;
        if (_routeFrom != 0 && graph.NodeOf(_routeFrom) is >= 0 and int start) _onRoute[start] = true;
        if (another)
        {
            var sizes = new Dictionary<int, int>();
            foreach (int folder in graph.Folders) sizes[folder] = sizes.GetValueOrDefault(folder) + 1;
            _folders.Clear();
            foreach (var (folder, maps) in sizes.Where(f => f.Key != 0 && f.Value > 1).OrderByDescending(f => f.Value).ThenBy(f => f.Key).Take(Hues.Length).OrderBy(f => f.Key))
                _folders.Add((folder, maps, Hues[_folders.Count]));
            _otherFolders = sizes.Count - _folders.Count;
            _otherMaps = count - _folders.Sum(f => f.Maps);
            _linkStrength = new float[graph.Pairs.Length];
            for (int p = 0; p < _linkStrength.Length; p++)
                _linkStrength[p] = Math.Clamp(MathF.Sqrt(12f / Math.Max(graph.Degree(graph.Pairs[p].A), graph.Degree(graph.Pairs[p].B))), 0.2f, 1f);
        }
        bool searching = _foundOf.Text.Length > 0;
        bool dim = settings.ExplorerUnreached == "dim", hide = settings.ExplorerUnreached == "hide";
        int selected = graph.NodeOf(_selected);
        for (int node = 0; node < count; node++)
        {
            bool reached = graph.Distances[node] >= 0, near = depth < 0 || (reached && graph.Distances[node] <= depth);
            _shown[node] = only ? _onRoute[node] : links ? _connected[node]
                : ((settings.ExplorerUnlinked || graph.Groups[node] >= 0) && (reached || !hide) && near && (ticked == null || Linked(graph, ticked, node))) || node == selected || (searching && _isFound[node]) || _onRoute[node];
            _faint[node] = !only && !links && !_onRoute[node] && ((!reached && dim) || (searching && !_isFound[node]));
            _tint[node] = settings.ExplorerColour switch
            {
                "distance" => reached ? Shade(graph.Distances[node] / (float)Math.Max(1, graph.Farthest)) : _unreached,
                "folder" => _folders.FindIndex(f => f.Folder == graph.Folders[node]) is >= 0 and int slot ? _folders[slot].Colour : Apart,
                _ => Plain,
            };
        }
    }

    private sealed record NodeName(string First, float FirstWidth, string? Second, float SecondWidth, string Short, float ShortWidth);

    private MapGraph? _namesOf;
    private float _namesSize, _namesRoom;
    private int _namesHidden;
    private NodeName?[] _names = [];
    private int[] _nameOrder = [];

    private static readonly char[] Blanks = [' ', (char)0x3000];

    private NodeName Named(MapGraph graph, int node)
    {
        if (_names[node] is { } known) return known;
        string text = ShownCaption(graph, node);
        float room = _namesRoom, width = ImGui.CalcTextSize(text).X;
        if (width <= room) return _names[node] = new NodeName(text, width, null, 0f, text, width);
        int fits = 1, most = text.Length - 1;
        while (fits < most)
        {
            int middle = (fits + most + 1) / 2;
            if (ImGui.CalcTextSize(text[..middle]).X <= room) fits = middle;
            else most = middle - 1;
        }
        if (fits > 1 && char.IsHighSurrogate(text[fits - 1])) fits--;
        int blank = text.LastIndexOfAny(Blanks, fits - 1);
        if (blank >= fits / 2 && blank > 0) fits = blank;
        string first = text[..fits].TrimEnd(Blanks), second = Fit(text[fits..].TrimStart(Blanks), room), cut = Fit(text, room);
        return _names[node] = new NodeName(first, ImGui.CalcTextSize(first).X, second, ImGui.CalcTextSize(second).X, cut, ImGui.CalcTextSize(cut).X);
    }

    private readonly record struct Claim(Vector2 Min, Vector2 Max, Vector2 Node, Vector2 Plate, float From = 0f);
    private readonly List<Claim> _claims = [];
    private List<int>[] _bins = [];
    private int _binsAcross, _binsDown;
    private Vector2 _binsFrom;
    private const float Bin = 32f;

    private static bool Overlap(Vector2 min, Vector2 max, Vector2 otherMin, Vector2 otherMax) =>
        min.X < otherMax.X && max.X > otherMin.X && min.Y < otherMax.Y && max.Y > otherMin.Y;

    private void Unclaim(Vector2 from, Vector2 size)
    {
        (_binsFrom, _binsAcross, _binsDown) = (from - new Vector2(Bin), (int)(size.X / Bin) + 3, (int)(size.Y / Bin) + 3);
        if (_bins.Length < _binsAcross * _binsDown) _bins = [.. Enumerable.Range(0, _binsAcross * _binsDown).Select(_ => new List<int>())];
        foreach (var bin in _bins) bin.Clear();
        _claims.Clear();
    }

    private (int Left, int Top, int Right, int Bottom) Bins(Claim claim) =>
        (Math.Max(0, (int)MathF.Floor((claim.Min.X - _binsFrom.X) / Bin)), Math.Max(0, (int)MathF.Floor((claim.Min.Y - _binsFrom.Y) / Bin)),
         Math.Min(_binsAcross - 1, (int)MathF.Floor((claim.Max.X - _binsFrom.X) / Bin)), Math.Min(_binsDown - 1, (int)MathF.Floor((claim.Max.Y - _binsFrom.Y) / Bin)));

    private void Take(Claim claim)
    {
        var (left, top, right, bottom) = Bins(claim);
        for (int y = top; y <= bottom; y++)
            for (int x = left; x <= right; x++) _bins[y * _binsAcross + x].Add(_claims.Count);
        _claims.Add(claim);
    }

    private float FreeFrom(Claim claim)
    {
        var (left, top, right, bottom) = Bins(claim);
        float from = 0f;
        for (int y = top; y <= bottom; y++)
            for (int x = left; x <= right; x++)
                foreach (int other in _bins[y * _binsAcross + x])
                {
                    var held = _claims[other];
                    if (!Overlap(claim.Min, claim.Max, held.Min, held.Max)) continue;
                    float parting = held.Plate == Vector2.Zero ? float.PositiveInfinity : Parting(claim, held);
                    if (held.From < parting) from = MathF.Max(from, parting);
                }
        return from;
    }

    private static float Parting(Claim name, Claim held)
    {
        Vector2 away = held.Node - name.Node;
        return MathF.Min((name.Plate.X + held.Plate.X) * 0.5f / MathF.Abs(away.X), (away.Y > 0f ? name.Plate.Y : held.Plate.Y) / MathF.Abs(away.Y));
    }

    private bool[] _showing = [], _showingNow = [];
    private double[] _changed = [];
    private float _namedZoom;
    private List<int> _showingNames = [], _shownNames = [];
    private const double Hold = 0.2;
    private const float Slack = 2f;

    private readonly List<int> _inView = [], _marked = [];
    private readonly Dictionary<int, int> _frames = [], _framesDrawn = [];
    private readonly Dictionary<(int, int), (int Count, int Taken)> _lanes = [];
    private const float RouteWide = 3f, LaneStep = RouteWide + 2f;
    private readonly List<(Vector2 Tail, Vector2 Head, uint Color, ExportDash Dash, int From, int To, uint Rail, float Wide)> _routeLines = [];

    private void DrawRouteLines(ImDrawListPtr dl, float arrow)
    {
        foreach (var line in _routeLines)
            if (line.Wide >= RouteWide) Link(dl, line.Tail, line.Head, line.Wide + 2f, Ground, 0f);
        foreach (var line in _routeLines) Link(dl, line.Tail, line.Head, line.Wide, line.Color, line.Wide >= RouteWide ? MathF.Max(arrow, 8f) : arrow, line.Dash);
    }

    private static (int, int) Link(int a, int b) => a < b ? (a, b) : (b, a);
    private readonly List<(Vector2 Min, Vector2 Max)> _always = [];
    private readonly HashSet<int> _named = [];
    private readonly record struct Shown(Thumbnail Thumbnail, Vector2 Min, Vector2 Max, uint Tint);
    private readonly List<Shown>[] _sheets = [.. Enumerable.Range(0, 96).Select(_ => new List<Shown>())];
    private readonly List<int> _wanted = [];

    private (Vector2 Min, Vector2 Max)? Extent(int count)
    {
        Vector2 min = new(float.MaxValue), max = new(float.MinValue);
        for (int node = 0; node < count; node++)
        {
            if (!_shown[node]) continue;
            var at = new Vector2(_x[node], _y[node]);
            (min, max) = (Vector2.Min(min, at), Vector2.Max(max, at));
        }
        return min.X > max.X ? null : (min, max);
    }

    private void MoveTo(Vector2 center, float zoom, bool glides)
    {
        zoom = Math.Clamp(zoom, LeastZoom, MostZoom);
        if (glides) _move = (_center, _zoom, center, zoom, ImGui.GetTime());
        else (_center, _zoom, _move) = (center, zoom, null);
    }

    private void ZoomBy(float factor, Vector2? about)
    {
        (_move, _follow) = (null, false);
        float zoom = Math.Clamp(_zoom * factor, LeastZoom, MostZoom);
        if (about is { } offset) _center += offset / _zoom - offset / zoom;
        _zoom = zoom;
    }

    private void Reveal(int node, bool always = false)
    {
        if (node < 0 || node >= _x.Length || !_placed) return;
        var at = new Vector2(_x[node], _y[node]);
        float zoom = MathF.Max(_zoom, 0.45f);
        Vector2 reach = _canvasSize * 0.5f / zoom - new Vector2(MapArrangement.NodeWidth, MapArrangement.NodeHeight) * 1.5f;
        if (!always && zoom == _zoom && MathF.Abs(at.X - _center.X) < reach.X && MathF.Abs(at.Y - _center.Y) < reach.Y) return;
        _follow = false;
        MoveTo(at, zoom, glides: true);
    }

    private void ShowAll(IReadOnlyList<int> nodes)
    {
        if (nodes.Count == 0 || !_placed || _canvasSize.X < 1f) return;
        Vector2 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (int node in nodes)
        {
            var at = new Vector2(_x[node], _y[node]);
            (min, max) = (Vector2.Min(min, at), Vector2.Max(max, at));
        }
        Vector2 extent = max - min + new Vector2(MapArrangement.NodeWidth, MapArrangement.NodeHeight) * 2.5f;
        _follow = false;
        MoveTo((min + max) * 0.5f, MathF.Min(1f, MathF.Min(_canvasSize.X / extent.X, _canvasSize.Y / extent.Y)), glides: true);
    }

    private void DrawCanvas(MapGraph graph, ReadOnlySpan<(Vector2 Min, Vector2 Max)> covers)
    {
        Vector2 size = ImGui.GetContentRegionAvail();
        if (size.X < 32f || size.Y < 32f) return;
        Vector2 origin = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##explorer_canvas", size,
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonMiddle | ImGuiButtonFlags.EnableNav);
        bool hovered = MouseOver(), active = ImGui.IsItemActive(), released = ImGui.IsItemDeactivated();
        bool keys = GridCursor.TakeKeys(escape: _selected != 0);
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(origin, origin + size, Ground);
        (_canvasMin, _canvasSize) = (origin, size);
        uint gray = ImGui.GetColorU32(ImGuiCol.TextDisabled);
        var pad = ImGui.GetStyle().WindowPadding;
        float high = ImGui.GetTextLineHeight();
        static Vector2 Beside(Vector2 origin, Vector2 pad, float y, float high, ReadOnlySpan<(Vector2 Min, Vector2 Max)> covers) =>
            new(PanePlace.Uncovered(origin.X, pad.X, y, y + high, covers), y);
        if (graph.Count == 0)
        {
            dl.AddText(Beside(origin, pad, origin.Y + pad.Y, high, covers), gray, "The game has no maps.");
            return;
        }
        dl.PushClipRect(origin, origin + size, true);
        if (_placed) DrawGraph(graph, dl, origin, size, hovered, active, released, keys);
        else _hover = -1;

        float line = ImGui.GetTextLineHeightWithSpacing(), statusY = origin.Y + size.Y - pad.Y - high;
        if (_thumbnails?.Progress is { Total: > 0 } drawn)
        {
            dl.AddText(Beside(origin, pad, statusY, high, covers), gray, $"Drawing thumbnails: {drawn.Done} of {drawn.Total}");
            statusY -= line;
        }
        if (_progress >= 0f) dl.AddText(Beside(origin, pad, statusY, high, covers), gray, $"Arranging the maps: {(int)(_progress * 100f)}%");
        dl.PopClipRect();
    }

    private void DrawGraph(MapGraph graph, ImDrawListPtr dl, Vector2 origin, Vector2 size, bool hovered, bool active, bool released, bool keys)
    {
        var settings = work.Settings;
        var io = ImGui.GetIO();
        int count = graph.Count;
        double time = ImGui.GetTime();
        var shownRoutes = ShownRoutes(graph);
        bool only = RoutesAlone, links = ConnectionsAlone, alone = only || links;
        if (links) shownRoutes = NoRoutes;
        Style(graph, only, links);
        MakeChanges(graph);
        MakeBookmarked(graph);

        string arranged = settings.ExplorerArrangement;
        bool byDistance = arranged == "distance", rings = byDistance && !alone;
        if (byDistance && !ReferenceEquals(_ringsOf, graph)) ((_ringX, _ringY, _rings), _ringsOf) = (MapArrangement.ByDistance(graph), graph);
        var (baseX, baseY) = arranged switch
        {
            "distance" => (_ringX, _ringY),
            "levels" or "branches" or "tree" or "folders" => Blocks(graph, arranged),
            _ => (_linkX, _linkY),
        };
        bool relaid = only ? LayRoutes(baseX, baseY) : links && LayConnections(graph, baseX, baseY);
        if (alone != _wasAlone || relaid)
        {
            if (_x.Length == count) _glide = ((float[])_x.Clone(), (float[])_y.Clone(), time);
            if (alone && !_wasAlone) _viewBefore = (_center, _zoom);
            if (alone) (_fit, _fitGlides) = (true, true);
            else if (_viewBefore is { } before)
            {
                _follow = false;
                MoveTo(before.Center, before.Zoom, glides: true);
                _viewBefore = null;
            }
            _wasAlone = alone;
        }
        float[] toX = only ? _wayX : links ? _nearX : baseX, toY = only ? _wayY : links ? _nearY : baseY;
        (_x, _y) = (toX, toY);
        float gliding = 1f;
        if (_glide is { } glide)
        {
            gliding = (float)((time - glide.At) / GlideSeconds);
            if (gliding >= 1f || glide.X.Length != count) (_glide, gliding) = (null, 1f);
            else
            {
                if (_glideX.Length != count) (_glideX, _glideY) = (new float[count], new float[count]);
                float eased = 1f - MathF.Pow(1f - gliding, 3f);
                for (int node = 0; node < count; node++)
                {
                    _glideX[node] = glide.X[node] + (toX[node] - glide.X[node]) * eased;
                    _glideY[node] = glide.Y[node] + (toY[node] - glide.Y[node]) * eased;
                }
                (_x, _y) = (_glideX, _glideY);
            }
        }

        if (_progress < 0f && !_fit) _follow = false;
        if ((_fit || _follow) && Extent(count) is var (least, most))
        {
            if (_glide != null)
            {
                (_x, _y) = (toX, toY);
                (least, most) = Extent(count)!.Value;
                (_x, _y) = (_glideX, _glideY);
            }
            if (rings && OuterRing() is { } outer)
            {
                float around = outer.Outer + RingEdge + 40f;
                (least, most) = (Vector2.Min(least, new Vector2(-around)), Vector2.Max(most, new Vector2(around)));
            }
            if (alone)
            {
                float names = ImGui.GetTextLineHeight() * 2f + 14f;
                Vector2 span = most - least + new Vector2(RouteColumn, MapArrangement.NodeHeight * 1.4f);
                float fit = MathF.Min(RoutesZoom, MathF.Min((size.X - 16f) / span.X, MathF.Max(1f, size.Y - names) / span.Y));
                MoveTo((least + most) * 0.5f + new Vector2(0f, names * 0.5f / fit), fit, _fitGlides || _glide != null);
            }
            else
            {
                Vector2 extent = most - least + new Vector2(MapArrangement.NodeWidth, MapArrangement.NodeHeight) * 1.6f;
                MoveTo((least + most) * 0.5f, MathF.Min(1f, MathF.Min(size.X / extent.X, size.Y / extent.Y)), _fitGlides || (_glide != null && !_follow));
            }
            (_fit, _fitGlides) = (false, false);
        }
        if (_move is { } move)
        {
            float along = (float)((time - move.At) / MoveSeconds);
            if (along >= 1f) (_center, _zoom, _move) = (move.ToCenter, move.ToZoom, null);
            else
            {
                float eased = 1f - MathF.Pow(1f - along, 3f);
                _center = Vector2.Lerp(move.Center, move.ToCenter, eased);
                _zoom = move.Zoom * MathF.Pow(move.ToZoom / move.Zoom, eased);
            }
        }
        if (hovered && io.MouseWheel != 0f) ZoomBy(MathF.Pow(1.2f, io.MouseWheel), io.MousePos - (origin + size * 0.5f));
        bool dragging = active && (ImGui.IsMouseDragging(ImGuiMouseButton.Left, 4f) || ImGui.IsMouseDragging(ImGuiMouseButton.Right, 4f) ||
                                   ImGui.IsMouseDragging(ImGuiMouseButton.Middle, 0f));
        if (dragging)
        {
            (_move, _follow, _dragged) = (null, false, true);
            _center -= io.MouseDelta / _zoom;
        }

        float zoom = _zoom;
        Vector2 middle = origin + size * 0.5f;
        middle = new Vector2(MathF.Round(middle.X), MathF.Round(middle.Y));
        Vector2 center = _center, half = size * 0.5f / zoom;
        float nodeWide = MapArrangement.NodeWidth * zoom, nodeTall = MapArrangement.NodeHeight * zoom;
        bool pictures = _thumbnails != null, far = nodeWide < FarNode;
        float dot = Math.Clamp(nodeWide * 0.22f, 2f, 9f);
        Vector2 box = pictures ? new Vector2(MathF.Max(nodeWide, 3f), MathF.Max(nodeTall, 3f)) * 0.5f : new Vector2(dot);
        float left = center.X - half.X, right = center.X + half.X, top = center.Y - half.Y, bottom = center.Y + half.Y;
        float reachX = MapArrangement.NodeWidth, reachY = MapArrangement.NodeHeight;
        Vector2 At(int node) => new(middle.X + (_x[node] - center.X) * zoom, middle.Y + (_y[node] - center.Y) * zoom);

        _inView.Clear();
        int over = -1;
        float nearest = 7f * 7f;
        Vector2 mouse = io.MousePos;
        for (int node = 0; node < count; node++)
        {
            if (!_shown[node]) continue;
            float x = _x[node], y = _y[node];
            if (x < left - reachX || x > right + reachX || y < top - reachY || y > bottom + reachY) continue;
            _inView.Add(node);
            if (!hovered) continue;
            Vector2 away = At(node) - mouse;
            if (MathF.Abs(away.X) <= box.X && MathF.Abs(away.Y) <= box.Y) (over, nearest) = (node, 0f);
            else if (away.LengthSquared() < nearest) (over, nearest) = (node, away.LengthSquared());
        }
        _hover = dragging ? -1 : over;
        if (keys) GraphKeys(graph);
        int selected = graph.NodeOf(_selected);
        _marked.Clear();
        void Unfade(int node)
        {
            if (node < 0 || !_faint[node]) return;
            _faint[node] = false;
            _marked.Add(node);
        }
        Unfade(selected);
        Unfade(_hover);

        foreach (var sheet in _sheets) sheet.Clear();
        _wanted.Clear();
        bool thumbnails = pictures && nodeWide >= ThumbnailNode, large = nodeWide >= LargeNode;
        var frame = new Vector2(nodeWide >= 48f ? 2f : 1f);
        Vector2 edge = thumbnails ? frame : Vector2.Zero;
        if (_drawn.Length != count)
            (_drawn, _drawnMin, _drawnMax, _picture, _hasPicture) = (new bool[count], new Vector2[count], new Vector2[count], new Thumbnail[count], new bool[count]);
        else Array.Clear(_drawn);
        if (pictures)
            foreach (int node in _inView)
            {
                Vector2 at = At(node), extent = box;
                Thumbnail picture = default;
                bool shows = thumbnails && !IsHidden(node);
                bool has = shows && ((large && _thumbnails!.Large(graph.Ids[node], out picture)) || _thumbnails!.Small(graph.Ids[node], out picture));
                if (shows && !has && _wanted.Count < 48) _wanted.Add(graph.Ids[node]);
                if (has) extent = new Vector2(picture.Width, picture.Height) * (MathF.Min(box.X * 2f / picture.Width, box.Y * 2f / picture.Height) * 0.5f);
                (_drawn[node], _picture[node], _hasPicture[node]) = (true, picture, has);
                (_drawnMin[node], _drawnMax[node]) = (Snap(at - extent) - edge, Snap(at + extent) + edge);
            }

        _frames.Clear();
        foreach (var shown in shownRoutes)
        {
            var route = shown.Nodes;
            for (int i = 0; i < route.Length; i++)
            {
                int frames = _frames.GetValueOrDefault(route[i]);
                if (frames > 0 && (only || i == 0 || i == route.Length - 1)) continue;
                _frames[route[i]] = frames + 1;
            }
        }
        int start = _routeFrom != 0 ? graph.NodeOf(_routeFrom) : -1;
        float Framed(int node) => MathF.Max(3f * _frames.GetValueOrDefault(node), node == selected || node == start ? 3f : 0f);
        float Reach(int node) => Framed(node) + (node == _hover && node != selected ? 2f : 0f);

        Vector2 Leave(int node, Vector2 inside, Vector2 toward)
        {
            Vector2 along = toward - inside;
            float length = along.Length(), reach;
            if (length < 1e-3f) return inside;
            along /= length;
            if (!pictures)
            {
                float framed = Framed(node), radius = dot + (node == _hover && node != selected ? framed + 2.5f : framed) - 0.75f;
                Vector2 off = inside - At(node);
                float b = Vector2.Dot(off, along), room = b * b - (off.LengthSquared() - radius * radius);
                reach = room > 0f ? MathF.Sqrt(room) - b : 0f;
            }
            else
            {
                var grow = new Vector2(Reach(node));
                Vector2 min, max;
                if (_drawn[node]) (min, max) = (_drawnMin[node] - grow, _drawnMax[node] + grow);
                else (min, max) = (Snap(At(node) - box) - edge - grow, Snap(At(node) + box) + edge + grow);
                float x = along.X > 0f ? (max.X - inside.X) / along.X : along.X < 0f ? (min.X - inside.X) / along.X : float.MaxValue;
                float y = along.Y > 0f ? (max.Y - inside.Y) / along.Y : along.Y < 0f ? (min.Y - inside.Y) / along.Y : float.MaxValue;
                reach = MathF.Min(x, y);
            }
            return inside + along * Math.Clamp(reach, 0f, length);
        }

        if (rings && gliding >= 1f) DrawRings(dl, middle, center, zoom, numbers: false);

        string kind = settings.ExplorerLinks;
        float strength = Math.Clamp(0.3f + (nodeWide - 5f) / 60f * 0.12f, 0.3f, 0.42f);
        bool arrows = nodeWide >= 14f;
        float arrow = Math.Clamp(nodeWide * 0.13f, 5f, 10f);
        var pairs = graph.Pairs;
        var open = OpenWays(graph);
        var ticked = TickedWays(graph);
        for (int p = 0; p < pairs.Length && !alone; p++)
        {
            var pair = pairs[p];
            int a = pair.A, b = pair.B;
            if (!_shown[a] || !_shown[b]) continue;
            if (kind != "all" && pair.TwoWay != (kind == "two-way")) continue;
            float ax = _x[a], ay = _y[a], bx = _x[b], by = _y[b];
            if ((ax < left && bx < left) || (ax > right && bx > right) || (ay < top && by < top) || (ay > bottom && by > bottom)) continue;
            if (a == _hover || b == _hover || a == selected || b == selected) continue;
            if (far && (graph.Degree(a) > ManyLinks || graph.Degree(b) > ManyLinks)) continue;
            Vector2 from = At(a), to = At(b);
            if ((to - from).LengthSquared() < 9f) continue;
            var (dash, dim, forth, back) = Look(graph, p, open, ticked);
            if (!forth && !back) continue;
            uint color = Faded(dim ? ClosedRed : Line, strength * _linkStrength[p] * (_faint[a] || _faint[b] ? 0.3f : 1f) * (dim ? ClosedAlpha : 1f));
            Vector2 tail = Leave(a, from, to), head = Leave(b, to, from);
            if (Vector2.Dot(head - tail, to - from) <= 0f) continue;
            Link(dl, forth ? tail : head, forth ? head : tail, 1f, color, arrows && forth != back ? arrow : 0f, dash);
        }
        if (!alone && selected >= 0 && _shown[selected]) DrawLinksOf(graph, dl, selected, Faded(Lit, 0.55f), kind, arrow, open, ticked, At, Leave);
        if (!alone && _hover >= 0 && _hover != selected) DrawLinksOf(graph, dl, _hover, Faded(Lit, 0.9f), kind, arrow, open, ticked, At, Leave);
        if (!alone) DrawChanges(dl, arrow, At, Leave, left, right, top, bottom);
        _lanes.Clear();
        _routeLines.Clear();
        foreach (var shown in shownRoutes)
            for (int step = 0; step + 1 < shown.Nodes.Length; step++)
            {
                var link = Link(shown.Nodes[step], shown.Nodes[step + 1]);
                _lanes[link] = (_lanes.GetValueOrDefault(link).Count + 1, 0);
            }
        foreach (var shown in shownRoutes)
        {
            var route = shown.Nodes;
            uint color = RouteColour(shown.Number);
            for (int step = 0; step + 1 < route.Length; step++)
            {
                int a = route[step], b = route[step + 1];
                var link = Link(a, b);
                var (sharing, taken) = _lanes[link];
                _lanes[link] = (sharing, taken + 1);
                Vector2 from = At(a), to = At(b), side = Vector2.Zero;
                Vector2 along = a < b ? to - from : from - to;
                if (sharing > 1 && along.LengthSquared() > 1f) side = Vector2.Normalize(new Vector2(-along.Y, along.X)) * ((taken - (sharing - 1) * 0.5f) * LaneStep);
                Vector2 tail = Leave(a, from + side, to + side), head = Leave(b, to + side, from + side);
                if (Vector2.Dot(head - tail, to - from) <= 0f) continue;
                var (dash, dim) = StepLook(graph, a, b, open);
                _routeLines.Add((tail, head, dim ? Closed(color) : color, dash, a, b, dim ? ClosedRed : color, RouteWide));
            }
        }
        if (_previewRoute is { Ticked: false } preview && !alone)
        {
            uint color = Faded(RouteColour(preview.Number), 0.85f), rail = RouteColour(preview.Number);
            for (int step = 0; step + 1 < preview.Nodes.Length; step++)
            {
                int a = preview.Nodes[step], b = preview.Nodes[step + 1];
                Vector2 from = At(a), to = At(b), tail = Leave(a, from, to), head = Leave(b, to, from);
                if (Vector2.Dot(head - tail, to - from) <= 0f) continue;
                var (dash, dim) = StepLook(graph, a, b, open);
                _routeLines.Add((tail, head, dim ? Closed(color) : color, dash, a, b, dim ? ClosedRed : rail, RouteWide));
            }
        }

        if (links) DrawConnections(selected, At, Leave);
        DrawRouteLines(dl, arrow);

        foreach (int node in _inView)
        {
            uint tint = _faint[node] ? Faded(_tint[node], 0.3f) : _tint[node];
            if (!pictures)
            {
                dl.AddCircleFilled(At(node), dot, tint);
                continue;
            }
            Vector2 min = _drawnMin[node] + edge, max = _drawnMax[node] - edge;
            dl.AddRectFilled(_drawnMin[node], _drawnMax[node], tint);
            if (!_hasPicture[node])
            {
                if (thumbnails) dl.AddRectFilled(min, max, Empty);
                continue;
            }
            var picture = _picture[node];
            if (picture.Sheet < _sheets.Length) _sheets[picture.Sheet].Add(new Shown(picture, min, max, _faint[node] ? Hex(0xFFFFFF, 0.3f) : Lit));
        }
        if (!thumbnails && pictures)
        {
            foreach (int node in _inView)
            {
                if (_wanted.Count >= 48) break;
                if (!IsHidden(node) && !_thumbnails!.Small(graph.Ids[node], out _)) _wanted.Add(graph.Ids[node]);
            }
        }
        if (_wanted.Count > 0) _thumbnails!.First(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_wanted));
        foreach (var sheet in _sheets)
            foreach (var shown in sheet)
            {
                if (shown.Tint != Lit) dl.AddRectFilled(shown.Min, shown.Max, Ground);
                dl.AddImage(shown.Thumbnail.Texture.Ref, shown.Min, shown.Max, shown.Thumbnail.Uv0, shown.Thumbnail.Uv1, shown.Tint);
            }

        if (_anyBookmark && settings.ExplorerShowMarks)
            foreach (int node in _inView)
            {
                if (!_bookmarked[node]) continue;
                float lift = Framed(node) + (node == _hover && node != selected ? 3f : 0f);
                if (pictures && _drawn[node]) DrawBookmark(dl, _drawnMax[node].X, _drawnMin[node].Y - lift, nodeWide);
                else if (!pictures) DrawBookmark(dl, At(node).X + dot, At(node).Y - dot - lift - 3f, nodeWide);
            }

        void Mark(int node, uint color, float width, float outset = 0f)
        {
            if (node < 0 || !_shown[node]) return;
            float w = MathF.Round(width);
            if (!pictures)
            {
                Vector2 at = At(node);
                float radius = dot + 2.5f + outset;
                if (outset == 0f)
                {
                    dl.AddCircleFilled(at, radius, Ground);
                    dl.AddCircleFilled(at, dot, _faint[node] ? Faded(_tint[node], 0.3f) : _tint[node]);
                }
                else
                {
                    float from = dot + outset + 0.25f, to = dot + outset + 1.5f;
                    dl.AddCircle(at, (from + to) * 0.5f + 0.5f, Ground, 0, to - from);
                }
                dl.AddCircle(at, radius, color, 0, width);
                return;
            }
            if (!_drawn[node]) return;
            var grow = new Vector2(1f + outset + w);
            dl.AddOutline(_drawnMin[node] - grow, _drawnMax[node] + grow, Ground, w + 1f);
            dl.AddOutline(_drawnMin[node] - grow, _drawnMax[node] + grow, color, w);
        }
        _framesDrawn.Clear();
        foreach (var shown in shownRoutes)
        {
            var route = shown.Nodes;
            for (int i = 0; i < route.Length; i++)
            {
                int node = route[i], frames = _framesDrawn.GetValueOrDefault(node);
                if (frames > 0 && (only || i == 0 || i == route.Length - 1)) continue;
                _framesDrawn[node] = frames + 1;
                Mark(node, RouteColour(shown.Number), 2f, frames * 3f);
            }
        }
        if (start >= 0 && !_frames.ContainsKey(start)) Mark(start, RouteColours[0], 2f);
        Mark(selected, Lit, 2f);
        if (_hover != selected) Mark(_hover, Faded(Lit, 0.7f), 1f, Framed(_hover));
        if (rings && gliding >= 1f) DrawRings(dl, middle, center, zoom, numbers: true);

        DrawNames(graph, dl, origin, size, box, selected, alone, far, zoom, edge.X, node => MathF.Max(3f, Framed(node) + 2f), At, center * zoom - (middle - origin));

        bool tipFar = pictures && nodeWide < 100f;
        if (_hover >= 0 && hovered && !dragging && (tipFar || NoteShown(graph, _hover).Length > 0))
        {
            if (_hover != _tipNode) (_tipNode, _tipSince) = (_hover, time);
            else if (time - _tipSince > 0.3) MapTip(graph, _hover, tipFar);
        }
        else _tipNode = -1;
        if (hovered && !dragging && _hover < 0 && StepsUnder(io.MousePos) is { } under)
        {
            if (under != _stepsTip) (_stepsTip, _stepsSince) = (under, time);
            else if (time - _stepsSince > 0.3) StepsTip(graph);
        }
        else _stepsTip = (-1, -1);

        if (released)
        {
            if (!_dragged && hovered && ImGui.IsMouseReleased(ImGuiMouseButton.Left))
            {
                int map = over >= 0 ? graph.Ids[over] : 0;
                if (!io.KeyCtrl) _selected = map;
                else if (map != 0 && map != _selected)
                {
                    if (_selected != 0) _routeFrom = graph.NodeOf(_selected) == graph.Center ? 0 : _selected;
                    _selected = map;
                }
            }
            if (!_dragged && hovered && over >= 0 && ImGui.IsMouseReleased(ImGuiMouseButton.Right))
            {
                _menuNode = over;
                ImGui.OpenPopup("##explorer_map_menu");
            }
            if (!_dragged && hovered && over < 0 && ImGui.IsMouseReleased(ImGuiMouseButton.Right) && LinesAt(io.MousePos)) ImGui.OpenPopup("##explorer_link_menu");
            _dragged = false;
        }
        if (hovered && over >= 0 && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) OpenMap(graph.Ids[over]);
        DrawMapMenu(graph);
        DrawLinkMenu(graph);
        foreach (int node in _marked) _faint[node] = true;
    }

    private const float LineReach = 6f * 6f;
    private int _menuNode = -1, _tipNode = -1;
    private double _tipSince;
    private readonly List<int> _stepsUnder = [];
    private readonly HashSet<(int, int)> _linksUnder = [];
    private (int, int) _stepsTip = (-1, -1);
    private double _stepsSince;

    private (int, int)? StepsUnder(Vector2 mouse)
    {
        _stepsUnder.Clear();
        _linksUnder.Clear();
        float nearest = LineReach;
        (int, int)? key = null;
        foreach (var line in _routeLines)
        {
            float away = Away(mouse, line.Tail, line.Head);
            if (away > LineReach) continue;
            _linksUnder.Add(Link(line.From, line.To));
            if (away <= nearest) (nearest, key) = (away, Link(line.From, line.To));
        }
        if (key == null) return null;
        for (int i = 0; i < _routeLines.Count; i++)
            if (_linksUnder.Contains(Link(_routeLines[i].From, _routeLines[i].To))) _stepsUnder.Add(i);
        return key;
    }

    private static float Away(Vector2 point, Vector2 tail, Vector2 head)
    {
        Vector2 along = head - tail;
        float length = along.LengthSquared();
        float t = length > 0f ? Math.Clamp(Vector2.Dot(point - tail, along) / length, 0f, 1f) : 0f;
        return Vector2.DistanceSquared(point, tail + along * t);
    }

    private void StepsTip(MapGraph graph)
    {
        if (work.Game is not { } game || _stepsUnder.Count == 0) return;
        float font = ImGui.GetFontSize(), rail = MathF.Max(3f, MathF.Round(font * 0.22f)), indent = rail + MathF.Round(font * 0.6f);
        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(font * 32f);
        var told = new HashSet<(int, int)>();
        foreach (int i in _stepsUnder)
        {
            var (from, to) = (_routeLines[i].From, _routeLines[i].To);
            if (!told.Add((from, to))) continue;
            if (told.Count > 1) ImGui.Separator();
            var colours = new List<uint>();
            foreach (int j in _stepsUnder)
                if (_routeLines[j].From == from && _routeLines[j].To == to && !colours.Contains(_routeLines[j].Rail)) colours.Add(_routeLines[j].Rail);
            Vector2 top = ImGui.GetCursorScreenPos();
            ImGui.Indent(indent);
            ImGui.TextUnformatted($"{Name(graph, from)} to {Name(graph, to)}");
            foreach (string line in WayLines(game, graph, graph.Way(from, to))) ColoredText(Gray, line);
            ImGui.Unindent(indent);
            Rail(top.X, top.Y, ImGui.GetItemRectMax().Y, rail, colours);
        }
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }

    private static void Rail(float x, float top, float bottom, float wide, List<uint> colours)
    {
        var dl = ImGui.GetWindowDrawList();
        (x, top, bottom) = (MathF.Round(x), MathF.Round(top), MathF.Round(bottom));
        float each = (bottom - top) / Math.Max(1, colours.Count);
        for (int n = 0; n < colours.Count; n++)
            dl.AddRectFilled(new Vector2(x, MathF.Round(top + n * each)), new Vector2(x + wide, MathF.Round(top + (n + 1) * each)), colours[n]);
    }
    private (Vector2 At, Vector2 Pivot)? _menuAt;

    private void GraphKeys(MapGraph graph)
    {
        var io = ImGui.GetIO();
        int selected = graph.NodeOf(_selected);
        var step = GridCursor.Arrows();
        if (step != (0, 0) && !io.KeyCtrl && !io.KeyAlt)
        {
            ImGui.SetNavCursorVisible(true);
            if (Nearest(graph, selected, step) is >= 0 and int next)
            {
                _selected = graph.Ids[next];
                KeepInSight(next);
            }
        }
        else if (selected >= 0 && EnterKey()) OpenMap(_selected);
        else if (selected >= 0 && MenuKey())
        {
            Vector2 middle = _canvasMin + _canvasSize * 0.5f;
            Vector2 at = new Vector2(MathF.Round(middle.X), MathF.Round(middle.Y)) + (new Vector2(_x[selected], _y[selected]) - _center) * _zoom;
            (_menuNode, _menuAt) = (selected, GridCursor.Beside(at, at));
            ImGui.OpenPopup("##explorer_map_menu");
        }
        else if (_selected != 0 && ImGui.IsKeyPressed(ImGuiKey.Escape, false)) _selected = 0;
    }

    private int Nearest(MapGraph graph, int from, (int X, int Y) step)
    {
        Vector2 at = from >= 0 ? new Vector2(_x[from], _y[from]) : _center;
        Vector2 way = Vector2.Normalize(new Vector2(step.X, step.Y)), side = new(-way.Y, way.X);
        int best = -1, count = Math.Min(graph.Count, Math.Min(_x.Length, _shown.Length));
        float least = float.MaxValue;
        for (int node = 0; node < count; node++)
        {
            if (node == from || !_shown[node]) continue;
            Vector2 away = new Vector2(_x[node], _y[node]) - at;
            float along = Vector2.Dot(away, way);
            if (from >= 0 && along <= 0f) continue;
            float score = from >= 0 ? along + MathF.Abs(Vector2.Dot(away, side)) * 2f : away.LengthSquared();
            if (score < least) (best, least) = (node, score);
        }
        return best;
    }

    private void KeepInSight(int node)
    {
        var at = new Vector2(_x[node], _y[node]);
        Vector2 reach = Vector2.Max(Vector2.Zero, _canvasSize * 0.5f / _zoom - new Vector2(MapArrangement.NodeWidth, MapArrangement.NodeHeight));
        Vector2 to = Vector2.Clamp(_center, at - reach, at + reach);
        if (to == _center) return;
        _follow = false;
        MoveTo(to, _zoom, glides: true);
    }

    private void DrawMapMenu(MapGraph graph)
    {
        if (!ImGui.IsPopupOpen("##explorer_map_menu")) _menuAt = null;
        else if (_menuAt is { } beside) ImGui.SetNextWindowPos(beside.At, ImGuiCond.Appearing, beside.Pivot);
        if (!ImGui.BeginPopup("##explorer_map_menu")) return;
        int node = _menuNode;
        if (node >= 0 && node < graph.Count)
        {
            ImGui.TextDisabled(Fit(Name(graph, node), Em(20f)));
            ImGui.Separator();
            int from = RouteStart(graph);
            if (ImGui.MenuItem("Route from here", "", false, node != from)) _routeFrom = node == graph.Center ? 0 : graph.Ids[node];
            if (ImGui.MenuItem("Route to here", "", false, node != from)) (_selected, _onlyRoutes, _onlyConnections) = (graph.Ids[node], true, false);
            MapConditions(graph, from, node);
            int map = graph.Ids[node];
            bool center = node == graph.Center;
            if (ImGui.MenuItem("Start/Center", "S", center, !center || node != graph.Start)) SetCenter(map, !center);
            if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip(CenterHelp);
            if (ImGui.MenuItem("Debug room", "D", _marks.IsDebugRoom(map))) SetDebugRoom(map, !_marks.IsDebugRoom(map));
            if (HelpHovered()) WrappedTooltip(DebugRoomHelp);
            if (ImGui.MenuItem("Bookmark", "B", _marks.IsBookmarked(map))) SetBookmark(map, !_marks.IsBookmarked(map));
            if (HelpHovered()) WrappedTooltip(BookmarkHelp);
            ImGui.Separator();
            if (ImGui.MenuItem("Open in the Editor")) OpenMap(graph.Ids[node]);
        }
        ImGui.EndPopup();
    }

    private void MapTip(MapGraph graph, int node, bool far)
    {
        int map = graph.Ids[node];
        string note = NoteShown(graph, node);
        Thumbnail picture = default;
        bool has = far && !IsHidden(node) && _thumbnails is { } thumbnails && (thumbnails.Large(map, out picture) || thumbnails.Small(map, out picture));
        if (!has && note.Length == 0) return;
        ImGui.BeginTooltip();
        if (has)
        {
            Vector2 size = new Vector2(picture.Width, picture.Height) * MathF.Min(160f / picture.Width, 120f / picture.Height), at = ImGui.GetCursorScreenPos();
            ImGui.Dummy(size);
            ImGui.GetWindowDrawList().AddImage(picture.Texture.Ref, at, at + size, picture.Uv0, picture.Uv1);
            ImGui.TextUnformatted(Name(graph, node));
            ColoredText(Gray, node == graph.Center ? "The Start/Center" : graph.Distances[node] < 0 ? "Not reached from the Start/Center" : $"{Words.Counted(graph.Distances[node], "teleport")} from the Start/Center");
        }
        if (note.Length > 0)
        {
            ImGui.PushTextWrapPos(Em(24f));
            ImGui.TextUnformatted(note);
            ImGui.PopTextWrapPos();
        }
        ImGui.EndTooltip();
    }

    private void OpenMap(int map)
    {
        work.OpenMap(new MapTarget(map, -1, -1));
    }

    private void DrawLinksOf(MapGraph graph, ImDrawListPtr dl, int node, uint color, string kind, float arrow, bool[]? open, bool[]? ticked,
                             Func<int, Vector2> at, Func<int, Vector2, Vector2, Vector2> leave)
    {
        Vector2 here = at(node);
        foreach (int p in graph.PairsOf(node))
        {
            var pair = graph.Pairs[p];
            int other = pair.Other(node);
            if (!_shown[other] || (kind != "all" && pair.TwoWay != (kind == "two-way"))) continue;
            Vector2 there = at(other), near = leave(node, here, there), far = leave(other, there, here);
            if (Vector2.Dot(far - near, there - here) <= 0f) continue;
            var (dash, dim, forth, back) = Look(graph, p, open, ticked);
            if (!forth && !back) continue;
            bool leaves = node == pair.A ? forth : back;
            Link(dl, leaves ? near : far, leaves ? far : near, 1.5f, dim ? Closed(color) : color, forth == back ? 0f : MathF.Max(arrow, 7f), dash);
        }
    }

    private const float ClosedAlpha = 0.8f;
    private static readonly uint ClosedRed = Hex(0xE5484D);

    private static uint Closed(uint color) => Faded(ClosedRed, (color >> 24) / 255f * ClosedAlpha);

    private static (ExportDash Dash, bool Dim, bool Forth, bool Back) Look(MapGraph graph, int p, bool[]? open, bool[]? ticked)
    {
        var pair = graph.Pairs[p];
        if (ticked != null && !(ticked[2 * p] && ticked[2 * p + 1]))
        {
            bool first = ticked[2 * p];
            var (one, faded) = WayLook(graph, p, first, open);
            return (one, faded, first, ticked[2 * p + 1]);
        }
        if (open != null && (open[2 * p] || open[2 * p + 1])) return (OpenDash(GraphCompare.KindOf(pair)), false, open[2 * p], open[2 * p + 1]);
        var dash = ExportWay.DashOf(GraphCompare.KindOf(pair), open != null);
        return (dash, open != null && dash == ExportDash.Dashed, pair.Forth.Any, pair.Back.Any);
    }

    private static (ExportDash Dash, bool Dim) StepLook(MapGraph graph, int from, int to, bool[]? open)
    {
        foreach (int p in graph.PairsOf(from))
        {
            var pair = graph.Pairs[p];
            if (pair.Other(from) != to) continue;
            return WayLook(graph, p, from == pair.A, open);
        }
        return (ExportDash.Solid, false);
    }

    private static (ExportDash Dash, bool Dim) WayLook(MapGraph graph, int p, bool forth, bool[]? open)
    {
        var way = forth ? graph.Pairs[p].Forth : graph.Pairs[p].Back;
        if (open != null && open[2 * p + (forth ? 0 : 1)]) return (OpenDash(way.Kind), false);
        var dash = ExportWay.DashOf(way.Kind, open != null);
        return (dash, open != null && dash == ExportDash.Dashed);
    }

    private static ExportDash OpenDash(WayKind kind) => kind == WayKind.Chance ? ExportDash.Dotted : ExportDash.Solid;

    private static void Link(ImDrawListPtr dl, Vector2 from, Vector2 to, float thickness, uint color, float arrow, ExportDash dash = ExportDash.Solid)
    {
        Vector2 along = to - from;
        float distance = along.Length();
        if (distance < 1f) return;
        int head = arrow > 0f && distance >= arrow * 1.5f ? (int)MathF.Round(arrow) : 0;
        bool across = MathF.Abs(along.Y) <= 1f, down = !across && MathF.Abs(along.X) <= 1f;
        var (on, period) = dash == ExportDash.Dotted ? (2f, 5f) : (6f, 10f);
        var (clipMin, clipMax) = dash == ExportDash.Solid ? (Vector2.Zero, Vector2.Zero) : (ImGui.GetClipRectMin(dl), ImGui.GetClipRectMax(dl));
        if (!across && !down)
        {
            along /= distance;
            (from, to) = (from - along, to + along);
            var half = new Vector2(0.5f);
            Vector2 back = to - along * arrow, end = head == 0 ? to : back + along;
            if (dash == ExportDash.Solid) dl.AddLine(from - half, end - half, color, thickness);
            else if (dash == ExportDash.Wavy) Wave(dl, from - half, end - half, color, thickness, clipMin, clipMax);
            else
            {
                float length = Vector2.Distance(from, end);
                var (t0, t1) = Inside(from, along, length, clipMin, clipMax, thickness);
                for (float t = MathF.Floor(t0 / period) * period; t < t1; t += period)
                    dl.AddLine(from + along * MathF.Max(t, 0f) - half, from + along * MathF.Min(t + on, length) - half, color, thickness);
            }
            if (head != 0)
            {
                Vector2 side = new Vector2(-along.Y, along.X) * (arrow * 0.45f);
                dl.AddTriangleFilled(to, back + side, back - side, color);
            }
            return;
        }
        int thick = 2 * (int)MathF.Floor(thickness * 0.5f) + 1;
        float sideways = across ? (from.Y + to.Y) * 0.5f : (from.X + to.X) * 0.5f;
        float first = Whole(sideways - thick * 0.5f), middle = first + (thick - 1) / 2;
        float tail = Whole(across ? from.X : from.Y), tip = Whole(across ? to.X : to.Y);
        int way = (across ? along.X : along.Y) > 0f ? 1 : -1;
        float stop = tip - way * head;
        void Fill(float a0, float a1, float s0, float s1)
        {
            if (across) dl.AddRectFilled(new Vector2(a0, s0), new Vector2(a1, s1), color);
            else dl.AddRectFilled(new Vector2(s0, a0), new Vector2(s1, a1), color);
        }
        if (dash == ExportDash.Solid) Fill(MathF.Min(tail, stop), MathF.Max(tail, stop), first, first + thick);
        else if (dash == ExportDash.Wavy)
            Wave(dl, across ? new Vector2(tail, middle) : new Vector2(middle, tail), across ? new Vector2(stop, middle) : new Vector2(middle, stop),
                 color, thickness, clipMin, clipMax);
        else
        {
            float reach = MathF.Abs(stop - tail), low = across ? clipMin.X : clipMin.Y, high = across ? clipMax.X : clipMax.Y;
            float near = way > 0 ? low - tail : tail - high, far = way > 0 ? high - tail : tail - low;
            for (float d = MathF.Max(0f, MathF.Floor(near / period) * period); d < MathF.Min(reach, far); d += period)
            {
                float end = MathF.Min(d + on, reach);
                Fill(way > 0 ? tail + d : tail - end, way > 0 ? tail + end : tail - d, first, first + thick);
            }
        }
        for (int step = 0; step < head; step++)
        {
            float at = way > 0 ? tip - 1 - step : tip + step, wide = step / 2;
            Fill(at, at + 1, middle - wide, middle + wide + 1);
        }
    }

    private static (float From, float To) Inside(Vector2 tail, Vector2 along, float length, Vector2 clipMin, Vector2 clipMax, float margin)
    {
        float t0 = 0f, t1 = length;
        for (int axis = 0; axis < 2 && t0 < t1; axis++)
        {
            float start = axis == 0 ? tail.X : tail.Y, step = axis == 0 ? along.X : along.Y;
            float low = (axis == 0 ? clipMin.X : clipMin.Y) - margin, high = (axis == 0 ? clipMax.X : clipMax.Y) + margin;
            if (MathF.Abs(step) < 1e-6f)
            {
                if (start < low || start > high) t1 = t0;
                continue;
            }
            float a = (low - start) / step, b = (high - start) / step;
            (t0, t1) = (MathF.Max(t0, MathF.Min(a, b)), MathF.Min(t1, MathF.Max(a, b)));
        }
        return (t0, t1);
    }

    private static void Wave(ImDrawListPtr dl, Vector2 from, Vector2 to, uint color, float thickness, Vector2 clipMin, Vector2 clipMax)
    {
        Vector2 along = to - from;
        float length = along.Length();
        if (length < 1f) return;
        along /= length;
        var side = new Vector2(-along.Y, along.X);
        float height = 1.5f + thickness * 0.5f, wave = 8f + thickness * 2f, step = wave / 8f;
        var (t0, t1) = Inside(from, along, length, clipMin, clipMax, height + thickness);
        if (t0 >= t1) return;
        dl.PathClear();
        for (float t = MathF.Max(0f, MathF.Floor(t0 / step) * step); ; t += step)
        {
            float at = MathF.Min(t, t1);
            dl.PathLineTo(from + along * at + side * (height * MathF.Sin(at / wave * MathF.Tau)));
            if (at >= t1) break;
        }
        dl.PathStroke(color, ImDrawFlags.None, thickness);
    }

    private const float RingEdge = 85f;

    private MapArrangement.Ring? OuterRing()
    {
        int most = work.Settings.ExplorerDepthLimit ? work.Settings.ExplorerDepth : int.MaxValue;
        MapArrangement.Ring? outer = null;
        foreach (var ring in _rings)
            if (ring.Distance <= most) outer = ring;
        return outer;
    }

    private void DrawRings(ImDrawListPtr dl, Vector2 middle, Vector2 center, float zoom, bool numbers)
    {
        Vector2 start = middle - center * zoom;
        uint line = Hex(0x8C95A6, 0.14f), text = Hex(0xB4BCC8);
        float size = ImGui.GetFontSize(), last = -1000f;
        int most = work.Settings.ExplorerDepthLimit ? work.Settings.ExplorerDepth : int.MaxValue;
        foreach (var ring in _rings)
        {
            if (ring.Distance > most) break;
            float radius = (ring.Outer + RingEdge) * zoom;
            if (!numbers)
            {
                dl.AddCircle(start, radius, line, radius > 600f ? 256 : 96, 1f);
                continue;
            }
            if (radius - last < size * 1.6f) continue;
            last = radius;
            string number = ring.Distance.ToString();
            Vector2 extent = ImGui.CalcTextSize(number), at = new(MathF.Round(start.X - extent.X * 0.5f), MathF.Round(start.Y - radius - extent.Y * 0.5f));
            dl.AddRectFilled(at - new Vector2(3f, 0f), at + extent + new Vector2(3f, 0f), Ground);
            dl.AddText(at, text, number);
        }
    }

    private void DrawNames(MapGraph graph, ImDrawListPtr dl, Vector2 origin, Vector2 size, Vector2 box, int selected, bool only, bool far,
                           float zoom, float frame, Func<int, float> reach, Func<int, Vector2> at, Vector2 view)
    {
        int count = graph.Count;
        float font = ImGui.GetFontSize(), tall = ImGui.GetTextLineHeight(), nodeWide = MapArrangement.NodeWidth * zoom;
        Vector2 World(int node) => new(_x[node], _y[node]);
        Vector2 Spot(int node) => World(node) * zoom;
        float Below(int node) => box.Y + frame + reach(node) + 2f;
        float Within(float left, float wide, float from) => Math.Clamp(left, from + 4f, MathF.Max(from + 4f, from + size.X - wide - 4f));
        (Vector2 Min, Vector2 Max) Plate(Vector2 corner, float wide, float lines) => (corner - new Vector2(2f, 0f), corner + new Vector2(wide + 2f, tall * lines));
        float between = MathF.Floor(MathF.Min(nodeWide * 1.5f - 8f, Em(14f)) / 6f) * 6f;
        bool rows = between >= Em(5.5f);
        float room = only ? MathF.Max(Em(3f), MathF.Floor((RouteColumn * nodeWide / MapArrangement.NodeWidth - 10f) / 6f) * 6f) : rows ? between : Em(9f);
        if (!ReferenceEquals(_namesOf, graph)) _nameOrder = [.. Enumerable.Range(0, count).OrderByDescending(graph.Degree)];
        if (!ReferenceEquals(_namesOf, graph) || _namesSize != font || _namesRoom != room || _namesHidden != _namesVersion)
        {
            (_namesOf, _namesSize, _namesRoom, _namesHidden) = (graph, font, room, _namesVersion);
            if (_names.Length != count) _names = new NodeName?[count];
            else Array.Clear(_names);
        }
        Unclaim(view, size);
        if (!far)
            foreach (int node in _inView) Take(new Claim(Spot(node) - box, Spot(node) + box, World(node), Vector2.Zero));

        _always.Clear();
        _named.Clear();
        Vector2 Pinned(int node, Vector2 middle, Vector2 extent, Vector2 from)
        {
            float top = middle.Y + Below(node);
            if (top + extent.Y > from.Y + size.Y - 2f) top = middle.Y - Below(node) - extent.Y;
            return new Vector2(Within(middle.X - extent.X * 0.5f, extent.X, from.X), top);
        }
        void Always(int node)
        {
            if (node < 0 || !_shown[node] || !_named.Add(node)) return;
            string label = Name(graph, node);
            Vector2 extent = ImGui.CalcTextSize(label), pad = new(3f, 1f), min = Pinned(node, Spot(node), extent, view) - pad, max = min + extent + pad * 2f;
            foreach (var (otherMin, otherMax) in _always)
                if (Overlap(min, max, otherMin, otherMax)) return;
            _always.Add((min, max));
            Take(new Claim(min, max, World(node), Vector2.Zero));
            Vector2 corner = Snap(Pinned(node, at(node), extent, origin));
            dl.AddRectFilled(corner - pad, corner + extent + pad, Backing);
            dl.AddText(corner, Lit, label);
        }

        if (only)
        {
            void Label(int node)
            {
                var name = Named(graph, node);
                float wide = MathF.Max(name.FirstWidth, name.Second == null ? 0f : name.SecondWidth), lines = name.Second == null ? 1f : 2f;
                Vector2 Corner(Vector2 middle, float from) => new(Within(middle.X - wide * 0.5f, wide, from), middle.Y + Below(node));
                var (low, high) = Plate(Corner(Spot(node), view.X), wide, lines);
                var claim = new Claim(low, high, World(node), new Vector2(wide + 4f, tall * lines));
                if (FreeFrom(claim) > 0f) return;
                Take(claim);
                Vector2 corner = Snap(Corner(at(node), origin.X));
                var (min, max) = Plate(corner, wide, lines);
                dl.AddRectFilled(min, max, Backing);
                dl.AddText(new Vector2(MathF.Round(corner.X + (wide - name.FirstWidth) * 0.5f), corner.Y), NameText, name.First);
                if (name.Second != null) dl.AddText(new Vector2(MathF.Round(corner.X + (wide - name.SecondWidth) * 0.5f), corner.Y + tall), NameText, name.Second);
            }
            if (selected >= 0 && _shown[selected]) Label(selected);
            foreach (int node in _inView)
                if (node != selected) Label(node);
            Always(_hover);
            return;
        }

        Always(selected);
        if (_hover != selected) Always(_hover);
        if (_routeFrom != 0) Always(graph.NodeOf(_routeFrom));
        if (_shownRoutes.Count > 0) Always(_shownRoutes[0].Nodes[0]);
        foreach (var shown in _shownRoutes)
            for (int step = shown.Nodes.Length - 1; step >= 0; step--) Always(shown.Nodes[step]);
        if (_foundOf.Text.Length > 0 && _found.Count <= 40)
            foreach (int node in _found) Always(node);

        if (!work.Settings.ExplorerNames) return;
        double now = ImGui.GetTime();
        bool calm = MathF.Abs(zoom / _namedZoom - 1f) < 0.05f;
        _namedZoom = zoom;
        if (_showing.Length != count) (_showing, _showingNow, _changed, _showingNames) = (new bool[count], new bool[count], new double[count], []);
        Array.Clear(_showingNow);
        _shownNames.Clear();
        float left = origin.X - Em(10f), right = origin.X + size.X, top = origin.Y - tall, bottom = origin.Y + size.Y;
        void Show(int node, bool held)
        {
            Vector2 middle = at(node), place = Spot(node);
            if (!held && (middle.X < left || middle.X > right + Em(10f) || middle.Y < top - box.Y || middle.Y > bottom)) return;
            var name = Named(graph, node);
            float below = Below(node);
            uint color = _faint[node] ? Faded(NameText, 0.35f) : NameText;
            Vector2 Kept(Vector2 corner, float width, int lines, Vector2 from) =>
                held ? new Vector2(Within(corner.X, width, from.X), Math.Clamp(corner.Y, from.Y, MathF.Max(from.Y, from.Y + size.Y - tall * lines))) : corner;
            bool Room(float width, int lines)
            {
                var (min, max) = Plate(Kept(place + new Vector2(width * -0.5f, below), width, lines, view), width, lines);
                var claim = new Claim(min, max, World(node), new Vector2(width + 4f, tall * lines));
                float from = held ? 0f : FreeFrom(_showing[node] ? claim with { Min = min + new Vector2(Slack), Max = max - new Vector2(Slack) } : claim);
                bool shows = held || (from == 0f && min.X >= view.X && min.Y >= view.Y && max.X <= view.X + size.X && max.Y <= view.Y + size.Y);
                if (shows || far) Take(claim with { From = shows ? 0f : from });
                return shows;
            }
            Vector2 Corner(float width, int lines) => Snap(Kept(middle + new Vector2(width * -0.5f, below), width, lines, origin));
            if (rows && name.Second != null && Room(MathF.Max(name.FirstWidth, name.SecondWidth), 2))
            {
                dl.AddText(Corner(name.FirstWidth, 2), color, name.First);
                dl.AddText(Corner(name.SecondWidth, 2) + new Vector2(0f, tall), color, name.Second);
            }
            else if (Room(name.ShortWidth, 1))
            {
                Vector2 corner = Corner(name.ShortWidth, 1);
                if (far)
                {
                    var (min, max) = Plate(corner, name.ShortWidth, 1);
                    dl.AddRectFilled(min, max, Faded(Backing, _faint[node] ? 0.4f : 1f));
                }
                dl.AddText(corner, color, name.Short);
            }
            else return;
            _showingNow[node] = true;
            _shownNames.Add(node);
        }
        foreach (int node in _showingNames)
            if (now - _changed[node] < Hold && node != selected && node != _hover) Show(node, held: true);
        int most = far ? (int)Math.Clamp(nodeWide * 16f, 32f, 144f) : int.MaxValue, rank = 0;
        foreach (int node in _nameOrder)
        {
            if (!_shown[node]) continue;
            if (rank++ >= most) break;
            if (node != selected && node != _hover && now - _changed[node] >= Hold && (calm || _showing[node])) Show(node, held: false);
        }
        foreach (int node in _showingNames)
            if (!_showingNow[node]) _changed[node] = now;
        foreach (int node in _shownNames)
            if (!_showing[node]) _changed[node] = now;
        (_showing, _showingNow, _showingNames, _shownNames) = (_showingNow, _showing, _shownNames, _showingNames);
    }
}
