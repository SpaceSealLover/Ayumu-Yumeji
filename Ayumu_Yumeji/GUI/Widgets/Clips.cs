using System.Runtime.InteropServices;
using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal static class Clips
{
    private static uint _read = uint.MaxValue;
    private static long _macChangeCount = long.MinValue;
    private static string? _text;
    private static Clip? _held;
    private static readonly Dictionary<string, (Clip Of, object? Read)> Typed = [];

    public static T? Held<T>(string kind, Func<Clip, T?> read) where T : class
    {
        bool changed;
        if (OperatingSystem.IsWindows())
        {
            uint count = GetClipboardSequenceNumber();
            changed = count != _read;
            _read = count;
        }
        else if (OperatingSystem.IsMacOS())
        {
            long count = MacClipboardChangeCount();
            changed = count != _macChangeCount;
            _macChangeCount = count;
        }
        else changed = true;

        if (changed && ImGui.GetClipboardTextS() is { Length: > 0 } text && text != _text)
            (_text, _held) = (text, Clip.Of(text));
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

    private static nint _pasteboardClass, _selGeneralPasteboard, _selChangeCount;

    [DllImport("/usr/lib/libobjc.dylib")]
    private static extern nint objc_getClass(string name);

    [DllImport("/usr/lib/libobjc.dylib")]
    private static extern nint sel_registerName(string name);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern nint objc_msgSend_nint(nint receiver, nint selector);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern long objc_msgSend_long(nint receiver, nint selector);

    private static long MacClipboardChangeCount()
    {
        if (_pasteboardClass == 0)
        {
            _pasteboardClass = objc_getClass("NSPasteboard");
            _selGeneralPasteboard = sel_registerName("generalPasteboard");
            _selChangeCount = sel_registerName("changeCount");
        }
        nint pasteboard = objc_msgSend_nint(_pasteboardClass, _selGeneralPasteboard);
        return pasteboard != 0 ? objc_msgSend_long(pasteboard, _selChangeCount) : 0;
    }
}
