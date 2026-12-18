using System.Runtime.InteropServices;
using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal static class Clips
{
    private static uint _read = uint.MaxValue;
    private static string? _text;
    private static Clip? _held;
    private static readonly Dictionary<string, (Clip Of, object? Read)> Typed = [];

    public static T? Held<T>(string kind, Func<Clip, T?> read) where T : class
    {
        uint count = GetClipboardSequenceNumber();
        if (count != _read)
        {
            _read = count;
            if (ImGui.GetClipboardTextS() is { Length: > 0 } text && text != _text) (_text, _held) = (text, Clip.Of(text));
        }
        if (_held is not { } clip || clip.Kind != kind) return null;
        if (Typed.TryGetValue(kind, out var kept) && ReferenceEquals(kept.Of, clip)) return (T?)kept.Read;
        var typed = read(clip);
        Typed[kind] = (clip, typed);
        return typed;
    }

    public static void Put(Clip clip)
    {
        (_held, _text) = (clip, clip.Text());
        ImGui.SetClipboardText(_text);
    }

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();
}
