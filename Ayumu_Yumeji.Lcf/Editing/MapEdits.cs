namespace Ayumu_Yumeji.Lcf;

public readonly record struct EventChange(Map Map, int Id, MapEvent? Before, MapEvent? After);

public static class MapEdits
{
    public static bool Free(Map map, int x, int y) => Free(map, [(x, y)]);

    public static bool Free(Map map, IReadOnlyCollection<(int X, int Y)> squares, IEnumerable<MapEvent>? leaving = null)
    {
        foreach (var (x, y) in squares)
            if (!map.Holds(x, y)) return false;
        var taken = squares.ToHashSet();
        var gone = leaving?.ToHashSet();
        return !map.Events.Values.Any(e => taken.Contains((e.X, e.Y)) && gone?.Contains(e) != true);
    }

    public static string? RenumberProblem(Map map, int to, bool is2003) =>
        to < 1 || to > MapEvent.MostId ? $"Event numbers go from 1 to {MapEvent.MostId}."
        : map.Events.ContainsKey(to) ? $"EV{to:0000} already exists."
        : map.Events.Values.Any(other => other.Pages.Any(page => EventNumbers.Uses(page.Commands, map.Id, to, is2003))) ? $"Commands on this map already refer to EV{to:0000}." : null;

    public static List<int> CommonEventsUsing(Database db, int map, int id, bool is2003) =>
        [.. db.CommonEvents.Values.Where(ce => EventNumbers.Uses(ce.Commands, map, id, is2003)).Select(ce => ce.Id)];

    public static List<int> MayUse(Map map, int id) => [.. map.Events.Values.Where(ev => ev.Pages.Exists(page => EventNumbers.MayUse(page.Commands, id))).Select(ev => ev.Id)];

    public static List<int> LimitsCrossed(Map map, int from, int to) =>
        [.. map.Events.Values.Where(ev => ev.Pages.Exists(page => EventNumbers.CrossesLimit(page.Commands, from, to))).Select(ev => ev.Id)];

    public static List<EventChange> Renumber(Map map, MapEvent ev, int to, bool is2003, bool rename)
    {
        int from = ev.Id;
        var changes = new List<EventChange> { new(map, from, ev.Clone(), null) };
        var moved = ev.Clone(to);
        if (rename) moved.Name = ev.NameFor(to);
        map.Restore(from, null);
        map.Restore(to, moved);
        foreach (var other in map.Events.Values)
        {
            var before = other.Clone();
            bool changed = false;
            foreach (var page in other.Pages)
                if (EventNumbers.Renumbered(page.Commands, map.Id, from, to, is2003) is { } list) (page.Commands, changed) = (list, true);
            if (changed) map.Touch(other);
            if (other.Id == to) changes.Add(new(map, to, null, other.Clone()));
            else if (changed) changes.Add(new(map, other.Id, before, other.Clone()));
        }
        return changes;
    }

    public static bool Fits(Map map, IReadOnlyCollection<MapEvent> events, int dx, int dy) =>
        Free(map, [.. events.Select(e => (e.X + dx, e.Y + dy))], events);

    public static List<EventChange> Move(Map map, IReadOnlyCollection<MapEvent> events, int dx, int dy, Func<int, Map?> mapOf)
    {
        if ((dx, dy) == (0, 0) || events.Count == 0 || !Fits(map, events, dx, dy)) return [];
        var touched = new Dictionary<MapEvent, (Map Map, MapEvent Before)>();
        foreach (var ev in events) touched[ev] = (map, ev.Clone());
        foreach (var (partner, (other, from)) in Partners(events, mapOf))
        {
            var before = partner.Clone();
            if (!Retarget(partner, map.Id, from, dx, dy)) continue;
            touched.TryAdd(partner, (other, before));
            other.Touch(partner);
        }
        foreach (var ev in events) map.MoveEvent(ev, ev.X + dx, ev.Y + dy);
        return [.. touched.Select(t => new EventChange(t.Value.Map, t.Key.Id, t.Value.Before, t.Key.Clone()))];
    }

