namespace Ayumu_Yumeji.Lcf;

public sealed record CommandContext(Database Database, Func<int, (int Width, int Height)?> MapSize, bool Commands2003, int Map = 0,
                                    IReadOnlySet<int>? Events = null, Func<string, string, bool>? HasFile = null, bool ManiacLoops = false);

public readonly record struct CommandProblem(int Line, bool Error, string Text);

public readonly record struct LoopExit(int Own, int Plain, int Maniac)
{
    public int Target(bool maniac) => maniac ? Maniac : Plain;

    public bool Misses(bool maniac) => Target(maniac) is >= 0 and var target && target != Own;
}

public static class CommandRules
{
    public static List<CommandProblem> Check(IReadOnlyList<EventCommand> commands, CommandContext context)
    {
        var problems = new List<CommandProblem>();
        Structure(commands, problems);
        for (int line = 0; line < commands.Count; line++)
        {
            Check(commands[line], context, line, problems);
            if (commands[line].Code == Cmd.BreakLoop && BreakExit(commands, line) is var exit && exit.Misses(context.ManiacLoops))
                problems.Add(new CommandProblem(line, false, BreakText(exit, context.ManiacLoops)));
        }
        problems.Sort((a, b) => a.Line.CompareTo(b.Line));
        return problems;
    }

    public static List<CommandProblem> Check(EventCommand command, CommandContext context, int line = 0)
    {
        var problems = new List<CommandProblem>();
        Check(command, context, line, problems);
        return problems;
    }

    private static void Check(EventCommand command, CommandContext context, int line, List<CommandProblem> problems)
    {
        var db = context.Database;
        bool is2003 = db.Is2003 || context.Commands2003;
        if (CommandForms.Of(command.Code, is2003) is not { } def) return;
        void Warn(string text)
        {
            var problem = new CommandProblem(line, false, text);
            if (!problems.Contains(problem)) problems.Add(problem);
        }
        var args = command.Args;
        foreach (var param in def.Params)
        {
            if ((param.Only2003 && !is2003) || !param.Used(args)) continue;
            int value = param.Read(args);
            string label = param.Name.Length > 0 ? param.Name : def.Params.TakeWhile(other => other != param).Select(other => other.Name).LastOrDefault(name => name.Length > 0) ?? "";
            switch (param.Kind)
            {
                case ParamKind.Number or ParamKind.Slider when param.Bounded:
                    int shown = param.Kind == ParamKind.Slider ? value / param.Scale : value;
                    if (shown < param.Min) Warn($"{label} is {shown}, less than the {param.Min} EasyRPG Player allows.");
                    else if (!param.Numbering && shown > param.Most) Warn($"{label} is {shown}, more than the {param.Most} EasyRPG Player allows.");
                    break;
                case ParamKind.Flag when param.Mask == 0 && value is not (0 or 1):
                    Warn($"{label} is {value}, where RPG Maker's editor writes 0 or 1.");
                    break;
                case ParamKind.Choice or ParamKind.Options:
                    if (!Array.Exists(def.Params, other => other.Kind is ParamKind.Choice or ParamKind.Options && other.Slot == param.Slot && Chooses(other, command.Args, is2003)))
                        Warn($"{label} is {value}, which isn't one of its choices.");
                    break;
                case ParamKind.Switch:
                    Numbered(value, "Switch", Warn);
                    break;
                case ParamKind.StringVariable:
                    Numbered(value, "String variable", Warn);
                    break;
                case ParamKind.Variable when value != 0 || param.Zero.Length == 0:
                    Numbered(value, "Variable", Warn);
                    break;
                case ParamKind.Place when value != 0:
                    if (context.MapSize(value) is not var (width, height)) Warn($"Map {value:0000} doesn't exist.");
                    else if (!Inside(command.Arg(param.Index + 1), command.Arg(param.Index + 2), width, height))
                        Warn($"({command.Arg(param.Index + 1)}, {command.Arg(param.Index + 2)}) is outside map {value:0000}, which is {width} x {height}.");
                    break;
                case ParamKind.Square when context.Map > 0 && context.MapSize(context.Map) is var (wide, high):
                    if (!Inside(value, command.Arg(param.Index + 1), wide, high))
                        Warn($"({value}, {command.Arg(param.Index + 1)}) is outside this map, which is {wide} x {high}.");
                    break;
                case ParamKind.Event or ParamKind.Target:
                    if (value is >= 10001 and <= 10005) break;
                    if (value <= 0) Warn($"{label} is {value}, which is no event.");
                    else if (context.Events is { } events && !events.Contains(value) && !CommandEdit.Extended(command.Code)) Warn($"This map has no event EV{value:0000}.");
                    break;
                default:
                    if (RecordOf(param, value) is { } section)
                    {
                        if (value <= 0) Warn($"{label} is {value}, which is no {section.Label.ToLowerInvariant()} record.");
                        else if (!db.Table(section).ContainsKey(value)) Warn($"{section.Label} {value:0000} isn't in the database.");
                    }
                    break;
            }
        }
        if (def.FolderFor(args) is { Length: > 0 } folder && def.TextUsed(args) && context.HasFile is { } has && command.Text(db.Encoding) is var name &&
            !ResourceUses.IsNone(name) && !ResourceUses.ReplacesName(command) && !has(folder, name))
            Warn($"{folder}\\{name} isn't in the game folder.");
    }

