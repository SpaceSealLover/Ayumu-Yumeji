namespace Ayumu_Yumeji.Lcf;

public readonly record struct Lead(CommandPlace At, int Through, int ToMap, int ToX, int ToY, int Guard, bool Several, int FromX = -1, int FromY = -1)
{
    public bool Known => ToX >= 0 && ToY >= 0;

    public WayKind Kind(Guard[] guards) => WayTeleport.KindOf(guards, Guard, Several);
}

public readonly record struct Destination(Lead Lead, WayKind Kind, int Count)
{
    public int Map => Lead.ToMap;
    public int From => Lead.At.Map;
}

public sealed class MapLeads
{
    public static readonly MapLeads None = new([], [], [], [], [], []);

    public IReadOnlyDictionary<int, Destination[]> Events { get; }
    public Destination[] Maps { get; }
    public Destination[] Sources { get; }
    public IReadOnlyDictionary<(int X, int Y), Lead[]> Arrivals { get; }

    private readonly Lead[] _from, _into;

    internal MapLeads(Dictionary<int, Destination[]> events, Destination[] maps, Destination[] sources, Dictionary<(int X, int Y), Lead[]> arrivals,
                      Lead[] from, Lead[] into) =>
        (Events, Maps, Sources, Arrivals, _from, _into) = (events, maps, sources, arrivals, from, into);

    public ReadOnlySpan<Destination> Of(int ev) => Events.TryGetValue(ev, out var found) ? found : [];

    public IEnumerable<Lead> Through(int ev, Destination to) =>
        _from.Where(lead => lead.At.Event == ev && lead.ToMap == to.Map && lead.ToX == to.Lead.ToX && lead.ToY == to.Lead.ToY);

    public IEnumerable<Lead> From(int map) => _into.Where(lead => lead.At.Map == map);

    public static (Lead Lead, bool? Open) Under(Guard[] guards, IEnumerable<Lead> leads, IPageState state, int shows = 0) =>
        leads.Select(lead => (Lead: lead, Open: shows != 0 && lead.At.Page != shows ? false : Open(guards[lead.Guard], lead.Several, state)))
             .OrderBy(way => way.Open switch { true => 0, null => 1, false => 2 })
             .ThenBy(way => MapGraph.Cost(guards, way.Lead.Guard, way.Lead.Several, null))
             .First();

    public static bool? Open(Guard guard, bool several, IPageState state) => guard.Status(state) is var status && status == true && several ? null : status;

    public static MapLeads FromIndex(GameIndex index, int map)
    {
        var from = new List<Lead>();
        var into = new List<Lead>();
        foreach (var link in index.Links)
        {
            if (link.FromMap != map && link.ToMap != map) continue;
            var lead = new Lead(new CommandPlace(link.FromMap, link.Event, link.Page, link.Line), 0, link.ToMap, link.ToX, link.ToY, link.Guard, false, link.X, link.Y);
            if (link.FromMap == map) from.Add(lead);
            if (link.ToMap == map) into.Add(lead);
        }
        foreach (var teleport in index.VariableTeleports)
            if (teleport.At.Map == map && teleport.Maps is { Anything: false, Runs.Count: > 0 } maps && maps.Size <= AnalysisLimits.Current.Targets)
                foreach (var (first, last) in maps.Runs)
                    for (int target = first; target <= last; target++)
                        from.Add(new Lead(teleport.At, 0, target, teleport.X, teleport.Y, teleport.Guard, false));
        return Make(map, index.Guards, Sorted(from), Sorted(into));
    }

    internal static Lead[] Sorted(List<Lead> leads)
    {
        var sorted = leads.ToArray();
        Array.Sort(sorted, static (a, b) => (a.At.Map, a.At.Event, a.At.Page, a.At.Line, a.ToMap, a.ToX, a.ToY).CompareTo((b.At.Map, b.At.Event, b.At.Page, b.At.Line, b.ToMap, b.ToX, b.ToY)));
        return sorted;
    }

