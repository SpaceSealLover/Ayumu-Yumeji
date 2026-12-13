using System.Globalization;
using System.Numerics;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal sealed class UiScript
{
    private readonly record struct Beat(Vector2? Move = null, int Button = -1, bool Down = false, ImGuiKey Key = ImGuiKey.None, bool KeyDown = false,
                                        string? Text = null, float Wheel = 0f, double Wait = 0, string? Shot = null);

    private static readonly Beat Idle = new(Button: -1);
    private readonly Queue<Beat> _beats = [];
    private Vector2 _at = new(-1f, -1f);
    private double _waitUntil;

    public bool Done => _beats.Count == 0;

    private UiScript() { }

    public static UiScript? Read(string script, out string problem)
    {
        var read = new UiScript();
        string[] steps = script.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (int index = 0; index < steps.Length; index++)
        {
            if (read.Add(steps[index]) is not { } why) continue;
            problem = $"Step {index + 1} of the --do script ({steps[index]}) can't run: {why}";
            return null;
        }
        problem = "";
        return read;
    }

    private string? Add(string raw)
    {
        int colon = raw.IndexOf(':');
        string what = colon < 0 ? raw : raw[..colon], rest = colon < 0 ? "" : raw[(colon + 1)..];
        int needs = what switch { "move" or "click" or "rclick" or "mclick" or "dclick" or "sclick" or "cclick" => 2, "drag" => 4, "wheel" or "wait" => 1, _ => 0 };
        string[] parts = needs == 0 ? [] : rest.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != needs) return $"it needs {needs} number{(needs == 1 ? "" : "s")} after the colon.";
        float[] n = new float[needs];
        for (int i = 0; i < needs; i++)
            if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i])) return $"{parts[i]} is not a number.";
        switch (what)
        {
            case "move": _beats.Enqueue(new Beat(Move: new Vector2(n[0], n[1]))); break;
            case "click": Click(new Vector2(n[0], n[1]), 0, 1); break;
            case "rclick": Click(new Vector2(n[0], n[1]), 1, 1); break;
            case "mclick": Click(new Vector2(n[0], n[1]), 2, 1); break;
            case "dclick": Click(new Vector2(n[0], n[1]), 0, 2); break;
            case "sclick": Click(new Vector2(n[0], n[1]), 0, 1, ImGuiKey.ModShift); break;
            case "cclick": Click(new Vector2(n[0], n[1]), 0, 1, ImGuiKey.ModCtrl); break;
            case "drag":
                Vector2 from = new(n[0], n[1]), to = new(n[2], n[3]);
                _beats.Enqueue(new Beat(Move: from));
                _beats.Enqueue(new Beat(Button: 0, Down: true));
                for (int i = 1; i <= 12; i++) _beats.Enqueue(new Beat(Move: Vector2.Lerp(from, to, i / 12f)));
                _beats.Enqueue(new Beat(Button: 0, Down: false));
                break;
            case "wheel": _beats.Enqueue(new Beat(Wheel: n[0])); break;
            case "text": _beats.Enqueue(new Beat(Text: rest)); break;
            case "key":
                string[] keys = rest.Split('+');
                var mods = new List<ImGuiKey>();
                foreach (string mod in keys[..^1])
                {
                    if (mod is not ("Ctrl" or "Shift" or "Alt")) return $"{mod} can't come before +, only Ctrl, Shift and Alt can.";
                    mods.Add(mod switch { "Ctrl" => ImGuiKey.ModCtrl, "Shift" => ImGuiKey.ModShift, _ => ImGuiKey.ModAlt });
                }
                string name = keys[^1];
                if (name.Length == 0) return "it needs a key name after the colon.";
                if (char.IsAsciiDigit(name[0]) || !Enum.TryParse(name, out ImGuiKey key) || !Enum.IsDefined(key) || key == ImGuiKey.None)
                    return $"there is no key called {name}. Keys use ImGui's names, such as UpArrow, Enter, Escape, F1 or A.";
                foreach (var mod in mods) _beats.Enqueue(new Beat(Key: mod, KeyDown: true));
                _beats.Enqueue(new Beat(Key: key, KeyDown: true));
                _beats.Enqueue(new Beat(Key: key, KeyDown: false));
                foreach (var mod in mods) _beats.Enqueue(new Beat(Key: mod, KeyDown: false));
                break;
            case "wait": _beats.Enqueue(new Beat(Wait: n[0])); break;
            case "shot" or "pick" when rest.Length == 0: return "it needs a file path after the colon.";
            case "shot": _beats.Enqueue(new Beat(Shot: rest)); break;
            case "pick": NativeDialogs.Scripted.Enqueue(rest); break;
            default: return $"there is no step called {what}. The steps are move, click, rclick, mclick, dclick, sclick, cclick, drag, wheel, text, key, wait, shot and pick.";
        }
        for (int i = 0; i < 3; i++) _beats.Enqueue(Idle);
        return null;
    }

    private void Click(Vector2 at, int button, int times, ImGuiKey held = ImGuiKey.None)
    {
        _beats.Enqueue(new Beat(Move: at));
        _beats.Enqueue(Idle);
        if (held != ImGuiKey.None) _beats.Enqueue(new Beat(Key: held, KeyDown: true));
        for (int i = 0; i < times; i++)
        {
            _beats.Enqueue(new Beat(Button: button, Down: true));
            _beats.Enqueue(new Beat(Button: button, Down: false));
        }
        if (held != ImGuiKey.None) _beats.Enqueue(new Beat(Key: held, KeyDown: false));
    }

    public string? Play(ImGuiIOPtr io, double now)
    {
        if (_at.X >= 0f) io.AddMousePosEvent(_at.X, _at.Y);
        if (_beats.Count == 0 || now < _waitUntil) return null;
        var beat = _beats.Dequeue();
        if (beat.Move is { } to)
        {
            _at = to;
            io.AddMousePosEvent(to.X, to.Y);
        }
        if (beat.Button >= 0) io.AddMouseButtonEvent(beat.Button, beat.Down);
        if (beat.Key != ImGuiKey.None) io.AddKeyEvent(beat.Key, beat.KeyDown);
        if (beat.Text != null) io.AddInputCharactersUTF8(beat.Text);
        if (beat.Wheel != 0f) io.AddMouseWheelEvent(0f, beat.Wheel);
        if (beat.Wait > 0) _waitUntil = now + beat.Wait;
        return beat.Shot;
    }
}
