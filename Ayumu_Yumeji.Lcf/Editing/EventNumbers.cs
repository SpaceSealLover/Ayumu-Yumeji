using Kept = System.Collections.Generic.Dictionary<int, (int[] From, bool Sure)>;

namespace Ayumu_Yumeji.Lcf;

internal static class EventNumbers
{
    private const int DatabaseName = 3, MapEventNames = 17, FromSquare = -1;

    private enum Use { Certain, Likely, Limit }

    public static bool Uses(EventCommand[] commands, int map, int id, bool is2003) => Of(commands, map, is2003).Contains(id);

    public static IEnumerable<int> Of(EventCommand[] commands, int map, bool is2003) =>
        Slots(commands, map, is2003).Select(slot => commands[slot.Line].Args[slot.At]).Concat(commands.SelectMany(CommandExpressions.Of).SelectMany(uses => uses.ReadEvents));

    public static EventCommand[]? Renumbered(EventCommand[] commands, int map, int from, int to, bool is2003) => Renumbered(commands, map, id => id == from ? to : id, is2003);

    public static EventCommand[]? Renumbered(EventCommand[] commands, int map, Func<int, int> number, bool is2003)
    {
        EventCommand[]? renumbered = null;
        foreach (var (line, at) in Slots(commands, map, is2003))
        {
            int was = commands[line].Args[at], now = number(was);
            if (now == was) continue;
            int[] args = [.. (renumbered ?? commands)[line].Args];
            args[at] = now;
            Put(line, args);
        }
        for (int line = 0; line < commands.Length; line++)
            if (CommandExpressions.Renumbered((renumbered ?? commands)[line], Expression) is { } args) Put(line, args);
        return renumbered;

        int Expression(ExpressionKind kind, int id) => kind == ExpressionKind.Event ? number(id) : id;

        void Put(int line, int[] args)
        {
            var c = commands[line];
            (renumbered ??= [.. commands])[line] = new EventCommand(c.Code, c.Indent, c.RawText, args);
        }
    }

    public static bool MayUse(EventCommand[] commands, int id) => Held(commands).Any(held => held.Use == Use.Likely && commands[held.Line].Args[held.At] == id);

    public static bool CrossesLimit(EventCommand[] commands, int from, int to) =>
        Held(commands).Any(held => held.Use == Use.Limit && Passes(commands[held.Line], from) != Passes(commands[held.Line], to));

    private static bool Passes(EventCommand branch, int number) => branch.Arg(4) switch
    {
        1 => number >= branch.Arg(3), 2 => number <= branch.Arg(3), 3 => number > branch.Arg(3), _ => number < branch.Arg(3),
    };

    private static IEnumerable<(int Line, int At)> Slots(EventCommand[] commands, int map, bool is2003)
    {
        for (int line = 0; line < commands.Length; line++)
            foreach (int at in Args(commands[line], map, is2003)) yield return (line, at);
        foreach (var (line, at, use) in Held(commands))
            if (use == Use.Certain) yield return (line, at);
    }

    private static IEnumerable<int> Args(EventCommand c, int map, bool is2003)
    {
        if (c.Args.Length > 5 && ReadsEventName(c)) yield return 5;
        if (c.Args.Length > 3 && ClonesFrom(c, map)) yield return 3;
        if (CommandForms.Of(c.Code, is2003) is not { } def) yield break;
        foreach (var param in def.Params)
        {
            if ((param.Only2003 && !is2003) || !param.Used(c.Args)) continue;
            int at = param.At(c.Args);
            if (param.Kind is ParamKind.Target or ParamKind.Event && param.Nibble < 0 && at < c.Args.Length) yield return at;
            else if (param.Kind == ParamKind.Events)
                for (int end = Math.Min(c.Args.Length, at + param.Length(c.Args)); at < end; at++) yield return at;
        }
    }

    private static bool ReadsEventName(EventCommand c) =>
        c.Code == Cmd.ControlStrings && (c.Arg(3) & 255) < 2 && (c.Arg(3) >> 8 & 255) == DatabaseName && c.Arg(4) == MapEventNames && (c.Arg(0) >> 8 & 15) == 0;

    private static bool ClonesFrom(EventCommand c, int map) =>
        c.Code == Cmd.CloneMapEvent && c.Arg(0) == 0 && (c.Arg(1) == 0 || c.Arg(1) == map) && c.Arg(2) == 0;

    private static IEnumerable<(int Line, int At, Use Use)> Held(EventCommand[] commands)
    {
        var called = commands.Where(CallsByVariable).Select(c => c.Arg(1)).ToHashSet();
        if (called.Count == 0 && !Array.Exists(commands, c => c.Code == Cmd.StoreEventId)) yield break;
        var held = new Kept();
        var forks = new Stack<(int Indent, Kept Before, List<Kept> Ends)>();
        for (int line = 0; line < commands.Length; line++)
        {
            var c = commands[line];
            if (c.Code == Cmd.Branch && c.Arg(0) == 1 && c.Arg(2) == 0 && c.Args.Length > 4 && held.TryGetValue(c.Arg(1), out var compared) && compared.From.Contains(FromSquare))
                yield return (line, 3, c.Arg(4) is >= 1 and <= 4 ? Use.Limit : compared.Sure ? Use.Certain : Use.Likely);
            if (CallsByVariable(c) && held.TryGetValue(c.Arg(1), out var number))
                foreach (int from in number.From)
                    if (from != FromSquare) yield return (from, 5, number.Sure ? Use.Certain : Use.Likely);

            switch (c.Code)
            {
                case Cmd.Branch or Cmd.ShowChoice:
                    forks.Push((c.Indent, new Kept(held), []));
                    continue;
                case Cmd.Else or Cmd.ChoiceCase when forks.TryPeek(out var split) && split.Indent == c.Indent:
                    split.Ends.Add(held);
                    held = new Kept(split.Before);
                    continue;
                case Cmd.EndBranch or Cmd.ChoiceEnd when forks.TryPeek(out var fork) && fork.Indent == c.Indent:
                    forks.Pop();
                    held = Joined([held, .. fork.Ends.Count > 0 ? fork.Ends : [fork.Before]]);
                    continue;
            }
            var writes = CommandWrites.Of([c]);
            foreach (int variable in held.Keys.ToList())
                if (writes.Any || c.Code is Cmd.CallEvent or Cmd.Label or Cmd.Loop) held[variable] = (held[variable].From, false);
                else if (writes.Has(variable)) held.Remove(variable);
            if (c.Code == Cmd.StoreEventId) held[c.Arg(3)] = ([FromSquare], true);
            else if (c.Code == Cmd.Variable && c.Args.Length > 5 && c.Arg(0) == 0 && c.Arg(3) == 0 && c.Arg(4) == 0 && called.Contains(c.Arg(1))) held[c.Arg(1)] = ([line], true);
        }
    }

    private static Kept Joined(List<Kept> ways)
    {
        var joined = new Kept();
        foreach (int variable in ways.SelectMany(way => way.Keys).Distinct())
        {
            var holding = ways.Where(way => way.ContainsKey(variable)).Select(way => way[variable]).ToList();
            joined[variable] = ([.. holding.SelectMany(way => way.From).Distinct()], holding.Count == ways.Count && holding.TrueForAll(way => way.Sure));
        }
        return joined;
    }

    private static bool CallsByVariable(EventCommand c) => c.Code == Cmd.CallEvent && c.Arg(0) == 2;
}
