using System.Text;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.Yume2kki;

internal sealed class Hero
{
    public string Name = "";
    public int Level = 1, Hp, HpBonus;
    public HashSet<int> Skills = [];
}

internal sealed class RunState
{
    public bool[] Switches = [false];
    public int[] Variables = [0];
    public Dictionary<int, int> Items = [];
    public List<int> Party = [];
    public int Gold, Map;
    public Dictionary<int, Hero> Heroes = [];

    private enum Change : byte { Switch, Variable, Item, Name, Level, Skill, Hp, Bonus, Map }

    private readonly List<(Change Kind, int Id, int Old, string? Text)> _journal = [];

    public int Mark => _journal.Count;

    public static RunState Blank(DatabaseView db)
    {
        var state = new RunState { Switches = new bool[db.SwitchCount + 2], Variables = new int[db.VariableCount + 2] };
        foreach (var (id, actor) in db.Actors)
            state.Heroes[id] = new Hero { Name = actor.Name, Level = actor.InitialLevel };
        return state;
    }

    public static RunState Of(SaveFile save, DatabaseView db)
    {
        var state = Blank(db);
        (state.Items, state.Party, state.Gold, state.Map) = (new Dictionary<int, int>(save.Items), [.. save.Party], save.Gold, save.MapId);
        for (int id = 1; id < state.Switches.Length; id++) state.Switches[id] = save.Switch(id);
        for (int id = 1; id < state.Variables.Length; id++) state.Variables[id] = save.Variable(id);
        foreach (var (id, actor) in save.Actors)
        {
            var hero = state.Hero(id);
            if (actor.Name != null) hero.Name = actor.Name;
            hero.Level = actor.Level;
            hero.Hp = actor.Hp;
            hero.HpBonus = actor.HpBonus;
            hero.Skills = [.. actor.Skills.Select(s => (int)s)];
        }
        return state;
    }

    public RunState Clone() => new()
    {
        Switches = [.. Switches],
        Variables = [.. Variables],
        Items = new Dictionary<int, int>(Items),
        Party = [.. Party],
        Gold = Gold,
        Map = Map,
        Heroes = Heroes.ToDictionary(h => h.Key, h => new Hero { Name = h.Value.Name, Level = h.Value.Level, Hp = h.Value.Hp, HpBonus = h.Value.HpBonus, Skills = [.. h.Value.Skills] }),
    };

    public Hero Hero(int id)
    {
        if (!Heroes.TryGetValue(id, out var hero)) Heroes[id] = hero = new Hero();
        return hero;
    }

    public bool Switch(int id) => id > 0 && id < Switches.Length && Switches[id];

    public int Variable(int id) => id > 0 && id < Variables.Length ? Variables[id] : 0;

    public int Item(int id) => Items.GetValueOrDefault(id);

    public void SetSwitch(int id, bool on)
    {
        if (id <= 0 || id >= Switches.Length || Switches[id] == on) return;
        _journal.Add((Change.Switch, id, Switches[id] ? 1 : 0, null));
        Switches[id] = on;
    }

    public void SetVariable(int id, long value)
    {
        if (id <= 0 || id >= Variables.Length) return;
        int clamped = (int)Math.Clamp(value, EventRun.Least, EventRun.Most);
        if (Variables[id] == clamped) return;
        _journal.Add((Change.Variable, id, Variables[id], null));
        Variables[id] = clamped;
    }

    public void SetItem(int id, int count)
    {
        count = Math.Clamp(count, 0, 99);
        if (Item(id) == count) return;
        _journal.Add((Change.Item, id, Item(id), null));
        if (count == 0) Items.Remove(id);
        else Items[id] = count;
    }

    public void SetName(int actor, string name)
    {
        var hero = Hero(actor);
        if (hero.Name == name) return;
        _journal.Add((Change.Name, actor, 0, hero.Name));
        hero.Name = name;
    }

