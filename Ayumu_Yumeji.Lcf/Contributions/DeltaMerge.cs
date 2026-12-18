using System.Text;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public enum DeltaAction { Take, Renumber, Update, Keep, Remove }

public sealed record Placed(int To, string Hash);

public sealed class DeltaItem(DeltaChange change, DeltaAction action, DeltaAction[] options, string why)
{
    public DeltaChange Change { get; } = change;
    public DeltaAction Action { get; set; } = action;
    public int To { get; internal set; } = change.Id;
    public IReadOnlyList<DeltaAction> Options { get; internal set; } = options;
    public string Why { get; internal set; } = why;
    public bool Choice => Options.Count > 1;
    public int Match { get; internal init; }
    internal bool Known { get; init; }
}

public sealed class DeltaMerge
{
    public IReadOnlyList<DeltaItem> Items => _items;
    public IReadOnlyList<string> Notes => _notes;
    public int Same { get; private set; }
    public string Identity { get; }
    public string MadeFrom { get; }
    public Dictionary<string, Placed> Placements { get; } = [];

    private readonly Game _game, _over;
    private readonly string _delta;
    private readonly List<DeltaItem> _items = [], _settled = [];
    private readonly List<string> _notes = [];
    private readonly Dictionary<string, HashSet<int>> _used = [];
    private readonly IReadOnlyDictionary<string, Placed> _before;
    private readonly GameIndex? _index;
    private bool _older;

    private const string Switches = "switches", Variables = "variables", Strings = "strings", ItemsGroup = "items", ActorsGroup = "actors", Commons = "common", Maps = "map";

    private DeltaMerge(Game game, Game over, string delta, string identity, string madeFrom, GameIndex? index, IReadOnlyDictionary<string, Placed>? before)
    {
        (_game, _over, _delta, Identity, MadeFrom, _before, _index) = (game, over, delta, identity, madeFrom, before ?? new Dictionary<string, Placed>(), index);
        if (index == null) return;
        _used[Switches] = NumberAllocator.Used(index, switches: true, game.Database.SwitchCount);
        _used[Variables] = NumberAllocator.Used(index, switches: false, game.Database.VariableCount);
    }

    private NumberRange? _range;
    private readonly HashSet<(string Group, int Id)> _given = [];

