using System.Globalization;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public static partial class CommandScript
{
    private sealed record Words(string Name, string Shown, string? Text, int[] Lead, int[] Numbers);

    private const string Generator = "only works in Add from TKcode, so";

    private sealed partial class Reading(Encoding encoding, Func<string, string?>? files, bool generator)
    {
        private readonly List<EventCommand> _commands = [];
        private readonly List<int> _lines = [];
        private readonly List<CommandProblem> _problems = [];
        private readonly HashSet<(int, string)> _noted = [];
        private Nesting _nesting = new();
        private int _route = -1, _line, _index;

        public void Run(string[] lines, int index)
        {
            (_nesting, _route, _index) = (new Nesting(), -1, index);
            for (_line = 0; _line < lines.Length; _line++) Take(lines[_line]);
            foreach (var (line, closer, depth) in _nesting.Closing())
            {
                _line = line;
                Note($"{NameOf[CommandRules.HeadCode(closer)].Name} has no {NameOf[closer].Name}; one is added at the end.");
                Add(new EventCommand(Cmd.End, depth, [], []));
                Add(new EventCommand(closer, depth - 1, [], []));
            }
        }

        public ScriptRead Finish()
        {
            _line = -1;
            Add(new EventCommand(Cmd.EmptyLine, 0, [], []));
            return new ScriptRead([.. _commands], [.. _lines], _problems);
        }

        private void Note(string text)
        {
            if (_noted.Add((_line, text))) _problems.Add(new CommandProblem(_line, false, text));
        }

        private void Add(EventCommand command)
        {
            _commands.Add(command);
            _lines.Add(_line);
        }

        private void Take(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            string trimmed = line.TrimStart();
            if (trimmed.StartsWith(Shortcut))
            {
                if (generator) Declare(trimmed);
                else Note($"a line starting with / {Generator} the line is left out.");
                return;
            }
            var words = Parse(line);
            if (words.Name.Equals(Step, StringComparison.OrdinalIgnoreCase))
            {
                AddStep(words);
                return;
            }
            _route = -1;
            if (words.Lead.Length > 0) Note("the text has to come first; the numbers before it are left out.");
            if (words.Name.Equals(Exact, StringComparison.OrdinalIgnoreCase)) AddExact(words);
            else if (CodeOf.TryGetValue(words.Name, out int code)) AddCommand(code, words);
            else Note($"no command is called {(words.Shown.Length > 0 ? words.Shown : line.Trim())}; the line is left out.");
        }

        private void AddCommand(int code, Words words)
        {
            var (name, count) = NameOf[code];
            int further = Continuation(code), head = CommandRules.HeadCode(code);
            if (further == code && (_commands.Count == 0 || (_commands[^1].Code != code && _commands[^1].Code != head)))
            {
                Note($"{name} has no {NameOf[head].Name} above it; the line is left out.");
                return;
            }
            if (_nesting.Place(code, _line, exact: false) is not var (depth, blank))
            {
                Note($"{name} has no {NameOf[head].Name} {(CommandEdit.Closes(code) ? "to close" : "above it")}; the line is left out.");
                return;
            }
            if (blank >= 0) Add(new EventCommand(Cmd.End, blank, [], []));
            int[] args = words.Numbers;
            if (args.Length < count)
            {
                Note($"{name} takes {count} numbers; the missing ones are 0.");
                args = [.. args, .. new int[count - args.Length]];
            }
            string text = words.Text == null ? "" : Expand(words.Text);
            string[] pieces = further != 0 ? text.Split(Break) : [text];
            for (int i = 0; i < pieces.Length; i++)
                Add(new EventCommand(i == 0 ? code : further, depth, encoding.GetBytes(pieces[i]), i == pieces.Length - 1 ? args : []));
            if (code == Cmd.MoveEvent) _route = _commands.Count - 1;
        }

        private void AddExact(Words words)
        {
            if (words.Numbers.Length < 2)
            {
                Note($"{Exact} needs a command number and a depth; the line is left out.");
                return;
            }
            if (Unescaped(words.Text ?? "") is not { } bytes) return;
            _nesting.Place(words.Numbers[0], _line, exact: true);
            Add(new EventCommand(words.Numbers[0], words.Numbers[1], bytes, words.Numbers[2..]));
        }

        private void AddStep(Words words)
        {
            if (_route < 0)
            {
                Note($"{Step} has no {NameOf[Cmd.MoveEvent].Name} above it; the line is left out.");
                return;
            }
            int[] numbers = [.. words.Lead, .. words.Numbers];
            if (numbers.Length == 0 || (words.Text != null && words.Lead.Length != 1))
            {
                Note($"{Step} needs the number of a move first; the line is left out.");
                return;
            }
            var shape = new MoveStep(numbers[0]);
            if ((words.Text != null) != shape.HasText || numbers.Length - 1 != shape.Values.Length)
            {
                string values = shape.Values.Length == 1 ? "1 number" : $"{shape.Values.Length} numbers";
                string takes = shape.HasText ? $"a file name and {values}" : shape.Values.Length > 0 ? values : "nothing else";
                Note($"{Step}({shape.Code}) takes {takes}; the line is left out.");
                return;
            }
            var moving = _commands[_route];
            int[] bytes = MoveRoute.ArgsFromSteps([MoveStep.Of(shape.Code, words.Text == null ? "" : Expand(words.Text), numbers[1..])], encoding);
            _commands[_route] = new EventCommand(moving.Code, moving.Indent, moving.RawText, [.. moving.Args, .. bytes]);
        }

        private Words Parse(string line)
        {
            int open = line.IndexOf('(');
            string shown = (open < 0 ? line : line[..open]).Trim();
            if (open < 0) return new Words(Squeezed(shown), shown, null, [], []);
            int first = line.IndexOf('"', open + 1), last = line.LastIndexOf('"'), after = open + 1;
            string? text = null;
            if (first >= 0 && first == last)
            {
                int comma = line.IndexOf(',', first + 1), bracket = line.LastIndexOf(')');
                after = comma >= 0 ? comma : bracket > first ? bracket : line.Length;
                Note($"the text has no closing quote; it ends at the {(comma >= 0 ? "first comma" : "closing bracket")}.");
                text = line[(first + 1)..after];
            }
            else if (first >= 0) (text, after) = (line[(first + 1)..last], last + 1);
            int close = line.LastIndexOf(')');
            if (close < after)
            {
                Note("the closing bracket is missing; the end of the line closes it.");
                close = line.Length;
            }
            else if (!string.IsNullOrWhiteSpace(line[(close + 1)..])) Note("there is more after the closing bracket; it is left out.");
            string rest = Squeezed(line[after..close]);
            if (text == null) return new Words(Squeezed(shown), shown, null, [], Numbers(rest));
            if (rest.Length > 0 && rest[0] != ',')
            {
                int comma = rest.IndexOf(',');
                Note($"a comma has to follow the text; {(comma < 0 ? rest : rest[..comma])} is left out.");
                rest = comma < 0 ? "" : rest[comma..];
            }
            return new Words(Squeezed(shown), shown, text, Numbers(Squeezed(line[(open + 1)..first]).TrimEnd(',')),
                             Numbers(rest.Length > 0 ? rest[1..] : ""));
        }

        private byte[]? Unescaped(string text)
        {
            var bytes = new List<byte>();
            var run = new StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] != '\\') run.Append(text[i]);
                else if (i + 1 < text.Length && text[i + 1] is '\\' or 'n' or 'r') run.Append(text[++i] switch { 'n' => '\n', 'r' => '\r', _ => '\\' });
                else if (i + 3 < text.Length && text[i + 1] == 'x' && byte.TryParse(text.AsSpan(i + 2, 2), NumberStyles.AllowHexSpecifier, null, out byte b))
                {
                    bytes.AddRange(encoding.GetBytes(run.ToString()));
                    run.Clear();
                    bytes.Add(b);
                    i += 3;
                }
                else
                {
                    Note($"in {Exact}'s text a backslash has to start \\\\, \\n, \\r or \\x with two hex digits; the line is left out.");
                    return null;
                }
            }
            bytes.AddRange(encoding.GetBytes(run.ToString()));
            return [.. bytes];
        }
    }
}
