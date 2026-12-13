using System.Numerics;
using System.Text;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;


internal sealed partial class MainWindow
{
    private readonly record struct LogLine(string Level, List<(Vector4 Color, string Text)> Segments);

    private readonly record struct LogRow(string Prefix, Vector4 PrefixColor, float Indent,
                                          List<(Vector4 Color, string Text)> Segments);

    private readonly System.Collections.Concurrent.ConcurrentQueue<(string lvl, string msg)> _incoming = new();
    private readonly List<LogLine> _lines = [];
    private const int MaxLines = 4000;

    private int _queued;
    private const int LinesPerFrame = 250;
    private bool _autoScroll = true;
    private bool _newLinesThisFrame;
    private bool _logWasHidden;

    private readonly List<LogRow> _rows = [];
    private float _rowsWidth;
    private int _rowsLines;
    private const float LevelGap = 6f;

    private void OnLineLogged(string lvl, string msg)
    {
        _incoming.Enqueue((lvl, msg));
        if (Interlocked.Increment(ref _queued) > MaxLines && _incoming.TryDequeue(out _))
            Interlocked.Decrement(ref _queued);
    }



    private void DrainLog()
    {
        _newLinesThisFrame = false;
        for (int read = 0; read < LinesPerFrame && _incoming.TryDequeue(out var item); read++)
        {
            Interlocked.Decrement(ref _queued);
            _lines.Add(new LogLine(item.lvl, ParseAnsi(item.msg, Gray)));
            _newLinesThisFrame = true;
        }
        if (_lines.Count > MaxLines)
        {
            int drop = _lines.Count - MaxLines;
            _lines.RemoveRange(0, drop);
            DropRows(drop);
            _rowsLines = Math.Max(0, _rowsLines - drop);
        }
    }


    private void ClearLog()
    {
        _lines.Clear();
        _rows.Clear();
        _rowsLines = 0;
    }


    private void DropRows(int lines)
    {
        int end = 0;
        for (int line = 0; line < lines && end < _rows.Count; line++)
        {
            end++;
            while (end < _rows.Count && _rows[end].Prefix.Length == 0) end++;
        }
        _rows.RemoveRange(0, end);
    }


    private void SyncRows(float width)
    {
        if (width < 64f) return;
        if (width != _rowsWidth)
        {
            _rows.Clear();
            _rowsLines = 0;
            _rowsWidth = width;
        }
        for (; _rowsLines < _lines.Count; _rowsLines++)
            WrapLine(_lines[_rowsLines], width, _rows);
    }


    private static void WrapLine(LogLine line, float width, List<LogRow> rows)
    {
        var (levelColor, levelText) = LevelStyle(line.Level);
        float indent = ImGui.CalcTextSize(levelText).X + LevelGap;
        float avail = MathF.Max(width - indent, 1f);

        var row = new List<(Vector4 Color, string Text)>();
        float used = 0f;
        bool first = true;

        void Break()
        {
            rows.Add(new LogRow(first ? levelText : "", levelColor, indent, row));
            row = [];
            used = 0f;
            first = false;
        }

        foreach (var (color, segment) in line.Segments)
        for (int start = 0; start >= 0;)
        {
            int end = segment.IndexOf('\n', start);
            string text = (end < 0 ? segment[start..] : segment[start..end]).TrimEnd('\r');
            if (start > 0) Break();
            start = end < 0 ? -1 : end + 1;
            string rest = text.Length == 0 ? " " : text;
            while (rest.Length > 0)
            {
                float restW = ImGui.CalcTextSize(rest).X;
                if (used + restW <= avail)
                {
                    row.Add((color, rest));
                    used += restW;
                    break;
                }

                int fit = FitLength(rest, avail - used);
                int cut = fit > 0 ? rest.LastIndexOf(' ', fit - 1) + 1 : 0;
                if (cut == 0)
                {
                    if (row.Count > 0) { Break(); continue; }
                    cut = Math.Max(fit, 1);
                    if (cut < rest.Length && char.IsHighSurrogate(rest[cut - 1])) cut++;
                }
                row.Add((color, rest[..cut]));
                rest = rest[cut..];
                Break();
            }
        }
        if (row.Count > 0 || first) Break();
    }