    public static DeltaMerge Plan(Game game, string delta, string? baseFolder = null, GameIndex? index = null,
                                  IReadOnlyDictionary<string, Dictionary<string, Placed>>? history = null, IReadOnlyList<NumberRange>? ranges = null)
    {
        if (!Directory.Exists(delta)) throw new DirectoryNotFoundException($"{delta} doesn't exist.");
        if (game.Layers.Append(baseFolder).Any(folder => folder != null && DeltaFolder.Overlaps(folder, delta)))
            throw new IOException("Pick a delta folder that is outside the game folder and outside its own delta folder.");
        if (!DeltaFolder.Fits(delta)) throw new IOException("That folder doesn't look like a delta folder.");
        int page = game.IsEasyRpg ? 0 : game.Encoding.CodePage;
        var under = baseFolder == null ? game : Game.Open(baseFolder, page, readOnly: true);
        var over = Game.Open(under.Folder, page, readOnly: true, [.. under.Deltas, delta]);
        var meta = DeltaFolder.Read(delta);
        string identity = meta?.Id ?? Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(delta)));
        var merge = new DeltaMerge(game, over, delta, identity, meta?.Game ?? "", index, history?.GetValueOrDefault(identity));
        var found = DeltaFolder.Compare(under, over, uses: baseFolder != null);
        var described = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (baseFolder == null && meta != null)
        {
            foreach (var file in meta.Files)
                if (DeltaFolder.FileHash(Path.Combine(delta, file.Path)) == file.Hash) described.Add(file.Path);
            bool whole = described.Count == meta.Files.Count && DeltaFolder.Files(delta).Count == meta.Files.Count;
            found.RemoveAll(c => described.Contains(c.File));
            found.AddRange(meta.Changes.Where(c => c.File.Length == 0 ? whole : described.Contains(c.File)));
            if (!whole) merge._notes.Add($"The delta's {DeltaFolder.MetadataFile} doesn't match all of its files, so those files were compared with this game.");
        }
        bool Exact(DeltaChange change) => baseFolder != null || change.File.Length == 0 || described.Contains(change.File);
        merge.Same = DeltaFolder.Files(delta).Count(f => game.FileOf(f) is { } mine && DeltaFolder.SameFile(mine, Path.Combine(delta, f)));
        if (found.Exists(change => !Exact(change))) merge.Older(found.Where(change => !Exact(change)));
        foreach (var change in found)
            if (merge.Decide(change, Exact(change)) is { } item) merge._items.Add(item);
        var moved = merge._items.Where(i => i.Change.Part == DeltaChange.MapPart && i.Action is DeltaAction.Renumber or DeltaAction.Update).Select(i => i.Change.Id).ToHashSet();
        merge._items.RemoveAll(i => i.Change.Part == DeltaChange.TreePart && moved.Contains(i.Change.Id));
        merge._range = meta?.Contributor is { Length: > 0 } author ? ranges?.FirstOrDefault(range => range.Name == author) : null;
        if (merge._range is { } own && own.Outside(found) is { } outside) merge._notes.Add($"{own.Name} writes outside their range: {outside}.");
        merge.Number();
        if (merge._range is { } theirs && merge._items.Exists(i => i.Action == DeltaAction.Renumber && merge.Group(i.Change) is Switches or Variables &&
                                                                  !theirs.Holds(merge.Group(i.Change) == Switches, i.To)))
            merge._notes.Add($"{theirs.Name}'s range is full, so some of their numbers go after the highest one.");
        merge.Safety(guessing: found.Exists(change => !Exact(change)));
        merge.Settle();
        return merge;
    }

    private void Older(IEnumerable<DeltaChange> guessed)
    {
        string database = Path.GetFileName(_over.Database.Path), tree = Path.GetFileName(_over.Tree.Path);
        bool ahead = (File.Exists(Path.Combine(_delta, database)) && DbSections.All.Any(section => section.IsTable &&
                         _game.Database.Table(section).Keys.Any(id => DeltaFolder.Record(section, _game.Database.Table(section), id) != null &&
                                                                      DeltaFolder.Record(section, _over.Database.Table(section), id) == null))) ||
                     (File.Exists(Path.Combine(_delta, tree)) && _game.Tree.Maps.Keys.Any(id => !_over.Tree.Maps.ContainsKey(id)));
        int same = 0, other = 0;
        foreach (var change in guessed)
            if (Bytes(_game, change, change.Id) != null && Bytes(_over, change, change.Id) != null)
            {
                if (Name(_game, change, change.Id) == Name(_over, change, change.Id)) same++;
                else other++;
            }
        _older = ahead && same > other;
        if (_older)
            _notes.Add("The delta is older than this game, so where both have something under the same number, this game's is kept unless you choose otherwise.");
    }

    private string? Group(DeltaChange change) => change.Part switch
    {
        Switches or Variables or Strings or ItemsGroup or ActorsGroup or Commons => change.Part,
        DeltaChange.MapPart when _over.Tree.Maps.ContainsKey(change.Id) => Maps,
        DeltaChange.TreePart when _over.Tree.Maps.TryGetValue(change.Id, out var node) && node.IsArea => Maps,
        _ => null,
    };

    private static string Key(DeltaChange change) => $"{change.Part}:{(change.Part == DeltaChange.FilePart ? change.File : change.Id)}";

    private DeltaItem? Decide(DeltaChange change, bool exact)
    {
        if (Earlier(change) is { } earlier) return earlier;
        if (change.Detail == DeltaFolder.UsedWithoutName)
            return Bytes(_game, change, change.Id) == null && Free(change) ? null : Conflict(change, sure: true);
        byte[]? here = Bytes(_game, change, change.Id), there = Bytes(_over, change, change.Id);
        if (here != null && there != null && here.AsSpan().SequenceEqual(there)) return null;
        string? hash = here == null ? null : DeltaFolder.Hash(here);
        if (exact)
            switch (change.Kind)
            {
                case DeltaKind.Added:
                    if (here == null && (Free(change) || change.Detail == DeltaFolder.Named)) return Auto(change, DeltaAction.Take);
                    if (change.Detail == DeltaFolder.Named)
                        return new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Take], "This game gave the same one another name.");
                    if (Meaningful(change, Name(_over, change, change.Id)) is { } name && name == Name(_game, change, change.Id))
                        return new DeltaItem(change, DeltaAction.Take, Group(change) != null ? [DeltaAction.Take, DeltaAction.Renumber, DeltaAction.Keep] : [DeltaAction.Take, DeltaAction.Keep],
                                             $"This game already has {name} under this number, maybe from an earlier version of this delta.");
                    return Conflict(change, sure: true);
                case DeltaKind.Changed:
                    if (hash == change.Base) return Auto(change, DeltaAction.Take);
                    return new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Take],
                                         here == null ? "It was deleted here, but the delta changes it." : "It was changed both here and in the delta.");
                default:
                    if (here == null) return null;
                    return hash == change.Base
                        ? Auto(change, DeltaAction.Remove)
                        : new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Remove], "The delta removes it, but it was changed here.");
            }
        if (there == null) return null;
        if (here == null && Free(change)) return Auto(change, DeltaAction.Take);
        if (here != null && ((change.Part == DeltaChange.TreePart && Group(change) == null) ||
                             (Name(_game, change, change.Id) == Name(_over, change, change.Id) && (Meaningful(change, Name(_over, change, change.Id)) != null || Group(change) == null))))
            return new DeltaItem(change, _older ? DeltaAction.Keep : DeltaAction.Take, _older ? [DeltaAction.Keep, DeltaAction.Take] : [DeltaAction.Take, DeltaAction.Keep],
                                 "This game has another version of it, and without the base game it can't be told which one is newer.");
        var conflict = Conflict(change, sure: false);
        if (_older) conflict.Action = DeltaAction.Keep;
        return conflict;
    }

    private DeltaItem? Earlier(DeltaChange change)
    {
        if (!_before.TryGetValue(Key(change), out var was)) return null;
        var act = change.Kind == DeltaKind.Removed ? DeltaAction.Remove : was.To == change.Id ? DeltaAction.Take : DeltaAction.Update;
        if (act == DeltaAction.Update && Group(change) == null) return null;
        byte[]? now = Bytes(_game, change, was.To);
        if (act == DeltaAction.Remove && now == null) return null;
        if (change.Detail == DeltaFolder.UsedWithoutName || (now != null && DeltaFolder.Hash(now) == was.Hash))
            return new DeltaItem(change, act, [act], "") { Match = was.To, Known = true };
        return new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, act],
                             now == null ? "It was merged from this delta before and has been deleted here since."
                                         : "It was merged from this delta before and has been changed here since.") { Match = was.To, Known = true };
    }

    private static DeltaItem Auto(DeltaChange change, DeltaAction action) => new(change, action, [action], "");

    private DeltaItem Conflict(DeltaChange change, bool sure)
    {
        string here = Name(_game, change, change.Id) is { Length: > 0 } name ? $" ({name})" : "";
        if (Group(change) == null)
            return new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Take],
                                 $"This game uses the number for something else{here}, and what refers to it can't be followed.");
        if (Match(change) is int at)
            return new DeltaItem(change, DeltaAction.Renumber, [DeltaAction.Renumber, DeltaAction.Update, DeltaAction.Take, DeltaAction.Keep],
                                 $"This game uses the number for something else{here}. It has {Name(_over, change, change.Id)} as {at:0000}, " +
                                 "which may be the same one from an earlier version of this delta.") { Match = at };
        return new DeltaItem(change, DeltaAction.Renumber, sure ? [DeltaAction.Renumber] : [DeltaAction.Renumber, DeltaAction.Take, DeltaAction.Keep],
                             sure ? "" : $"This game uses the number for something else{here}. Without the base game it can't be told whether the delta added it or changed it.");
    }

    private int? Match(DeltaChange change)
    {
        if (Meaningful(change, Name(_over, change, change.Id)) is not { } name || Group(change) is not { } group) return null;
        var same = (Section(change) is { IsTable: true } section
                ? _game.Database.Table(section).Keys.Where(id => _game.Database.Name(section, id) == name)
                : _game.Tree.Maps.Values.Where(node => node.Name == name && node.Type == _over.Tree.Maps[change.Id].Type).Select(node => node.Id))
            .Where(id => id != change.Id).Take(2).ToList();
        return same.Count == 1 && !_items.Exists(i => i.Match == same[0] && Group(i.Change) == group) ? same[0] : null;
    }

    private static string? Meaningful(DeltaChange change, string name) =>
        name.Length == 0 || (change.Part is DeltaChange.MapPart or DeltaChange.TreePart && name == $"MAP{change.Id:0000}") ? null : name;

    private bool Free(DeltaChange change) => Group(change) switch
    {
        Maps => !_game.Tree.Maps.ContainsKey(change.Id) && _game.FileOf(MapFile(change.Id)) == null,
        Switches or Variables or Strings => !Taken(change.Part, change.Id) || Uses(change.Part, change.Id) == Place.Shared,
        _ => true,
    };

    private bool Taken(string group, int id) =>
        _used.TryGetValue(group, out var used) ? used.Contains(id) : group == Strings && _index != null && _index.StringUses(id).Any();

    private Dictionary<int, List<Use>> Table(string group) => group switch
    {
        Switches => _index!.Switches,
        Variables => _index!.Variables,
        _ => _index!.Strings,
    };

    private enum Place { Shared, Overwritten, Unknown }

    private readonly Dictionary<int, (Map? Here, Map? There)> _maps = [];

    private Place Uses(string group, int id)
    {
        if (_index == null || !Table(group).TryGetValue(id, out var uses)) return Place.Unknown;
        var found = Place.Unknown;
        foreach (var at in uses.Select(use => use.At).Distinct())
        {
            bool known, same;
            if (at.Map <= 0)
            {
                var section = at.InCommonEvent ? DbSections.CommonEvents : DbSections.Troops;
                known = File.Exists(Path.Combine(_delta, Path.GetFileName(_over.Database.Path)));
                same = DeltaFolder.Record(section, _game.Database.Table(section), at.Event) is { } here &&
                       DeltaFolder.Record(section, _over.Database.Table(section), at.Event) is { } there && here.AsSpan().SequenceEqual(there);
            }
            else
            {
                known = File.Exists(Path.Combine(_delta, MapFile(at.Map)));
                if (!_maps.TryGetValue(at.Map, out var pair)) _maps[at.Map] = pair = (Load(_game, at.Map), Load(_over, at.Map));
                same = pair.Here?.Events.GetValueOrDefault(at.Event) is { } mine && pair.There?.Events.GetValueOrDefault(at.Event) is { } theirs && mine.Same(theirs);
            }
            if (known && same) return Place.Shared;
            if (known) found = Place.Overwritten;
        }
        return found;
    }

    private string MapFile(int id) => $"Map{id:0000}.{(_game.IsEasyRpg ? "emu" : "lmu")}";

    private static DbSection? Section(DeltaChange change) => DbSections.All.FirstOrDefault(s => s.Key == change.Part);

    private static byte[]? Bytes(Game game, DeltaChange change, int id)
    {
        if (Section(change) is { } section)
            return section.IsTable ? DeltaFolder.Record(section, game.Database.Table(section), id) : DeltaFolder.Single(game.Database, section);
        return change.Part switch
        {
            DeltaChange.TreePart => DeltaFolder.Node(game.Tree, id),
            DeltaChange.StartPart => Encoding.ASCII.GetBytes(DeltaFolder.Starts(game.Tree)),
            DeltaChange.MapPart => DeltaFolder.MapBytes(game, id),
            _ => game.FileOf(change.File) is { } path ? File.ReadAllBytes(path) : null,
        };
    }

    private static string Name(Game game, DeltaChange change, int id) =>
        Section(change) is { IsTable: true } section ? game.Database.Name(section, id)
        : change.Part is DeltaChange.MapPart or DeltaChange.TreePart ? game.Tree.Name(id) : "";

    public void Number()
    {
        var next = new Dictionary<string, int>
        {
            [Switches] = Math.Max(_game.Database.SwitchCount, _over.Database.SwitchCount),
            [Variables] = Math.Max(_game.Database.VariableCount, _over.Database.VariableCount),
            [Strings] = Math.Max(_game.Database.Count(DbSections.StringVariables), _over.Database.Count(DbSections.StringVariables)),
            [ItemsGroup] = Math.Max(_game.Database.Count(DbSections.Items), _over.Database.Count(DbSections.Items)),
            [ActorsGroup] = Math.Max(_game.Database.Count(DbSections.Actors), _over.Database.Count(DbSections.Actors)),
            [Commons] = Math.Max(_game.Database.Count(DbSections.CommonEvents), _over.Database.Count(DbSections.CommonEvents)),
            [Maps] = new[] { _game.Tree.Maps.Keys.DefaultIfEmpty().Max(), _over.Tree.Maps.Keys.DefaultIfEmpty().Max(), _game.MapFiles.Keys.DefaultIfEmpty().Max(), _over.MapFiles.Keys.DefaultIfEmpty().Max() }.Max(),
        };
        _given.Clear();
        foreach (var item in _items)
        {
            item.To = item.Action switch
            {
                DeltaAction.Update => item.Match,
                DeltaAction.Remove when item.Match > 0 => item.Match,
                _ => item.Change.Id,
            };
            if (item.Action != DeltaAction.Renumber && Group(item.Change) is { } group) _given.Add((group, item.To));
        }
        foreach (var item in _items)
            if (item.Action == DeltaAction.Renumber && Group(item.Change) is { } group) item.To = Fresh(group, next);
    }

    private int Fresh(string group, Dictionary<string, int> next)
    {
        if (_range is { } range && group is Switches or Variables && InRange(range, group) is > 0 and int own) return own;
        int id = next[group];
        do id++;
        while (Taken(group, id) || _given.Contains((group, id)));
        _given.Add((group, id));
        return next[group] = id;
    }

    private int InRange(NumberRange range, string group)
    {
        bool switches = group == Switches;
        var (from, to) = range.Of(switches);
        for (int id = Math.Max(1, from); id <= to; id++)
            if (Named(_game, switches, id).Length == 0 && Named(_over, switches, id).Length == 0 && !Taken(group, id) && _given.Add((group, id)))
                return id;
        return 0;
    }

    private static string Named(Game game, bool switches, int id) => switches ? game.Database.SwitchName(id) : game.Database.VariableName(id);

    private Renumbering Renumbering() => new(
        _items.Concat(_settled).Where(i => i.Action is DeltaAction.Renumber or DeltaAction.Update && i.To != i.Change.Id && Group(i.Change) != null)
              .GroupBy(i => Group(i.Change)!)
              .ToDictionary(g => g.Key, g => g.GroupBy(i => i.Change.Id).ToDictionary(x => x.Key, x => x.First().To)),
        _over.Encoding, _over.Database.Is2003);

    private void Safety(bool guessing)
    {
        var unsure = new Renumbering.Unsure(_over.Encoding, _over.Database.Is2003);
        foreach (var item in _items.Where(i => i.Action is DeltaAction.Take or DeltaAction.Renumber or DeltaAction.Update))
            foreach (var list in Content(item.Change)) unsure.Scan(list);
        foreach (var item in _items.Where(i => i.Action is DeltaAction.Renumber or DeltaAction.Update && !i.Choice && !i.Known))
            if (Group(item.Change) is { } group && unsure.Covers(group, item.Change.Id) is { } why)
                (item.Options, item.Why) = ([item.Action, DeltaAction.Take, DeltaAction.Keep], why);
        if (!guessing || _index == null) return;
        foreach (var (section, used) in new[]
                 {
                     (DbSections.Switches, unsure.Switches), (DbSections.Variables, unsure.Variables), (DbSections.StringVariables, unsure.Strings),
                 })
            foreach (int id in used.Order())
            {
                if (DeltaFolder.Record(section, _over.Database.Table(section), id) != null || _items.Exists(i => i.Change.Part == section.Key && i.Change.Id == id) ||
                    !Taken(section.Key, id)) continue;
                var place = Uses(section.Key, id);
                if (place == Place.Shared) continue;
                var change = new DeltaChange("", section.Key, id, DeltaKind.Added, "", DeltaFolder.UsedWithoutName, null);
                _items.Add(place == Place.Overwritten
                    ? new DeltaItem(change, DeltaAction.Renumber, [DeltaAction.Renumber, DeltaAction.Keep], "This game uses it for something of its own, and the delta uses it without a name.")
                    : new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Renumber], "This game and the delta both use it without a name, and it can't be told whether they mean the same thing."));
            }
        Number();
    }

    private static Map? Load(Game game, int id) =>
        DeltaFolder.MapBytes(game, id) is { } lcf ? Map.FromBytes(lcf, "", id, game.Encoding, game.Database.Is2003) : null;

    private IEnumerable<EventCommand[]> Content(DeltaChange change)
    {
        if (Section(change) is { IsTable: true } section && _over.Database.Table(section).TryGetValue(change.Id, out var record))
            return Lcf.Renumbering.Lists(record, LcfSchema.Struct(section.Struct));
        if (change.Part == DeltaChange.MapPart && Load(_over, change.Id) is { } map)
            return [.. map.Events.Values.SelectMany(ev => ev.Pages).Select(page => page.Commands)];
        return [];
    }

    private void Settle()
    {
        var renumber = Renumbering();
        var done = _items.Where(item => item.Change.Detail == DeltaFolder.UsedWithoutName
            ? item.Known && item.Action == DeltaAction.Update
            : item.Action is not (DeltaAction.Remove or DeltaAction.Renumber) && Incoming(item, renumber) is { } now &&
              Bytes(_game, item.Change, item.Action == DeltaAction.Keep ? item.Change.Id : item.To) is { } here && here.AsSpan().SequenceEqual(now)).ToList();
        foreach (var item in done)
        {
            _items.Remove(item);
            if (item.Action == DeltaAction.Update) _settled.Add(item);
        }
    }

    private byte[]? Incoming(DeltaItem item, Renumbering renumber)
    {
        var change = item.Change;
        if (Section(change) is { IsTable: true } section)
        {
            if (!_over.Database.Table(section).TryGetValue(change.Id, out var found)) return null;
            var record = new ChunkList(found);
            renumber.Record(record, LcfSchema.Struct(section.Struct));
            return DeltaFolder.Record(section, new SortedDictionary<int, ChunkList> { [item.To] = record }, item.To);
        }
        if (change.Part == DeltaChange.MapPart && DeltaFolder.MapBytes(_over, change.Id) is { } lcf) return renumber.MapBytes(lcf, item.To);
        return Bytes(_over, change, change.Id);
    }

    public void Apply(int keep)
    {
        if (_game.ReadOnly) throw new ReadOnlyGameException();
        Number();
        foreach (var (path, under, stamp) in new[] { (_game.Database.Path, _game.Database.Under, _game.Database.Stamp), (_game.Tree.Path, _game.Tree.Under, _game.Tree.Stamp) })
            if (FileStamp.Of(path, under) is var now && now != stamp) throw new FileChangedException(path, deleted: stamp.Exists && !now.Exists);
        static bool Doing(DeltaItem item) => item.Action is DeltaAction.Take or DeltaAction.Renumber or DeltaAction.Update;
        if (_items.Concat(_settled).Where(i => Doing(i) && i.Change.Part != DeltaChange.FilePart).GroupBy(i => (Group(i.Change) ?? i.Change.Part, i.To))
                  .FirstOrDefault(g => g.Count() > 1) is { } twice)
            throw new IOException($"{string.Join(" and ", twice.Select(i => i.Change.What))} would both be merged as {twice.Key.To:0000}. Choose something else for one of them.");
        var renumber = Renumbering();
        var maps = new Dictionary<int, byte[]>();
        foreach (var item in _items.Where(i => Doing(i) && i.Change.Part == DeltaChange.MapPart))
            if (DeltaFolder.MapBytes(_over, item.Change.Id) is { } lcf) maps[item.To] = renumber.MapBytes(lcf, item.To);
        var records = new List<(DbSection Section, int To, ChunkList? Record)>();
        foreach (var item in _items.Where(i => Doing(i) || i.Action == DeltaAction.Remove))
        {
            if (Section(item.Change) is not { } section) continue;
            ChunkList? record = null;
            if (item.Action != DeltaAction.Remove)
            {
                record = !section.IsTable ? new ChunkList(_over.Database.Single(section))
                    : _over.Database.Table(section).TryGetValue(item.Change.Id, out var found) ? new ChunkList(found) : [];
                renumber.Record(record, LcfSchema.Struct(section.Struct));
            }
            records.Add((section, item.To, record));
        }
        var nodes = _items.Where(i => Doing(i) && i.Change.Part is DeltaChange.MapPart or DeltaChange.TreePart && _over.Tree.Maps.ContainsKey(i.Change.Id)).ToList();
        var removed = _items.Where(i => i.Action == DeltaAction.Remove && i.Change.Part == DeltaChange.TreePart).ToList();
        bool start = _items.Exists(i => Doing(i) && i.Change.Part == DeltaChange.StartPart);
        if (nodes.Count > 0 || removed.Count > 0 || start)
            _game.ChangeMaps(files =>
            {
                var adding = nodes.Where(i => !_game.Tree.Maps.ContainsKey(i.To)).ToDictionary(i => i.Change.Id);
                foreach (int id in _over.Tree.Order)
                {
                    if (!adding.TryGetValue(id, out var item)) continue;
                    int parent = renumber.Get(Maps, _over.Tree.Maps[id].Parent);
                    _game.Tree.Put(item.To, _game.Tree.Maps.ContainsKey(parent) ? parent : 0, new ChunkList(_over.Tree.Maps[id].Raw));
                    if (maps.Remove(item.To, out byte[]? lcf)) files.Create(item.To, lcf);
                }
                foreach (var item in nodes.Where(i => !adding.ContainsKey(i.Change.Id) && (i.Action == DeltaAction.Update || i.Change.Part == DeltaChange.TreePart)))
                {
                    var raw = new ChunkList(_over.Tree.Maps[item.Change.Id].Raw);
                    if (raw.Int(2) is var parent && parent != 0) raw.SetInt(2, renumber.Get(Maps, parent));
                    if (!DeltaFolder.Node(_game.Tree.Maps[item.To].Raw).AsSpan().SequenceEqual(DeltaFolder.Node(raw))) _game.Tree.Replace(item.To, raw);
                }
                foreach (var item in removed)
                {
                    if (!_game.Tree.Maps.TryGetValue(item.To, out var node)) continue;
                    foreach (int child in node.Children.Where(child => !removed.Exists(r => r.To == child)).ToList())
                    {
                        var raw = new ChunkList(_game.Tree.Maps[child].Raw);
                        raw.SetInt(2, node.Parent);
                        _game.Tree.Replace(child, raw);
                    }
                    foreach (int gone in _game.Tree.Remove(item.To)) files.Delete(gone);
                }
                if (start)
                    for (int who = 0; who < 4; who++)
                    {
                        var (map, x, y) = _over.Tree.StartOf(who);
                        _game.Tree.SetStartOf(who, renumber.Get(Maps, map), x, y);
                    }
                return 0;
            }, keep);
        foreach (var (to, lcf) in maps) _game.WriteMap(to, lcf, keep);
        if (records.Count > 0)
        {
            var db = _game.Database;
            foreach (var (section, to, record) in records)
            {
                if (!section.IsTable)
                {
                    var single = db.Single(section);
                    single.Clear();
                    single.AddRange(record!);
                }
                else
                {
                    var table = db.Table(section);
                    for (int gap = 1; gap < to; gap++) table.TryAdd(gap, []);
                    if (record == null || record.Count > 0) table[to] = record ?? [];
                    else table.TryAdd(to, []);
                }
                db.Touch(section);
            }
            db.Save(keep);
        }
        foreach (var item in _items.Where(i => Doing(i) && i.Change.Part == DeltaChange.FilePart))
            _game.Put(item.Change.File, File.ReadAllBytes(Path.Combine(_delta, item.Change.File)), keep);
        _game.RefreshFiles();
        foreach (var item in _items.Where(Doing).Concat(_settled))
            Placements[Key(item.Change)] = new Placed(item.To, Bytes(_game, item.Change, item.To) is { } now ? DeltaFolder.Hash(now) : "");
    }
}

