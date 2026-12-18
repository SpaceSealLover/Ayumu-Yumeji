namespace Ayumu_Yumeji.Lcf;

internal sealed class CommandWrites
{
    public const int ThisEvent = 10005;

    public bool Any, Yields, Transfers, ByVariables, AnySwitch;
    public readonly HashSet<int> Variables = [];
    public readonly List<(int First, int Last)> Runs = [];
    public readonly HashSet<int> SwitchesOn = [];
    public readonly HashSet<int> Calls = [];
    public readonly HashSet<(int Event, int Page)> MapCalls = [];

    public bool Has(int variable)
    {
        if (Any || Variables.Contains(variable)) return true;
        foreach (var (first, last) in Runs)
            if (first <= variable && variable <= last) return true;
        return false;
    }

    public bool TurnsOn(int sw) => AnySwitch || SwitchesOn.Contains(sw);

    public void Add(CommandWrites other)
    {
        (Any, Yields, Transfers, ByVariables) = (Any | other.Any, Yields | other.Yields, Transfers | other.Transfers, ByVariables | other.ByVariables);
        AnySwitch |= other.AnySwitch;
        Variables.UnionWith(other.Variables);
        Runs.AddRange(other.Runs);
        SwitchesOn.UnionWith(other.SwitchesOn);
        MapCalls.UnionWith(other.MapCalls);
    }

    public static void TurnOn(EventCommand c, HashSet<int> into, ref bool any)
    {
        if (c.Arg(3) == 1) return;
        if (c.Arg(0) == 0) into.Add(c.Arg(1));
        else if (c.Arg(0) == 1 && Math.Abs((long)c.Arg(2) - c.Arg(1)) < 64)
            for (int sw = Math.Min(c.Arg(1), c.Arg(2)); sw <= Math.Max(c.Arg(1), c.Arg(2)); sw++) into.Add(sw);
        else any = true;
    }

    private void AddForm(EventCommand c)
    {
        if (c.Code == Cmd.Script) AddScriptResults(c);
        if (CommandForms.Of(c.Code, true) is not { } def) return;
        foreach (var param in def.Params)
        {
            if (param.Kind is not (ParamKind.Variable or ParamKind.Switch) || !param.Used(c.Args)) continue;
            int id = param.Read(c.Args);
            if (param.Kind == ParamKind.Switch)
            {
                if (param.Writes) SwitchesOn.Add(id);
            }
            else if (param.Through || param.Writes && param.Run < 0) Any = true;
            else if (!param.Writes) continue;
            else if (param.Run > 1) Runs.Add((id, id + param.Run - 1));
            else Variables.Add(id);
        }
    }

    internal static IEnumerable<(int Type, int Id)> ScriptResults(EventCommand c)
    {
        for (int i = 0; i < c.Arg(4) && i < 4096; i++) yield return (c.Arg(5 + i * 2), c.Arg(6 + i * 2));
    }

    private void AddScriptResults(EventCommand c)
    {
        foreach (var (type, id) in ScriptResults(c))
            switch (type)
            {
                case 0: SwitchesOn.Add(id); break;
                case 1: AnySwitch = true; break;
                case 2: Variables.Add(id); break;
                case 3: Any = true; break;
            }
    }

    public static bool Unknown(int code) => code is > 10 and < 10000 or >= 30000;

    public static bool Still(int code) => code is Cmd.EmptyLine or Cmd.End or Cmd.Switch or Cmd.Comment or Cmd.CommentLine
        or Cmd.Branch or Cmd.Else or Cmd.EndBranch or Cmd.Loop or Cmd.BreakLoop or Cmd.EndLoop or Cmd.Label or Cmd.JumpToLabel
        or Cmd.PlaySound or Cmd.PlayBgm or Cmd.GetSaveInfo or Cmd.GetMousePosition or Cmd.SetMousePosition or Cmd.ControlVariableArray
        or Cmd.KeyInputEx or Cmd.RewriteMap or Cmd.ControlGlobalSave or Cmd.ChangePictureId or Cmd.SetGameOption or Cmd.GetGameInfo
        or Cmd.SetInterpreterFlag or Cmd.TriggerEventAt or Cmd.EndLoadProcess or Cmd.ProcessJson or Cmd.ControlStrings or Cmd.ControlBattle
        or Cmd.ControlAtbGauge or Cmd.ChangeBattleCommandEx or Cmd.GetBattleInfo;

