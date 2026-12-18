using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public enum DeltaAction { Take, Renumber, Update, Keep, Remove, Merge }

public sealed record Placed(int To, string Hash,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Node = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<int, int>? Events = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<string>? LeftOut = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? From = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Made = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Before = null)
{
    internal bool Untouched(string? now) => now == (Made ?? Hash);
}

internal sealed record ItemChoice(DeltaAction Action, bool Picked, Dictionary<string, MapChoice>? Map)
{
    internal ItemChoice Unlike(ItemChoice other) =>
        this with { Map = Map?.Where(choice => other.Map?.TryGetValue(choice.Key, out var held) == true && !held.Same(choice.Value)).ToDictionary() };

    internal bool Same(ItemChoice other) => (Action, Picked) == (other.Action, other.Picked) && Unlike(other).Map is not { Count: > 0 };
}

public sealed record MergeStep(string Name, DeltaChange? About = null, MapChange? Change = null)
{
    internal IReadOnlyList<(string Key, ItemChoice Before, ItemChoice After)> Choices { get; init; } = [];
}

public sealed class DeltaItem(DeltaChange change, DeltaAction action, DeltaAction[] options, string why)
{
    public DeltaChange Change { get; } = change;
    public DeltaAction Action { get; internal set; } = action;
    public bool Adds { get; internal init; }
    public int To { get; internal set; } = change.Id;
    public IReadOnlyList<DeltaAction> Options { get; internal set; } = options;
    public string Why { get; internal set; } = why;
    public DeltaAction Theirs => Options.FirstOrDefault(option => option is DeltaAction.Take or DeltaAction.Update or DeltaAction.Remove, Options[0]);
    public bool Choice => Options.Count > 1;
    public bool Asks => Choice && !(Options[0] == DeltaAction.Merge && Map is { Conflicts: 0 }) && LeftOut == 0;
    public bool Waits => Action == DeltaAction.Merge && Map != null ? Open > 0 : Asks && !_picked;
    public IReadOnlyList<MapProblem> Warnings => Action == DeltaAction.Merge && Map is { Open: 0 } map ? map.Problems : [];
    public int LeftOut => Map is { Again: true, News: false } map ? map.LeftBefore : 0;
    public string Detail => Map is { Again: true, Whole: null, News: true } map ? map.Detail : Change.Detail;
    public int Open => Action == DeltaAction.Merge && Map is { } map ? map.Open : 0;
    public MapMerge? Map { get; internal set; }
    public bool Compares { get; internal init; }
    public int Match { get; internal init; }
    internal bool Known { get; init; }
    internal bool Exact { get; init; }
    internal bool Unnamed { get; init; }
    internal bool Afresh { get; set; }
    internal bool Stale { get; set; }

    private bool _picked;

    public void Pick(DeltaAction action)
    {
        if (Options.Contains(action)) (Action, _picked) = (action, true);
    }

    internal ItemChoice Held => new(Action, _picked, Map?.Choices);

    internal void Restore(ItemChoice choice)
    {
        (Action, _picked) = (choice.Action, choice.Picked);
        if (choice.Map != null) Map?.Restore(choice.Map);
    }

    internal bool Follow(DeltaItem shown)
    {
        if (!Options.SequenceEqual(shown.Options) && !(shown._picked && Options.Contains(shown.Action)) || (Action, _picked) == (shown.Action, shown._picked)) return false;
        (Action, _picked) = (shown.Action, shown._picked);
        return true;
    }

    internal bool Doubt(DeltaAction sure, string? why)
    {
        Options = why == null ? [sure] : [sure, DeltaAction.Take, DeltaAction.Keep];
        Why = why ?? "";
        if (Options.Contains(Action)) return false;
        (Action, _picked) = (sure, false);
        return true;
    }
}

public sealed class DeltaMerge
{
    public IReadOnlyList<DeltaItem> Items => _items;
    public IReadOnlyList<string> Notes => _items.Count > 0 && _standing.Length > 0 ? [.. _notes, _standing] : _notes;
    public int Same { get; private set; }
    public string Identity { get; }
    public string MadeFrom { get; }
    public Game Delta => _over;
    public Game? Base => _base;
    public string Theirs => _copy ? OtherCopy : Words.TheDelta;
    public int Version { get; private set; }
    internal const string OtherCopy = "the other copy";
    public Dictionary<string, Placed> Placements { get; } = [];

    private readonly Game _game, _over;
    private readonly Game? _base;
    private readonly string _delta;
    private readonly string? _mergedMaps;
    private readonly bool _renames;
    private readonly IReadOnlyDictionary<int, MapFingerprint> _originals;
    private readonly Dictionary<int, byte[]> _kept = [];
    private readonly List<DeltaItem> _items = [], _settled = [];
    private readonly HashSet<int> _moved = [];
    private readonly List<string> _notes = [];
    private readonly Dictionary<string, HashSet<int>> _used = [];
    private readonly IReadOnlyDictionary<string, Placed> _before;
    private readonly GameIndex? _index;
    private readonly Lazy<IReadOnlySet<int>> _reserved;
    private readonly Dictionary<DeltaItem, Renumbering.Unsure> _scans = [];
    private readonly Dictionary<(string Part, int Id), DeltaItem?> _unnamed = [];
    private List<(DeltaItem Item, DeltaAction Sure)> _sure = [];
    private bool _older, _copy, _unmarked, _guessing;
    private string _numbered = "", _standing = "";

