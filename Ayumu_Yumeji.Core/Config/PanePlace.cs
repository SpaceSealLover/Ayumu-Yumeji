using System.Numerics;

namespace Ayumu_Yumeji.Config;

internal readonly record struct PanePlace(float Across, float Down, float Width, float Height)
{
    public bool Placed => Width > 0f && Height > 0f;

    public static PanePlace Freed(bool right, float width, Vector2 min, Vector2 max, float em) =>
        new(right ? 0.85f : 0.15f, 0.5f, MathF.Max(width * 1.5f / em, 30f), Room(min, max).Room.Y * 0.5f / em);

    public (Vector2 At, Vector2 Size) In(Vector2 min, Vector2 max, float em, Vector2 least)
    {
        var (low, room) = Room(min, max);
        Vector2 size = Vector2.Min(Vector2.Max(Round(new Vector2(Width, Height) * em), Ceiling(least)), room);
        Vector2 along = new(Math.Clamp(Across, 0f, 1f), Math.Clamp(Down, 0f, 1f));
        return (low + Round((room - size) * along), size);
    }

    public PanePlace Moved(Vector2 at, Vector2 size, Vector2 min, Vector2 max)
    {
        var (low, room) = Room(min, max);
        Vector2 free = room - size;
        return this with
        {
            Across = free.X > 0f ? Math.Clamp((at.X - low.X) / free.X, 0f, 1f) : Across,
            Down = free.Y > 0f ? Math.Clamp((at.Y - low.Y) / free.Y, 0f, 1f) : Down,
        };
    }

    public PanePlace Resized(Vector2 at, Vector2 size, Vector2 min, Vector2 max, float em) =>
        Moved(at, size, min, max) with { Width = size.X / em, Height = size.Y / em };

    public static (Vector2 Least, Vector2 Most) Reach(Vector2 at, Vector2 size, Vector2 min, Vector2 max, Vector2 least, Vector2 pulled)
    {
        var (low, room) = Room(min, max);
        Vector2 most = new(Along(at.X - low.X, size.X, room.X, pulled.X), Along(at.Y - low.Y, size.Y, room.Y, pulled.Y));
        return (Vector2.Min(Ceiling(least), most), most);
    }

    public static float Uncovered(float edge, float gap, float top, float bottom, ReadOnlySpan<(Vector2 Min, Vector2 Max)> covers)
    {
        for (bool moved = true; moved;)
        {
            moved = false;
            foreach (var (min, max) in covers)
                if (max.X > min.X && max.Y > min.Y && min.X <= edge + gap && max.X > edge && min.Y < bottom && max.Y > top)
                    (edge, moved) = (max.X, true);
        }
        return edge + gap;
    }

    private static float Along(float at, float size, float room, float pulled) =>
        pulled > 0f ? room - at : pulled < 0f ? at + size : room;

    private static (Vector2 Low, Vector2 Room) Room(Vector2 min, Vector2 max)
    {
        Vector2 low = Ceiling(min);
        return (low, Vector2.Max(new Vector2(MathF.Floor(max.X), MathF.Floor(max.Y)) - low, Vector2.Zero));
    }

    private static Vector2 Ceiling(Vector2 v) => new(MathF.Ceiling(v.X), MathF.Ceiling(v.Y));

    private static Vector2 Round(Vector2 v) => new(MathF.Round(v.X), MathF.Round(v.Y));
}
