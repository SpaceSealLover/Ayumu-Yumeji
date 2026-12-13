using System.Text;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public static partial class CommandScript
{
    private const int Slots = 100;

    private sealed partial class Reading
    {
        private readonly (string Name, string[] Lines)?[] _txt = new (string, string[])?[Slots], _csv = new (string, string[])?[Slots];

        private int[] Numbers(string squeezed)
        {
            var parts = new List<string>();
            int depth = 0, start = 0;
            for (int i = 0; i < squeezed.Length; i++)
            {
                if (squeezed[i] is '(' or '[') depth++;
                else if (squeezed[i] is ')' or ']') depth--;
                else if (squeezed[i] == ',' && depth <= 0)
                {
                    parts.Add(squeezed[start..i]);
                    start = i + 1;
                }
            }
            if (start < squeezed.Length) parts.Add(squeezed[start..]);
            var values = new int[parts.Count];
            for (int i = 0; i < values.Length; i++)
            {
                if (parts[i].Length == 0) Note("a number is missing between two commas; 0 is used.");
                else values[i] = Number(parts[i]);
            }
            return values;
        }

        private int Number(string part)
        {
            try
            {
                int at = 0;
                if (Sum(part, ref at) is { } result && at == part.Length)
                {
                    if (result is >= int.MinValue and <= int.MaxValue) return (int)result;
                    throw new OverflowException();
                }
                int used = Digits().Match(Substituted(part)) is { Success: true } digits && int.TryParse(digits.Value, out int found) ? found : 0;
                Note($"{part} is not a whole number; {used} is used.");
                return used;
            }
            catch (DivideByZeroException)
            {
                Note($"{part} divides by zero; 0 is used.");
            }
            catch (OverflowException)
            {
                Note($"{part} is outside {int.MinValue} to {int.MaxValue}; 0 is used.");
            }
            return 0;
        }

        public long? Evaluate(string expression)
        {
            string squeezed = Squeezed(expression);
            int at = 0;
            try
            {
                return Sum(squeezed, ref at) is { } value && at == squeezed.Length ? value : null;
            }
            catch (ArithmeticException)
            {
                return null;
            }
        }

        private string Substituted(string part)
        {
            var plain = new StringBuilder(part.Length);
            for (int at = 0; at < part.Length;)
            {
                if (part[at] == 'i' && (at + 1 == part.Length || !char.IsAsciiLetter(part[at + 1])) && (at == 0 || !char.IsAsciiLetter(part[at - 1])))
                {
                    plain.Append(Index());
                    at++;
                }
                else if (Value(part, ref at) is { } value) plain.Append(value);
                else plain.Append(part[at++]);
            }
            return plain.ToString();
        }

        private long? Sum(string s, ref int at)
        {
            long? total = Product(s, ref at);
            while (total != null && at < s.Length && s[at] is '+' or '-')
                total = s[at++] == '+' ? checked(total + Product(s, ref at)) : checked(total - Product(s, ref at));
            return total;
        }

        private long? Product(string s, ref int at)
        {
            long? total = Factor(s, ref at);
            while (total != null && at < s.Length && s[at] is '*' or '/' or '%')
                total = s[at++] switch { '*' => checked(total * Factor(s, ref at)), '/' => total / Factor(s, ref at), _ => total % Factor(s, ref at) };
            return total;
        }

        private long? Factor(string s, ref int at)
        {
            if (at >= s.Length) return null;
            if (s[at] is '-' or '+') return s[at++] == '-' ? checked(-Factor(s, ref at)) : Factor(s, ref at);
            if (s[at] == '(')
            {
                at++;
                long? inner = Sum(s, ref at);
                if (at >= s.Length || s[at] != ')') return null;
                at++;
                return inner;
            }
            if (s[at] == 'i' && (at + 1 == s.Length || !char.IsAsciiLetter(s[at + 1])))
            {
                at++;
                return Index();
            }
            if (Value(s, ref at) is { } value)
                return Digits().Match(value) is { Success: true } digits && long.TryParse(digits.Value, out long number) ? number : null;
            int start = at;
            while (at < s.Length && char.IsAsciiDigit(s[at])) at++;
            if (at == start) return null;
            return long.TryParse(s.AsSpan(start, at - start), out long whole) ? whole : throw new OverflowException();
        }

        private int Index()
        {
            if (!generator) Note($"i {Generator} it is 0 here.");
            return _index;
        }

        private string? Value(string s, ref int at)
        {
            if (Reference().Match(s, at) is not { Success: true } match) return null;
            bool csv = match.Groups[1].Value.Equals("csv", StringComparison.OrdinalIgnoreCase);
            int slot = int.Parse(match.Groups[2].Value), inner = at + match.Length;
            long? row = Sum(s, ref inner), column = 0;
            if (csv && row != null && inner < s.Length && s[inner] == ',')
            {
                inner++;
                column = Sum(s, ref inner);
            }
            if (row == null || column == null || inner >= s.Length || s[inner] != ']') return null;
            at = inner + 1;
            string kind = match.Groups[1].Value.ToLowerInvariant();
            if (!generator)
            {
                Note($"{kind}{slot}[...] {Generator} it is empty here.");
                return "";
            }
            if (slot >= Slots || (csv ? _csv : _txt)[slot] is not { Lines: var lines })
            {
                Note($"no file is set for {kind}{slot}; its values are empty.");
                return "";
            }
            if (row < 0 || row >= lines.Length) return "";
            if (!csv) return lines[row.Value].Trim(Blank);
            var fields = Fields(lines[row.Value]);
            return column >= 0 && column < fields.Count ? fields[(int)column.Value].Trim(Blank) : "";
        }

        private string Expand(string text)
        {
            if (!text.Contains(Inline, StringComparison.Ordinal)) return text;
            if (!generator)
            {
                if (Worked(text)) Note($"#{{...}} {Generator} the text keeps it as typed.");
                return text;
            }
            var expanded = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length;)
            {
                if (text.AsSpan(i).StartsWith("#" + Inline, StringComparison.Ordinal))
                {
                    expanded.Append(Inline);
                    i += 3;
                }
                else if (text.AsSpan(i).StartsWith(Inline, StringComparison.Ordinal))
                {
                    int close = text.IndexOf('}', i + 2);
                    if (close < 0)
                    {
                        expanded.Append(text, i, text.Length - i);
                        break;
                    }
                    expanded.Append(Inlined(Squeezed(text[(i + 2)..close])) ?? text[i..(close + 1)]);
                    i = close + 1;
                }
                else expanded.Append(text[i++]);
            }
            return expanded.ToString();
        }

        private bool Worked(string text)
        {
            var trial = new Reading(encoding, null, true);
            for (int at = text.IndexOf(Inline, StringComparison.Ordinal); at >= 0; at = text.IndexOf(Inline, at + Inline.Length, StringComparison.Ordinal))
                if ((at == 0 || text[at - 1] != '#') && text.IndexOf('}', at) is var close and > 0 && trial.Inlined(Squeezed(text[(at + Inline.Length)..close])) != null) return true;
            return false;
        }

        private string? Inlined(string inner)
        {
            int at = 0;
            if (Value(inner, ref at) is { } value && at == inner.Length) return value;
            at = 0;
            long? number;
            try
            {
                number = Sum(inner, ref at);
            }
            catch (ArithmeticException)
            {
                number = null;
            }
            if (number != null && at == inner.Length) return number.ToString();
            Note($"{Inline}{inner}}} is not a number or a file value; it is kept as typed.");
            return null;
        }

        private void Declare(string trimmed)
        {
            if (Declaration().Match(trimmed) is not { Success: true } match) return;
            bool csv = match.Groups[1].Value.Equals("csv", StringComparison.OrdinalIgnoreCase);
            string kind = match.Groups[1].Value.ToLowerInvariant();
            if (!int.TryParse(match.Groups[2].Value, out int slot) || slot >= Slots)
            {
                Note($"/{kind} takes 0 to {Slots - 1}; the line is left out.");
                return;
            }
            int first = trimmed.IndexOf('"'), last = trimmed.LastIndexOf('"');
            string name = first < 0 ? "" : first == last ? trimmed[(first + 1)..] : trimmed[(first + 1)..last];
            if (!name.Contains('.' + kind, StringComparison.OrdinalIgnoreCase)) name += '.' + kind;
            var slots = csv ? _csv : _txt;
            if (slots[slot] is { Name: var held } && held == name) return;
            if (files?.Invoke(name) is not { } content)
            {
                Note($"there is no file {name}.");
                return;
            }
            string[] lines = content.Split(["\r\n", "\r", "\n"], StringSplitOptions.None);
            slots[slot] = (name, lines.Length > 0 && lines[^1].Length == 0 ? lines[..^1] : lines);
        }
    }

    private static readonly char[] Blank = [.. Enumerable.Range(0, 33).Select(c => (char)c)];

    private static List<string> Fields(string row)
    {
        var fields = new List<string>();
        int at = 0;
        while (at < row.Length && row[at] <= ' ') at++;
        while (at < row.Length)
        {
            var field = new StringBuilder();
            if (row[at] == '"')
            {
                for (at++; at < row.Length; at++)
                {
                    if (row[at] != '"') field.Append(row[at]);
                    else if (at + 1 < row.Length && row[at + 1] == '"') field.Append(row[++at]);
                    else
                    {
                        at++;
                        break;
                    }
                }
            }
            else
                while (at < row.Length && row[at] > ' ' && row[at] != ',') field.Append(row[at++]);
            fields.Add(field.ToString());
            while (at < row.Length && row[at] <= ' ') at++;
            if (at < row.Length && row[at] == ',')
            {
                at++;
                while (at < row.Length && row[at] <= ' ') at++;
            }
        }
        return fields;
    }

    [GeneratedRegex("-?[0-9]+")]
    private static partial Regex Digits();

    [GeneratedRegex(@"\G(txt|csv)([0-9]+)\[", RegexOptions.IgnoreCase)]
    private static partial Regex Reference();

    [GeneratedRegex(@"^/(txt|csv)([0-9]+)", RegexOptions.IgnoreCase)]
    private static partial Regex Declaration();
}
