namespace Ayumu_Yumeji.Lcf;

public enum MapSide { Here, Delta, Both, Unknown }

public enum MapPick { None, Here, Delta, Both, Parts }

public enum EventDeed { Added, Removed, Moved, Changed, MovedAndChanged }

public enum MapField { Size, Tileset, ScrollType, Parallax, ParallaxAcross, ParallaxDown, Dungeon, Other }

public enum MapStanding { None, Open, Rejected, LeftBefore, Accepted, Combined }

public readonly record struct MapChoice(MapPick Pick, bool?[] Parts)
{
    internal bool Same(MapChoice other) => Pick == other.Pick && Parts.SequenceEqual(other.Parts);
}

public abstract class MapChange(MapSide side, bool conflict, string why)
{
    public MapSide Side { get; } = side;
    public bool Conflict { get; } = conflict;
    public string Why { get; } = why;
    public MapPick Pick { get; private protected set; } = conflict ? MapPick.None : side == MapSide.Here ? MapPick.Here : MapPick.Delta;
    public bool Open => Pick == MapPick.None;
    public bool LeftBefore { get; private set; }
    public bool AsksAgain { get; init; }
    public virtual (int X, int Y)? Square => null;
    internal abstract string Key { get; }
    internal virtual string Trace => Key;
    internal virtual IEnumerable<string> Marks => [Key];

    public virtual bool Offers(MapPick pick) => pick is MapPick.Here or MapPick.Delta;

    internal virtual void Take(MapPick pick) => Pick = pick;

    internal virtual bool Like(MapChange other) => (Trace, Side, Conflict, Square) == (other.Trace, other.Side, other.Conflict, other.Square);

    public MapStanding Standing => Pick switch
    {
        MapPick.None => MapStanding.Open,
        MapPick.Here => LeftBefore ? MapStanding.LeftBefore : MapStanding.Rejected,
        MapPick.Delta => MapStanding.Accepted,
        _ => MapStanding.Combined,
    };

    internal virtual MapChoice Choice => new(Pick, []);

    internal virtual void Restore(MapChoice choice) => Pick = choice.Pick;

    internal void LeaveOut() => (LeftBefore, Pick) = (true, MapPick.Here);
}

public sealed class MapSettingChange(MapField field, MapSide side, bool conflict, string why) : MapChange(side, conflict, why)
{
    public MapField Field { get; } = field;
    internal override string Key => Field.ToString();
}

public sealed class MapTileChange(IReadOnlyList<(int X, int Y)> squares, MapSide side, bool conflict, string why) : MapChange(side, conflict, why)
{
    public IReadOnlyList<(int X, int Y)> Squares { get; } = squares;
    public override (int X, int Y)? Square => Squares[0];
    internal override string Key => $"tiles {Squares[0].X} {Squares[0].Y}";

    internal override IEnumerable<string> Marks
    {
        get
        {
            foreach (var row in Squares.GroupBy(square => square.Y, square => square.X))
            {
                int[] across = [.. row.Order()];
                for (int from = 0, to; from < across.Length; from = to)
                {
                    for (to = from + 1; to < across.Length && across[to] == across[to - 1] + 1;) to++;
                    yield return $"tiles {row.Key} {across[from]} {across[to - 1]}";
                }
            }
        }
    }

    internal override bool Like(MapChange other) => base.Like(other) && other is MapTileChange same && same.Squares.SequenceEqual(Squares);
}

public sealed class MapEventChange : MapChange
{
    public const int Place = 0, Name = 1, FirstPage = 2;

    private readonly bool[] _differ;
    private readonly bool?[] _own;
    private bool?[] _parts;

    internal MapEventChange(MapEvent? here, MapEvent? there, MapSide side, bool conflict, string why, bool[]? differ = null, bool?[]? own = null) : base(side, conflict, why)
    {
        (Here, There, _differ, _own) = (here, there, differ ?? [], own ?? []);
        _parts = new bool?[_own.Length];
    }

    public MapEvent? Here { get; }
    public MapEvent? There { get; }
    public int Id { get; init; }
    public int DeltaId { get; init; }
    public int CopyId { get; internal set; }
    public EventDeed? ByHere { get; init; }
    public EventDeed? ByDelta { get; init; }
    public (int X, int Y)? Was { get; init; }
    public MapEvent? Original { get; init; }
    internal int ThereId { get; init; }
    internal override string Key => $"event {Id}";
    internal override string Trace => Side == MapSide.Here ? Key : $"delta's event {DeltaId}";
    internal override IEnumerable<string> Marks => [Here == null && ByDelta == EventDeed.Added ? $"added {Id}" : Key];

    public override (int X, int Y)? Square => (There ?? Here) is { } ev ? (ev.X, ev.Y) : null;

    public EventDeed Deed => (Side == MapSide.Here ? ByHere : ByDelta) ?? EventDeed.Changed;

    public bool ByPart => _differ.Count(differs => differs) > 1;

    public bool Combines => Side == MapSide.Both && ByPart && !Own().Contains(null);

    public bool Mixed => Pick == MapPick.Parts && _own.Where((own, part) => _differ[part] && own != _parts[part]).Any();

    public bool Differs(int part) => part < _differ.Length && _differ[part];

    public bool? ChangedByDelta(int part) => part < _own.Length ? _own[part] : null;

    public bool? FromDelta(int part) => Pick switch { MapPick.Here => false, MapPick.Delta => true, _ => _parts[part] };

    public override bool Offers(MapPick pick) => pick switch
    {
        MapPick.Both => Conflict && CopyId > 0 && !Combines,
        MapPick.Parts => Combines,
        _ => base.Offers(pick),
    };

    private IEnumerable<bool?> Own() => _own.Where((_, part) => _differ[part]);

    internal override void Take(MapPick pick)
    {
        base.Take(pick);
        _parts = pick == MapPick.Parts ? [.. _own] : new bool?[_own.Length];
    }

    internal void Set(int part, bool delta)
    {
        bool first = Pick == MapPick.Both || Pick == MapPick.None && Array.TrueForAll(_parts, chosen => chosen == null);
        _parts = [.. _parts.Select((_, at) => at == part ? delta : first ? _own[at] : FromDelta(at))];
        Settle();
    }

    private void Settle()
    {
        var chosen = _parts.Where((_, part) => _differ[part]).Distinct().ToList();
        Pick = chosen.Contains(null) ? MapPick.None : chosen is [{ } one] ? one ? MapPick.Delta : MapPick.Here : MapPick.Parts;
    }

    internal override bool Like(MapChange other) =>
        base.Like(other) && other is MapEventChange same && (same.ByHere, same.ByDelta) == (ByHere, ByDelta) &&
        same._differ.SequenceEqual(_differ) && same._own.SequenceEqual(_own);

    internal override MapChoice Choice => new(Pick, _parts);

    internal override void Restore(MapChoice choice)
    {
        base.Restore(choice);
        if (choice.Parts.Length == _parts.Length) _parts = choice.Parts;
    }

    public static string Did(EventDeed deed) => deed switch
    {
        EventDeed.Added => "added",
        EventDeed.Removed => "removed",
        EventDeed.Moved => "moved",
        EventDeed.MovedAndChanged => "moved and changed",
        _ => "changed",
    };
}

public readonly record struct MapProblem(string Text, params int[] Events);
