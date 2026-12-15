using System.Numerics;
using System.Text;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed unsafe class ScriptBox
{
    private const int Capacity = 1 << 22, Settle = 4;

    private readonly ImGuiInputTextCallback _track;
    private readonly List<ScriptSpan> _spans = [];
    private readonly List<int> _starts = [0];
    private readonly List<string> _numbers = [];
    private string? _indexed = "";
    private int _cursorLine = -1, _cursorColumn, _first = -1, _last = -1, _goTo = -1, _goToFrame, _activeFrame = -2;
    private (int First, int Last, string Lines)? _splice;
    private bool _focus, _active, _helpOn;
    private string? _helpLine;
    private ScriptHelp? _help;
    private Vector2 _below, _helpSize;

    public ScriptBox() => _track = Track;

    public bool Active => _active;

    public (int First, int Last)? Selection => _activeFrame >= ImGui.GetFrameCount() - 1 && _first >= 0 ? (_first, _last) : null;

    public int Count(string text)
    {
        Index(text);
        return _starts.Count;
    }

    public string Line(string text, int line)
    {
        Index(text);
        return text[_starts[line]..End(text, line)];
    }

    public void GoTo(int line) => (_goTo, _goToFrame, _focus) = (line, ImGui.GetFrameCount(), true);

    public void Splice(ref string text, int first, int last, string lines)
    {
        if (_active)
        {
            _splice = (first, last, lines);
            return;
        }
        Index(text);
        text = string.Concat(text.AsSpan(0, _starts[first]), lines, text.AsSpan(End(text, last)));
    }

    public void Draw(string id, ref string text, Vector2 frame, bool readOnly, IReadOnlyDictionary<int, CommandProblem> marks, Func<string, ScriptHelp?> help)
    {
        var style = ImGui.GetStyle();
        Index(text);
        float numbers = ImGui.CalcTextSize("0").X * (Math.Max(3, _starts.Count.ToString().Length) + 0.5f), border = style.ChildBorderSize;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        bool shown = ImGui.BeginChild(id, frame, ImGuiChildFlags.Borders, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        ImGui.PopStyleVar();
        if (shown)
        {
            var size = ImGui.GetWindowSize();
            var pad = new Vector2(style.FramePadding.X, MathF.Max(0f, style.WindowPadding.Y - border));
            float left = MathF.Round(style.WindowPadding.X + numbers + style.ItemSpacing.X - pad.X);
            ImGui.SetCursorPos(new Vector2(left, border));
            if (_focus)
            {
                ImGui.SetKeyboardFocusHere();
                _focus = false;
            }
            uint input = ImGui.GetID("##text");
            bool leave = _active && ImGui.IsKeyPressed(ImGuiKey.Escape, false);
            if (leave) ImGuiP.SetKeyOwner(ImGuiKey.Escape, ImGui.GetID("##leave"), (ImGuiInputFlags)ImGuiInputFlagsPrivate.LockThisFrame);
            var ink = style.Colors[(int)ImGuiCol.Text];
            ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, pad);
            ImGui.PushStyleColor(ImGuiCol.FrameBg, 0u);
            ImGui.PushStyleColor(ImGuiCol.Text, ink with { W = 0f });
            ImGui.InputTextMultiline("##text", ref text, Capacity, new Vector2(MathF.Max(1f, size.X - left - border), MathF.Max(1f, size.Y - border * 2f)),
                (_goTo >= 0 && !_active ? ImGuiInputTextFlags.None : ImGuiInputTextFlags.AllowTabInput) | ImGuiInputTextFlags.CallbackAlways |
                (readOnly ? ImGuiInputTextFlags.ReadOnly : ImGuiInputTextFlags.None), _track);
            ImGui.PopStyleColor(2);
            ImGui.PopStyleVar();
            _active = ImGui.IsItemActive();
            if (_active && leave)
            {
                ImGuiP.ClearActiveID();
                _active = false;
            }
            if (_active) _activeFrame = ImGui.GetFrameCount();
            if (_splice is var (first, last, lines))
            {
                _splice = null;
                Index(text);
                text = string.Concat(text.AsSpan(0, _starts[first]), lines, text.AsSpan(End(text, last)));
            }
            if (_goTo >= 0 && ImGui.GetFrameCount() - _goToFrame > Settle) _goTo = -1;
            Index(text);
            if (Box(input) is { IsNull: false } box) Paint(box, input, text, pad, numbers, marks);
        }
        ImGui.EndChild();
        if (_active && ImGui.IsKeyPressed(ImGuiKey.F1, false)) _helpOn = !_helpOn;
        if (_helpOn && _active && _cursorLine >= 0 && _cursorLine < _starts.Count) DrawHelp(Line(text, _cursorLine), help);
    }

    private void DrawHelp(string line, Func<string, ScriptHelp?> help)
    {
        if (line != _helpLine) (_helpLine, _help) = (line, help(line));
        if (_help is not { } shown) return;
        var viewport = ImGui.GetMainViewport();
        var at = _below;
        float right = viewport.WorkPos.X + viewport.WorkSize.X, bottom = viewport.WorkPos.Y + viewport.WorkSize.Y;
        at.X = MathF.Max(viewport.WorkPos.X, MathF.Min(at.X, right - _helpSize.X));
        bool above = at.Y + _helpSize.Y > bottom;
        ImGui.SetNextWindowPos(above ? at with { Y = at.Y - ImGui.GetFontSize() } : at, ImGuiCond.Always, new Vector2(0f, above ? 1f : 0f));
        if (!UI.BeginPanel("##tkcodehelp"))
        {
            ImGui.End();
            return;
        }
        ImGui.TextUnformatted(shown.Title);
        if (shown.Fields.Count > 0 && ImGui.BeginTable("##fields", 3, ImGuiTableFlags.SizingFixedFit))
        {
            foreach (var field in shown.Fields)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - TextWidth(field.Place));
                ColoredText(PrefixGray, field.Place);
                ImGui.TableNextColumn();
                ColoredText(Gray, field.Label);
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(field.Value);
            }
            ImGui.EndTable();
        }
        _helpSize = ImGui.GetWindowSize();
        ImGui.End();
    }

    private static ImGuiWindowPtr Box(uint input)
    {
        var children = ImGuiP.GetCurrentWindow().DC.ChildWindows;
        for (int i = 0; i < children.Size; i++)
            if (children[i].ChildId == input) return children[i];
        return default;
    }

    private void Paint(ImGuiWindowPtr box, uint input, string text, Vector2 pad, float numbers, IReadOnlyDictionary<int, CommandProblem> marks)
    {
        var style = ImGui.GetStyle();
        float font = ImGui.GetFontSize();
        var baked = ImGui.GetFontBaked();
        float scale = font / baked.Size;
        var state = ImGuiP.GetInputTextState(input);
        uint active = ImGuiP.GetActiveID();
        bool typing = !state.IsNull && active == input;
        bool live = typing || (!state.IsNull && active == ImGuiP.GetWindowScrollbarID(box, ImGuiAxis.Y));
        float originX = box.Pos.X + pad.X - (live ? state.Scroll.X : 0f), originY = box.Pos.Y + pad.Y - box.Scroll.Y;
        float x0 = MathF.Truncate(originX), y0 = MathF.Truncate(originY);
        Vector2 min = box.InnerClipRect.Min, max = box.InnerClipRect.Max;
        int first = Math.Max(0, (int)MathF.Floor((min.Y - y0) / font)), last = Math.Min(_starts.Count - 1, (int)MathF.Floor((max.Y - y0) / font));

        var list = box.DrawList;
        uint plain = ImGui.GetColorU32(ImGuiCol.Text);
        list.PushClipRect(min, max, false);
        for (int line = first; line <= last; line++)
        {
            string row = text[_starts[line]..End(text, line)];
            float y = y0 + line * font;
            CommandScript.Parts(row, _spans);
            if (_spans is [{ Part: ScriptPart.Spelled }, ..])
            {
                Run(list, baked, scale, x0, y, row, ImGui.GetColorU32(Theme.ScriptCode), min.X, max.X);
                continue;
            }
            float x = x0;
            int at = 0;
            foreach (var span in _spans)
            {
                if (x > max.X) break;
                if (span.Start > at) x = Run(list, baked, scale, x, y, row.AsSpan(at, span.Start - at), plain, min.X, max.X);
                x = Run(list, baked, scale, x, y, row.AsSpan(span.Start, span.Length), Color(span, plain), min.X, max.X);
                at = span.Start + span.Length;
            }
            if (at < row.Length && x <= max.X) Run(list, baked, scale, x, y, row.AsSpan(at), plain, min.X, max.X);
        }

        _below = new Vector2(box.Pos.X + pad.X, MathF.Truncate(originY + (Math.Max(0, _cursorLine) + 1) * font));
        if (typing && _cursorLine >= 0 && _cursorLine < _starts.Count)
        {
            float anim = state.CursorAnim;
            if (!ImGui.GetIO().ConfigInputTextCursorBlink || anim <= 0f || anim % 1.2f <= 0.8f)
            {
                string row = text[_starts[_cursorLine]..End(text, _cursorLine)];
                float x = MathF.Truncate(originX + Run(default, baked, scale, 0f, 0f, row.AsSpan(0, Math.Min(_cursorColumn, row.Length)), 0u, 0f, 0f));
                float y = MathF.Truncate(originY + (_cursorLine + 1) * font);
                list.AddLine(new Vector2(x, y - font + 0.5f), new Vector2(x, y - 1.5f), ImGui.GetColorU32(ImGuiCol.InputTextCursor), 1f);
            }
        }
        list.PopClipRect();

        var gutter = ImGui.GetWindowDrawList();
        var frame = ImGui.GetWindowPos();
        float right = frame.X + style.WindowPadding.X + numbers;
        gutter.PushClipRect(new Vector2(frame.X, min.Y), new Vector2(box.Pos.X, max.Y), true);
        for (int line = first; line <= last; line++)
        {
            while (_numbers.Count <= line) _numbers.Add((_numbers.Count + 1).ToString());
            string number = _numbers[line];
            var color = marks.TryGetValue(line, out var mark) ? mark.Error ? Red : Yellow : PrefixGray;
            Run(gutter, baked, scale, MathF.Truncate(right - ImGui.CalcTextSize(number).X), y0 + line * font, number, ImGui.GetColorU32(color), frame.X, box.Pos.X);
        }
        gutter.PopClipRect();

        if (!ImGui.IsWindowHovered()) return;
        var mouse = ImGui.GetMousePos();
        if (mouse.X >= box.Pos.X || mouse.Y < min.Y || mouse.Y >= max.Y) return;
        if (marks.TryGetValue((int)MathF.Floor((mouse.Y - y0) / font), out var shown)) WrappedTooltip(shown.Text);
        if (box.ScrollMax.Y <= 0f) return;
        ImGuiP.SetKeyOwner(ImGuiKey.MouseWheelY, ImGui.GetID("##numbers"), ImGuiInputFlags.None);
        float wheel = ImGui.GetIO().MouseWheel;
        if (wheel != 0f) ImGuiP.SetScrollY(box, box.Scroll.Y - wheel * MathF.Truncate(MathF.Min(5f * font, (box.InnerRect.Max.Y - box.InnerRect.Min.Y) * 0.67f)));
    }

    private static uint Color(ScriptSpan span, uint plain) => span.Part switch
    {
        ScriptPart.Command => ImGui.GetColorU32(CommandListView.Color(CommandText.Kind(span.Code))),
        ScriptPart.Text => ImGui.GetColorU32(Theme.ScriptText),
        ScriptPart.Number => ImGui.GetColorU32(Theme.ScriptNumber),
        ScriptPart.Sign => ImGui.GetColorU32(Theme.ScriptSign),
        ScriptPart.Generator => ImGui.GetColorU32(Theme.ScriptGenerator),
        _ => plain,
    };

    private static float Run(ImDrawListPtr list, ImFontBakedPtr baked, float scale, float x, float y, ReadOnlySpan<char> text, uint color, float left, float right)
    {
        for (int i = 0; i < text.Length; i++)
        {
            uint c = text[i];
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) c = (uint)char.ConvertToUtf32(text[i], text[++i]);
            else if (char.IsSurrogate(text[i])) c = 0xFFFD;
            if (c == '\r') continue;
            var glyph = baked.FindGlyph(c);
            if (!list.IsNull && glyph->Visible != 0)
            {
                float x1 = x + glyph->X0 * scale, x2 = x + glyph->X1 * scale;
                if (x1 <= right && x2 >= left)
                {
                    list.PrimReserve(6, 4);
                    list.PrimRectUV(new Vector2(x1, y + glyph->Y0 * scale), new Vector2(x2, y + glyph->Y1 * scale), new Vector2(glyph->U0, glyph->V0),
                        new Vector2(glyph->U1, glyph->V1), glyph->Colored != 0 ? color | 0x00FFFFFFu : color);
                }
            }
            x += glyph->AdvanceX * scale;
        }
        return x;
    }

    private int Track(ImGuiInputTextCallbackData* data)
    {
        var call = new ImGuiInputTextCallbackDataPtr(data);
        if (_splice is var (first, last, lines))
        {
            _splice = null;
            var held = new ReadOnlySpan<byte>(data->Buf, data->BufTextLen);
            int start = LineByte(held, first), end = last + 1 < held.Count((byte)'\n') + 1 ? LineByte(held, last + 1) - 1 : held.Length;
            call.DeleteChars(start, end - start);
            call.InsertChars(start, lines);
            int after = start + Encoding.UTF8.GetByteCount(lines);
            call.SelectionStart = start;
            call.SelectionEnd = after;
            call.CursorPos = after;
        }
        var bytes = new ReadOnlySpan<byte>(data->Buf, data->BufTextLen);
        if (_goTo >= 0)
        {
            if (ImGui.GetFrameCount() - _goToFrame <= Settle) call.CursorPos = call.SelectionStart = call.SelectionEnd = LineByte(bytes, _goTo);
            _goTo = -1;
        }
        int cursor = Math.Clamp(data->CursorPos, 0, bytes.Length);
        _cursorLine = bytes[..cursor].Count((byte)'\n');
        int from = bytes[..cursor].LastIndexOf((byte)'\n') + 1;
        _cursorColumn = Encoding.UTF8.GetCharCount(bytes[from..cursor]);
        int low = Math.Clamp(Math.Min(data->SelectionStart, data->SelectionEnd), 0, bytes.Length), high = Math.Clamp(Math.Max(data->SelectionStart, data->SelectionEnd), 0, bytes.Length);
        if (low == high) (_first, _last) = (-1, -1);
        else
        {
            _first = bytes[..low].Count((byte)'\n');
            _last = bytes[..high].Count((byte)'\n') - (bytes[high - 1] == (byte)'\n' ? 1 : 0);
        }
        return 0;
    }

    private static int LineByte(ReadOnlySpan<byte> bytes, int line)
    {
        int at = 0;
        for (int i = 0; i < line; i++)
        {
            int next = bytes[at..].IndexOf((byte)'\n');
            if (next < 0) return bytes.Length;
            at += next + 1;
        }
        return at;
    }

    private int End(string text, int line) => line + 1 < _starts.Count ? _starts[line + 1] - 1 : text.Length;

    private void Index(string text)
    {
        if (ReferenceEquals(text, _indexed)) return;
        _indexed = text;
        _starts.Clear();
        _starts.Add(0);
        for (int at = text.IndexOf('\n'); at >= 0; at = text.IndexOf('\n', at + 1)) _starts.Add(at + 1);
    }
}