    public static string? Note(EventCommand command, RuntimeLimits limits, bool is2003)
    {
        if (CommandForms.Of(command.Code, is2003) is { } def)
            foreach (var param in def.Params)
                if ((!param.Only2003 || is2003) && param.Used(command.Args) &&
                    limits.Line(MeasureOf(command.Code, param, command.Args), param.Read(command.Args)) is { } line)
                    return line;
        return limits.Runs(RuntimeSupport.Of(command, is2003));
    }

    public static LoopExit BreakExit(IReadOnlyList<EventCommand> commands, int line) =>
        new(OwnLoopEnd(commands, line), BreakTarget(commands, line, maniac: false), BreakTarget(commands, line, maniac: true));

    public static string BreakText(LoopExit exit, bool maniac)
    {
        string target = (maniac ? "the Repeat above at line " : "the first Repeat above on its way, at line ") + (exit.Target(maniac) + 1);
        return exit.Own < 0 ? $"Break loop isn't inside a loop, so it continues after {target}. This is an RPG Maker bug."
                            : $"Break loop continues after {target}, not after its own loop's Repeat above at line {exit.Own + 1}. " +
                              "This is an RPG Maker bug. Use Label and Jump to label to leave this loop.";
    }

    public static int BreakTarget(IReadOnlyList<EventCommand> commands, int line, bool maniac)
    {
        int deepest = maniac ? commands[line].Indent - 1 : int.MaxValue;
        for (int i = line + 1; i < commands.Count; i++)
            if (commands[i].Code == Cmd.EndLoop && commands[i].Indent <= deepest) return i;
        return -1;
    }

    private static int OwnLoopEnd(IReadOnlyList<EventCommand> commands, int line)
    {
        int need = commands[line].Indent;
        for (int i = line - 1; i >= 0 && need > 0; i--)
        {
            if (commands[i].Indent >= need) continue;
            if (commands[i].Code == Cmd.Loop)
            {
                for (int j = i + 1; j < commands.Count; j++)
                    if (commands[j].Indent <= commands[i].Indent) return commands[j] is { Code: Cmd.EndLoop } end && end.Indent == commands[i].Indent ? j : -1;
                return -1;
            }
            need = commands[i].Indent;
        }
        return -1;
    }

