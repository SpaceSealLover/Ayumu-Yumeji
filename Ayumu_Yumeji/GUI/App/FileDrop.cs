using System.Numerics;

namespace Ayumu_Yumeji.GUI;

internal static class FileDrop
{
    private static (string Path, Vector2 At)? _dropped;

    public static void Clear() => _dropped = null;

    public static void Set(string path, Vector2 at) => _dropped = (path, at);

    public static bool Take(Vector2 min, Vector2 max, out string path)
    {
        path = "";
        if (_dropped is not { } drop || drop.At.X < min.X || drop.At.Y < min.Y || drop.At.X >= max.X || drop.At.Y >= max.Y) return false;
        (path, _dropped) = (drop.Path, null);
        return true;
    }
}
