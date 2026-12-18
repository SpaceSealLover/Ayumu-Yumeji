using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private static EventClip? CopiedEvents => Clips.Held(EventClip.Kind, EventClip.Of);

    private static bool Free(Map map, int x, int y) => MapEdits.Free(map, x, y);

    private void NewEvent(Map map, int x, int y)
    {
        if (Locked) return;
        var ev = map.AddEvent(x, y);
        Push(new EventEdit(ev.Id, null, ev.Clone()) { Open = false });
        EventsChanged(map);
        Select(ev.Id);
    }

    private void NewTransferEvent(Game game, Map map, int x, int y, int toMap, int toX, int toY, int direction)
    {
        if (Locked) return;
        if (MapEdits.TransferEvent(map, x, y, toMap, toX, toY, direction, game.Database.Is2003) is not { } made) return;
        Record($"the transfer event on map {map.Id:0000}", [made]);
        EventsChanged(map);
        Select(made.Id);
    }

    private Doc? DocOf(Game game, int id)
    {
        if (_doc is { } open && open.Map.Id == id) return open;
        if (_unsaved.TryGetValue(id, out var kept) || (_kept.TryGetValue(id, out kept) && UpToDate(kept))) return kept;
        try { return new Doc(game.LoadMap(id)); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException)
        {
            work.Log.LogWarning($"Map {id:0000}: {ex.Message}");
            return null;
        }
    }

    private void NewTransferPair(Game game, Map map, int x, int y, int toMap, int toX, int toY, int direction)
    {
        if (Locked) return;
        if (DocOf(game, toMap) is not { } other) return;
        var changes = MapEdits.TransferPair(map, other.Map, x, y, toX, toY, direction, game.Database.Is2003, out string? note);
        if (note != null) work.Log.LogWarning(note);
        if (changes.Count == 0) return;
        Record(toMap == map.Id ? $"the door pair on map {map.Id:0000}" : $"the door pair between maps {map.Id:0000} and {toMap:0000}", changes, Docs(other));
        EventsChanged(map);
        if (changes.Find(c => ReferenceEquals(c.Map, map) && c.After is { } ev && (ev.X, ev.Y) == (x, y)) is { After: not null } door) Select(door.Id);
    }

    private void NewEdgeExits(Game game, Map map, int x, int y, int toMap, int toX, int toY)
    {
        if (Locked) return;
        if (toMap == map.Id || DocOf(game, toMap) is not { } other) return;
        var changes = MapEdits.EdgeExits(map, other.Map, x, y, toX, toY, game.Database.Is2003);
        if (changes.Count == 0) return;
        Record($"the edge exits between maps {map.Id:0000} and {toMap:0000}", changes, Docs(other));
        EventsChanged(map);
    }

    private bool MoveEvents(Map map, IReadOnlyList<MapEvent> events, int dx, int dy, bool merge = false)
    {
        if (Locked || work.Game is not { } game) return false;
        var docs = new Dictionary<int, Doc>();
        Map? MapOf(int id)
        {
            if (docs.TryGetValue(id, out var doc)) return doc.Map;
            if (DocOf(game, id) is not { } found) return null;
            docs[id] = found;
            return found.Map;
        }
        var changes = MapEdits.Move(map, events, dx, dy, MapOf);
        if (changes.Count == 0) return false;
        Record($"moving {Named(events)} on map {map.Id:0000}", changes, docs, merge: merge);
        EventsChanged(map);
        return true;
    }

    private string? RenumberEvent(Map map, MapEvent ev, int to)
    {
        if (Locked || work.Game is not { } game || to == ev.Id) return null;
        bool is2003 = game.Runtime.Commands2003;
        if (MapEdits.RenumberProblem(map, to, is2003) is { } problem) return problem;
        int from = ev.Id;
        Record($"renumbering EV{from:0000} on map {map.Id:0000}", MapEdits.Renumber(map, ev, to, is2003, work.Settings.NamesFollowNumbers));
        EventsChanged(map);
        Choose(to);
        Tell(MapEdits.CommonEventsUsing(game.Database, map.Id, from, is2003), from, gone: true);
        Tell(MapEdits.CommonEventsUsing(game.Database, map.Id, to, is2003), to, gone: false);
        if (MapEdits.MayUse(map, from) is { Count: > 0 } unsure)
            work.Log.LogWarning($"{Listed(unsure)} on map {map.Id:0000} may still go by the old number {from}. Check the commands there that compare event numbers or call events by a variable.");
        if (MapEdits.LimitsCrossed(map, from, to) is { Count: > 0 } limits)
            work.Log.LogWarning($"{Listed(limits)} on map {map.Id:0000} {(limits.Count == 1 ? "compares" : "compare")} event numbers with a limit between " +
                                $"{Math.Min(from, to)} and {Math.Max(from, to)}, so EV{to:0000} is now on the other side of it.");
        return null;

        static string Listed(List<int> events) => string.Join(", ", events.Select(MapEvent.DefaultName));

        void Tell(List<int> commons, int id, bool gone)
        {
            if (commons.Count == 0) return;
            bool one = commons.Count == 1;
            work.Log.LogWarning($"{(one ? "Common event" : "Common events")} {string.Join(", ", commons.Select(ce => ce.ToString("0000")))} {(one ? "uses" : "use")} EV{id:0000}, " +
                                $"so on map {map.Id:0000} {(one ? "it" : "they")} {(gone ? "no longer" : "now")} {(one ? "reaches" : "reach")} the renumbered event.");
        }
    }

    private static string Named(IReadOnlyList<MapEvent> events) => events.Count == 1 ? $"EV{events[0].Id:0000}" : Words.Counted(events.Count, "event");

    private static Dictionary<int, Doc> Docs(params Doc[] docs) => docs.ToDictionary(doc => doc.Map.Id);

    private void Scatter(Map map, int cx, int cy, int copies, int within)
    {
        if (Locked || work.Game is not { } game || CopiedEvents is not { } clip || _scene?.Tiles is not { } tiles) return;
        var (lost, lacks) = (new List<string>(), new List<string>());
        if (clip.For(game, lost, lacks) is not { } events)
        {
            work.LogUnpasted("events");
            return;
        }
        var changes = MapEdits.Scatter(map, events, cx, cy, copies, within, (x, y) => tiles.Passable(map.LowerAt(x, y), map.UpperAt(x, y)), Random.Shared,
                                       work.Settings.NamesFollowNumbers);
        if (changes.Count == 0) return;
        Record($"the copies on map {map.Id:0000}", changes);
        EventsChanged(map);
        work.LogPasted(events.Length == 1 ? "event" : "events", lost, lacks);
    }

    private string[] Templates()
    {
        string folder = work.Data.Templates;
        return Directory.Exists(folder) ? [.. Directory.GetFiles(folder, "*.event").Order(StringComparer.OrdinalIgnoreCase)] : [];
    }

    private void SaveTemplate(Map map, MapEvent ev, string name)
    {
        string folder = work.Data.Templates;
        try
        {
            Directory.CreateDirectory(folder);
            SafeWrite.Write(Path.Combine(folder, name + ".event"), MapEdits.TemplateBytes(map, ev), keep: 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogWarning($"Could not save the template {name}: {ex.Message}");
        }
    }

    private void PlaceTemplate(Map map, string path, int x, int y)
    {
        if (Locked) return;
        EventChange? placed;
        try { placed = MapEdits.PlaceTemplate(map, File.ReadAllBytes(path), x, y); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or IndexOutOfRangeException)
        {
            work.Log.LogWarning($"Could not read the template {Path.GetFileNameWithoutExtension(path)}: {ex.Message}");
            return;
        }
        if (placed is not { } made) return;
        Record($"the template on map {map.Id:0000}", [made]);
        EventsChanged(map);
        Select(made.Id);
    }

    private void MakeRare(Game game, Map map, MapEvent ev, int chance, int variable, int[] commonEvents)
    {
        if (Locked) return;
        var changes = MapEdits.MakeRare(map, ev, chance, variable, out int cleared, out string? why);
        if (why != null)
        {
            work.Log.LogWarning(why);
            return;
        }
        var records = new List<RecordEdit>();
        var db = game.Database;
        if (db.VariableName(variable).Length == 0)
        {
            var section = DbSections.Variables;
            var before = new Dictionary<int, ChunkList?>();
            for (int id = db.Count(section) + 1; id <= variable; id++) before[id] = null;
            before[variable] = db.Record(section, variable);
            db.SetName(section, variable, $"Roll for EV{ev.Id:0000} on {map.Id:0000}");
            records.Add(new RecordEdit(section, [.. before.Select(r => (r.Key, r.Value, db.Record(section, r.Key)))]));
        }
        var commons = MapEdits.ClearBeforeLeaving(db, map.Id, variable, commonEvents);
        if (commons.Length > 0) records.Add(new RecordEdit(DbSections.CommonEvents, commons));
        if (records.Count > 0)
        {
            db.Refresh();
            work.GameChanged();
        }
        work.Numbers.UseVariable(variable);
        Record($"making EV{ev.Id:0000} on map {map.Id:0000} rare", changes, records: records);
        EventsChanged(map);
        string?[] places =
        [
            cleared > 0 ? $"{cleared} event{(cleared == 1 ? "" : "s")} on this map" : null,
            commons.Length > 0 ? $"common event{(commons.Length == 1 ? "" : "s")} {string.Join(", ", commons.Select(c => c.Id.ToString("0000")))}" : null,
        ];
        if (places.Any(p => p != null))
            work.Log.Log($"Variable {variable:0000} is set to 0 before teleports that leave map {map.Id:0000}, in {string.Join(" and ", places.OfType<string>())}, so a new visit never starts with the last roll.");
    }

    private void MakeChaser(Game game, Map map, MapEvent ev, int toMap, int toX, int toY)
    {
        if (Locked) return;
        var made = MapEdits.MakeChaser(map, ev, toMap, toX, toY, game.Database.Is2003);
        Record($"the chaser on map {map.Id:0000}", [made]);
        EventsChanged(map);
    }

    private int FreeVariable(Game game)
    {
        var range = work.Data.OwnRange();
        int variable = work.Numbers.Variable(game.Database, work.Index, UnsavedMaps(), range);
        if (range?.Holds(switches: false, variable) == false)
            work.Log.LogWarning($"Your variables {range.VariableFrom} to {range.VariableTo} are all used, so {variable:0000} is outside your range.");
        return variable;
    }

    private IEnumerable<Map> UnsavedMaps()
    {
        foreach (var doc in _unsaved.Values) yield return doc.Map;
        if (_doc is { Map.Dirty: true } open && !_unsaved.ContainsKey(open.Map.Id)) yield return open.Map;
    }

    private void CopyEvents(Map map)
    {
        if (Chosen(map) is { Count: > 0 } chosen && work.Game is { } game) Clips.Put(EventClip.Copy(game, map, chosen));
    }

    private void CutEvents(Map map)
    {
        if (Locked) return;
        CopyEvents(map);
        DeleteEvents(map, Chosen(map));
    }

    private void PasteEvents(Map map, (int X, int Y)? at)
    {
        if (Locked || work.Game is not { } game || CopiedEvents is not { } clip) return;
        var copied = clip.Events;
        var (x, y) = PasteAt(map, at, copied.Max(e => e.X) - copied.Min(e => e.X) + 1, copied.Max(e => e.Y) - copied.Min(e => e.Y) + 1);
        var (lost, lacks) = (new List<string>(), new List<string>());
        if (clip.For(game, lost, lacks) is not { } events)
        {
            work.LogUnpasted("events");
            return;
        }
        var changes = MapEdits.Paste(map, events, x, y, work.Settings.NamesFollowNumbers);
        if (changes.Count == 0)
        {
            work.Log.LogWarning(events.Length == 1 ? "Can't paste there: the square already has an event."
                : "Can't paste there: some of the squares already have events or are off the map.");
            return;
        }
        Record($"pasting {Words.Counted(changes.Count, "event")} on map {map.Id:0000}", changes);
        EventsChanged(map);
        Select(changes[0].Id);
        foreach (var change in changes) _chosen.Add(change.Id);
        work.LogPasted(events.Length == 1 ? "event" : "events", lost, lacks);
    }

    private void DeleteEvents(Map map, IReadOnlyList<MapEvent> events)
    {
        if (Locked || events.Count == 0) return;
        Record($"deleting {Named(events)} on map {map.Id:0000}", MapEdits.Delete(map, events));
        EventsChanged(map);
    }
}
