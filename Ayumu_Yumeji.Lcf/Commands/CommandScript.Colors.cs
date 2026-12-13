namespace Ayumu_Yumeji.Lcf;

public enum ScriptPart { Plain, Command, Text, Number, Sign, Generator, Spelled }

public readonly record struct ScriptSpan(int Start, int Length, ScriptPart Part, int Code = 0);

public static partial class CommandScript
{
    public static void Parts(string line, List<ScriptSpan> spans)
    {
        spans.Clear();
        int at = 0;
        while (at < line.Length && char.IsWhiteSpace(line[at])) at++;
        if (at == line.Length) return;
        if (line[at] == Shortcut)
        {
            spans.Add(new ScriptSpan(at, line.Length - at, ScriptPart.Generator));
            return;
        }
        int open = line.IndexOf('(');
        int end = open < 0 ? line.Length : open;
        string name = Squeezed(line[at..end]);
        spans.Add(name.Equals(Exact, StringComparison.OrdinalIgnoreCase) ? new ScriptSpan(at, end - at, ScriptPart.Spelled)
            : name.Equals(Step, StringComparison.OrdinalIgnoreCase) ? new ScriptSpan(at, end - at, ScriptPart.Command, Cmd.MoveEvent)
            : CodeOf.TryGetValue(name, out int code) ? new ScriptSpan(at, end - at, ScriptPart.Command, code)
            : new ScriptSpan(at, end - at, ScriptPart.Plain));
        if (open < 0) return;
        int first = line.IndexOf('"', open + 1), last = line.LastIndexOf('"');
        bool spelled = spans[0].Part == ScriptPart.Spelled;
        for (at = open; at < line.Length;)
        {
            char c = line[at];
            if (c == '"' && at == first && last > first)
            {
                Quoted(line, first, last + 1, spelled, spans);
                at = last + 1;
            }
            else if (char.IsAsciiDigit(c))
            {
                int start = at;
                while (at < line.Length && char.IsAsciiDigit(line[at])) at++;
                spans.Add(new ScriptSpan(start, at - start, ScriptPart.Number));
            }
            else if (c == 'i' && (at + 1 == line.Length || !char.IsAsciiLetter(line[at + 1])) && (at == 0 || !char.IsAsciiLetter(line[at - 1])))
                spans.Add(new ScriptSpan(at++, 1, ScriptPart.Generator));
            else if (char.IsAsciiLetter(c))
            {
                int start = at;
                while (at < line.Length && char.IsAsciiLetterOrDigit(line[at])) at++;
                bool file = at - start > 3 && (line.AsSpan(start, 3).Equals("txt", StringComparison.OrdinalIgnoreCase) || line.AsSpan(start, 3).Equals("csv", StringComparison.OrdinalIgnoreCase));
                spans.Add(new ScriptSpan(start, at - start, file ? ScriptPart.Generator : ScriptPart.Plain));
            }
            else if (char.IsWhiteSpace(c)) at++;
            else spans.Add(new ScriptSpan(at++, 1, c is '(' or ')' or ',' or '[' or ']' or '+' or '-' or '*' or '/' or '%' ? ScriptPart.Sign : ScriptPart.Plain));
        }
    }

    private static void Quoted(string line, int from, int to, bool spelled, List<ScriptSpan> spans)
    {
        int start = from;
        for (int at = from; !spelled && at < to - 1;)
        {
            if (line.AsSpan(at).StartsWith("#" + Inline, StringComparison.Ordinal)) at += 3;
            else if (line.AsSpan(at).StartsWith(Inline, StringComparison.Ordinal) && line.IndexOf('}', at + 2) is var close && close >= 0 && close < to - 1)
            {
                if (at > start) spans.Add(new ScriptSpan(start, at - start, ScriptPart.Text));
                spans.Add(new ScriptSpan(at, close + 1 - at, ScriptPart.Generator));
                at = start = close + 1;
            }
            else at++;
        }
        if (to > start) spans.Add(new ScriptSpan(start, to - start, ScriptPart.Text));
    }
}