    private static int FitLength(string text, float width)
    {
        int lo = 0, hi = text.Length;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (ImGui.CalcTextSize(text[..mid]).X <= width) lo = mid;
            else hi = mid - 1;
        }
        return lo;
    }

    private void DrawLogPanel()
    {
        var style = ImGui.GetStyle();
        ImGui.AlignTextToFramePadding();
        ColoredText(Gray, "Log");
        float autoW = ImGui.GetFrameHeight() + style.ItemInnerSpacing.X + ImGui.CalcTextSize("Auto-scroll").X;
        float clearLogW = ImGui.CalcTextSize("Clear log").X + style.FramePadding.X * 2f;
        float logGroup = autoW + style.ItemSpacing.X + clearLogW;
        ImGui.SameLine();
        float logX = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - logGroup;
        if (logX > ImGui.GetCursorPosX()) ImGui.SetCursorPosX(logX);
        ImGui.Checkbox("Auto-scroll", ref _autoScroll);
        ImGui.SameLine();
        if (ImGui.Button("Clear log")) ClearLog();

        ImGui.BeginChild("##log", new Vector2(0, 0), ImGuiChildFlags.Borders);
        SyncRows(ImGui.GetContentRegionAvail().X);
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(_rows.Count);
        while (clipper.Step())
            for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
                RenderLogRow(_rows[i]);
        clipper.End();
        clipper.Destroy();
        if (_autoScroll && (_newLinesThisFrame || _logWasHidden))
            ImGui.SetScrollHereY(1f);
        _logWasHidden = false;
        ImGui.EndChild();
    }



    private static void RenderLogRow(LogRow row)
    {
        var segs = row.Segments;
        if (row.Prefix.Length > 0)
        {
            ColoredText(row.PrefixColor, row.Prefix);
            for (int i = 0; i < segs.Count; i++)
            {
                ImGui.SameLine(0, i == 0 ? LevelGap : 0f);
                ColoredText(segs[i].Color, segs[i].Text);
            }
            return;
        }

        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + row.Indent);
        for (int i = 0; i < segs.Count; i++)
        {
            if (i > 0) ImGui.SameLine(0, 0f);
            ColoredText(segs[i].Color, segs[i].Text);
        }
    }

    private static (Vector4 color, string text) LevelStyle(string level) => level switch
    {
        LogLevel.PrefixWarning => (Yellow, "[WARN]"),
        LogLevel.PrefixError => (Red, "[ERROR]"),
        LogLevel.PrefixDebug => (PrefixGray, "[DEBUG]"),
        _ => (PrefixGray, "[INFO]"),
    };

    private static List<(Vector4 Color, string Text)> ParseAnsi(string s, Vector4 def)
    {
        var segs = new List<(Vector4, string)>();
        var cur = def;
        var sb = new StringBuilder();
        int i = 0;
        while (i < s.Length)
        {
            char c = s[i];
            if (c == '\u001b' && i + 1 < s.Length && s[i + 1] == '[')
            {
                if (sb.Length > 0) { segs.Add((cur, sb.ToString())); sb.Clear(); }
                int j = i + 2;
                while (j < s.Length && s[j] != 'm') j++;
                cur = InterpretAnsi(s.Substring(i + 2, Math.Max(0, j - (i + 2))), def, cur);
                i = j + 1;
            }
            else
            {
                sb.Append(c);
                i++;
            }
        }
        if (sb.Length > 0) segs.Add((cur, sb.ToString()));
        return segs;
    }

    private static Vector4 InterpretAnsi(string code, Vector4 def, Vector4 cur)
    {
        var p = code.Split(';');
        if (p.Length >= 5 && p[0] == "38" && p[1] == "2" &&
            int.TryParse(p[2], out int r) && int.TryParse(p[3], out int g) && int.TryParse(p[4], out int b))
            return Rgb(r, g, b);
        if (p.Length == 1 && (p[0] == "0" || p[0].Length == 0))
            return def;
        return cur;
    }
}