    private static Dictionary<MapEvent, (Map Map, HashSet<(int X, int Y)> From)> Partners(IEnumerable<MapEvent> moving, Func<int, Map?> mapOf)
    {
        var partners = new Dictionary<MapEvent, (Map Map, HashSet<(int X, int Y)> From)>();
        foreach (var ev in moving)
            foreach (var (toMap, toX, toY) in ev.Pages.SelectMany(p => p.Commands).Where(c => c.Code == Cmd.Teleport).Select(c => (c.Arg(0), c.Arg(1), c.Arg(2))).Distinct())
            {
                if (mapOf(toMap) is not { } other) continue;
                foreach (var partner in other.Events.Values)
                {
                    if (partner == ev || (partner.X, partner.Y) != (toX, toY)) continue;
                    if (!partners.TryGetValue(partner, out var found)) partners[partner] = found = (other, []);
                    found.From.Add((ev.X, ev.Y));
                }
            }
        return partners;
    }

    private static bool Retarget(MapEvent ev, int mapId, HashSet<(int X, int Y)> from, int dx, int dy)
    {
        bool changed = false;
        foreach (var page in ev.Pages)
        {
            EventCommand[]? list = null;
            for (int i = 0; i < page.Commands.Length; i++)
                if (page.Commands[i] is { Code: Cmd.Teleport, Args.Length: >= 3 } c && c.Arg(0) == mapId && from.Contains((c.Arg(1), c.Arg(2))))
                {
                    int[] args = [.. c.Args];
                    (args[1], args[2]) = (args[1] + dx, args[2] + dy);
                    list ??= [.. page.Commands];
                    list[i] = new EventCommand(c.Code, c.Indent, c.RawText, args);
                }
            if (list == null) continue;
            page.Commands = list;
            changed = true;
        }
        return changed;
    }

    public static MapEvent[] Copy(IEnumerable<MapEvent> events) => [.. events.OrderBy(e => e.Id).Select(e => e.Clone())];

    public static (int X, int Y) Offset(IReadOnlyCollection<MapEvent> events, int x, int y) => (x - events.Min(e => e.X), y - events.Min(e => e.Y));

    private static (int X, int Y)[] Placed(IReadOnlyCollection<MapEvent> copied, int x, int y)
    {
        var (dx, dy) = Offset(copied, x, y);
        return [.. copied.Select(e => (e.X + dx, e.Y + dy))];
    }

    public static bool Pastes(Map map, IReadOnlyCollection<MapEvent> copied, int x, int y) => copied.Count > 0 && Free(map, Placed(copied, x, y));

    public static List<EventChange> Paste(Map map, IReadOnlyList<MapEvent> copied, int x, int y, bool rename)
    {
        if (!Pastes(map, copied, x, y)) return [];
        var squares = Placed(copied, x, y);
        var changes = new List<EventChange>();
        for (int i = 0; i < copied.Count; i++) changes.Add(Added(map, map.AddCopy(copied[i], squares[i].X, squares[i].Y, rename)));
        return changes;
    }

    public static List<EventChange> Delete(Map map, IEnumerable<MapEvent> events)
    {
        var changes = new List<EventChange>();
        foreach (var ev in events.ToList())
        {
            if (!map.Events.TryGetValue(ev.Id, out var own) || own != ev) continue;
            changes.Add(new EventChange(map, ev.Id, ev.Clone(), null));
            map.RemoveEvent(ev.Id);
        }
        return changes;
    }

