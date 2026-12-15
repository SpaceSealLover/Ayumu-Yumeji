namespace Ayumu_Yumeji.Lcf;

internal enum ArrivalChange { Moves, Tiles }

internal sealed class Arrivals
{
    private const int Hero = 10001, Moves = 1, Tiles = 2, Teleports = 4, Autorun = 3, Parallel = 4;

    private readonly IReadOnlyDictionary<int, CommonEvent> _commons;
    private readonly CommonEffects _effects;
    private readonly HashSet<int> _waterways = [];
    private readonly (int Common, int Flags)? _everywhere;

    public Arrivals(GameSnapshot game)
    {
        _commons = game.Database.CommonEvents;
        _effects = new CommonEffects(_commons, Effect);
        foreach (var (id, common) in _commons)
            if (common.Trigger is Autorun or Parallel && _effects.Find(common.Commands) is { } found)
            {
                _everywhere = (id, found.Flags);
                break;
            }
        if (game.Database.Parts.TryGetValue(DbSections.Terrain.Chunk, out var terrains))
            foreach (var (id, terrain) in LcfIO.ReadArray(terrains))
                if (terrain.Int(5, 0) != 0 || terrain.Int(6, 0) != 0) _waterways.Add(id);
    }

    internal sealed record Surface(Dictionary<(int X, int Y), int> Tiles, HashSet<(int X, int Y)> Touchable);

    public Surface SurfaceOf(Map map, Chipset chipset)
    {
        var surface = new Surface([], []);
        foreach (var ev in map.Events.Values)
            foreach (var page in ev.Pages)
            {
                if (page.Layer == 0 && page.UsesTile && page.CharIndex is > 0 and <= 143 && chipset.PassUpper[page.CharIndex] is var pass && (pass & Pass.Above) == 0)
                    surface.Tiles[(ev.X, ev.Y)] = surface.Tiles.GetValueOrDefault((ev.X, ev.Y)) | pass;
                if (page.Trigger <= 1 && _effects.Find(page.Commands) != null) surface.Touchable.Add((ev.X, ev.Y));
            }
        return surface;
    }

    public bool Stuck(Map map, Chipset chipset, Surface surface, int x, int y)
    {
        var (tiles, touchable) = surface;
        if (_waterways.Contains(chipset.Terrain[TileId.LowerKind(map.LowerAt(x, y))])) return false;
        if (touchable.Contains((x, y))) return false;
        foreach (var (dx, dy, leave, enter) in Steps)
        {
            int nx = x + dx, ny = y + dy;
            if (map.LoopsHorizontally) nx = (nx + map.Width) % map.Width;
            if (map.LoopsVertically) ny = (ny + map.Height) % map.Height;
            if (nx < 0 || ny < 0 || nx >= map.Width || ny >= map.Height) continue;
            if (touchable.Contains((nx, ny)) || (Passes(map, chipset, tiles, x, y, leave) && Passes(map, chipset, tiles, nx, ny, enter))) return false;
        }
        return true;
    }

    private static readonly (int X, int Y, int Leave, int Enter)[] Steps =
        [(0, 1, Pass.Down, Pass.Up), (-1, 0, Pass.Left, Pass.Right), (1, 0, Pass.Right, Pass.Left), (0, -1, Pass.Up, Pass.Down)];

    private static bool Passes(Map map, Chipset chipset, Dictionary<(int X, int Y), int> tiles, int x, int y, int bit)
    {
        if (tiles.TryGetValue((x, y), out int onTile)) return (onTile & bit) != 0;
        int upper = chipset.PassUpper[TileId.UpperIndex(map.UpperAt(x, y))];
        if ((upper & bit) == 0) return false;
        if ((upper & Pass.Above) == 0) return true;
        int lower = map.LowerAt(x, y), pass = chipset.PassLower[TileId.LowerKind(lower)];
        if (lower is >= TileId.Terrain and < TileId.Lower && (pass & Pass.Wall) != 0 && OpenWallShape((lower - TileId.Terrain) % 50)) return true;
        return (pass & bit) != 0;
    }

    private static bool OpenWallShape(int shape) => shape is (>= 20 and <= 23) or (>= 33 and <= 37) or 42 or 43 or 45 or 46;

    private static int Effect(EventCommand command)
    {
        if (command.PartyTarget != null || command.PartyMapVariable > 0) return Teleports;
        return command.Code switch
        {
            Cmd.MoveEvent or Cmd.SetEventLocation => command.Arg(0) == Hero ? Moves : 0,
            Cmd.SwapEventLocations => command.Arg(0) == Hero || command.Arg(1) == Hero ? Moves : 0,
            Cmd.Pathfinder or Cmd.CallMovementAction => command.Arg(1) == Hero ? Moves : 0,
            Cmd.ChangeTileset or Cmd.TileSubstitution or Cmd.EditTile or Cmd.RewriteMap => Tiles,
            _ => 0,
        };
    }

    public (ArrivalChange Kind, string Who)? Own(MapLink link, Map? source)
    {
        if (Teleporting(link, source) is { } own && _effects.Find(own.Commands, link.Line, Teleports) is { } inOwn)
            return (Kind(inOwn.Flags), inOwn.Common > 0 ? _effects.Label(inOwn.Common) : own.Who);
        return null;
    }

    public (ArrivalChange Kind, string Who)? There(Map target, MapLink link) =>
        Running(target, link) is { } there ? (Kind(there.Flags), there.Common > 0 ? _effects.Label(there.Common) : $"EV{there.Event:0000} of that map") : null;

    public (ArrivalChange Kind, string Who)? Anywhere() => _everywhere is { } every ? (Kind(every.Flags), _effects.Label(every.Common)) : null;

    private static ArrivalChange Kind(int flags) => (flags & (Moves | Teleports)) != 0 ? ArrivalChange.Moves : ArrivalChange.Tiles;

    private (EventCommand[] Commands, string Who)? Teleporting(MapLink link, Map? source)
    {
        if (link.FromMap == 0)
            return _commons.TryGetValue(link.Event, out var common) ? (common.Commands, _effects.Label(link.Event)) : null;
        var page = source?.Events.GetValueOrDefault(link.Event)?.Pages.Find(p => p.Number == link.Page);
        return page == null ? null : (page.Commands, "the teleporting event");
    }

    private (int Event, int Flags, int Common)? Running(Map map, MapLink link)
    {
        foreach (var ev in map.Events.Values)
        {
            bool there = (ev.X, ev.Y) == (link.ToX, link.ToY);
            foreach (var page in ev.Pages)
                if ((there || page.Trigger >= Autorun) && !(map.Id == link.FromMap && ev.Id == link.Event && page.Number == link.Page) &&
                    _effects.Find(page.Commands) is { } found)
                    return (ev.Id, found.Flags, found.Common);
        }
        return null;
    }
}