    public static bool KeepsTime(EventCommand c) => c.Args.Length > 8 && (c.Arg(8) & 1) != 0;

    public static CommandWrites Of(ReadOnlySpan<EventCommand> commands)
    {
        var writes = new CommandWrites();
        foreach (var c in commands)
        {
            foreach (var uses in CommandExpressions.Of(c))
            {
                writes.Variables.UnionWith(uses.WriteVariables);
                writes.SwitchesOn.UnionWith(uses.WriteSwitches);
            }
            switch (c.Code)
            {
                case Cmd.Variable:
                    if (c.Arg(0) == 0) writes.Variables.Add(c.Arg(1));
                    else if (c.Arg(0) == 1) writes.Runs.Add((Math.Min(c.Arg(1), c.Arg(2)), Math.Max(c.Arg(1), c.Arg(2))));
                    else writes.Any = true;
                    break;
                case Cmd.Switch:
                    TurnOn(c, writes.SwitchesOn, ref writes.AnySwitch);
                    break;
                case Cmd.MemorizeLocation:
                    for (int i = 0; i < 3; i++) writes.Variables.Add(c.Arg(i));
                    break;
                case Cmd.StoreTerrainId or Cmd.StoreEventId:
                    writes.Variables.Add(c.Arg(3));
                    break;
                case Cmd.InputNumber:
                    writes.Variables.Add(c.Arg(1));
                    writes.Yields = true;
                    break;
                case Cmd.KeyInput:
                    writes.Variables.Add(c.Arg(0));
                    if (KeepsTime(c)) writes.Variables.Add(c.Arg(7));
                    writes.Yields = true;
                    break;
                case Cmd.CallEvent:
                    if (c.Arg(0) == 0) writes.Calls.Add(c.Arg(1));
                    else if (c.Arg(0) == 1 && (c.Arg(1) <= MapEvent.MostId || c.Arg(1) == ThisEvent)) writes.MapCalls.Add((c.Arg(1), c.Arg(2)));
                    else writes.Any = true;
                    break;
                case Cmd.EnemyEncounter or Cmd.LoadGame or Cmd.CallCommand:
                    writes.Any = true;
                    break;
                case var code when CommandEdit.Extended(code):
                    writes.Yields |= !Still(code);
                    writes.AddForm(c);
                    break;
                default:
                    if (Unknown(c.Code)) writes.Any = true;
                    else if (c.PartyTarget != null || c.PartyMapVariable > 0)
                    {
                        writes.Transfers = writes.Yields = true;
                        writes.ByVariables |= c.PartyMapVariable > 0;
                    }
                    else if (!Still(c.Code)) writes.Yields = true;
                    break;
            }
        }
        return writes;
    }

    public static (Dictionary<int, CommandWrites> Commons, CommandWrites Parallel, List<(int Switch, CommandWrites Writes)> Switched)
        Summaries(IReadOnlyDictionary<int, CommonEvent> commonEvents)
    {
        var own = commonEvents.ToDictionary(e => e.Key, e => Of(e.Value.Commands));
        var commons = new Dictionary<int, CommandWrites>();
        foreach (int id in own.Keys)
        {
            var all = new CommandWrites();
            var seen = new HashSet<int>();
            var next = new Stack<int>();
            next.Push(id);
            while (next.TryPop(out int at))
            {
                if (!seen.Add(at) || !own.TryGetValue(at, out var writes)) continue;
                all.Add(writes);
                foreach (int called in writes.Calls) next.Push(called);
            }
            commons[id] = all;
        }
        var parallel = new CommandWrites();
        var switched = new List<(int Switch, CommandWrites Writes)>();
        foreach (var common in commonEvents.Values)
            if (common.Trigger != 4) continue;
            else if (common.UsesSwitch) switched.Add((common.SwitchId, commons[common.Id]));
            else parallel.Add(commons[common.Id]);
        return (commons, parallel, switched);
    }
}