    public static void MakeTransfer(MapEvent ev, bool is2003, int toMap, int toX, int toY, int direction, bool hides)
    {
        ev.Pages[0].Trigger = 1;
        var teleport = new EventCommand(Cmd.Teleport, 0, [], direction >= 0 ? [toMap, toX, toY, direction] : [toMap, toX, toY]);
        ev.Pages[0].Commands = hides
            ? [.. CommandEdit.NewCommand(Cmd.EraseScreen, is2003), teleport, .. CommandEdit.NewCommand(Cmd.ShowScreen, is2003), .. ev.Pages[0].Commands]
            : [teleport, .. ev.Pages[0].Commands];
    }

    private static EventChange Added(Map map, MapEvent ev)
    {
        map.Touch(ev);
        return new EventChange(map, ev.Id, null, ev.Clone());
    }

    public static EventChange? TransferEvent(Map map, int x, int y, int toMap, int toX, int toY, int direction, bool is2003)
    {
        if (!Free(map, x, y)) return null;
        var ev = map.AddEvent(x, y);
        MakeTransfer(ev, is2003, toMap, toX, toY, direction, hides: true);
        return Added(map, ev);
    }

    public static List<EventChange> TransferPair(Map map, Map there, int x, int y, int toX, int toY, int direction, bool is2003, out string? note)
    {
        note = null;
        var changes = new List<EventChange>();
        if (!Free(map, x, y)) return changes;
        if (!ReferenceEquals(map, there) || (toX, toY) != (x, y))
        {
            if (!Free(there, toX, toY)) note = $"Map {there.Id:0000} already has an event at ({toX}, {toY}), so no door back was made.";
            else
            {
                var back = there.AddEvent(toX, toY);
                MakeTransfer(back, is2003, map.Id, x, y, direction >= 0 ? 0 : -1, hides: true);
                changes.Add(Added(there, back));
            }
        }
        if (TransferEvent(map, x, y, there.Id, toX, toY, direction, is2003) is { } door) changes.Add(door);
        return changes;
    }

    public static List<EventChange> EdgeExits(Map map, Map there, int x, int y, int toX, int toY, bool is2003)
    {
        var changes = new List<EventChange>();
        if (ReferenceEquals(map, there)) return changes;
        bool across = x == 0 || x == map.Width - 1;
        int length = across ? map.Height : map.Width, otherLength = across ? there.Height : there.Width;
        int shift = across ? toY - y : toX - x;
        (int X, int Y) Here(int i) => across ? (x, i) : (i, y);
        (int X, int Y) Edge(int i) => across ? (x == 0 ? there.Width - 1 : 0, i) : (i, y == 0 ? there.Height - 1 : 0);
        (int X, int Y) Into(int i) => across ? (x == 0 ? there.Width - 2 : 1, i) : (i, y == 0 ? there.Height - 2 : 1);
        (int X, int Y) Back(int i) => across ? (x == 0 ? 1 : map.Width - 2, i) : (i, y == 0 ? 1 : map.Height - 2);
        for (int i = 0; i < length; i++)
        {
            var (hx, hy) = Here(i);
            if (!Free(map, hx, hy)) continue;
            var (ix, iy) = Into(Math.Clamp(i + shift, 0, otherLength - 1));
            var ev = map.AddEvent(hx, hy);
            MakeTransfer(ev, is2003, there.Id, ix, iy, -1, hides: false);
            changes.Add(Added(map, ev));
        }
        for (int i = 0; i < otherLength; i++)
        {
            var (ex, ey) = Edge(i);
            if (!Free(there, ex, ey)) continue;
            var (bx, by) = Back(Math.Clamp(i - shift, 0, length - 1));
            var ev = there.AddEvent(ex, ey);
            MakeTransfer(ev, is2003, map.Id, bx, by, -1, hides: false);
            changes.Add(Added(there, ev));
        }
        return changes;
    }

