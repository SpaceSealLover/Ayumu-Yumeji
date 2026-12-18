using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class MapLens
{
    private const float MostFitted = 3f;

    public Vector2 Center;
    public float Zoom = 1f;

    public static Vector2 Extent(Map map) => new(map.Width * 16f, map.Height * 16f);

    public static float Stepped(float zoom, int steps)
    {
        var all = MapsTab.ZoomSteps;
        int nearest = 0;
        for (int i = 0; i < all.Length; i++)
            if (MathF.Abs(all[i] - zoom) < MathF.Abs(all[nearest] - zoom)) nearest = i;
        return all[Math.Clamp(nearest + steps, 0, all.Length - 1)];
    }

    public static float Fitting(Vector2 size, Vector2 extent)
    {
        float fit = MathF.Min(MathF.Min(size.X / extent.X, size.Y / extent.Y), MostFitted), zoom = MapsTab.ZoomSteps[0];
        foreach (float step in MapsTab.ZoomSteps)
            if (step <= fit) zoom = step;
        return zoom;
    }

    public static float ZoomButtonsWidth => ImGui.GetFrameHeight() * 2f + ImGui.GetStyle().ItemInnerSpacing.X * 2f + ButtonWidth("12.5%");

    public static (int Steps, bool Fit) ZoomButtons(string id, float zoom, string help)
    {
        float square = ImGui.GetFrameHeight(), inner = ImGui.GetStyle().ItemInnerSpacing.X;
        int steps = Glyphs.Square(Id("-##", id, "_out"), Glyph.ZoomOut, "Zoom out", square) ? -1 : 0;
        ImGui.SameLine(0, inner);
        bool fit = ImGui.Button(Id($"{zoom * 100:0.#}%", "###", id), new Vector2(ButtonWidth("12.5%"), 0f));
        if (HelpHovered()) WrappedTooltip(help);
        ImGui.SameLine(0, inner);
        if (Glyphs.Square(Id("+##", id, "_in"), Glyph.ZoomIn, "Zoom in", square)) steps = 1;
        return (steps, fit);
    }

    public void Step(int steps, Vector2? around = null)
    {
        float next = Stepped(Zoom, steps);
        if (around is { } offset) Center += offset / Zoom - offset / next;
        Zoom = next;
    }

    public void Fit(Vector2 size, Vector2 extent) => (Zoom, Center) = (Fitting(size, extent), extent * 0.5f);

    public void Look(Vector2 at, Vector2 size, Vector2 extent)
    {
        static float Along(float at, float room, float length) => length <= room * 2f ? length * 0.5f : Math.Clamp(at, room, length - room);
        Vector2 half = size * 0.5f / Zoom;
        Center = new Vector2(Along(at.X, half.X, extent.X), Along(at.Y, half.Y, extent.Y));
    }

    public void Move(Vector2 origin, Vector2 size, bool hovered, bool active)
    {
        var io = ImGui.GetIO();
        if (hovered && io.MouseWheel != 0f) Step(io.MouseWheel > 0f ? 1 : -1, io.MousePos - (origin + size * 0.5f));
        if (active && (ImGui.IsMouseDragging(ImGuiMouseButton.Right, 3f) || ImGui.IsMouseDragging(ImGuiMouseButton.Middle, 0f))) Center -= io.MouseDelta / Zoom;
    }

    public Vector2 TopLeft(Vector2 origin, Vector2 size, Vector2 extent)
    {
        Center = Vector2.Clamp(Center, Vector2.Zero, extent);
        Vector2 topLeft = origin + size * 0.5f - Center * Zoom;
        return new Vector2(MathF.Round(topLeft.X), MathF.Round(topLeft.Y));
    }

    public (int X, int Y)? SquareAt(Vector2 at, Vector2 topLeft, Map map)
    {
        float tile = 16f * Zoom;
        int x = (int)MathF.Floor((at.X - topLeft.X) / tile), y = (int)MathF.Floor((at.Y - topLeft.Y) / tile);
        return map.Holds(x, y) ? (x, y) : null;
    }

    public void DrawMap(ImDrawListPtr dl, MapScene scene, AppSettings settings, (MapEvent Event, EventPage? Page)[] shown, bool editor,
                        Vector2 origin, Vector2 size, Vector2 topLeft)
    {
        var map = scene.Map;
        float z = Zoom, tile = 16f * z;
        Vector2 mapMax = topLeft + Extent(map) * z;
        dl.AddRectFilled(topLeft, mapMax, Rgba(0, 0, 0));
        scene.NextFrame();
        Sampling.Pixel(dl);
        if (settings.ShowParallax && scene.Parallax is { } back) MapCanvas.Parallax(dl, back, origin, size, topLeft, mapMax, z, Vector2.Zero);
        var chunks = MapCanvas.Visible(origin, size, topLeft, MapScene.ChunkTiles * tile, scene.ChunksX, scene.ChunksY);
        int budget = MapScene.FrameBudget;
        for (int layer = 0; layer < 2; layer++)
        {
            MapCanvas.Chunks(dl, scene, topLeft, z, chunks, 0, 0, above: layer == 1, ref budget);
            if (editor) continue;
            foreach (var (ev, page) in shown)
                if (page != null && page.Layer >= 2 == (layer == 1)) MapCanvas.Sprite(dl, scene, ev, page, topLeft, z, 0, 255, origin, origin + size);
        }
        Sampling.Smooth(dl);
        var squares = MapCanvas.Visible(origin, size, topLeft, tile, map.Width, map.Height);
        if (settings.ShowGrid && tile >= 6f) MapCanvas.SquareGrid(dl, topLeft, tile, squares.X0, squares.X1, squares.Y0, squares.Y1);
        dl.AddOutline(topLeft - Vector2.One, mapMax + Vector2.One, GameArt.Edge);
        MapCanvas.EventBoxes(dl, scene, shown, topLeft, z, squares, editor, settings.ShowEventMarks, 255);
    }
}
