using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapCompare
{
    private enum Version { Result, Here, There, Original }

    private sealed class Layer(MapScene scene, Map map) : IDisposable
    {
        public MapScene Scene { get; } = scene;
        public Map Map { get; set; } = map;
        public (MapEvent Event, EventPage? Page)[] Events { get; private set; } = [];
        public HashSet<(int Id, int X, int Y)> Places { get; private set; } = [];
        private (Map Map, IPageState Pages, bool Editor)? _for;

        public void Refresh(IPageState pages, bool editor, bool is2003)
        {
            if (_for == (Map, pages, editor)) return;
            _for = (Map, pages, editor);
            Events = MapCanvas.Shown(Map, pages, editor, is2003);
            Places = [.. Map.Events.Values.Select(ev => (ev.Id, ev.X, ev.Y))];
        }

        public void Dispose() => Scene.Dispose();
    }

    private readonly record struct Spot(int X, int Y, MapEvent? Event, bool Old);

    private sealed record Mark(MapChange Change, Spot[] Spots, (Spot From, Spot To)[] Lines, IReadOnlySet<(int X, int Y)> Squares, MapCanvas.RimSquare[] Rim)
    {
        public (Vector2 Min, Vector2 Max)? Bounds { get; } = BoundsOf([.. Spots.Select(spot => (spot.X, spot.Y)), .. Squares]);
    }

    private readonly Dictionary<Version, Layer> _layers = [];
    private readonly MapLens _lens = new();
    private readonly GridCursor _cursor = new();
    private Version _version;
    private Mark[] _marks = [];
    private bool _fit;
    private (Vector2 Min, Vector2 Max)? _look;
    private double _lookedAt;
    private (int X, int Y)? _spot;
    private Map? _result;

    private Version[] Versions => _of!.Chooses && _map!.Whole == null ? [Version.Result, Version.Here, Version.There, Version.Original]
        : _of.Chooses ? [Version.Here, Version.There, Version.Original] : [Version.Here, Version.There];

    private bool Has(Version version) => version != Version.Original || _map!.Original != null;

    private string NameOf(Version version) => version switch
    {
        Version.Result => "Result",
        Version.Here => "This game's",
        Version.There => Theirs,
        _ => _map!.Again ? "Last merge" : "Original",
    };

    private string HelpOf(Version version) => version switch
    {
        Version.Result => "The map as it will be with the choices made so far.",
        Version.Here => "The map as this game has it.",
        Version.There => $"The map as {_map!.Theirs} has it.",
        _ when _map!.Again => "The delta's map as it was when you last merged it.",
        _ when _map!.Original != null => "The map as it was before either side changed it.",
        _ when _map!.Known => "The original map isn't here. The delta's contribution.json tells which side changed what.",
        _ => "The original map isn't known.",
    };

    private Map ResultMap => _result ??= _map!.Result();

    private void RefreshResult()
    {
        _result = null;
        if (!_layers.TryGetValue(Version.Result, out var layer)) return;
        var (was, now) = (layer.Scene.Map, ResultMap);
        if ((was.Width, was.Height) != (now.Width, now.Height) || was.Settings != now.Settings)
        {
            layer.Dispose();
            _layers.Remove(Version.Result);
            return;
        }
        for (int y = 0; y < now.Height; y++)
            for (int x = 0; x < now.Width; x++)
            {
                if ((was.LowerAt(x, y), was.UpperAt(x, y)) == (now.LowerAt(x, y), now.UpperAt(x, y))) continue;
                was.SetLower(x, y, now.LowerAt(x, y));
                was.SetUpper(x, y, now.UpperAt(x, y));
                layer.Scene.InvalidateChunk(x / MapScene.ChunkTiles, y / MapScene.ChunkTiles);
            }
        layer.Map = now;
    }

    private Layer LayerOf(Version version)
    {
        if (!_layers.TryGetValue(version, out var layer))
        {
            var of = _of!;
            var map = version switch { Version.Result => ResultMap, Version.Here => _map!.Here, Version.There => _map!.There, _ => _map!.Original! };
            var (own, beside) = version switch
            {
                Version.There => (of.There, of.Here),
                Version.Original when of.Origin != null => (of.Origin, of.Here),
                _ => (of.Here, of.There),
            };
            var art = TileArt.Load(own, map);
            if (art.Tiles == null && TileArt.Load(beside, map) is { Tiles: not null } other) art = other;
            var drawn = version == Version.Result ? _map!.Result() : map;
            _layers[version] = layer = new Layer(new MapScene(own, drawn, art, beside), map);
        }
        layer.Refresh(work.Pages, work.Settings.EditorView, _of!.Here.Database.Is2003);
        return layer;
    }

    private void DropLayers()
    {
        foreach (var layer in _layers.Values) layer.Dispose();
        _layers.Clear();
        _result = null;
    }

    private static Mark MarkOf(MapChange change)
    {
        if (change is MapTileChange tiles)
        {
            var squares = tiles.Squares.ToHashSet();
            return new Mark(change, [], [], squares, MapCanvas.Rim(squares));
        }
        var spots = new List<Spot>();
        var lines = new List<(Spot, Spot)>();
        if (change is MapEventChange ev)
        {
            Spot? At(MapEvent? found, bool old = false) => found == null ? null : new Spot(found.X, found.Y, found, old);
            void Move(Spot? from, Spot? to)
            {
                if (to is { } now) spots.Add(now);
                if (from is not { } was || to is { } at && (at.X, at.Y) == (was.X, was.Y)) return;
                spots.Add(was);
                if (to is { } end) lines.Add((was, end));
            }
            if (ev.Side == MapSide.Here) Move(At(ev.There, ev.ByHere != EventDeed.Removed), At(ev.Here));
            else if (ev.Side != MapSide.Both) Move(At(ev.Here, ev.Deed != EventDeed.Removed), At(ev.There));
            else
            {
                Spot? was = ev.Was is (int x, int y) ? new Spot(x, y, ev.Original, true) : null;
                Move(was, At(ev.Here));
                Move(was, At(ev.There));
            }
        }
        return new Mark(change, [.. spots.OrderBy(spot => spot.Old).DistinctBy(spot => (spot.X, spot.Y))], [.. lines], new HashSet<(int X, int Y)>(), []);
    }

    private static (Vector2 Min, Vector2 Max)? BoundsOf((int X, int Y)[] all) =>
        all.Length == 0 ? null : (new Vector2(all.Min(at => at.X), all.Min(at => at.Y)) * 16f, new Vector2(all.Max(at => at.X) + 1, all.Max(at => at.Y) + 1) * 16f);

    private Mark MarkFor(MapChange change) => Array.Find(_marks, mark => mark.Change == change)!;

    private void DrawCanvas(ReadOnlySpan<(Vector2 Min, Vector2 Max)> covers)
    {
        Vector2 origin = ImGui.GetCursorScreenPos(), size = ImGui.GetContentRegionAvail();
        if (size.X < 16f || size.Y < 16f) return;
        ImGui.InvisibleButton("##compare_map", size,
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonMiddle | ImGuiButtonFlags.EnableNav);
        bool hovered = MouseOver(), active = ImGui.IsItemActive();
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(origin, origin + size, GameArt.Back);
        if (!Has(_version)) _version = Versions[0];
        var layer = LayerOf(_version);
        var map = layer.Scene.Map;
        var extent = MapLens.Extent(map);
        bool keys = _cursor.Update(map.Width, map.Height);
        var (clear, room) = Uncovered(origin, size, covers);
        if (_fit)
        {
            _fit = false;
            _lens.Fit(room, extent);
        }
        if (_look is var (min, max))
        {
            (_look, _lookedAt) = (null, ImGui.GetTime());
            _lens.Look((min + max) * 0.5f, room, extent);
            _cursor.Place((int)(min.X / 16f), (int)(min.Y / 16f));
        }
        _lens.Move(clear, room, hovered, active);
        if (keys) _cursor.View(ref _lens.Center, room * 0.5f / _lens.Zoom);
        Vector2 topLeft = _lens.TopLeft(clear, room, extent);
        float tile = 16f * _lens.Zoom;

        dl.PushClipRect(origin, origin + size, true);
        _lens.DrawMap(dl, layer.Scene, work.Settings, layer.Events, work.Settings.EditorView, origin, size, topLeft);
        var seen = MapCanvas.Visible(origin, size, topLeft, tile, map.Width, map.Height);
        DrawMarks(dl, layer, topLeft, (seen.X0 - 1, seen.X1 + 1, seen.Y0 - 1, seen.Y1 + 1));
        if (_spot is (int sx, int sy) && !MapCanvas.Flash(dl, topLeft + new Vector2(sx, sy) * tile, topLeft + new Vector2(sx + 1, sy + 1) * tile, _lookedAt)) _spot = null;
        var under = hovered && !keys ? _lens.SquareAt(ImGui.GetIO().MousePos, topLeft, map) : null;
        if (under is (int hx, int hy)) dl.AddOutline(topLeft + new Vector2(hx, hy) * tile, topLeft + new Vector2(hx + 1, hy + 1) * tile, Rgba(255, 255, 255, 110));
        if (keys) GridCursor.Draw(dl, topLeft + new Vector2(_cursor.X, _cursor.Y) * tile, topLeft + new Vector2(_cursor.X + 1, _cursor.Y + 1) * tile, inside: true);
        DrawKey(dl, origin, size, covers);
        if (layer.Scene.Problem != null) MapCanvas.ViewNote(dl, origin, ImGui.GetColorU32(Yellow), layer.Scene.Problem, covers);
        dl.PopClipRect();

        if ((under ?? (keys ? (_cursor.X, _cursor.Y) : null)) is not { } square) return;
        var here = MarksAt(square);
        if (here.Count == 0) return;
        if (under != null && ImGui.IsMouseClicked(ImGuiMouseButton.Left) || _cursor.Space || _cursor.Enter)
            Select(here[(here.FindIndex(mark => mark.Change == _selected) + 1) % here.Count].Change, look: false);
        if (under != null && ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip)) HoverTip(here);
    }

    private void LookAt(MapEvent ev) => (_version, _spot, _look) = (Version.Result, (ev.X, ev.Y), BoundsOf([(ev.X, ev.Y)]));

    private static (Vector2 Min, Vector2 Size) Uncovered(Vector2 min, Vector2 size, ReadOnlySpan<(Vector2 Min, Vector2 Max)> covers)
    {
        foreach (var (low, high) in covers)
        {
            Vector2 max = min + size, from = Vector2.Clamp(low, min, max), to = Vector2.Clamp(high, min, max);
            if (from.X >= to.X || from.Y >= to.Y) continue;
            (Vector2 Min, Vector2 Size)[] beside =
            [
                (min, size with { X = from.X - min.X }), (min with { X = to.X }, size with { X = max.X - to.X }),
                (min, size with { Y = from.Y - min.Y }), (min with { Y = to.Y }, size with { Y = max.Y - to.Y }),
            ];
            (min, size) = beside.MaxBy(part => part.Size.X * part.Size.Y);
        }
        return (min, size);
    }

    private bool Shows(MapChange change) => change.Side != MapSide.Here || change.Conflict || work.Settings.CompareOwn;

    private List<Mark> MarksAt((int X, int Y) square) =>
        [.. _marks.Where(mark => Shows(mark.Change) && (mark.Squares.Contains(square) || Array.Exists(mark.Spots, spot => (spot.X, spot.Y) == square))).OrderBy(mark => mark.Squares.Count)];

    private const int MostListed = 4;

    private void HoverTip(List<Mark> here)
    {
        ImGui.BeginTooltip();
        foreach (var mark in here.Take(MostListed))
        {
            Swatch(ColorOf(mark.Change), framed: false);
            ImGui.TextUnformatted(NameOf(mark.Change));
            ColoredText(Gray, Summary(mark.Change));
        }
        if (here.Count > MostListed) ColoredText(Gray, $"and {here.Count - MostListed} more");
        ImGui.EndTooltip();
    }

    private string Summary(MapChange change)
    {
        if (change.Conflict && change.Why.Length > 0) return change.Why;
        if (change.Side == MapSide.Unknown)
            return change is MapEventChange { There: null } ? "Only in this game" : change is MapEventChange { Here: null } ? $"Only in {_map!.Theirs}" : $"Different in {_map!.Theirs}";
        var row = new Row(change, change.Side == MapSide.Here);
        return $"{WhatOf(row)} in {(row.Here ? "this game" : _map!.Theirs)}" + (Taken(row) ? "" : ", left out");
    }

    private void DrawMarks(ImDrawListPtr dl, Layer layer, Vector2 topLeft, (int X0, int X1, int Y0, int Y1) seen)
    {
        foreach (var mark in _marks)
            if (mark.Change != _selected && Shows(mark.Change)) DrawMark(dl, layer, mark, topLeft, seen);
        if (_selected != null) DrawMark(dl, layer, MarkFor(_selected), topLeft, seen);
    }

    private void DrawMark(ImDrawListPtr dl, Layer layer, Mark mark, Vector2 topLeft, (int X0, int X1, int Y0, int Y1) seen)
    {
        float z = _lens.Zoom, tile = 16f * z;
        bool chosen = mark.Change == _selected, left = Chooses && !mark.Change.Conflict && !Taken(new Row(mark.Change, mark.Change.Side == MapSide.Here));
        uint color = MapCanvas.Faded(ImGui.GetColorU32(ColorOf(mark.Change)), left ? 110 : 235);
        bool Seen(int x, int y) => x >= seen.X0 && x <= seen.X1 && y >= seen.Y0 && y <= seen.Y1;
        foreach (var spot in mark.Spots)
            if (spot.Event is { } ev && Seen(spot.X, spot.Y) && !Holds(layer, (MapEventChange)mark.Change, ev)) Ghost(dl, layer, ev, topLeft);
        foreach (var (from, to) in mark.Lines) Connect(dl, topLeft, tile, from, to, color);
        foreach (var spot in mark.Spots)
        {
            if (!Seen(spot.X, spot.Y)) continue;
            Vector2 min = topLeft + new Vector2(spot.X, spot.Y) * tile, max = min + new Vector2(tile);
            if (tile < 4f) dl.AddRectFilled(min, max, color);
            else if (spot.Old) dl.AddOutline(min, max, MapCanvas.Faded(color, 170));
            else dl.AddOutline(min - new Vector2(2f), max + new Vector2(2f), color, 2f);
        }
        if (mark.Rim.Length > 0) MapCanvas.SquaresFrame(dl, topLeft, tile, mark.Rim, color, seen);
        if (!chosen) return;
        uint accent = ImGui.GetColorU32(Theme.AccentActive);
        var reach = new Vector2(tile < 4f ? 2f : 4f);
        foreach (var spot in mark.Spots)
            if (Seen(spot.X, spot.Y)) Pick(topLeft + new Vector2(spot.X, spot.Y) * tile, topLeft + new Vector2(spot.X + 1, spot.Y + 1) * tile);
        if (mark.Squares.Count > 0 && mark.Bounds is var (low, high)) Pick(topLeft + low * z, topLeft + high * z);

        void Pick(Vector2 min, Vector2 max)
        {
            dl.AddOutline(min - reach, max + reach, accent, 2f);
            MapCanvas.Flash(dl, min - reach, max + reach, _lookedAt);
        }
    }

    private static bool Holds(Layer layer, MapEventChange change, MapEvent ev) =>
        layer.Places.Contains((ev.Id, ev.X, ev.Y)) || layer.Places.Contains((change.Id, ev.X, ev.Y)) || change.CopyId > 0 && layer.Places.Contains((change.CopyId, ev.X, ev.Y));

    private void Ghost(ImDrawListPtr dl, Layer layer, MapEvent ev, Vector2 topLeft)
    {
        const int alpha = MapScene.SeeThroughAlpha;
        var settings = work.Settings;
        bool editor = settings.EditorView;
        var page = editor ? ev.Pages.FirstOrDefault() : PageRules.Active(ev, work.Pages, _of!.Here.Database.Is2003) ?? ev.Pages.FirstOrDefault();
        if (!editor && page != null)
        {
            Sampling.Pixel(dl);
            Vector2 at = topLeft + new Vector2(ev.X, ev.Y) * 16f * _lens.Zoom, reach = new(64f * _lens.Zoom);
            MapCanvas.Sprite(dl, layer.Scene, ev, page, topLeft, _lens.Zoom, 0, alpha, at - reach, at + reach);
            Sampling.Smooth(dl);
        }
        MapCanvas.EventBoxes(dl, layer.Scene, [(ev, page)], topLeft, _lens.Zoom, (ev.X, ev.X, ev.Y, ev.Y), editor, settings.ShowEventMarks, alpha);
    }

    private static void Connect(ImDrawListPtr dl, Vector2 topLeft, float tile, Spot from, Spot to, uint color)
    {
        Vector2 a = topLeft + new Vector2(from.X + 0.5f, from.Y + 0.5f) * tile, b = topLeft + new Vector2(to.X + 0.5f, to.Y + 0.5f) * tile, way = b - a;
        Vector2 Edge(float half) => way * MathF.Min(half / MathF.Max(MathF.Abs(way.X), 0.001f), half / MathF.Max(MathF.Abs(way.Y), 0.001f));
        Vector2 start = a + Edge(tile * 0.5f), end = b - Edge(tile * 0.5f + 2f);
        if (Vector2.Dot(end - start, way) > 0f) dl.AddLine(start - new Vector2(0.5f), end - new Vector2(0.5f), color, 2f);
    }

    private static readonly (string Name, Vector4 Color)[] KeyNames =
        [("Added", Theme.Added), ("Removed", Theme.Removed), ("Changed", Theme.Changed), ("Moved", Theme.Moved), ("Conflict", Theme.Conflict)];

    private void DrawKey(ImDrawListPtr dl, Vector2 origin, Vector2 size, ReadOnlySpan<(Vector2 Min, Vector2 Max)> covers)
    {
        var used = _marks.Where(mark => Shows(mark.Change) && (mark.Spots.Length > 0 || mark.Squares.Count > 0)).Select(mark => ColorOf(mark.Change)).ToHashSet();
        var names = KeyNames.Where(key => used.Contains(key.Color)).ToList();
        if (names.Count == 0) return;
        Vector2 pad = new(MathF.Round(Em(0.4f)), MathF.Round(Em(0.25f)));
        float line = ImGui.GetTextLineHeight(), side = MathF.Round(line * 0.6f), gap = MathF.Round(Em(0.3f)), apart = MathF.Round(Em(0.8f));
        float wide = names.Sum(key => side + gap + TextWidth(key.Name)) + apart * (names.Count - 1);
        Vector2 box = new(MathF.Round(wide) + pad.X * 2f, line + pad.Y * 2f);
        float top = origin.Y + size.Y - pad.X - box.Y;
        Vector2 at = Snap(new Vector2(PanePlace.Uncovered(origin.X, pad.X, top, top + box.Y, covers), top));
        dl.AddRectFilled(at, at + box, Rgba(10, 11, 14, 225), pad.Y);
        float x = at.X + pad.X;
        foreach (var (name, color) in names)
        {
            Vector2 min = Snap(new Vector2(x, at.Y + (box.Y - side) * 0.5f));
            dl.AddRectFilled(min, min + new Vector2(side), ImGui.GetColorU32(color));
            dl.AddText(new Vector2(MathF.Round(x + side + gap), at.Y + pad.Y), ImGui.GetColorU32(ImGuiCol.Text), name);
            x += side + gap + TextWidth(name) + apart;
        }
    }
}