    public static List<EventChange> Scatter(Map map, IReadOnlyList<MapEvent> copied, int cx, int cy, int copies, int within, Func<int, int, bool> standable, Random random,
                                            bool rename)
    {
        var room = new List<(int X, int Y)>();
        for (int y = Math.Max(0, cy - within); y <= Math.Min(map.Height - 1, cy + within); y++)
            for (int x = Math.Max(0, cx - within); x <= Math.Min(map.Width - 1, cx + within); x++)
                if (Free(map, x, y) && standable(x, y)) room.Add((x, y));
        var changes = new List<EventChange>();
        for (int i = 0; i < copies && room.Count > 0; i++)
        {
            int at = random.Next(room.Count);
            var (x, y) = room[at];
            (room[at], room[^1]) = (room[^1], room[at]);
            room.RemoveAt(room.Count - 1);
            changes.Add(Added(map, map.AddCopy(copied[random.Next(copied.Count)], x, y, rename)));
        }
        return changes;
    }

    public static EventCommand[]? ClearBeforeLeaving(EventCommand[] list, int map, int variable)
    {
        List<EventCommand>? made = null;
        int copied = 0;
        for (int i = 0; i < list.Length; i++)
        {
            var c = list[i];
            EventCommand[] clear;
            if (c.PartyTarget is { } to && to.Map != map) clear = [Cleared(c.Indent)];
            else if (c.PartyMapVariable > 0)
                clear =
                [
                    new(Cmd.Branch, c.Indent, [], [1, c.PartyMapVariable, 0, map, 5, 0]), Cleared(c.Indent + 1),
                    new(Cmd.End, c.Indent + 1, [], []), new(Cmd.EndBranch, c.Indent, [], []),
                ];
            else continue;
            if (i >= clear.Length && Enumerable.Range(0, clear.Length).All(k => list[i - clear.Length + k].Same(clear[k]))) continue;
            made ??= [];
            made.AddRange(list.AsSpan(copied, i - copied));
            made.AddRange(clear);
            copied = i;
        }
        if (made == null) return null;
        made.AddRange(list.AsSpan(copied));
        return [.. made];

        EventCommand Cleared(int indent) => new(Cmd.Variable, indent, [], [0, variable, variable, 0, 0, 0, 0]);
    }

    public static int[] CommonEventsToClear(Database db, int map, int variable, IReadOnlySet<int>? only = null) =>
        [.. db.CommonEvents.Values.Where(e => (only?.Contains(e.Id) ?? true) && ClearBeforeLeaving(e.Commands, map, variable) != null).Select(e => e.Id)];

    public static HashSet<int>? CommonEventsRunOn(Database db, Map map, IEnumerable<int> battleCalls)
    {
        var reached = new HashSet<int>();
        var queue = new Queue<EventCommand[]>(map.Events.Values.SelectMany(e => e.Pages).Select(page => page.Commands));
        void Reach(int id)
        {
            if (db.CommonEvents.TryGetValue(id, out var common) && reached.Add(id)) queue.Enqueue(common.Commands);
        }
        foreach (int id in db.CommonEvents.Values.Where(e => e.Trigger is 3 or 4).Select(e => e.Id).Concat(battleCalls)) Reach(id);
        while (queue.TryDequeue(out var commands))
            foreach (var c in commands)
            {
                if (c.Code == Cmd.CallCommand || c.Code == Cmd.CallEvent && c.Arg(0) > 2) return null;
                if (c.Code == Cmd.CallEvent && c.Arg(0) == 0) Reach(c.Arg(1));
            }
        return reached;
    }

    public static (int Id, ChunkList? Before, ChunkList? After)[] ClearBeforeLeaving(Database db, int map, int variable, IEnumerable<int> commons)
    {
        var field = LcfSchema.Struct("CommonEvent").Field("event_commands")!;
        var changed = new List<(int Id, ChunkList? Before, ChunkList? After)>();
        foreach (int id in commons)
        {
            if (ClearBeforeLeaving(db.CommonEvents[id].Commands, map, variable) is not { } commands || db.Record(DbSections.CommonEvents, id) is not { } after) continue;
            var before = new ChunkList(after);
            LcfValue.SetCommands(after, field, commands);
            changed.Add((id, before, after));
        }
        db.Restore(DbSections.CommonEvents, changed.Select(c => (c.Id, c.After)));
        return [.. changed];
    }

