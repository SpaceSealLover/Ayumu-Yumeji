using System.Diagnostics.CodeAnalysis;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class Asks
{
    private readonly Dictionary<Type, object> _held = [];

    public void Put<T>(T ask) where T : notnull => _held[typeof(T)] = ask;

    public bool Take<T>([MaybeNullWhen(false)] out T ask) where T : notnull
    {
        if (_held.Remove(typeof(T), out object? held))
        {
            ask = (T)held;
            return true;
        }
        ask = default;
        return false;
    }

    public bool Peek<T>([MaybeNullWhen(false)] out T ask) where T : notnull
    {
        bool held = _held.TryGetValue(typeof(T), out object? value);
        ask = held ? (T)value! : default;
        return held;
    }

    public void Clear() => _held.Clear();
}

internal readonly record struct TabAsk(string Title);
internal readonly record struct SearchAsk(string Text);
internal readonly record struct RecordAsk(DbSection Section, int Id);
internal readonly record struct ExplorerAsk(int Select, int From, bool OnlyRoutes);
internal readonly record struct ScanAsk;
internal readonly record struct ZoomAsk(float Zoom);
internal readonly record struct PaneAsk(string Pane);
internal readonly record struct SectionAsk(string Key);
internal readonly record struct CommandAsk(int Line);