internal sealed partial class Renumbering(Dictionary<string, Dictionary<int, int>> numbers, Encoding encoding, bool is2003)
{
    public int Get(string group, int id) => numbers.TryGetValue(group, out var map) && map.TryGetValue(id, out int to) ? to : id;

    private static string? Group(ParamKind kind) => kind switch
    {
        ParamKind.Switch => "switches", ParamKind.Variable => "variables", ParamKind.StringVariable => "strings", ParamKind.Item => "items", ParamKind.Actor => "actors",
        ParamKind.CommonEvent => "common", ParamKind.Place => "map", _ => null,
    };

    private static string? Group(ExpressionKind kind) => kind switch
    {
        ExpressionKind.Variable => "variables", ExpressionKind.Switch => "switches", ExpressionKind.Actor => "actors", ExpressionKind.Item => "items", _ => null,
    };

    private static string? Group(string of) => of switch
    {
        "Switch" => "switches", "Variable" => "variables", "StringVariable" => "strings", "Item" => "items", "Actor" => "actors", "CommonEvent" => "common", _ => null,
    };

    private static string? Listed(FieldDef field) =>
        field.Kind == FieldKind.Equipment ? "items" : field.Kind == FieldKind.Numbers && field.Index == "Actor" ? "actors" : null;

    private int[]? Allowed(ReadOnlyMemory<byte> data)
    {
        var moves = numbers["actors"].Where(move => move.Key >= 1 && move.Value >= 1 && move.Key != move.Value).ToList();
        int[] was = [.. data.ToArray().Select(allowed => (int)allowed)];
        int Held(int actor) => actor <= was.Length ? was[actor - 1] : 1;
        var now = new List<int>(was);
        while (now.Count < moves.Select(move => move.Value).DefaultIfEmpty().Max()) now.Add(1);
        foreach (var move in moves.Where(move => move.Key <= now.Count && !moves.Exists(other => other.Value == move.Key)))
            now[move.Key - 1] = 1;
        foreach (var move in moves) now[move.Value - 1] = Held(move.Key);
        while (now.Count > was.Length && now[^1] == 1) now.RemoveAt(now.Count - 1);
        return now.SequenceEqual(was) ? null : [.. now];
    }