    internal static MapLeads Make(int map, Guard[] guards, Lead[] from, Lead[] into)
    {
        var events = new Dictionary<int, Destination[]>();
        var list = new List<Destination>();
        var maps = new Dictionary<int, Destination>();
        for (int i = 0; i < from.Length; )
        {
            int ev = from[i].At.Event;
            list.Clear();
            for (; i < from.Length && from[i].At.Event == ev; i++)
            {
                int at = list.FindIndex(d => d.Lead.ToMap == from[i].ToMap && d.Lead.ToX == from[i].ToX && d.Lead.ToY == from[i].ToY);
                if (at < 0) list.Add(new Destination(from[i], from[i].Kind(guards), 1));
                else list[at] = Merge(guards, list[at], from[i]);
                if (from[i].ToMap != map) Group(guards, maps, from[i].ToMap, from[i]);
            }
            list.Sort(static (a, b) => (a.Kind, a.Map, a.Lead.ToX, a.Lead.ToY).CompareTo((b.Kind, b.Map, b.Lead.ToX, b.Lead.ToY)));
            events[ev] = [.. list];
        }
        var sources = new Dictionary<int, Destination>();
        var arrivals = new Dictionary<(int X, int Y), List<Lead>>();
        foreach (var lead in into)
        {
            if (lead.At.Map != map) Group(guards, sources, lead.At.Map, lead);
            if (!lead.Known) continue;
            if (!arrivals.TryGetValue((lead.ToX, lead.ToY), out var arriving)) arrivals[(lead.ToX, lead.ToY)] = arriving = [];
            if (lead.At.Map == map) arriving.Insert(arriving.FindLastIndex(l => l.At.Map == map) + 1, lead);
            else arriving.Add(lead);
        }
        return new MapLeads(events, [.. maps.Values.OrderBy(d => d.Map)], [.. sources.Values.OrderBy(d => d.From)],
                            arrivals.ToDictionary(a => a.Key, a => a.Value.ToArray()), from, into);
    }

    private static void Group(Guard[] guards, Dictionary<int, Destination> by, int key, Lead lead) =>
        by[key] = by.TryGetValue(key, out var known) ? Merge(guards, known, lead) : new Destination(lead, lead.Kind(guards), 1);

    private static Destination Merge(Guard[] guards, Destination known, Lead lead)
    {
        var kind = lead.Kind(guards);
        var best = MapGraph.Cost(guards, lead.Guard, lead.Several, null) < MapGraph.Cost(guards, known.Lead.Guard, known.Lead.Several, null) ? lead : known.Lead;
        return new Destination(best, kind < known.Kind ? kind : known.Kind, known.Count + 1);
    }
}

public sealed partial class MapGraph
{
    public MapLeads LeadsOf(int map) =>
        NodeOf(map) is >= 0 and int node ? MapLeads.Make(map, Guards, _leadsFrom[node], _leadsInto[node]) : MapLeads.None;
}

public static class WayWords
{
    public static string Sentence(string phrase) => phrase.Length == 0 ? "" : char.ToUpperInvariant(phrase[0]) + phrase[1..] + ".";

    public static string Marked(string conditions, bool? open) =>
        $"{conditions.TrimEnd('.')} ({(open == true ? "open" : open == false ? "closed" : "can't tell")})";

    public static string Kind(WayKind kind) => kind switch
    {
        WayKind.Chance => "chance", WayKind.Conditional => "conditional", WayKind.Uncertain => "uncertain", _ => "free",
    };

    public static List<string> Conditions(Guard guard, bool several, Database db, Translation? translation)
    {
        var lines = new List<string>(2);
        if (guard.Text(db, translation) is { Length: > 0 } needs) lines.Add(Sentence(needs));
        if (several) lines.Add("Its teleport takes the map from variables that can hold several maps.");
        return lines;
    }

    public static string Status(Guard guard, bool several, Database db, Translation? translation, IPageState state) =>
        guard.Status(state) switch
        {
            false => "Closed: " + guard.Why(db, translation, state),
            true when !several => "Open",
            _ => guard.Unsure(db, translation, state) is { Length: > 0 } unsure ? "Can't tell: depends on " + unsure : "Can't tell",
        };
}