    private static bool Chooses(ParamDef param, IReadOnlyList<int> args, bool is2003) =>
        param.Read(args) - param.First is >= 0 and var at && at < param.Choices.Length &&
        (is2003 || at >= param.ChoiceOnly2003.Length || !param.ChoiceOnly2003[at]);

    public static Measure MeasureOf(int code, ParamDef param, IReadOnlyList<int> args)
    {
        int Arg(int index) => index < args.Count ? args[index] : 0;
        if (param.Kind != ParamKind.Number) return Measure.None;
        return (code, param.Index) switch
        {
            (Cmd.Variable, 5 or 6) when Arg(3) == 0 => Measure.Variable,
            (Cmd.ShowPicture or Cmd.MovePicture or Cmd.ErasePicture, 0) or (Cmd.ErasePicture, 2) => Measure.Picture,
            (Cmd.Branch or Cmd.BattleBranch, 3) when Arg(0) == 1 => Measure.Variable,
            (Cmd.Branch, 1) when Arg(0) == 3 => Measure.Money,
            (Cmd.Branch, 3) when Arg(0) == 5 => Arg(2) == 2 ? Measure.Level : Measure.Hp,
            _ => Measure.None,
        };
    }

    private static void Numbered(int value, string kind, Action<string> warn)
    {
        if (value <= 0) warn($"{kind} {value} doesn't exist; numbers start at 1.");
    }

    private static bool Inside(int x, int y, int width, int height) => x >= 0 && y >= 0 && x < width && y < height;

    private static DbSection? RecordOf(ParamDef param, int value) =>
        Table(param.Kind) is { } section && (value != 0 || param.Zero.Length == 0) && value != param.ZeroIs ? section : null;

    public static IEnumerable<(ParamKind Kind, int Id)> References(EventCommand command, bool is2003)
    {
        if (CommandForms.Of(command.Code, is2003) is not { } def) yield break;
        foreach (var param in def.Params)
            if ((!param.Only2003 || is2003) && param.Used(command.Args) && param.Read(command.Args) is > 0 and var id && (param.Kind == ParamKind.Place || RecordOf(param, id) != null))
                yield return (param.Kind, id);
    }

    public static DbSection? Table(ParamKind kind) => kind switch
    {
        ParamKind.Item => DbSections.Items, ParamKind.Actor => DbSections.Actors, ParamKind.Skill => DbSections.Skills,
        ParamKind.State => DbSections.States, ParamKind.CommonEvent => DbSections.CommonEvents, ParamKind.Animation => DbSections.Animations,
        ParamKind.Tileset => DbSections.Tilesets, ParamKind.Troop => DbSections.Troops, ParamKind.Class => DbSections.Classes,
        ParamKind.Terrain => DbSections.Terrain,
        _ => null,
    };

    private static readonly Dictionary<int, int[]> HeadOf = new()
    {
        [Cmd.Else] = [Cmd.Branch], [Cmd.EndBranch] = [Cmd.Branch], [Cmd.ChoiceCase] = [Cmd.ShowChoice], [Cmd.ChoiceEnd] = [Cmd.ShowChoice],
        [Cmd.EndLoop] = [Cmd.Loop], [Cmd.MessageLine] = [Cmd.ShowMessage], [Cmd.CommentLine] = [Cmd.Comment], [Cmd.ScriptLine] = [Cmd.Script],
        [Cmd.BattleVictory] = [Cmd.EnemyEncounter], [Cmd.BattleEscape] = [Cmd.EnemyEncounter], [Cmd.BattleDefeat] = [Cmd.EnemyEncounter],
        [Cmd.BattleEnd] = [Cmd.EnemyEncounter], [Cmd.ShopTransaction] = [Cmd.OpenShop], [Cmd.ShopNoTransaction] = [Cmd.OpenShop],
        [Cmd.ShopEnd] = [Cmd.OpenShop], [Cmd.InnStay] = [Cmd.ShowInn], [Cmd.InnNoStay] = [Cmd.ShowInn], [Cmd.InnEnd] = [Cmd.ShowInn],
        [Cmd.BattleElse] = [Cmd.BattleBranch], [Cmd.BattleEndBranch] = [Cmd.BattleBranch],
    };