    private static bool Says(int code) => code is Cmd.ShowMessage or Cmd.MessageLine or Cmd.ShowChoice or Cmd.ChoiceCase;

    [GeneratedRegex(@"\\[Vv]\[(\d+)\]")]
    private static partial Regex VariableCode();

    [GeneratedRegex(@"\\[Vv]\[\\[Vv]\[")]
    private static partial Regex NestedCode();

    public EventCommand Command(EventCommand c)
    {
        int[] args = c.Args;
        int[]? copy = null;
        void Set(int at, int value)
        {
            if (at >= args.Length || (copy ?? args)[at] == value) return;
            copy ??= [.. args];
            copy[at] = value;
        }
        if (CommandForms.Of(c.Code, is2003) is { } def)
            foreach (var param in def.Params)
                if ((!param.Only2003 || is2003) && param.Used(args) && Group(param.Kind) is { } group && param.At(args) is >= 0 and var at && at < args.Length)
                    Set(at, Get(group, args[at]));
        if (c.Code == Cmd.CloneMapEvent && c.Arg(0) == 0) Set(1, Get("map", c.Arg(1)));
        if (c.Code is Cmd.Switch or Cmd.Variable && c.Arg(0) == 0) Set(2, Get(c.Code == Cmd.Switch ? "switches" : "variables", c.Arg(2)));
        if (c.Code == Cmd.OpenShop)
            for (int at = 4; at < args.Length; at++) Set(at, Get("items", args[at]));
        if (c.Code == Cmd.MoveEvent && args.Length > 4)
        {
            var steps = MoveRoute.StepsFromArgs(args, 4, encoding);
            if (Steps(steps)) copy = [.. (copy ?? args).AsSpan(0, 4), .. MoveRoute.ArgsFromSteps(steps, encoding)];
        }
        if (CommandExpressions.Renumbered(copy == null ? c : new EventCommand(c.Code, c.Indent, c.RawText, copy), Expression) is { } moved) copy = moved;
        byte[] text = Says(c.Code) ? Text(c.RawText) : c.Code == Cmd.ShowStringPicture ? Pieces(c, Set) : c.RawText;
        return copy == null && ReferenceEquals(text, c.RawText) ? c : new EventCommand(c.Code, c.Indent, text, copy ?? args);
    }

