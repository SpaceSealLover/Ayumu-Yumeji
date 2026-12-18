using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal static class MapCanvas
{
    public static (int X0, int X1, int Y0, int Y1) Visible(Vector2 origin, Vector2 size, Vector2 topLeft, float cell, int across, int down) =>
        (Math.Max(0, (int)MathF.Floor((origin.X - topLeft.X) / cell)), Math.Min(across - 1, (int)MathF.Floor((origin.X + size.X - topLeft.X) / cell)),
         Math.Max(0, (int)MathF.Floor((origin.Y - topLeft.Y) / cell)), Math.Min(down - 1, (int)MathF.Floor((origin.Y + size.Y - topLeft.Y) / cell)));

    public static void Chunks(ImDrawListPtr dl, MapScene scene, Vector2 topLeft, float z, (int X0, int X1, int Y0, int Y1) chunks, int water, int animated,
                              bool above, ref int budget)
    {
        float chunkPx = MapScene.ChunkTiles * 16f * z;
        for (int cy = chunks.Y0; cy <= chunks.Y1; cy++)
            for (int cx = chunks.X0; cx <= chunks.X1; cx++)
                if (scene.Chunk(cx, cy, water, animated, z, ref budget) is { } chunk && (above ? chunk.Above : chunk.Below) is { } picture)
                {
                    Vector2 at = topLeft + new Vector2(cx, cy) * chunkPx;
                    dl.AddImage(picture.Ref, at, at + new Vector2(chunk.Width, chunk.Height) * z);
                }
    }

    public static void Parallax(ImDrawListPtr dl, Texture parallax, Vector2 origin, Vector2 size, Vector2 mapMin, Vector2 mapMax, float z, Vector2 shift,
                                Vector2? tiledFrom = null)
    {
        Vector2 step = new Vector2(parallax.Width, parallax.Height) * z;
        if (step.X < 4f || step.Y < 4f) return;
        Vector2 clipMin = Vector2.Max(origin, mapMin), clipMax = Vector2.Min(origin + size, mapMax);
        if (clipMax.X <= clipMin.X || clipMax.Y <= clipMin.Y) return;
        dl.PushClipRect(clipMin, clipMax, true);
        Vector2 first = (tiledFrom ?? mapMin) + shift * z;
        int ix0 = (int)MathF.Floor((clipMin.X - first.X) / step.X), ix1 = (int)MathF.Floor((clipMax.X - first.X) / step.X);
        int iy0 = (int)MathF.Floor((clipMin.Y - first.Y) / step.Y), iy1 = (int)MathF.Floor((clipMax.Y - first.Y) / step.Y);
        for (int iy = iy0; iy <= iy1; iy++)
            for (int ix = ix0; ix <= ix1; ix++)
            {
                Vector2 at = first + new Vector2(ix, iy) * step;
                dl.AddImage(parallax.Ref, at, at + step);
            }
        dl.PopClipRect();
    }

    private static readonly uint BorderLight = Rgba(255, 207, 0, 150), BorderDark = Rgba(0, 0, 0, 120);

    public static void Border(ImDrawListPtr dl, Vector2 mapMin, Vector2 mapMax, float z)
    {
        float line = MathF.Max(1f, MathF.Round(z));
        Ring(dl, mapMin, mapMax, line, BorderLight);
        Ring(dl, mapMin - new Vector2(line), mapMax + new Vector2(line), line, BorderDark);
    }

    private static void Ring(ImDrawListPtr dl, Vector2 min, Vector2 max, float width, uint color)
    {
        dl.AddRectFilled(min - new Vector2(width), new Vector2(max.X + width, min.Y), color);
        dl.AddRectFilled(new Vector2(min.X - width, max.Y), max + new Vector2(width), color);
        dl.AddRectFilled(new Vector2(min.X - width, min.Y), new Vector2(min.X, max.Y), color);
        dl.AddRectFilled(new Vector2(max.X, min.Y), new Vector2(max.X + width, max.Y), color);
    }

    public static void Sprite(ImDrawListPtr dl, MapScene scene, MapEvent ev, EventPage page, Vector2 topLeft, float z, long ticks, int alpha,
                              Vector2 viewMin, Vector2 viewMax)
    {
        Vector2 reachMin = topLeft + new Vector2(ev.X * 16f - 4f, ev.Y * 16f - 16f) * z, reachMax = topLeft + new Vector2(ev.X * 16f + 20f, ev.Y * 16f + 16f) * z;
        if (reachMax.X <= viewMin.X || reachMax.Y <= viewMin.Y || reachMin.X >= viewMax.X || reachMin.Y >= viewMax.Y) return;
        if (scene.GameSprite(page, ticks) is not { } sprite) return;
        float x = ev.X * 16f + 8f - sprite.Width * 0.5f, y = ev.Y * 16f + 16f - sprite.Height;
        SpriteImage(dl, sprite, page, topLeft + new Vector2(x, y) * z, z, alpha);
    }

    public static void SpriteImage(ImDrawListPtr dl, Sprite sprite, EventPage page, Vector2 min, float z, int alpha) =>
        dl.AddImage(sprite.Texture.Ref, min, min + new Vector2(sprite.Width, sprite.Height) * z, sprite.Uv0, sprite.Uv1,
                    Faded(page.Translucent ? (uint)EventPage.TranslucentAlpha << 24 | 0xFFFFFFu : 0xFFFFFFFFu, alpha));

    public static float BoxInset(float z) => z >= 0.375f ? MathF.Max(1f, MathF.Round(2f * z)) : 0f;

    public static (int Num, int Den) EditorScale(float z)
    {
        int num = (int)MathF.Round(z * 2f), den = 4;
        while (den > 1 && num % 2 == 0) (num, den) = (num / 2, den / 2);
        return (num, den);
    }

    public static void SquareGrid(ImDrawListPtr dl, Vector2 topLeft, float tile, int tx0, int tx1, int ty0, int ty1)
    {
        int across = tx1 - tx0 + 2, down = ty1 - ty0 + 2;
        if (across < 2 || down < 2) return;
        uint dark = Rgba(0, 0, 0, 56), light = Rgba(255, 255, 255, 28);
        Span<float> xs = across <= 512 ? stackalloc float[across] : new float[across];
        Span<float> ys = down <= 512 ? stackalloc float[down] : new float[down];
        for (int i = 0; i < across; i++) xs[i] = Snap(topLeft + new Vector2((tx0 + i) * tile, 0f)).X;
        for (int j = 0; j < down; j++) ys[j] = Snap(topLeft + new Vector2(0f, (ty0 + j) * tile)).Y;
        foreach (float x in xs) Band(dl, new Vector2(x - 1f, ys[0] - 1f), new Vector2(x + 1f, ys[^1] + 1f), dark, light);
        foreach (float y in ys)
            for (int i = 0; i + 1 < across; i++) Band(dl, new Vector2(xs[i] + 1f, y - 1f), new Vector2(xs[i + 1] - 1f, y + 1f), dark, light);

        static void Band(ImDrawListPtr dl, Vector2 min, Vector2 max, uint dark, uint light)
        {
            dl.AddRectFilled(min, max, dark);
            dl.AddRectFilled(min, max, light);
        }
    }

    private static void EditorBox(ImDrawListPtr dl, MapScene scene, EventPage? page, Vector2 min, Vector2 max, bool framed, bool pictures, int num, int den, int alpha)
    {
        if (framed) dl.AddOutline(min - Vector2.One, max + Vector2.One, Faded(Rgba(0, 0, 0, 150), alpha));
        if (pictures && page != null && scene.EditorSprite(page, num, den) is { } sprite)
        {
            if (sprite.Backing != 0) dl.AddRectFilled(min, max, Faded(sprite.Backing, alpha));
            dl.AddImage(sprite.Texture.Ref, min, max, sprite.Uv0, sprite.Uv1, Faded(0xFFFFFFFFu, alpha));
        }
        else dl.AddRectFilled(min, max, Faded(TriggerColor(page, 56), alpha));
        dl.AddOutline(min, max, Faded(TriggerColor(page, 240), alpha));
    }

    public static (MapEvent Event, EventPage? Page)[] Shown(Map map, IPageState pages, bool editor, bool is2003) =>
        [.. map.Events.Values.OrderBy(ev => ev.Y).ThenBy(ev => ev.Id).Select(ev => (ev, editor ? ev.Pages.FirstOrDefault() : PageRules.Active(ev, pages, is2003)))];

    public static void EventBoxes(ImDrawListPtr dl, MapScene scene, IEnumerable<(MapEvent Event, EventPage? Page)> shown, Vector2 topLeft, float z,
                                  (int X0, int X1, int Y0, int Y1) squares, bool editor, bool marks, int alpha)
    {
        float tile = 16f * z, inset = BoxInset(z);
        var (num, den) = EditorScale(z);
        bool pictures = editor && tile >= 8f && num > 0;
        if (pictures) Sampling.Pixel(dl);
        foreach (var (ev, page) in shown)
        {
            if (ev.X < squares.X0 || ev.X > squares.X1 || ev.Y < squares.Y0 || ev.Y > squares.Y1) continue;
            Vector2 square = topLeft + new Vector2(ev.X, ev.Y) * tile;
            Vector2 min = square + new Vector2(inset), max = square + new Vector2(tile - inset);
            if (editor) EditorBox(dl, scene, page, min, max, inset >= 2f, pictures, num, den, alpha);
            else if (marks && tile >= 3f && (page == null || scene.DrawsNothing(page)))
            {
                dl.AddRectFilled(min, max, Faded(TriggerColor(page, page == null ? 26 : 46), alpha));
                dl.AddOutline(min, max, Faded(TriggerColor(page, page == null ? 110 : 200), alpha));
            }
        }
        if (pictures) Sampling.Smooth(dl);
    }

    public static void Graphic(ImDrawListPtr dl, MapScene? scene, EventPage page, Vector2 at, Vector2 box, long ticks)
    {
        dl.AddRectFilled(at, at + box, Rgba(0, 0, 0));
        if (scene?.GameSprite(page, ticks) is { } sprite)
        {
            float zoom = MathF.Max(1f, MathF.Min(PixelZoom(2f), MathF.Floor(MathF.Min(box.X / sprite.Width, box.Y / sprite.Height))));
            Sampling.Pixel(dl);
            SpriteImage(dl, sprite, page, Snap(at + (box - new Vector2(sprite.Width, sprite.Height) * zoom) * 0.5f), zoom, 255);
            Sampling.Smooth(dl);
        }
        dl.AddOutline(at, at + box, ImGui.GetColorU32(ImGuiCol.Border));
    }

    public static void EventCircle(ImDrawListPtr dl, Vector2 square, float z)
    {
        int stroke = Math.Max(1, (int)MathF.Round(z));
        float radius = MathF.Floor(5.5f * z);
        if (radius < stroke) return;
        uint color = Rgba(255, 255, 255, MapScene.SeeThroughAlpha);
        Vector2 middle = square + new Vector2(8f * z);
        // ImGui strokes a circle half a pixel inside the radius it is given.
        dl.AddCircle(middle, radius - stroke * 0.5f + 0.5f, color, 0, stroke);
        if (z < 1f) return;
        float wide = MathF.Round(4f * z), high = MathF.Round(6f * z), bar = Whole((high - stroke) * 0.5f);
        Vector2 e = Snap(middle - new Vector2(wide, high) * 0.5f);
        dl.AddRectFilled(e, e + new Vector2(wide, stroke), color);
        dl.AddRectFilled(e + new Vector2(0f, bar), e + new Vector2(wide, bar + stroke), color);
        dl.AddRectFilled(e + new Vector2(0f, high - stroke), e + new Vector2(wide, high), color);
        dl.AddRectFilled(e + new Vector2(0f, stroke), e + new Vector2(stroke, bar), color);
        dl.AddRectFilled(e + new Vector2(0f, bar + stroke), e + new Vector2(stroke, high - stroke), color);
    }

    public static uint Faded(uint color, int alpha) => color & 0xFFFFFFu | (color >> 24) * (uint)alpha / 255u << 24;

    public static void AreaFrame(ImDrawListPtr dl, Vector2 min, Vector2 max)
    {
        uint light = Rgba(255, 255, 128), dark = Rgba(32, 32, 32);
        dl.AddOutline(min, max, light);
        dl.AddOutline(min + Vector2.One, max - Vector2.One, dark);
        if (max.X - min.X < 12f || max.Y - min.Y < 12f) return;
        dl.AddOutline(min + new Vector2(4f), max - new Vector2(4f), light);
        dl.AddOutline(min + new Vector2(5f), max - new Vector2(5f), dark);
    }

    public readonly record struct RimSquare(int X, int Y, int Touches);

    private static readonly (int X, int Y)[] Around = [(-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (1, -1), (-1, 1), (1, 1)];

    public static RimSquare[] Rim(IReadOnlySet<(int X, int Y)> squares) =>
        [.. squares.SelectMany(at => Around.Select(step => (X: at.X + step.X, Y: at.Y + step.Y))).Where(at => !squares.Contains(at)).Distinct()
                   .Select(at => new RimSquare(at.X, at.Y, Around.Select((step, side) => squares.Contains((at.X + step.X, at.Y + step.Y)) ? 1 << side : 0).Sum()))];

    public static void SquaresFrame(ImDrawListPtr dl, Vector2 topLeft, float tile, IReadOnlySet<(int X, int Y)> squares, uint color) =>
        SquaresFrame(dl, topLeft, tile, Rim(squares), color, (int.MinValue, int.MaxValue, int.MinValue, int.MaxValue));

    public static void SquaresFrame(ImDrawListPtr dl, Vector2 topLeft, float tile, RimSquare[] rim, uint color, (int X0, int X1, int Y0, int Y1) seen)
    {
        foreach (var (x, y, touches) in rim)
        {
            if (x < seen.X0 || x > seen.X1 || y < seen.Y0 || y > seen.Y1) continue;
            Vector2 min = topLeft + new Vector2(x, y) * tile, max = min + new Vector2(tile);
            if (tile < 4f)
            {
                dl.AddRectFilled(min, max, color);
                continue;
            }
            bool Touches(int side) => (touches >> side & 1) != 0;
            bool left = Touches(0), right = Touches(1), up = Touches(2), down = Touches(3);
            float l = left ? min.X + 2f : min.X, r = right ? max.X - 2f : max.X, t = up ? min.Y + 2f : min.Y, b = down ? max.Y - 2f : max.Y;
            if (left) dl.AddRectFilled(min, new Vector2(l, max.Y), color);
            if (right) dl.AddRectFilled(new Vector2(r, min.Y), max, color);
            if (up) dl.AddRectFilled(new Vector2(l, min.Y), new Vector2(r, t), color);
            if (down) dl.AddRectFilled(new Vector2(l, b), new Vector2(r, max.Y), color);
            if (!left && !up && Touches(4)) dl.AddRectFilled(min, min + new Vector2(2f), color);
            if (!right && !up && Touches(5)) dl.AddRectFilled(new Vector2(max.X - 2f, min.Y), new Vector2(max.X, min.Y + 2f), color);
            if (!left && !down && Touches(6)) dl.AddRectFilled(new Vector2(min.X, max.Y - 2f), new Vector2(min.X + 2f, max.Y), color);
            if (!right && !down && Touches(7)) dl.AddRectFilled(max - new Vector2(2f), max, color);
        }
    }

    private const double FlashSeconds = 2.5;

    public static bool Flash(ImDrawListPtr dl, Vector2 min, Vector2 max, double since)
    {
        double age = ImGui.GetTime() - since;
        if (age > FlashSeconds) return false;
        int alpha = (int)(200 * (0.5 + 0.5 * Math.Cos(age * 9.0)) * (1.0 - age / FlashSeconds));
        dl.AddOutline(min - new Vector2(3f), max + new Vector2(3f), Rgba(255, 240, 120, Math.Clamp(alpha + 40, 0, 255)), 3f);
        return true;
    }

    public static uint TriggerColor(EventPage? page, int alpha) => page?.Trigger switch
    {
        null => Rgba(150, 150, 150, alpha),
        0 => Rgba(90, 210, 120, alpha),
        1 => Rgba(96, 170, 255, alpha),
        2 => Rgba(90, 210, 210, alpha),
        3 => Rgba(255, 96, 96, alpha),
        _ => Rgba(255, 176, 80, alpha),
    };

    public static void ViewLine(ImDrawListPtr dl, Vector2 origin, float high, uint color, string text, ReadOnlySpan<(Vector2 Min, Vector2 Max)> covers)
    {
        Vector2 pad = new(MathF.Round(Em(0.3f)), MathF.Round(Em(0.18f))), box = ImGui.CalcTextSize(text) + pad * 2f;
        float top = origin.Y + (high > 0f ? high - pad.X - box.Y : pad.X);
        Vector2 min = Snap(new Vector2(PanePlace.Uncovered(origin.X, pad.X, top, top + box.Y, covers), top));
        dl.AddRectFilled(min, min + box, Rgba(10, 11, 14), pad.Y);
        dl.AddText(min + pad, color, text);
    }

    public static void ViewNote(ImDrawListPtr dl, Vector2 origin, uint color, string text, ReadOnlySpan<(Vector2 Min, Vector2 Max)> covers = default) =>
        ViewLine(dl, origin, 0f, color, text, covers);
}
