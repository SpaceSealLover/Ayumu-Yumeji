using System.Text;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public enum ScriptReplace { Text, Switches, Variables, Pictures, Labels, Actors, Events }

public static partial class CommandScript
{
    public static string Replace(string text, ScriptReplace kind, string find, string with, bool is2003, out int count, out string problem)
    {
        (count, problem) = (0, "");
        if (kind == ScriptReplace.Text)
        {
            if (find.Length == 0) return text;
            count = (text.Length - text.Replace(find, "", StringComparison.Ordinal).Length) / find.Length;
            return text.Replace(find, with, StringComparison.Ordinal);
        }
        if (Finding().Match(Squeezed(find)) is not { Success: true } finding)
        {
            problem = "Find takes a number, or a name in small letters such as a, with limits such as 20 < a < 100.";
            return text;
        }
        string name = finding.Groups[2].Value;
        long? low = finding.Groups[1].Success ? long.Parse(finding.Groups[1].Value) : null, high = finding.Groups[3].Success ? long.Parse(finding.Groups[3].Value) : null;
        long? only = finding.Groups[4].Success ? long.Parse(finding.Groups[4].Value) : null;
        var reading = new Reading(Encoding.UTF8, null, false);
        string sum = Squeezed(with);
        if (reading.Evaluate(name.Length > 0 ? Named(name, sum, 0) : sum) == null)
        {
            problem = name.Length > 0 ? $"Replace with takes numbers, + - * / %, brackets and {name}." : "Replace with takes numbers, + - * / % and brackets.";
            return text;
        }
        string[] lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            var (named, _, spans) = Pieces(lines[i]);
            bool step = named.Equals(Step, StringComparison.OrdinalIgnoreCase);
            if (!CodeOf.TryGetValue(named, out int code) && !step) continue;
            int[] values = [.. spans.Select(span => (int)Math.Clamp(reading.Evaluate(lines[i].Substring(span.Start, span.Length)) ?? 0, int.MinValue, int.MaxValue))];
            var line = new StringBuilder(lines[i]);
            foreach (int index in Indices(kind, code, step, values, is2003).Distinct().Where(index => index < spans.Count).OrderByDescending(index => spans[index].Start))
            {
                var (start, length) = spans[index];
                if (!long.TryParse(lines[i].AsSpan(start, length), out long value) || (only != null ? value != only : value <= low || value >= high)) continue;
                if (reading.Evaluate(name.Length > 0 ? Named(name, sum, value) : sum) is not { } replaced) continue;
                line.Remove(start, length).Insert(start, replaced);
                count++;
            }
            lines[i] = line.ToString();
        }
        if (count == 0) problem = "Nothing matched.";
        return string.Join('\n', lines);
    }

    private static string Named(string name, string sum, long value) => Regex.Replace(sum, $@"(?<![a-z]){name}(?![a-z])", $"({value})");

    private static (string Name, string? Text, List<(int Start, int Length)> Spans) Pieces(string line)
    {
        int open = line.IndexOf('(');
        var spans = new List<(int, int)>();
        if (open < 0) return (Squeezed(line), null, spans);
        int first = line.IndexOf('"', open + 1), last = line.LastIndexOf('"'), close = line.LastIndexOf(')');
        if (close < open) close = line.Length;
        if (first < 0 || last == first)
        {
            Split(line, open + 1, close, spans);
            return (Squeezed(line[..open]), null, spans);
        }
        Split(line, open + 1, first, spans);
        int comma = line.IndexOf(',', last + 1);
        if (comma >= 0 && comma < close) Split(line, comma + 1, close, spans);
        return (Squeezed(line[..open]), line[(first + 1)..last], spans);
    }

    private static void Split(string line, int from, int to, List<(int Start, int Length)> spans)
    {
        int depth = 0, start = from;
        for (int i = from; i <= to; i++)
        {
            if (i < to && line[i] is '(' or '[') depth++;
            else if (i < to && line[i] is ')' or ']') depth--;
            else if (i == to || (line[i] == ',' && depth <= 0))
            {
                int s = start, e = i;
                while (s < e && char.IsWhiteSpace(line[s])) s++;
                while (e > s && char.IsWhiteSpace(line[e - 1])) e--;
                if (e > s || i < to) spans.Add((s, e - s));
                start = i + 1;
            }
        }
    }

    private static IEnumerable<int> Indices(ScriptReplace kind, int code, bool step, int[] values, bool is2003)
    {
        if (step)
        {
            if (kind == ScriptReplace.Switches && values.Length > 1 && new MoveStep(values[0]).HasSwitch) yield return 1;
            yield break;
        }
        if (kind == ScriptReplace.Pictures && code is Cmd.ShowPicture or Cmd.MovePicture or Cmd.ErasePicture)
            foreach (int index in PictureNumbers(code, values)) yield return index;
        if (kind == ScriptReplace.Labels && code is Cmd.Label or Cmd.JumpToLabel) yield return 0;
        if (((kind == ScriptReplace.Switches && code == Cmd.Switch) || (kind == ScriptReplace.Variables && code == Cmd.Variable)) && values is [0 or 1, ..])
        {
            yield return 1;
            yield return 2;
        }
        if (CommandForms.Of(code, is2003) is not { } def) yield break;
        foreach (var param in def.Params)
        {
            if ((param.Only2003 && !is2003) || !param.Used(values)) continue;
            bool fits = kind switch
            {
                ScriptReplace.Switches => param.Kind == ParamKind.Switch,
                ScriptReplace.Variables => param.Kind == ParamKind.Variable,
                ScriptReplace.Actors => param.Kind == ParamKind.Actor,
                ScriptReplace.Events => param.Kind is ParamKind.Target or ParamKind.Event,
                _ => false,
            };
            if (fits) yield return param.Index;
        }
    }

    private static IEnumerable<int> PictureNumbers(int code, int[] values)
    {
        bool erase = code == Cmd.ErasePicture;
        int mode = (erase ? 1 : 17) < values.Length ? values[erase ? 1 : 17] : 0;
        if (mode == 0 || erase && mode == 2) yield return 0;
        if (erase && mode == 2) yield return 2;
    }

    [GeneratedRegex(@"^(?:(?:(-?[0-9]+)<)?([a-z]+)(?:<(-?[0-9]+))?|(-?[0-9]+))$")]
    private static partial Regex Finding();
}
