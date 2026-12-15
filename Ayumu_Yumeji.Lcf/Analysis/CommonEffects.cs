namespace Ayumu_Yumeji.Lcf;

internal sealed class CommonEffects
{
    private readonly IReadOnlyDictionary<int, CommonEvent> _events;
    private readonly Func<EventCommand, int> _of;
    private readonly Dictionary<int, int> _flags = [];

    public CommonEffects(IReadOnlyDictionary<int, CommonEvent> events, Func<EventCommand, int> of)
    {
        (_events, _of) = (events, of);
        var calls = new Dictionary<int, List<int>>();
        foreach (var (id, common) in events)
        {
            int flags = 0;
            foreach (var command in common.Commands)
            {
                flags |= of(command);
                if (Called(command) is int callee)
                {
                    if (!calls.TryGetValue(id, out var list)) calls[id] = list = [];
                    list.Add(callee);
                }
            }
            if (flags != 0) _flags[id] = flags;
        }
        for (bool more = true; more; )
        {
            more = false;
            foreach (var (id, callees) in calls)
            {
                int own = _flags.GetValueOrDefault(id), all = own;
                foreach (int callee in callees) all |= _flags.GetValueOrDefault(callee);
                if (all == own) continue;
                _flags[id] = all;
                more = true;
            }
        }
    }

    public static int? Called(EventCommand command) => command.Code == Cmd.CallEvent && command.Arg(0) == 0 ? command.Arg(1) : null;

    public static string Label(IReadOnlyDictionary<int, CommonEvent> events, int id) =>
        $"common event {id:0000} {(events.TryGetValue(id, out var common) ? common.Name : "")}".TrimEnd();

    public string Label(int id) => Label(_events, id);

    public (int Flags, int Common)? Find(EventCommand[] commands, int after = -1, int ignore = 0)
    {
        for (int line = after + 1; line < commands.Length; line++)
        {
            if (after >= 0 && Alternatives(commands, after, line)) continue;
            if ((_of(commands[line]) & ~ignore) is int own and not 0) return (own, 0);
            if (Called(commands[line]) is int callee && (_flags.GetValueOrDefault(callee) & ~ignore) is int inherited and not 0) return (inherited, callee);
        }
        return null;
    }

    private static bool Alternatives(EventCommand[] commands, int a, int b)
    {
        var (first, last) = a < b ? (a, b) : (b, a);
        int shallowest = int.MaxValue;
        for (int line = first + 1; line < last; line++) shallowest = Math.Min(shallowest, commands[line].Indent);
        if (shallowest >= Math.Min(commands[first].Indent, commands[last].Indent)) return false;
        for (int line = first + 1; line < last; line++)
            if (commands[line].Indent == shallowest && !IsSeparator(commands[line].Code)) return false;
        return true;
    }

    private static bool IsSeparator(int code) =>
        code is Cmd.Else or Cmd.ChoiceCase or Cmd.ShopTransaction or Cmd.ShopNoTransaction or Cmd.InnStay or Cmd.InnNoStay
            or Cmd.BattleVictory or Cmd.BattleEscape or Cmd.BattleDefeat or Cmd.BattleElse;

    public bool Any(EventCommand[] commands) => Find(commands) != null;
}
