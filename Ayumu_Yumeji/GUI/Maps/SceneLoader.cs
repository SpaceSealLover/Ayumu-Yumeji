using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class SceneLoader : IDisposable
{
    private sealed record Read(MapScene? Scene, string? Problem);

    private readonly Background<Read> _work = new();
    private MapScene? _scene;
    private string? _problem;
    private (MapEvent Event, EventPage Page)[]? _shown;
    private IPageState? _shownBy;

    public int Wanted { get; private set; }

    public bool Loading => _work.Running;

    public string? Problem => _problem;

    public void Want(Game game, int id, Func<int, Map?>? inMemory, (int X, int Y)? around = null)
    {
        if (id == Wanted) return;
        _work.Cancel();
        _scene?.Dispose();
        (_scene, _problem, _shown, Wanted) = (null, null, null, id);
        if (id <= 0) return;
        _ = game.MapFiles.TryGetValue(id, out string? path);
        var held = inMemory?.Invoke(id) ?? (path == null && game.HasMap(id) ? game.LoadMap(id) : null);
        var (encoding, is2003) = (game.Encoding, game.Database.Is2003);
        _work.Start((cancel, _) =>
        {
            try
            {
                var map = held;
                if (map == null)
                {
                    if (path == null) return new Read(null, $"Map {id:0000} has no file in the game folder.");
                    map = Lcf.Map.Load(path, id, encoding, is2003);
                }
                cancel.ThrowIfCancellationRequested();
                var scene = new MapScene(game, map);
                if (around is { } square)
                {
                    var (left, top, wide, high) = MapScene.Screen(map, square.X, square.Y);
                    try { scene.Prepare(left, top, wide, high, cancel); }
                    catch (IndexOutOfRangeException) { }
                }
                return new Read(scene, null);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException)
            {
                return new Read(null, ex.Message);
            }
        });
    }

    public MapScene? Scene()
    {
        if (_scene == null && _work.TryTake(out var read, out var error))
        {
            if (read?.Scene is { } scene) _scene = scene;
            else _problem = read?.Problem ?? error?.Message;
        }
        return _scene;
    }

    public void Draw(Game game, int mapId, int x, int y, Func<int, Map?>? inMemory, IPageState pages)
    {
        Want(game, mapId, inMemory, (x, y));
        if (Scene() is not { } scene) return;
        var map = scene.Map;
        bool known = x >= 0 && y >= 0;
        var (left, top, wide, high) = MapScene.Screen(map, x, y);
        Vector2 at = Snap(ImGui.GetCursorScreenPos()), size = new(wide * 16f, high * 16f), topLeft = at - new Vector2(left, top) * 16f;
        ImGui.Dummy(size);
        var dl = ImGui.GetWindowDrawList();
        dl.PushClipRect(at, at + size, true);
        dl.AddRectFilled(at, at + size, 0xFF000000);
        scene.NextFrame();
        Sampling.Pixel(dl);
        if (scene.Parallax is { } back) MapCanvas.Parallax(dl, back, at, size, topLeft, topLeft + new Vector2(map.Width, map.Height) * 16f, 1f, Vector2.Zero);
        var chunks = MapCanvas.Visible(at, size, topLeft, MapScene.ChunkTiles * 16f, scene.ChunksX, scene.ChunksY);
        int budget = MapScene.FrameBudget;
        if (_shown == null || !ReferenceEquals(_shownBy, pages)) (_shown, _shownBy) = (Shown(map, pages, game.Database.Is2003), pages);
        for (int layer = 0; layer < 2; layer++)
        {
            MapCanvas.Chunks(dl, scene, topLeft, 1f, chunks, 0, 0, above: layer == 1, ref budget);
            foreach (var (ev, page) in _shown)
                if (page.Layer >= 2 == (layer == 1)) MapCanvas.Sprite(dl, scene, ev, page, topLeft, 1f, 0, 255, at, at + size);
        }
        Sampling.Smooth(dl);
        if (known)
        {
            Vector2 square = topLeft + new Vector2(x, y) * 16f;
            uint accent = ImGui.GetColorU32(Theme.AccentActive);
            dl.AddOutline(square - new Vector2(3f), square + new Vector2(19f), 0xC8000000);
            dl.AddOutline(square - new Vector2(2f), square + new Vector2(18f), accent, 2f);
        }
        dl.PopClipRect();
    }

    private static (MapEvent Event, EventPage Page)[] Shown(Map map, IPageState pages, bool is2003)
    {
        var shown = new List<(MapEvent, EventPage)>();
        foreach (var ev in map.Events.Values.OrderBy(e => e.Y).ThenBy(e => e.Id))
            if (PageRules.Active(ev, pages, is2003) is { } page) shown.Add((ev, page));
        return [.. shown];
    }

    public void Dispose()
    {
        _work.Cancel();
        _scene?.Dispose();
        (_scene, _problem, _shown, Wanted) = (null, null, null, 0);
    }
}
