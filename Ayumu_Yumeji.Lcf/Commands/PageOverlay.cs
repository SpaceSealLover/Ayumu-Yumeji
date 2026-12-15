namespace Ayumu_Yumeji.Lcf;

public sealed class PageOverlay : IPageState
{
    private readonly record struct Fact(NeedKind Kind, int Id);

    private readonly Dictionary<Fact, int> _set;

    public PageOverlay(IPageState under) : this(under, []) { }

    private PageOverlay(IPageState under, Dictionary<Fact, int> set) => (Under, _set) = (under, set);

    public static PageOverlay From(IPageState under, IEnumerable<(NeedKind Kind, int Id, int Value)> facts)
    {
        var set = new Dictionary<Fact, int>();
        foreach (var (kind, id, value) in facts) set[new Fact(kind, id)] = value;
        return new PageOverlay(under, set);
    }

    public IPageState Under { get; }

    public bool Changed => _set.Any(fact => Of(Under, fact.Key) != fact.Value);

    public IEnumerable<(NeedKind Kind, int Id, int Value)> Facts => _set.Select(fact => (fact.Key.Kind, fact.Key.Id, fact.Value));

    public bool Switch(int id) => Value(new Fact(NeedKind.Switch, id)) != 0;

    public int Variable(int id) => Value(new Fact(NeedKind.Variable, id));

    public bool Held(int item) => Value(new Fact(NeedKind.Item, item)) != 0;

    public bool InParty(int actor) => Value(new Fact(NeedKind.Actor, actor)) != 0;

    public int TimerSeconds(int timer) => Value(new Fact(NeedKind.Other, timer));

    public PageOverlay On(IPageState under) => new(under, _set);

    public int Value(NeedKind kind, int id) => Value(new Fact(kind, id));

    public int Beneath(NeedKind kind, int id) => Of(Under, new Fact(kind, id));

    public PageOverlay With(NeedKind kind, int id, int value)
    {
        var fact = new Fact(kind, id);
        var set = new Dictionary<Fact, int>(_set);
        if (value == Of(Under, fact)) set.Remove(fact);
        else set[fact] = value;
        return new PageOverlay(Under, set);
    }

    public (PageOverlay? Shown, EventPage? Instead, bool Always) Show(MapEvent ev, EventPage page, bool is2003)
    {
        if (PageRules.Active(ev, this, is2003) == page) return (this, null, false);
        var wanted = page.Condition;
        int at = ev.Pages.IndexOf(page);
        var later = ev.Pages.GetRange(at + 1, ev.Pages.Count - at - 1);
        var read = new HashSet<Fact>();
        foreach (var c in later.Select(other => other.Condition).Append(wanted))
            foreach (var (_, kind, id) in PageRules.Reads(c, is2003)) read.Add(new Fact(kind, id));
        var set = _set.Where(fact => !read.Contains(fact.Key)).ToDictionary();
        var trial = new PageOverlay(Under, set);
        bool Holds(PageCondition c) => PageRules.Holds(c, trial, is2003);
        T With<T>(Fact fact, int value, Func<T> test)
        {
            bool had = set.TryGetValue(fact, out int old);
            set[fact] = value;
            var result = test();
            if (had) set[fact] = old;
            else set.Remove(fact);
            return result;
        }

        foreach (var (bit, fact, hold, _) in Literals(wanted, is2003))
            if (!Holds(wanted with { Flags = bit })) set[fact] = hold;

        var plain = wanted with { Flags = wanted.Flags & ~PageCondition.UsesVariable };
        var stuck = later.Where(other => !Literals(other.Condition, is2003).Any(literal =>
            With(literal.Fact, literal.Fail, () => !Holds(other.Condition with { Flags = literal.Bit }) && Holds(plain)))).ToHashSet();

        PageCondition Own(int id) => UsesVariable(wanted) && wanted.Variable == id ? wanted with { Flags = PageCondition.UsesVariable } : PageCondition.None;
        SortedSet<int> Values(int id)
        {
            var values = new SortedSet<int> { trial.Variable(id) };
            foreach (var c in later.Select(other => other.Condition).Append(wanted))
            {
                if (!UsesVariable(c) || c.Variable != id) continue;
                values.Add(c.Value);
                if (c.Value > int.MinValue) values.Add(c.Value - 1);
                if (c.Value < int.MaxValue) values.Add(c.Value + 1);
            }
            return values;
        }

        var variables = stuck.Where(other => UsesVariable(other.Condition)).Select(other => other.Condition.Variable).ToHashSet();
        if (UsesVariable(wanted)) variables.Add(wanted.Variable);
        foreach (int id in variables)
        {
            var fact = new Fact(NeedKind.Variable, id);
            var asking = later.Where(other => UsesVariable(other.Condition) && other.Condition.Variable == id).ToList();
            int now = trial.Variable(id);
            var allowed = Values(id).Where(value => With(fact, value, () => Holds(Own(id)))).ToList();
            if (allowed.Count == 0) continue;
            set[fact] = allowed.MinBy(value => With(fact, value, () => (asking.Count(other => stuck.Contains(other) && Holds(other.Condition)),
                                                                         asking.Count(other => !stuck.Contains(other) && Holds(other.Condition)),
                                                                         Math.Abs((long)value - now))));
        }

        foreach (var other in later)
        {
            if (!Holds(other.Condition)) continue;
            foreach (var (_, fact, _, fail) in Literals(other.Condition, is2003))
                if (With(fact, fail, () => !Holds(other.Condition) && Holds(wanted)))
                {
                    set[fact] = fail;
                    break;
                }
        }

        var shown = new PageOverlay(Under, set.Where(fact => !read.Contains(fact.Key) || Of(Under, fact.Key) != fact.Value).ToDictionary());
        var active = PageRules.Active(ev, shown, is2003);
        if (active == page) return (shown, null, false);
        bool always = active != null && stuck.Contains(active) && (!UsesVariable(active.Condition) || Values(active.Condition.Variable).All(value =>
            With(new Fact(NeedKind.Variable, active.Condition.Variable), value,
                 () => !Holds(Own(active.Condition.Variable)) || Holds(active.Condition with { Flags = PageCondition.UsesVariable }))));
        return (null, active, always);
    }

    private static bool UsesVariable(PageCondition c) => (c.Flags & PageCondition.UsesVariable) != 0;

    private static IEnumerable<(int Bit, Fact Fact, int Hold, int Fail)> Literals(PageCondition c, bool is2003)
    {
        foreach (var (bit, kind, id) in PageRules.Reads(c, is2003))
        {
            if (bit == PageCondition.UsesVariable) continue;
            int hold = kind != NeedKind.Other ? 1 : id == 1 ? c.Timer : c.Timer2;
            yield return (bit, new Fact(kind, id), hold, kind != NeedKind.Other ? 0 : hold + 1);
        }
    }

    private int Value(Fact fact) => _set.TryGetValue(fact, out int value) ? value : Of(Under, fact);

    private static int Of(IPageState state, Fact fact) => fact.Kind switch
    {
        NeedKind.Switch => state.Switch(fact.Id) ? 1 : 0,
        NeedKind.Variable => state.Variable(fact.Id),
        NeedKind.Item => state.Held(fact.Id) ? 1 : 0,
        NeedKind.Actor => state.InParty(fact.Id) ? 1 : 0,
        _ => state.TimerSeconds(fact.Id),
    };
}
