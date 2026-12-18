using System.Numerics;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal enum LineMark { None, Added, Removed, Changed }

internal sealed class ListPair
{
    private readonly Dictionary<object, Vector2> _given = [];
    private Vector2 _at;
    private int _reveal = -1;

    public void Reveal(int row) => _reveal = row;

    public void Scroll(object list, float rowHeight)
    {
        if (_reveal >= 0)
        {
            _at = new Vector2(0f, MathF.Max(0f, (_reveal - 2) * rowHeight));
            _reveal = -1;
            _given.Clear();
        }
        Vector2 now = new(ImGui.GetScrollX(), ImGui.GetScrollY()), most = new(ImGui.GetScrollMaxX(), ImGui.GetScrollMaxY());
        if (_given.TryGetValue(list, out var given) && Apart(now, Vector2.Min(given, most))) _at = now;
        else if (Apart(now, Vector2.Min(_at, most)))
        {
            ImGui.SetScrollX(_at.X);
            ImGui.SetScrollY(_at.Y);
        }
        _given[list] = _at;
    }

    private static bool Apart(Vector2 a, Vector2 b) => MathF.Abs(a.X - b.X) > 1f || MathF.Abs(a.Y - b.Y) > 1f;
}