    private const string Switches = "switches", Variables = "variables", Strings = "strings", ItemsGroup = "items", ActorsGroup = "actors", Commons = "common", Maps = "map";

    private DeltaMerge(Game game, Game? under, Game over, string delta, string identity, DeltaMetadata? meta, GameIndex? index, IReadOnlyDictionary<string, Placed>? before,
                       string? mergedMaps, bool renames)
    {
        (_game, _base, _over, _delta, Identity, MadeFrom, _before, _index) = (game, under, over, delta, identity, meta?.Game ?? "", before ?? new Dictionary<string, Placed>(), index);
        (_mergedMaps, _renames) = (mergedMaps == null ? null : Path.Combine(mergedMaps, DeltaFolder.Hash(Encoding.UTF8.GetBytes(identity))), renames);
        _reserved = new(() => new[] { game, over }.SelectMany(of => of.Database.CommonEvents.Values)
                                                  .SelectMany(common => EventNumbers.Of(common.Commands, 0, game.Database.Is2003)).ToHashSet());
        _originals = (meta?.Originals ?? []).DistinctBy(print => print.Map).ToDictionary(print => print.Map);
        if (index == null) return;
        _used[Switches] = NumberAllocator.Used(index, switches: true, game.Database.SwitchCount);
        _used[Variables] = NumberAllocator.Used(index, switches: false, game.Database.VariableCount);
    }

    private NumberRange? _range;
    private readonly HashSet<(string Group, int Id)> _given = [];