    public void SetLevel(int actor, int level)
    {
        var hero = Hero(actor);
        if (hero.Level == level) return;
        _journal.Add((Change.Level, actor, hero.Level, null));
        hero.Level = level;
    }

    public void SetSkill(int actor, int skill, bool learned)
    {
        var skills = Hero(actor).Skills;
        if (skills.Contains(skill) == learned) return;
        _journal.Add((Change.Skill, actor, learned ? skill : -skill, null));
        if (learned) skills.Add(skill);
        else skills.Remove(skill);
    }

    public void SetHp(int actor, int bonus, int hp)
    {
        var hero = Hero(actor);
        if (hero.HpBonus != bonus) _journal.Add((Change.Bonus, actor, hero.HpBonus, null));
        if (hero.Hp != hp) _journal.Add((Change.Hp, actor, hero.Hp, null));
        (hero.HpBonus, hero.Hp) = (bonus, hp);
    }

    public void SetMap(int map)
    {
        if (Map == map) return;
        _journal.Add((Change.Map, 0, Map, null));
        Map = map;
    }

    public void Touched(int mark, HashSet<int> variables, HashSet<int> switches)
    {
        for (int i = mark; i < _journal.Count; i++)
            if (_journal[i].Kind == Change.Variable) variables.Add(_journal[i].Id);
            else if (_journal[i].Kind == Change.Switch) switches.Add(_journal[i].Id);
    }

    public void Undo(int mark)
    {
        for (int i = _journal.Count - 1; i >= mark; i--)
        {
            var (kind, id, old, text) = _journal[i];
            switch (kind)
            {
                case Change.Switch: Switches[id] = old != 0; break;
                case Change.Variable: Variables[id] = old; break;
                case Change.Item:
                    if (old == 0) Items.Remove(id);
                    else Items[id] = old;
                    break;
                case Change.Name: Hero(id).Name = text!; break;
                case Change.Level: Hero(id).Level = old; break;
                case Change.Skill:
                    if (old > 0) Hero(id).Skills.Remove(old);
                    else Hero(id).Skills.Add(-old);
                    break;
                case Change.Hp: Hero(id).Hp = old; break;
                case Change.Bonus: Hero(id).HpBonus = old; break;
                case Change.Map: Map = old; break;
            }
        }
        _journal.RemoveRange(mark, _journal.Count - mark);
    }
}

internal sealed class CountLimitException() : Exception("The count did not finish.");

internal sealed class GameCode(GameSnapshot game)
{
    public GameSnapshot Game { get; } = game;
    public DatabaseView Db => Game.Database;
    public Encoding Encoding => Game.Encoding;

    private readonly Dictionary<int, Map?> _maps = [];

    public Map? Map(int id)
    {
        lock (_maps)
        {
            if (!_maps.TryGetValue(id, out var map)) _maps[id] = map = Load(id);
            return map;
        }
    }

    private Map? Load(int id)
    {
        try
        {
            return Game.MapFiles.ContainsKey(id) ? Game.LoadMap(id) : null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException)
        {
            return null;
        }
    }

    private readonly Dictionary<EventCommand, string> _texts = new(ReferenceEqualityComparer.Instance);

    public string Text(EventCommand c)
    {
        lock (_texts)
        {
            if (!_texts.TryGetValue(c, out string? text)) _texts[c] = text = c.Text(Encoding);
            return text;
        }
    }
}

internal sealed class EventRun(GameCode code, RunState state)
{
    public const int Least = -999999, Most = 999999;
    private const int StepLimit = 30_000_000, DeepestCall = 64;

    public static readonly int[] Unexpected = [Cmd.ShowChoice, Cmd.InputNumber, Cmd.Timer, Cmd.Teleport, Cmd.KeyInput, Cmd.GameOver, Cmd.ReturnToTitle];

    public HashSet<int> Reached { get; } = [];
    public Action<EventCommand, int, int>? Added { get; init; }