    private int Expression(ExpressionKind kind, int id) => Group(kind) is { } group ? Get(group, id) : id;

    private string? Decoded(byte[] raw)
    {
        if (raw.Length == 0) return null;
        string text = encoding.GetString(raw);
        return encoding.GetBytes(text).AsSpan().SequenceEqual(raw) ? text : null;
    }

    private byte[] Pieces(EventCommand c, Action<int, int> set)
    {
        if (Decoded(c.RawText) is not { } whole) return c.RawText;
        var (modes, texts) = TextPieces.Split(whole);
        bool moved = false;
        foreach (var (segment, mode, id) in TextPieces.References(modes, texts, c.Arg(TextPieces.FirstReference)))
        {
            if (Get(mode == 1 ? "strings" : "variables", id) is var to && to == id) continue;
            moved = true;
            if (segment == 0) set(TextPieces.FirstReference, to);
            else texts[segment] = TextPieces.Reference(to);
        }
        return moved ? encoding.GetBytes(TextPieces.Join(modes, texts)) : c.RawText;
    }

    private byte[] Text(byte[] raw)
    {
        if (!numbers.ContainsKey("variables") || Decoded(raw) is not { } text) return raw;
        string now = VariableCode().Replace(text, m => int.TryParse(m.Groups[1].ValueSpan, out int was) && Get("variables", was) is var to && to != was
            ? $"{m.Value[..3]}{to}]" : m.Value);
        return now == text ? raw : encoding.GetBytes(now);
    }