    public static DeltaMerge Plan(Game game, string delta, string? baseFolder = null, GameIndex? index = null,
                                  IReadOnlyDictionary<string, Dictionary<string, Placed>>? history = null, IReadOnlyList<NumberRange>? ranges = null,
                                  string? mergedMaps = null, bool renames = false, DeltaFiles? files = null, int codePage = 0)
    {
        files ??= DeltaFiles.Read(game, delta, baseFolder);
        var under = baseFolder == null ? game : Game.OpenCopy(baseFolder, game, codePage);
        var over = Over(under.CodePage);
        var meta = DeltaFolder.Read(delta);
        bool copy = meta == null && IsWhole(over, files);
        if (baseFolder != null) under.Reencode(game.Encoding);
        else if (copy && Game.OpenCopy(delta, game, codePage).CodePage is var page && page != game.CodePage) over = Over(page);
        string identity = meta?.Id ?? Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(delta)));
        var before = copy ? null : history?.GetValueOrDefault(identity);
        var merge = new DeltaMerge(game, baseFolder == null ? null : under, over, delta, identity, meta, index, before, meta == null ? null : mergedMaps, renames)
            { _copy = copy, _unmarked = meta == null };
        var found = DeltaFolder.Compare(under, over, files, uses: baseFolder != null);
        if (over.Converted) found.RemoveAll(change => DeltaFolder.Is(change.File, "RPG_RT.ini"));
        var described = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (baseFolder == null && meta != null)
        {
            foreach (var file in meta.Files)
                if (files.All.Contains(file.Path) && DeltaFolder.FileHash(Path.Combine(delta, file.Path)) == file.Hash) described.Add(file.Path);
            bool whole = described.Count == meta.Files.Count && files.All.Count == meta.Files.Count;
            found.RemoveAll(c => described.Contains(c.File));
            found.AddRange(meta.Changes.Where(c => c.File.Length == 0 ? whole : described.Contains(c.File)));
            if (!whole) merge._notes.Add($"The {Words.Delta}'s {DeltaFolder.MetadataFile} doesn't match all of its files, so those files were compared with this game.");
        }
        bool Exact(DeltaChange change) => baseFolder != null || change.File.Length == 0 || described.Contains(change.File);
        var lost = over.Lost.Except(under.Lost).ToList();
        if (lost.Count > 0) merge._notes.Add(Transcode.LostNote(lost, game.Encoding));
        merge.Same = files.Same;
        if (found.Exists(change => !Exact(change))) merge.Older(found.Where(change => !Exact(change)));
        foreach (var change in found)
            if (merge.Decide(change, Exact(change)) is { } item) merge._items.Add(item);
        foreach (var item in merge._items.Where(i => i.Change.Part == DeltaChange.MapPart))
            if (item.Action is DeltaAction.Renumber or DeltaAction.Update || item.Match > 0 && item.Match != item.Change.Id) merge._moved.Add(item.Change.Id);
        merge._items.RemoveAll(i => i.Change.Part == DeltaChange.TreePart && merge._moved.Contains(i.Change.Id));
        merge._range = meta?.Contributor is { Length: > 0 } author ? ranges?.FirstOrDefault(range => range.Name == author) : null;
        if (merge._range is { } own && own.Outside(found) is { } outside) merge._notes.Add($"{own.Name} writes outside their range: {outside}.");
        merge.Assign();
        if (merge._range is { } theirs && merge._items.Exists(i => i.Action == DeltaAction.Renumber && merge.Group(i.Change) is Switches or Variables &&
                                                                  !theirs.Holds(merge.Group(i.Change) == Switches, i.To)))
            merge._notes.Add($"{theirs.Name}'s range is full, so some of their numbers go after the highest one.");
        merge.Scan(guessing: found.Exists(change => !Exact(change)));
        merge.Question();
        merge.Assign();
        merge.Settle();
        merge.Number();
        merge.RefreshAll();
        merge.Judge();
        Parallel.ForEach(merge._items, Workers.Options(), item => _ = item.Warnings);
        return merge;

        Game Over(int page)
        {
            var read = Game.Open(under.Folder, page, readOnly: true, [.. under.Deltas, delta]);
            read.Reencode(game.Encoding);
            return read;
        }
    }

    private void Judge()
    {
        foreach (var item in _items.Where(i => i.Map is { Known: true, Whole: null, News: false }).ToList())
            if (Missing(item) is { } missing)
            {
                (item.Action, item.Options, item.Map, item.Afresh) = (DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Merge], missing, true);
                item.Why = $"It was merged from {Theirs} before, but this map doesn't have its changes now.";
            }
            else if (item.Map!.LeftBefore > 0)
                (item.Action, item.Options, item.Why) = (DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Merge], "You left these changes out when you merged it before.");
            else
            {
                _items.Remove(item);
                if (item.To != item.Change.Id) _settled.Add(item);
            }
    }

    private MapMerge? Missing(DeltaItem item)
    {
        if (!item.Map!.Again || _before.GetValueOrDefault(Key(item.Change)) is not { } was || HashOf(_game, item.Change, was.To) is not { } now || was.Untouched(now)) return null;
        return Combine(item.Change, was.To, was, item.Exact, afresh: true) is { Whole: null } map && map.News && (now == was.Before || item.Map.LeftBefore == 0 && map.Untaken()) ? map : null;
    }

    private static string? HashOf(Game game, DeltaChange change, int id) => Bytes(game, change, id) is { } now ? DeltaFolder.Hash(now) : null;

    private static bool IsWhole(Game over, DeltaFiles files) =>
        new[] { over.Database.Path, over.Tree.Path }.All(path => files.All.Contains(Path.GetFileName(path))) &&
        over.Tree.Maps.Values.All(node => !node.IsMap || files.All.Contains(over.FileNameOf(node.Id)) || over.FileOf(over.FileNameOf(node.Id)) == null);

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
        _standing = _copy ? "This is a whole copy of the game. Without the original it can't be told which side changed what, so this game's versions are kept unless you choose otherwise. " +
                            "If you have the original, pick it as the base game."
            : _older ? $"The {Words.Delta} is older than this game, so where both have something under the same number, this game's is kept unless you choose otherwise." : "";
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
        if (Earlier(change, exact, out var earlier)) return earlier;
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
                        return new DeltaItem(change, DeltaAction.Take,
                                             change.Part == DeltaChange.MapPart ? [DeltaAction.Take, DeltaAction.Renumber, DeltaAction.Keep, .. Merges(change, change.Id)]
                                             : Group(change) != null ? [DeltaAction.Take, DeltaAction.Renumber, DeltaAction.Keep] : [DeltaAction.Take, DeltaAction.Keep],
                                             $"This game already has {name} under this number, maybe from an earlier version of {Theirs}.")
                            { Exact = true, Compares = change.Part == DeltaChange.MapPart };
                    return Conflict(change, sure: true);
                case DeltaKind.Changed:
                    if (hash == change.Base) return Retold(change) is { } told ? Auto(told, DeltaAction.Take) : null;
                    if (here == null) return new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Take], $"It was deleted here, but {Theirs} changes it.");
                    string both = $"It was changed both here and in {Theirs}.";
                    return change.Part == DeltaChange.MapPart
                        ? Combined(change, null, DeltaAction.Take, both)
                        : new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Take], both);
                default:
                    if (here == null) return null;
                    string? mine = change.Part == DeltaChange.TreePart ? DeltaFolder.ContentHash(_game, change.Id) : null;
                    if (hash == change.Base && mine == change.Content) return Auto(change, DeltaAction.Remove);
                    return new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Remove],
                                         $"{Words.Capital(Theirs)} removes it, " + (hash == change.Base && change.Content == null ? "and it can't be told whether it was changed here." : "but it was changed here."));
            }
        if (there == null) return null;
        var was = _unmarked ? _before.GetValueOrDefault(Key(change)) : null;
        if (was != null && was.Untouched(hash) && was.From == DeltaFolder.Hash(there)) return null;
        bool edited = was != null && !was.Untouched(hash), keeps = _older || _copy || edited;
        if (here == null && Free(change))
            return !_copy ? Auto(change, DeltaAction.Take)
                : new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Take], "This game doesn't have it. It was either added in the copy or deleted here.")
                    { Adds = true };
        if (here != null && ((change.Part == DeltaChange.TreePart && Group(change) == null) ||
                             (Name(_game, change, change.Id) == Name(_over, change, change.Id) && (Meaningful(change, Name(_over, change, change.Id)) != null || Group(change) == null)) ||
                             (change.Part == DeltaChange.MapPart && Alike(change.Id))))
        {
            List<DeltaAction> options = keeps ? [DeltaAction.Keep, DeltaAction.Take] : [DeltaAction.Take, DeltaAction.Keep];
            if (change.Part == DeltaChange.MapPart) options.AddRange(Merges(change, change.Id));
            return new DeltaItem(change, options[0], [.. options], edited ? Edited : "This game has another version of it, and without the base game it can't be told which one is newer.")
                { Compares = change.Part == DeltaChange.MapPart };
        }
        var conflict = Conflict(change, sure: false);
        if (keeps) conflict.Action = DeltaAction.Keep;
        return conflict;
    }

    private DeltaChange? Retold(DeltaChange change)
    {
        if (change is not { Part: DeltaChange.MapPart, Detail: DeltaFolder.SavedDifferently }) return change;
        try
        {
            return Load(_game, change.Id) is not { } here || Load(_over, change.Id) is not { } there ? change
                : GameCompare.MapChanges(here, there, "") is { Count: > 0 } said ? change with { Detail = string.Join(", ", said) } : null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException) { return change; }
    }

    private string Edited => $"It was merged from {Theirs} before and has been changed here since.";

    private DeltaAction[] Merges(DeltaChange change, int here)
    {
        try
        {
            return Load(_game, here) is { } mine && Load(_over, change.Id) is { } theirs && (mine.Width, mine.Height, mine.ChipsetId) == (theirs.Width, theirs.Height, theirs.ChipsetId)
                ? [DeltaAction.Merge] : [];
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException) { return []; }
    }

    private bool Alike(int map)
    {
        try
        {
            if (Load(_game, map) is not { } here || Load(_over, map) is not { } there) return false;
            int shared = here.Events.Values.Count(ev => there.Events.TryGetValue(ev.Id, out var other) && ev.Same(other));
            if (shared > 0) return shared * 2 >= Math.Min(here.Events.Count, there.Events.Count);
            if ((here.Width, here.Height) != (there.Width, there.Height)) return false;
            return here.Lower.Distinct().Skip(1).Any() && here.Lower.Zip(there.Lower).Count(pair => pair.First == pair.Second) * 2 >= here.Lower.Length;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException) { return false; }
    }

    private bool Earlier(DeltaChange change, bool exact, out DeltaItem? item)
    {
        item = null;
        if (!_before.TryGetValue(Key(change), out var was) || _unmarked && !StillThere(change, was)) return false;
        var act = change.Kind == DeltaKind.Removed ? DeltaAction.Remove : was.To == change.Id ? DeltaAction.Take : DeltaAction.Update;
        if (act == DeltaAction.Update && Group(change) == null) return false;
        byte[]? now = Bytes(_game, change, was.To);
        if (act == DeltaAction.Remove && now == null) return false;
        bool map = change.Part == DeltaChange.MapPart;
        string? hash = now == null ? null : DeltaFolder.Hash(now);
        if (change.Detail == DeltaFolder.UsedWithoutName || (hash == was.Hash && !(map && was.Events != null)))
            item = new DeltaItem(change, act, [act], "") { Match = was.To, Known = true, Exact = exact, Compares = map };
        else if (map && now != null) item = Combined(change, was, act, was.Untouched(hash) ? $"It was merged from {Theirs} before." : Edited, exact);
        else
            item = new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, act], now == null ? $"It was merged from {Theirs} before and has been deleted here since." : Edited)
                { Match = was.To, Known = true };
        return true;
    }

    private bool StillThere(DeltaChange change, Placed was) => was.To != change.Id &&
        (change.Detail == DeltaFolder.UsedWithoutName || Meaningful(change, Name(_over, change, change.Id)) is { } name && name == Name(_game, change, was.To));

    private static DeltaItem Auto(DeltaChange change, DeltaAction action) =>
        new(change, action, [action], "") { Exact = true, Compares = change is { Part: DeltaChange.MapPart, Kind: DeltaKind.Changed } };

    private DeltaItem Combined(DeltaChange change, Placed? was, DeltaAction act, string why, bool exact = true)
    {
        var map = Combine(change, was?.To ?? change.Id, was, exact);
        if (map is not { Whole: null }) return Item(DeltaAction.Keep, [DeltaAction.Keep, act], map?.Whole ?? why);
        return map.Known ? Item(DeltaAction.Merge, [DeltaAction.Merge, DeltaAction.Keep, act], why) : Item(DeltaAction.Keep, [DeltaAction.Keep, act, DeltaAction.Merge], why);

        DeltaItem Item(DeltaAction action, DeltaAction[] options, string because) =>
            new(change, action, options, because) { Match = was?.To ?? 0, Known = was != null, Exact = exact, Compares = map != null, Map = map };
    }

    private MapMerge? Combine(DeltaChange change, int here, Placed? was, bool exact, bool afresh = false)
    {
        try
        {
            if (DeltaFolder.MapBytes(_game, here) is not { } mine || DeltaFolder.MapBytes(_over, change.Id) is not { } made) return null;
            var (encoding, is2003, renumber) = (_game.Encoding, _game.Database.Is2003, Renumbering());
            Map Read(byte[] lcf) => Map.FromBytes(lcf, "", change.Id, encoding, is2003);
            string? merged = was == null || _mergedMaps == null ? null : Path.Combine(_mergedMaps, MergedMap(change.Id));
            bool again = !afresh && File.Exists(merged);
            byte[]? before = again ? File.ReadAllBytes(merged!) : _base != null ? DeltaFolder.MapBytes(_base, change.Id) : exact ? Unchanged(change) : null;
            var original = before != null ? MapOriginal.Of(Read(before))
                : exact && _originals.TryGetValue(change.Id, out var print) ? MapOriginal.Of(print, Read(made), encoding, is2003) : null;
            return new MapMerge(here, mine, made, lcf => renumber.MapBytes(lcf, here), original, was, again, encoding, is2003, _renames, _reserved.Value, Theirs)
            {
                Commons = [.. _items.Where(item => Doing(item) && item.Change.Part == Commons)
                                    .Select(item => _over.Database.CommonEvents.GetValueOrDefault(item.Change.Id)).OfType<CommonEvent>()],
            };
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or IndexOutOfRangeException or ArgumentException) { return null; }
    }

    private byte[]? Unchanged(DeltaChange change)
    {
        foreach (string layer in _game.Layers)
            if (Path.Combine(layer, _game.FileNameOf(change.Id)) is var path && File.Exists(path) &&
                ProjectFiles.Read(path, LcfPart.Map, _game.Encoding, _game.Database.Is2003) is var lcf && DeltaFolder.Hash(lcf) == change.Base) return lcf;
        return null;
    }

    private static string MergedMap(int id) => $"Map{id:0000}.lmu";

    public MapMerge? Compare(DeltaItem item)
    {
        item.Stale = false;
        if (!item.Compares) return null;
        int here = item.Match > 0 ? item.Match : item.Change.Id;
        var map = Combine(item.Change, here, item.Known ? _before.GetValueOrDefault(Key(item.Change)) : null, item.Exact, item.Afresh);
        if (map != null && item.Map is { } shown) map.Follow(shown);
        return item.Map = map;
    }

    public bool Refresh(DeltaItem item)
    {
        if (!item.Stale) return false;
        Compare(item);
        return true;
    }

    private void RefreshAll() => Parallel.ForEach(_items.Where(item => item.Stale).ToList(), Workers.Options(), item => Refresh(item));

    public MapMerge? Chosen(DeltaItem item)
    {
        if (item.Map is { } map) item.Action = !item.Choice && map.AllDelta ? item.Options[0] : DeltaAction.Merge;
        Number();
        Refresh(item);
        return item.Map;
    }

    private UndoList<MergeStep> _steps = new();

    public MergeStep? Next(bool again) => _steps.Next(again);

    private Dictionary<string, DeltaItem> Known() =>
        _items.Concat(_unnamed.Values.OfType<DeltaItem>()).DistinctBy(item => Key(item.Change)).ToDictionary(item => Key(item.Change));

    public void Decide(MergeStep step, int most, Action choose)
    {
        var before = Known().ToDictionary(item => item.Key, item => item.Value.Held);
        choose();
        Number();
        var now = Known();
        var changed = new List<(string, ItemChoice, ItemChoice)>();
        foreach (var (key, was) in before)
            if (now.GetValueOrDefault(key)?.Held is { } held && !held.Same(was)) changed.Add((key, was.Unlike(held), held.Unlike(was)));
        if (changed.Count > 0) _steps.Add(step with { Choices = changed }, most);
    }

    public MergeStep? TakeBack(bool again)
    {
        if (_steps.Next(again) is not { } step) return null;
        var items = Known();
        foreach (var (key, before, after) in step.Choices)
            if (items.TryGetValue(key, out var item)) item.Restore(again ? after : before);
        _steps.Move(again);
        Number();
        return step;
    }

    public bool Follow(DeltaMerge shown)
    {
        _steps = shown._steps;
        var before = shown.Known();
        bool same = true, more = true;
        for (int round = 0; more && round < 4; round++)
        {
            more = false;
            foreach (var (key, item) in Known())
                if (before.TryGetValue(key, out var chosen)) more |= item.Follow(chosen);
            if (more) Number();
        }
        foreach (var item in _items.ToList())
        {
            if (!before.TryGetValue(Key(item.Change), out var chosen) || chosen.Map is not { } map) continue;
            same &= Compare(item)?.Follow(map) == true;
            if (chosen.Action == DeltaAction.Merge && item.Map is { Whole: null }) Chosen(item);
        }
        RefreshAll();
        return same && _items.Count == shown._items.Count &&
               _items.Zip(shown._items).All(pair => pair.First.Change == pair.Second.Change && pair.First.Options.SequenceEqual(pair.Second.Options));
    }

    private DeltaItem Conflict(DeltaChange change, bool sure)
    {
        string here = Name(_game, change, change.Id) is { Length: > 0 } name ? $" ({name})" : "";
        if (Group(change) == null)
            return new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Take],
                                 $"This game uses the number for something else{here}, and what refers to it can't be followed.");
        bool Map(int id) => change.Part == DeltaChange.MapPart && _game.MapFiles.ContainsKey(id);
        if (Match(change) is int at)
            return new DeltaItem(change, DeltaAction.Renumber, [DeltaAction.Renumber, DeltaAction.Update, DeltaAction.Take, DeltaAction.Keep, .. Map(at) ? Merges(change, at) : []],
                                 $"This game uses the number for something else{here}. It has {Name(_over, change, change.Id)} as {at:0000}, " +
                                 $"which may be the same one from an earlier version of {Theirs}.") { Match = at, Compares = Map(at) };
        if (sure) return new DeltaItem(change, DeltaAction.Renumber, [DeltaAction.Renumber], "");
        return new DeltaItem(change, DeltaAction.Renumber, [DeltaAction.Renumber, DeltaAction.Take, DeltaAction.Keep, .. Map(change.Id) ? Merges(change, change.Id) : []],
                             $"This game uses the number for something else{here}. Without the base game it can't be told whether {Theirs} added it or changed it.")
            { Compares = Map(change.Id) };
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
        Maps => !_game.Tree.Maps.ContainsKey(change.Id) && _game.FileOf(_game.FileNameOf(change.Id)) == null,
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
                known = File.Exists(Path.Combine(_delta, _game.FileNameOf(at.Map)));
                if (!_maps.TryGetValue(at.Map, out var pair)) _maps[at.Map] = pair = (Load(_game, at.Map), Load(_over, at.Map));
                same = pair.Here?.Events.GetValueOrDefault(at.Event) is { } mine && pair.There?.Events.GetValueOrDefault(at.Event) is { } theirs && mine.Same(theirs);
            }
            if (known && same) return Place.Shared;
            if (known) found = Place.Overwritten;
        }
        return found;
    }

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
        Question();
        Assign();
        string now = string.Join(' ', _items.Concat(_settled).Where(item => Moved(item) || Doing(item) && item.Change.Part == Commons)
                                            .Select(item => $"{Key(item.Change)}>{item.To}"));
        if (now == _numbered) return;
        _numbered = now;
        foreach (var item in _items.Where(i => i.Map != null)) item.Stale = true;
    }

    private void Assign()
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
                DeltaAction.Remove or DeltaAction.Merge when item.Match > 0 => item.Match,
                DeltaAction.Keep when item.Known => item.Match,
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

    private bool Moved(DeltaItem item) => item.Action != DeltaAction.Remove && item.To != item.Change.Id && Group(item.Change) != null;

    private Renumbering Renumbering() => new(
        _items.Concat(_settled).Where(Moved)
              .GroupBy(i => Group(i.Change)!)
              .ToDictionary(g => g.Key, g => g.GroupBy(i => i.Change.Id).ToDictionary(x => x.Key, x => x.First().To)),
        _over.Encoding, _over.Database.Is2003);

    private void Scan(bool guessing)
    {
        var maps = _items.Where(item => item.Change.Part == DeltaChange.MapPart).ToList();
        var scans = new Renumbering.Unsure?[maps.Count];
        Parallel.For(0, maps.Count, Workers.Options(), at =>
        {
            try { scans[at] = Scanned(maps[at].Change); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException) { }
        });
        foreach (var (item, scan) in maps.Zip(scans))
            if (scan != null) _scans[item] = scan;
        var broken = maps.FindAll(item => !_scans.ContainsKey(item));
        if (broken.Count > 0)
        {
            _items.RemoveAll(broken.Contains);
            _notes.Add($"{Words.Listed(broken.Select(item => item.Change.File))} can't be read, so {(broken.Count == 1 ? "it was" : "they were")} left out.");
        }
        foreach (var item in _items.Where(item => Section(item.Change) != null)) _scans[item] = Scanned(item.Change);
        _guessing = guessing && _index != null;
        _sure = [.. _items.Where(i => i.Action is DeltaAction.Renumber or DeltaAction.Update && !i.Choice && !i.Known).Select(i => (i, i.Action))];
        if (!_guessing) return;
        foreach (var scan in _scans.Values.ToList()) Unnamed(scan);
        _maps.Clear();
    }

    private Renumbering.Unsure Scanned(DeltaChange change)
    {
        var scan = new Renumbering.Unsure(_over.Encoding, _over.Database.Is2003);
        foreach (var list in Content(change)) scan.Scan(list);
        return scan;
    }

    private void Question()
    {
        if (!_guessing && _sure.Count == 0) return;
        var unsure = ScanOfChosen();
        while (Doubted(unsure)) unsure = ScanOfChosen();
        if (!_guessing) return;
        var before = _items.FindAll(item => item.Unnamed);
        var now = Unnamed(unsure);
        if (now.SequenceEqual(before)) return;
        _items.RemoveAll(item => item.Unnamed);
        _items.AddRange(now);
        Version++;
    }

    private Renumbering.Unsure ScanOfChosen()
    {
        var unsure = new Renumbering.Unsure(_over.Encoding, _over.Database.Is2003);
        foreach (var item in _items.Where(Doing))
            if (_scans.TryGetValue(item, out var scan)) unsure.Add(scan);
        return unsure;
    }

    private bool Doubted(Renumbering.Unsure unsure)
    {
        bool changed = false;
        foreach (var (item, sure) in _sure)
        {
            string? why = Group(item.Change) is { } group ? unsure.Covers(group, item.Change.Id) ?? _scans.GetValueOrDefault(item)?.Covers(group, item.Change.Id) : null;
            changed |= item.Doubt(sure, why == null ? null : $"{Words.Capital(Theirs)} {why}, so not every reference to it can be found.");
        }
        return changed;
    }

    private List<DeltaItem> Unnamed(Renumbering.Unsure used) =>
        [.. Unnamed(DbSections.Switches, used.Switches), .. Unnamed(DbSections.Variables, used.Variables), .. Unnamed(DbSections.StringVariables, used.Strings)];

    private IEnumerable<DeltaItem> Unnamed(DbSection section, HashSet<int> used)
    {
        foreach (int id in used.Order())
        {
            if (!_unnamed.TryGetValue((section.Key, id), out var item)) _unnamed[(section.Key, id)] = item = Unnamed(section, id);
            if (item != null) yield return item;
        }
    }

    private DeltaItem? Unnamed(DbSection section, int id)
    {
        if (!Taken(section.Key, id) || DeltaFolder.Record(section, _over.Database.Table(section), id) != null ||
            _items.Exists(i => i.Change.Part == section.Key && i.Change.Id == id) || Uses(section.Key, id) is var place && place == Place.Shared) return null;
        var change = new DeltaChange("", section.Key, id, DeltaKind.Added, "", DeltaFolder.UsedWithoutName, null);
        if (Earlier(change, exact: false, out var earlier))
        {
            if (earlier is not { Action: DeltaAction.Update }) return null;
            earlier.To = earlier.Match;
            _settled.Add(earlier);
            return null;
        }
        return place == Place.Overwritten
            ? new DeltaItem(change, DeltaAction.Renumber, [DeltaAction.Renumber, DeltaAction.Keep], $"This game uses it for something of its own, and {Theirs} uses it without a name.")
                { Unnamed = true }
            : new DeltaItem(change, DeltaAction.Keep, [DeltaAction.Keep, DeltaAction.Renumber], $"This game and {Theirs} both use it without a name, and it can't be told whether they mean the same thing.")
                { Unnamed = true };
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
            : item.Action is not (DeltaAction.Remove or DeltaAction.Renumber or DeltaAction.Merge) && Incoming(item, renumber) is { } now &&
              Bytes(_game, item.Change, item.To) is { } here && here.AsSpan().SequenceEqual(now)).ToList();
        foreach (var item in done)
        {
            _items.Remove(item);
            if (item.To != item.Change.Id) _settled.Add(item);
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

    private static bool Doing(DeltaItem item) => item.Action is DeltaAction.Take or DeltaAction.Renumber or DeltaAction.Update or DeltaAction.Merge;

    private byte[]? MapNode(int id) => DeltaFolder.Node(_game.Tree, id);

    private bool NodeFollows(DeltaItem item) =>
        item.Action == DeltaAction.Update || item.Change.Part == DeltaChange.TreePart || item.Action == DeltaAction.Take && _moved.Contains(item.Change.Id) ||
        item.Action == DeltaAction.Merge && item.To != item.Change.Id && MapNode(item.To) is { } now &&
        _before.GetValueOrDefault(Key(item.Change))?.Node == DeltaFolder.Hash(now);

    public void Apply(int keep, bool keepDeleted = false)
    {
        if (_game.ReadOnly) throw new ReadOnlyGameException();
        Number();
        foreach (var item in _items.Where(i => i.Action == DeltaAction.Merge))
            if (Compare(item) is not { Open: 0 }) throw new IOException($"{item.Change.What} still has changes to choose.");
        foreach (var (path, under, stamp) in new[] { (_game.Database.Path, _game.Database.Under, _game.Database.Stamp), (_game.Tree.Path, _game.Tree.Under, _game.Tree.Stamp) })
            if (FileStamp.Of(path, under) is var now && now != stamp) throw new FileChangedException(path, deleted: stamp.Exists && !now.Exists);
        if (_items.Concat(_settled).Where(i => Doing(i) && i.Change.Part != DeltaChange.FilePart).GroupBy(i => (Group(i.Change) ?? i.Change.Part, i.To))
                  .FirstOrDefault(g => g.Count() > 1) is { } twice)
            throw new IOException($"{string.Join(" and ", twice.Select(i => i.Change.What))} would both be merged as {twice.Key.To:0000}. Choose something else for one of them.");
        var renumber = Renumbering();
        var maps = new Dictionary<int, byte[]>();
        foreach (var item in _items.Where(i => Doing(i) && i.Change.Part == DeltaChange.MapPart))
            if (item.Action == DeltaAction.Merge) maps[item.To] = item.Map!.ToBytes();
            else if (DeltaFolder.MapBytes(_over, item.Change.Id) is { } lcf) maps[item.To] = renumber.MapBytes(lcf, item.To);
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
        var files = _items.Where(i => Doing(i) && i.Change.Part == DeltaChange.FilePart).Select(i => i.Change.File).ToList();
        var undo = new Rollback([_game.Tree.Path, _game.Database.Path, .. maps.Keys.Concat(removed.Select(i => i.To)).Select(_game.MapTarget), .. files.Select(file => Path.Combine(_game.WriteFolder, file))]);
        var before = _items.Where(i => Doing(i) && i.Change.Part == DeltaChange.MapPart).ToDictionary(i => i, i => HashOf(_game, i.Change, i.To));
        try { Write(); }
        catch
        {
            undo.Undo();
            throw;
        }
        _game.RefreshFiles();
        if (_copy) return;
        foreach (var item in _items.Where(Doing).Concat(_settled))
        {
            var placed = new Placed(item.To, HashOf(_game, item.Change, item.To) ?? "");
            if (item.Change.Part == DeltaChange.MapPart)
            {
                string made = placed.Hash;
                placed = placed with { Node = MapNode(item.To) is { } node ? DeltaFolder.Hash(node) : null, From = HashOf(_over, item.Change, item.Change.Id), Before = before.GetValueOrDefault(item) };
                if (item is { Action: DeltaAction.Merge, Map: { } map })
                {
                    var (lcf, events, left) = map.Settled();
                    placed = placed with { Hash = DeltaFolder.Hash(lcf), Events = events, LeftOut = left, Made = made };
                    _kept[item.Change.Id] = lcf;
                }
                else if (DeltaFolder.MapBytes(_game, item.To) is { } whole) _kept[item.Change.Id] = whole;
            }
            Placements[Key(item.Change)] = placed;
        }

        void Write()
        {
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
                    foreach (var item in nodes.Where(i => !adding.ContainsKey(i.Change.Id) && NodeFollows(i)))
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
                }, keep, keepDeleted: keepDeleted);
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
            foreach (string file in files) _game.Put(file, File.ReadAllBytes(Path.Combine(_delta, file)), keep);
        }
    }

    private sealed class Rollback(IEnumerable<string> paths)
    {
        private readonly List<(string Path, byte[]? Was)> _files = [.. paths.Distinct(StringComparer.OrdinalIgnoreCase).Select(path => (path, File.Exists(path) ? File.ReadAllBytes(path) : null))];

        public void Undo()
        {
            foreach (var (path, was) in _files)
                try
                {
                    if (was == null) File.Delete(path);
                    else if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(was)) SafeWrite.Write(path, was, keep: 0);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    public void KeepMaps()
    {
        if (_mergedMaps == null || _kept.Count == 0) return;
        Directory.CreateDirectory(_mergedMaps);
        foreach (var (id, lcf) in _kept) SafeWrite.Write(Path.Combine(_mergedMaps, MergedMap(id)), lcf, keep: 0);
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
        private const string MapNumbers = "stores map numbers in variables";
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

        public void Add(Unsure other)
        {
            foreach (var (group, why) in other._all) _all.TryAdd(group, why);
            _ranges.AddRange(other._ranges);
            Switches.UnionWith(other.Switches);
            Variables.UnionWith(other.Variables);
            Strings.UnionWith(other.Strings);
        }

        private void Reaches(string group) => _all.TryAdd(group, $"reaches {Plural(group)} through a number held in another variable");

        private static bool Alternative(ParamDef a, ParamDef b) =>
            a.Index == b.Index && a.When.Length == b.When.Length &&
            a.When.Zip(b.When).Count(pair => pair.First.Slot != pair.Second.Slot || !pair.First.Values.AsSpan().SequenceEqual(pair.Second.Values)) == 1;

        private void Together(string group, int from, int to) =>
            _ranges.Add((group, from, to, $"sets {Plural(group)} {from} to {to} together"));

        private void Held(CommandDef def, ParamDef param, EventCommand c, HashSet<int> numbers)
        {
            string group = Group(param.Kind)!;
            int id = param.Read(c.Args);
            numbers.Add(id);
            if (param.Points || param.Through) Reaches(Array.Exists(def.Params, other => other.Kind == ParamKind.StringVariable && Alternative(other, param)) ? "strings" : group);
            else if (param.Writes && param.Run < 0) _all.TryAdd(group, $"sets a block of {Plural(group)} of no fixed size");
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
                if (Group(kind) is { } group) _all.TryAdd(group, $"reaches {Plural(group)} through a number worked out in an expression");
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
                            _all.TryAdd("actors", "picks actors by a number held in a variable");
                    }
                foreach (var uses in CommandExpressions.Of(c)) Worked(uses);
                switch (c.Code)
                {
                    case Cmd.Switch when c.Arg(0) == 2: _all.TryAdd("switches", "turns switches on and off by a number held in a variable"); break;
                    case Cmd.Switch when c.Arg(0) == 1: Together("switches", c.Arg(1), c.Arg(2)); break;
                    case Cmd.Variable when c.Arg(0) == 2 || c.Arg(4) == 2: Reaches("variables"); break;
                    case Cmd.Variable when c.Arg(0) == 1: Together("variables", c.Arg(1), c.Arg(2)); break;
                    case Cmd.Variable when c.Arg(4) == 6 && c.Arg(6) == 0: _all.TryAdd("map", MapNumbers); break;
                    case Cmd.Item when c.Arg(1) == 1:
                    case Cmd.Equipment when c.Arg(2) == 0 && c.Arg(3) == 1:
                        _all.TryAdd("items", "picks items by a number held in a variable"); break;
                    case Cmd.CloneMapEvent when c.Arg(0) != 0:
                    case Cmd.MemorizeLocation or Cmd.RecallLocation:
                    case Cmd.SetVehicleLocation when c.Arg(1) == 1:
                        _all.TryAdd("map", MapNumbers); break;
                    case var code when Says(code) && NestedCode().IsMatch(c.Text(encoding)):
                        _all.TryAdd("variables", "shows a variable picked by another variable in a message"); break;
                }
            }
        }

        public string? Covers(string group, int id) =>
            _all.GetValueOrDefault(group) ?? _ranges.Find(r => r.Group == group && Math.Min(r.From, r.To) <= id && id <= Math.Max(r.From, r.To)).Why;
    }
}