    private long _steps;
    private readonly Random _random = new(1);

    public void Common(int id)
    {
        if (code.Db.CommonEvents.TryGetValue(id, out var ce)) Run(ce.Commands, 0, 0);
    }

    public void Run(EventCommand[] commands, int thisEvent) => Run(commands, thisEvent, 0);

    private int Operand(int kind, int a, int b) => kind switch
    {
        0 => a,
        1 => state.Variable(a),
        2 => state.Variable(state.Variable(a)),
        3 => _random.Next(Math.Min(a, b), Math.Max(a, b) + 1),
        4 => b == 0 ? state.Item(a) : 0,
        5 => b == 0 ? state.Hero(a).Level : b == 2 ? state.Hero(a).Hp : 0,
        7 => a == 0 ? state.Gold : a == 2 ? state.Party.Count : 0,
        _ => 0,
    };

    public static bool Compare(int left, int op, int right) => op switch
    {
        0 => left == right,
        1 => left >= right,
        2 => left <= right,
        3 => left > right,
        4 => left < right,
        _ => left != right,
    };

    public bool Holds(EventCommand c)
    {
        switch (c.Arg(0))
        {
            case 0: return state.Switch(c.Arg(1)) == (c.Arg(2) == 0);
            case 1: return Compare(state.Variable(c.Arg(1)), c.Arg(4), c.Arg(2) == 0 ? c.Arg(3) : state.Variable(c.Arg(3)));
            case 3: return c.Arg(2) == 0 ? state.Gold >= c.Arg(1) : state.Gold <= c.Arg(1);
            case 4: return state.Item(c.Arg(1)) > 0 == (c.Arg(2) == 0);
            case 5:
                var hero = state.Hero(c.Arg(1));
                return c.Arg(2) switch
                {
                    0 => state.Party.Contains(c.Arg(1)),
                    1 => hero.Name == code.Text(c),
                    2 => hero.Level >= c.Arg(3),
                    3 => hero.Hp >= c.Arg(3),
                    4 => hero.Skills.Contains(c.Arg(3)),
                    _ => false,
                };
            default: return false;
        }
    }

    private IEnumerable<int> Targets(EventCommand c) => c.Arg(0) switch
    {
        0 => [c.Arg(1)],
        1 => Enumerable.Range(c.Arg(1), Math.Max(0, c.Arg(2) - c.Arg(1) + 1)),
        _ => [state.Variable(c.Arg(1))],
    };

    private IEnumerable<int> Actors(EventCommand c) => c.Arg(0) switch
    {
        0 => state.Party.ToArray(),
        1 => [c.Arg(1)],
        _ => [state.Variable(c.Arg(1))],
    };

    private void CallMapEvent(int ev, int page, int thisEvent, int depth)
    {
        int id = ev == 10005 ? thisEvent : ev;
        if (code.Map(state.Map) is not { } map || !map.Events.TryGetValue(id, out var found)) return;
        if (found.Pages.FirstOrDefault(p => p.Number == page) is { } called) Run(called.Commands, id, depth + 1);
    }