    private bool Steps(List<MoveStep> steps)
    {
        bool changed = false;
        for (int i = 0; i < steps.Count; i++)
            if (steps[i].HasSwitch && Get("switches", steps[i].A) is var to && to != steps[i].A)
                (steps[i], changed) = (steps[i] with { A = to }, true);
        return changed;
    }

    public EventCommand[] Commands(EventCommand[] list, out bool changed)
    {
        var result = new EventCommand[list.Length];
        changed = false;
        for (int i = 0; i < list.Length; i++)
        {
            result[i] = Command(list[i]);
            changed |= !ReferenceEquals(result[i], list[i]);
        }
        return result;
    }

    public bool Record(ChunkList record, StructDef def)
    {
        bool any = false;
        for (int i = 0; i < record.Count; i++)
        {
            var (id, data) = record[i];
            if (def.Field(id) is not { } field) continue;
            switch (field.Kind)
            {
                case FieldKind.Reference when data.Length > 0 && Group(field.Of) is { } group:
                    int was = Ber.ReadInt(data.Span), now = Get(group, was);
                    if (now != was) (record[i], any) = (new Chunk(id, Ber.Bytes(now)), true);
                    break;
                case FieldKind.Equipment or FieldKind.Numbers when Listed(field) is { } listed && numbers.ContainsKey(listed):
                    short[] held = LcfIO.Numbers<short>(data);
                    bool moved = false;
                    for (int at = 0; at < held.Length; at++)
                        if (Get(listed, held[at]) is var to && to != held[at]) (held[at], moved) = ((short)to, true);
                    if (moved) (record[i], any) = (new Chunk(id, LcfIO.NumberBytes<short>(held)), true);
                    break;
                case FieldKind.Bits when field.Index == "Actor" && numbers.ContainsKey("actors"):
                    if (Allowed(data) is not { } allowed) break;
                    LcfValue.SetNumbers(record, field, allowed);
                    any = true;
                    break;
                case FieldKind.Commands:
                    var commands = Commands(EventCommand.ReadList(data), out bool changed);
                    if (!changed) break;
                    LcfValue.SetCommands(record, field, commands);
                    any = true;
                    break;
                case FieldKind.Struct:
                    var inner = LcfIO.ReadStruct(data);
                    if (Record(inner, LcfSchema.Struct(field.Of))) (record[i], any) = (new Chunk(id, LcfIO.StructBytes(inner)), true);
                    break;
                case FieldKind.Records:
                    var rows = LcfIO.ReadArray(data);
                    bool row = false;
                    foreach (var r in rows.Values) row |= Record(r, LcfSchema.Struct(field.Of));
                    if (row) (record[i], any) = (new Chunk(id, LcfIO.ArrayBytes(rows)), true);
                    break;
            }
        }
        return any;
    }