    private static readonly Dictionary<int, int> CloserOf = new()
    {
        [Cmd.Branch] = Cmd.EndBranch, [Cmd.ShowChoice] = Cmd.ChoiceEnd, [Cmd.Loop] = Cmd.EndLoop, [Cmd.BattleBranch] = Cmd.BattleEndBranch,
    };

    internal static bool Opens(int code) => code is Cmd.Branch or Cmd.Else or Cmd.Loop or Cmd.ChoiceCase or Cmd.BattleVictory or Cmd.BattleEscape
        or Cmd.BattleDefeat or Cmd.ShopTransaction or Cmd.ShopNoTransaction or Cmd.InnStay or Cmd.InnNoStay or Cmd.BattleBranch or Cmd.BattleElse;

    internal static int HeadCode(int code) => HeadOf.TryGetValue(code, out int[]? heads) ? heads[0] : 0;

    internal static int CloserCode(int head)
    {
        foreach (var (code, heads) in HeadOf)
            if (CommandEdit.Closes(code) && Array.IndexOf(heads, head) >= 0) return code;
        return 0;
    }

    private static void Structure(IReadOnlyList<EventCommand> commands, List<CommandProblem> problems)
    {
        void Error(int line, string text) => problems.Add(new CommandProblem(line, true, text));
        for (int i = 0; i < commands.Count; i++)
        {
            var c = commands[i];
            int indent = c.Indent, before = i > 0 ? commands[i - 1].Indent : 0;
            string name = CommandEdit.Name(c.Code);
            if (indent < 0) Error(i, $"{name} has a depth below 0.");
            else if (indent > before + 1) Error(i, $"{name} is nested more than one level deeper than the line above.");
            else if (indent < before - 1) Error(i, $"{name} is more than one level less deep than the line above.");
            else if (indent < before && !CommandEdit.Continues(c.Code))
                Error(i, $"{name} follows a block, where only a line that carries its command on can stand, such as Else or End.");
            else if (indent == before + 1 && (i == 0 || !Opens(commands[i - 1].Code)))
                Error(i, $"{name} is nested under {(i == 0 ? "nothing" : CommandEdit.Name(commands[i - 1].Code))}, which doesn't open a block.");
            if (indent < before && commands[i - 1].Code != Cmd.End)
                problems.Add(new CommandProblem(i - 1, false, "A block ends here without the blank line RPG Maker ends every block with."));
            if (HeadOf.TryGetValue(c.Code, out int[]? heads))
            {
                int head = -1;
                for (int j = i - 1; j >= 0 && commands[j].Indent >= indent; j--)
                    if (commands[j].Indent == indent && !CommandEdit.Continues(commands[j].Code))
                    {
                        head = j;
                        break;
                    }
                if (head < 0 || Array.IndexOf(heads, commands[head].Code) < 0)
                    Error(i, $"{name} doesn't stand under {CommandEdit.Name(heads[0])}.");
            }
            if (CloserOf.TryGetValue(c.Code, out int closer))
            {
                int j = i + 1;
                while (j < commands.Count && (commands[j].Indent > indent || (commands[j].Indent == indent && CommandEdit.Continues(commands[j].Code) && commands[j].Code != closer))) j++;
                if (j >= commands.Count || commands[j].Code != closer || commands[j].Indent != indent) Error(i, $"{name} isn't closed by {CommandEdit.Name(closer)}.");
            }
        }
        if (commands.Count == 0 || commands[^1] is not { Code: Cmd.EmptyLine, Indent: 0 })
            Error(Math.Max(0, commands.Count - 1), "The list doesn't end with the empty line every list ends with.");
    }
}