    private void Run(EventCommand[] cmds, int thisEvent, int depth)
    {
        if (depth > DeepestCall) throw new CountLimitException();
        int n = cmds.Length, i = 0;
        while (i < n)
        {
            if (++_steps > StepLimit) throw new CountLimitException();
            var c = cmds[i];
            switch (c.Code)
            {
                case Cmd.Branch:
                    if (!Holds(c))
                    {
                        i++;
                        while (i < n && !(cmds[i].Indent <= c.Indent && cmds[i].Code is Cmd.Else or Cmd.EndBranch)) i++;
                    }
                    i++;
                    continue;
                case Cmd.Else or Cmd.ChoiceCase:
                    i++;
                    while (i < n && !(cmds[i].Indent <= c.Indent && cmds[i].Code is Cmd.EndBranch or Cmd.ChoiceEnd)) i++;
                    continue;
                case Cmd.EndLoop:
                    int loop = i;
                    while (loop >= 0 && !(cmds[loop].Indent == c.Indent && cmds[loop].Code == Cmd.Loop)) loop--;
                    i = loop + 1;
                    continue;
                case Cmd.BreakLoop:
                    int passed = c.Code;
                    i++;
                    while (i < n && passed != Cmd.EndLoop) passed = cmds[i++].Code;
                    continue;
                case Cmd.JumpToLabel:
                    int label = Array.FindIndex(cmds, x => x.Code == Cmd.Label && x.Args.Length > 0 && x.Arg(0) == c.Arg(0));
                    i = (label >= 0 ? label : i) + 1;
                    continue;
                case Cmd.EndEvent:
                    return;
                case Cmd.CallEvent:
                    if (c.Arg(0) == 0)
                    {
                        if (code.Db.CommonEvents.TryGetValue(c.Arg(1), out var ce)) Run(ce.Commands, 0, depth + 1);
                    }
                    else if (c.Arg(0) == 1) CallMapEvent(c.Arg(1), c.Arg(2), thisEvent, depth);
                    else if (c.Arg(0) == 2) CallMapEvent(state.Variable(c.Arg(1)), state.Variable(c.Arg(2)), thisEvent, depth);
                    break;
                case Cmd.Switch:
                    foreach (int id in Targets(c))
                        state.SetSwitch(id, c.Arg(3) == 2 ? !state.Switch(id) : c.Arg(3) == 0);
                    break;
                case Cmd.Variable:
                    foreach (int id in Targets(c))
                    {
                        int value = Operand(c.Arg(4), c.Arg(5), c.Arg(6));
                        long was = state.Variable(id);
                        state.SetVariable(id, c.Arg(3) switch
                        {
                            0 => value,
                            1 => was + value,
                            2 => was - value,
                            3 => was * value,
                            4 => value != 0 ? was / value : was,
                            5 => value != 0 ? was % value : 0,
                            _ => was,
                        });
                        if (c.Arg(3) == 1) Added?.Invoke(c, id, value);
                    }
                    break;
                case Cmd.HeroName:
                    state.SetName(c.Arg(0), code.Text(c));
                    break;
                case Cmd.Skills:
                    int skill = c.Arg(3) == 0 ? c.Arg(4) : state.Variable(c.Arg(4));
                    foreach (int actor in Actors(c)) state.SetSkill(actor, skill, c.Arg(2) == 0);
                    break;
                case Cmd.Level:
                    int levels = c.Arg(3) == 0 ? c.Arg(4) : state.Variable(c.Arg(4));
                    int top = code.Db.Is2003 ? 99 : 50;
                    foreach (int actor in Actors(c))
                        state.SetLevel(actor, Math.Clamp(state.Hero(actor).Level + (c.Arg(2) == 0 ? levels : -levels), 1, top));
                    break;
                case Cmd.Item:
                    int item = c.Arg(1) == 0 ? c.Arg(2) : state.Variable(c.Arg(2));
                    int count = c.Arg(3) == 0 ? c.Arg(4) : state.Variable(c.Arg(4));
                    state.SetItem(item, state.Item(item) + (c.Arg(0) == 0 ? count : -count));
                    break;
                case Cmd.MemorizeLocation:
                    state.SetVariable(c.Arg(0), state.Map);
                    state.SetVariable(c.Arg(1), 0);
                    state.SetVariable(c.Arg(2), 0);
                    break;
                case Cmd.SetVehicleLocation when c.Arg(0) == -1:
                    state.SetMap(c.Arg(1) == 0 ? c.Arg(2) : state.Variable(c.Arg(2)));
                    break;
                default:
                    if (Array.IndexOf(Unexpected, c.Code) >= 0) Reached.Add(c.Code);
                    break;
            }
            i++;
        }
    }
}