    public static IEnumerable<EventCommand[]> Lists(ChunkList record, StructDef def)
    {
        foreach (var (id, data) in record)
        {
            if (def.Field(id) is not { } field) continue;
            if (field.Kind == FieldKind.Commands) yield return EventCommand.ReadList(data);
            else if (field.Kind == FieldKind.Struct)
                foreach (var list in Lists(LcfIO.ReadStruct(data), LcfSchema.Struct(field.Of))) yield return list;
            else if (field.Kind == FieldKind.Records)
                foreach (var r in LcfIO.ReadArray(data).Values)
                    foreach (var list in Lists(r, LcfSchema.Struct(field.Of))) yield return list;
        }
    }

    public byte[] MapBytes(byte[] lcf, int id)
    {
        if (numbers.Count == 0) return lcf;
        var map = Map.FromBytes(lcf, "", id, encoding, is2003);
        bool any = false;
        foreach (var ev in map.Events.Values)
        {
            bool changed = false;
            foreach (var page in ev.Pages)
            {
                var was = page.Condition;
                var now = was with
                {
                    SwitchA = Get("switches", was.SwitchA), SwitchB = Get("switches", was.SwitchB),
                    Variable = Get("variables", was.Variable), Item = Get("items", was.Item), Actor = Get("actors", was.Actor),
                };
                if (now != was) (page.Condition, changed) = (now, true);
                var commands = Commands(page.Commands, out bool moved);
                if (moved) (page.Commands, changed) = (commands, true);
                var route = page.Route(encoding);
                if (Steps(route.Steps))
                {
                    page.SetRoute(route, encoding);
                    changed = true;
                }
            }
            if (!changed) continue;
            map.Touch(ev);
            any = true;
        }
        return any ? map.ToBytes() : lcf;
    }