    public static List<EventChange> MakeRare(Map map, MapEvent ev, int chance, int variable, out int cleared, out string? why)
    {
        (why, cleared) = (null, 0);
        if (!ev.Pages.Exists(page => (page.Condition.Flags & PageCondition.UsesVariable) == 0))
        {
            why = $"EV{ev.Id:0000}: every page already has a variable condition, so it wasn't made rare.";
            return [];
        }
        (int X, int Y)? spot = null;
        for (int y = 0; y < map.Height && spot == null; y++)
            for (int x = 0; x < map.Width && spot == null; x++)
                if (Free(map, x, y)) spot = (x, y);
        if (spot is not { } at)
        {
            why = $"Map {map.Id:0000} has no free square for the event that rolls the chance, so EV{ev.Id:0000} wasn't made rare.";
            return [];
        }
        var before = ev.Clone();
        foreach (var page in ev.Pages)
        {
            var c = page.Condition;
            if ((c.Flags & PageCondition.UsesVariable) == 0)
                page.Condition = c with { Flags = c.Flags | PageCondition.UsesVariable, Variable = variable, Value = chance, Operator = 1 };
        }
        var changes = new List<EventChange>();
        foreach (var other in map.Events.Values.ToList())
        {
            var pages = other.Pages.Select(page => ClearBeforeLeaving(page.Commands, map.Id, variable)).ToList();
            bool leaves = pages.Exists(commands => commands != null);
            if (other != ev && !leaves) continue;
            var was = other == ev ? before : other.Clone();
            for (int i = 0; i < pages.Count; i++)
                if (pages[i] is { } commands) other.Pages[i].Commands = commands;
            if (leaves) cleared++;
            map.Touch(other);
            changes.Add(new EventChange(map, other.Id, was, other.Clone()));
        }
        var roll = map.AddEvent(at.X, at.Y);
        roll.Name = $"Roll for EV{ev.Id:0000}";
        roll.Pages[0].Trigger = 4;
        roll.Pages[0].Commands =
        [
            new EventCommand(Cmd.Variable, 0, [], [0, variable, variable, 0, 3, 1, chance]),
            new EventCommand(Cmd.EraseEvent, 0, [], []),
            .. roll.Pages[0].Commands,
        ];
        changes.Add(Added(map, roll));
        return changes;
    }

    public static EventChange MakeChaser(Map map, MapEvent ev, int toMap, int toX, int toY, bool is2003)
    {
        var before = ev.Clone();
        var page = ev.Pages[0];
        (page.Trigger, page.Layer, page.MoveType, page.MoveFrequency) = (2, 1, 4, Math.Max(page.MoveFrequency, 6));
        page.Commands =
        [
            .. CommandEdit.NewCommand(Cmd.EraseScreen, is2003),
            new EventCommand(Cmd.Teleport, 0, [], [toMap, toX, toY]),
            .. CommandEdit.NewCommand(Cmd.ShowScreen, is2003),
            new EventCommand(Cmd.EmptyLine, 0, [], []),
        ];
        map.Touch(ev);
        return new EventChange(map, ev.Id, before, ev.Clone());
    }

    public static byte[] TemplateBytes(Map map, MapEvent ev) => map.EventBytes(ev);

    public static EventChange? PlaceTemplate(Map map, byte[] template, int x, int y)
    {
        if (!Free(map, x, y) || map.AddFromBytes(template, x, y) is not { } ev) return null;
        if (ev.Name.Length == 6 && ev.Name.StartsWith("EV", StringComparison.Ordinal) && ev.Name[2..].All(char.IsAsciiDigit)) ev.Name = MapEvent.DefaultName(ev.Id);
        return Added(map, ev);
    }
}