    internal sealed class Unsure(Encoding encoding, bool is2003)
    {
        private readonly Dictionary<string, string> _all = [];
        private readonly List<(string Group, int From, int To, string Why)> _ranges = [];
        public HashSet<int> Switches { get; } = [];
        public HashSet<int> Variables { get; } = [];
        public HashSet<int> Strings { get; } = [];

        private HashSet<int>? Numbers(ParamKind kind) => kind switch
        {
            ParamKind.Switch => Switches, ParamKind.Variable => Variables, ParamKind.StringVariable => Strings, _ => null,
        };

        private static string Plural(string group) => group == "strings" ? "string variables" : group;

        private void Reaches(string group) => _all.TryAdd(group, $"The delta reaches {Plural(group)} through a number held in another variable");

        private static bool Alternative(ParamDef a, ParamDef b) =>
            a.Index == b.Index && a.When.Length == b.When.Length &&
            a.When.Zip(b.When).Count(pair => pair.First.Slot != pair.Second.Slot || !pair.First.Values.AsSpan().SequenceEqual(pair.Second.Values)) == 1;

        private void Together(string group, int from, int to) =>
            _ranges.Add((group, from, to, $"The delta sets {Plural(group)} {from} to {to} together"));

        private void Held(CommandDef def, ParamDef param, EventCommand c, HashSet<int> numbers)
        {
            string group = Group(param.Kind)!;
            int id = param.Read(c.Args);
            numbers.Add(id);
            if (param.Points || param.Through) Reaches(Array.Exists(def.Params, other => other.Kind == ParamKind.StringVariable && Alternative(other, param)) ? "strings" : group);
            else if (param.Writes && param.Run < 0) _all.TryAdd(group, $"The delta sets a block of {Plural(group)} of no fixed size");
            else if (param.Writes && param.Until >= 0 && id > 0) Together(group, id, c.Arg(param.Until));
            else if (param.Writes && param.Run > 1 && id > 0) Together(group, id, id + param.Run - 1);
        }

        private void Worked(ExpressionUses uses)
        {
            Variables.UnionWith(uses.ReadVariables);
            Variables.UnionWith(uses.WriteVariables);
            Switches.UnionWith(uses.ReadSwitches);
            Switches.UnionWith(uses.WriteSwitches);
            foreach (var kind in uses.ByNumber)
                if (Group(kind) is { } group) _all.TryAdd(group, $"The delta reaches {Plural(group)} through a number worked out in an expression");
        }

        public void Scan(EventCommand[] list)
        {
            foreach (var c in list)
            {
                if (CommandForms.Of(c.Code, is2003) is { } def)
                    foreach (var param in def.Params)
                    {
                        if ((param.Only2003 && !is2003) || !param.Used(c.Args)) continue;
                        if (Numbers(param.Kind) is { } numbers) Held(def, param, c, numbers);
                        if (param.Kind == ParamKind.Variable && Array.Exists(def.Params, other => other.Kind == ParamKind.Actor && Alternative(other, param)))
                            _all.TryAdd("actors", "The delta picks actors by a number held in a variable");
                    }
                foreach (var uses in CommandExpressions.Of(c)) Worked(uses);
                switch (c.Code)
                {
                    case Cmd.Switch when c.Arg(0) == 2: _all.TryAdd("switches", "The delta turns switches on and off by a number held in a variable"); break;
                    case Cmd.Switch when c.Arg(0) == 1: Together("switches", c.Arg(1), c.Arg(2)); break;
                    case Cmd.Variable when c.Arg(0) == 2 || c.Arg(4) == 2: Reaches("variables"); break;
                    case Cmd.Variable when c.Arg(0) == 1: Together("variables", c.Arg(1), c.Arg(2)); break;
                    case Cmd.Variable when c.Arg(4) == 6 && c.Arg(6) == 0: _all.TryAdd("map", "The delta stores map numbers in variables"); break;
                    case Cmd.Item when c.Arg(1) == 1:
                    case Cmd.Equipment when c.Arg(2) == 0 && c.Arg(3) == 1:
                        _all.TryAdd("items", "The delta picks items by a number held in a variable"); break;
                    case Cmd.CloneMapEvent when c.Arg(0) != 0:
                    case Cmd.MemorizeLocation or Cmd.RecallLocation:
                    case Cmd.SetVehicleLocation when c.Arg(1) == 1:
                        _all.TryAdd("map", "The delta stores map numbers in variables"); break;
                    case var code when Says(code) && NestedCode().IsMatch(c.Text(encoding)):
                        _all.TryAdd("variables", "The delta shows a variable picked by another variable in a message"); break;
                }
            }
        }

        public string? Covers(string group, int id) =>
            _all.TryGetValue(group, out string? why) ? why + ", so not every reference to it can be found."
            : _ranges.Find(r => r.Group == group && Math.Min(r.From, r.To) <= id && id <= Math.Max(r.From, r.To)) is { Why: { } range }
                ? range + ", so not every reference to it can be found." : null;
    }
}
