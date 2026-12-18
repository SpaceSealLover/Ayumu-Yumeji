using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private enum EditLayer { Lower, Upper, Events }
    private enum Tool { Select, Pencil, Rectangle, Oval, Fill }

    private bool Locked => work.ReadOnly;

    private EditLayer _layer = EditLayer.Events;
    private Tool _tool = Tool.Pencil;
    private bool _paletteUpper, _selectsEvents;

    private void SetLayer(EditLayer layer)
    {
        if (_layer == layer) return;
        if (_layer == EditLayer.Events) (_selecting, _dragEvent, _collapse) = (false, 0, 0);
        _layer = layer;
        if (layer == EditLayer.Events)
        {
            Deselect();
            if (_tabShown == TilesTab) _tabAsked = EventTab;
        }
        else
        {
            _paletteUpper = layer == EditLayer.Upper;
            _tabAsked = TilesTab;
        }
    }

    private void SetTool(Tool tool)
    {
        if (_tool == tool) return;
        if (_stroking && Map is { } map) EndStroke(map);
        Deselect();
        _tool = tool;
    }

    private sealed record Brush(int Width, int Height, ushort[] Tiles, int Column, int Row, (int X, int Y)[]? Cells = null);

    private Brush _lowerBrush = new(1, 1, [Autotile.Plain(18)], 0, 3), _upperBrush = new(1, 1, [TileId.Upper], 0, 0);
    private Brush Current => _layer == EditLayer.Upper ? _upperBrush : _lowerBrush;

    private interface IEdit
    {
        void Apply(MapsTab tab, Map map, bool again);
    }

    private sealed class TileEdit : IEdit
    {
        public readonly List<(int Index, bool Upper, ushort Old, ushort New)> Cells = [];

        public void Apply(MapsTab tab, Map map, bool again)
        {
            foreach (var (index, upper, old, now) in Cells)
            {
                int x = index % map.Width, y = index / map.Width;
                if (upper) map.SetUpper(x, y, again ? now : old);
                else map.SetLower(x, y, again ? now : old);
                tab._rebake.Add((x / MapScene.ChunkTiles, y / MapScene.ChunkTiles));
            }
            tab.Rebake();
        }
    }

    private sealed class EventEdit(int id, MapEvent? before, MapEvent? after) : IEdit
    {
        public int Id => id;
        public MapEvent? After = after;
        public long At = Environment.TickCount64;
        public bool Open = true;
        public uint Field;

        public bool Nothing => before != null && After != null && before.Same(After);

        public void Apply(MapsTab tab, Map map, bool again)
        {
            Open = false;
            map.Restore(id, again ? After : before);
            tab.EventsChanged(map);
        }
    }

    private sealed class GroupEdit(List<EventEdit> edits) : IEdit
    {
        public readonly List<EventEdit> Edits = edits;

        public void Apply(MapsTab tab, Map map, bool again)
        {
            if (again)
                foreach (var edit in Edits) edit.Apply(tab, map, again);
            else
                for (int i = Edits.Count - 1; i >= 0; i--) Edits[i].Apply(tab, map, again);
        }
    }

    private sealed class SizeEdit(int width, int height, ushort[] lower, ushort[] upper, int newWidth, int newHeight, ushort[] newLower, ushort[] newUpper) : IEdit
    {
        public void Apply(MapsTab tab, Map map, bool again)
        {
            if (again) map.SetLayers(newWidth, newHeight, newLower, newUpper);
            else map.SetLayers(width, height, lower, upper);
            tab._reshaped = true;
        }
    }

    private sealed class SettingsEdit(MapSettings before, MapSettings after) : IEdit
    {
        public void Apply(MapsTab tab, Map map, bool again)
        {
            map.Set(again ? after : before);
            tab._reshaped = true;
        }
    }

    private sealed class ShiftEdit(int dx, int dy, (int Id, int X, int Y)[] outside) : IEdit
    {
        public void Apply(MapsTab tab, Map map, bool again)
        {
            int x = again ? dx : -dx, y = again ? dy : -dy;
            map.Shift(x, y);
            if (!again)
                foreach (var (id, wasX, wasY) in outside)
                    if (map.Events.TryGetValue(id, out var ev)) map.MoveEvent(ev, wasX, wasY);
            tab.MoveStarts(map, x, y);
            tab.Redraw(map);
        }
    }

    private sealed class DungeonEdit(TileEdit tiles, (int Id, ReadOnlyMemory<byte>? Data)[] before, (int Id, ReadOnlyMemory<byte>? Data)[] after) : IEdit
    {
        public void Apply(MapsTab tab, Map map, bool again)
        {
            tiles.Apply(tab, map, again);
            map.SetDungeonFields(again ? after : before);
        }
    }

    private sealed class Linked(string name)
    {
        public readonly string Name = name;
        public readonly List<(Doc Doc, LinkedEdit Edit)> Maps = [];
        public readonly List<RecordEdit> Records = [];
    }

    private sealed class LinkedEdit(Linked change, IEdit inner) : IEdit
    {
        public readonly Linked Change = change;

        public void Apply(MapsTab tab, Map map, bool again) => inner.Apply(tab, map, again);
    }

    private sealed class Doc(Map map)
    {
        public readonly Map Map = map;
        public readonly List<IEdit> Undo = [], Redo = [];
        public IEdit? SavedAt;
        public bool SavedLost;
        public readonly List<(int X, int Y, int Width, int Height)> StartShifts = [];

        public bool AtSaved => !SavedLost && (Undo.Count == 0 ? SavedAt == null : ReferenceEquals(Undo[^1], SavedAt));

        public void MarkSaved()
        {
            (SavedAt, SavedLost) = (Undo.Count > 0 ? Undo[^1] : null, false);
            if (SavedAt is EventEdit last) last.Open = false;
            StartShifts.Clear();
        }
    }

    private readonly Dictionary<int, Doc> _unsaved = [];
    private readonly Dictionary<int, Doc> _kept = [];
    private Doc? _doc;
    private bool _reshaped;
    private readonly HashSet<(int X, int Y)> _rebake = [];

    public int Unsaved => _unsaved.Count + (_doc is { Map.Dirty: true } doc && !_unsaved.ContainsKey(doc.Map.Id) ? 1 : 0);

    public IEnumerable<string> UnsavedFiles
    {
        get
        {
            var maps = new SortedDictionary<int, string>();
            foreach (var (id, kept) in _unsaved) maps[id] = Path.GetFileName(kept.Map.Path);
            if (_doc is { Map.Dirty: true } doc) maps[doc.Map.Id] = Path.GetFileName(doc.Map.Path);
            return maps.Values;
        }
    }

    private bool Changed(int id) => _unsaved.ContainsKey(id) || (_doc is { Map.Dirty: true } doc && doc.Map.Id == id);

    private Doc? Edited(int id) => _doc is { } open && open.Map.Id == id ? open : _unsaved.GetValueOrDefault(id);

    private void Shelve()
    {
        if (_doc != null) Keep(_doc);
    }

    private void Keep(Doc doc)
    {
        int id = doc.Map.Id;
        _unsaved.Remove(id);
        _kept.Remove(id);
        if (doc.Map.Dirty) _unsaved[id] = doc;
        else if (Keeps(doc)) _kept[id] = doc;
    }

    private bool Keeps(Doc doc) =>
        doc.Undo.Exists(e => e is LinkedEdit) || doc.Redo.Exists(e => e is LinkedEdit) || (_tabs.Holds(doc.Map.Id) && (doc.Undo.Count > 0 || doc.Redo.Count > 0));

    private bool Holds(Doc doc) =>
        ReferenceEquals(doc, _doc) || (_unsaved.TryGetValue(doc.Map.Id, out var unsaved) && ReferenceEquals(unsaved, doc)) ||
        (_kept.TryGetValue(doc.Map.Id, out var kept) && ReferenceEquals(kept, doc));

    private void Record(string name, IReadOnlyList<EventChange> changes, IReadOnlyDictionary<int, Doc>? docs = null,
                        IReadOnlyList<RecordEdit>? records = null, bool merge = false)
    {
        var parts = new List<(Doc Doc, List<EventEdit> Edits)>();
        foreach (var change in changes)
        {
            var doc = _doc is { } open && ReferenceEquals(open.Map, change.Map) ? open : docs?.GetValueOrDefault(change.Map.Id);
            if (doc == null || !ReferenceEquals(doc.Map, change.Map)) continue;
            var edit = new EventEdit(change.Id, change.Before, change.After) { Open = merge };
            if (parts.FindIndex(p => ReferenceEquals(p.Doc, doc)) is >= 0 and int at) parts[at].Edits.Add(edit);
            else parts.Add((doc, [edit]));
        }
        static IEdit One(List<EventEdit> edits) => edits.Count == 1 ? edits[0] : new GroupEdit(edits);
        if (parts.Count == 1 && records is not { Count: > 0 })
        {
            if (!merge || !Fold(parts[0].Doc, parts[0].Edits)) PushTo(parts[0].Doc, One(parts[0].Edits));
            return;
        }
        var linked = new Linked(name);
        linked.Records.AddRange(records ?? []);
        foreach (var (doc, edits) in parts)
        {
            var part = new LinkedEdit(linked, One(edits));
            linked.Maps.Add((doc, part));
            PushTo(doc, part);
        }
    }

    private void Relink(Linked change, bool again)
    {
        string verb = again ? "redo" : "undo";
        foreach (var (doc, part) in change.Maps)
        {
            var from = again ? doc.Redo : doc.Undo;
            if (Holds(doc) && from.Count > 0 && ReferenceEquals(from[^1], part)) continue;
            work.Log.LogWarning($"Can't {verb} {change.Name}: map {doc.Map.Id:0000} has changes made after it. {(again ? "Redo" : "Undo")} those first.");
            return;
        }
        var db = work.Game?.Database;
        if (change.Records.Count > 0 && (db == null || !change.Records.TrueForAll(r => r.Holds(db, after: !again))))
        {
            work.Log.LogWarning($"Can't {verb} {change.Name}: the database was changed after it.");
            return;
        }
        foreach (var (doc, part) in change.Maps)
        {
            var (from, to) = again ? (doc.Redo, doc.Undo) : (doc.Undo, doc.Redo);
            from.RemoveAt(from.Count - 1);
            part.Apply(this, doc.Map, again);
            to.Add(part);
            if (doc.AtSaved) doc.Map.MarkUnchanged();
            if (!ReferenceEquals(doc, _doc)) Keep(doc);
        }
        if (db != null && change.Records.Count > 0)
        {
            foreach (var record in change.Records) record.Apply(db, again);
            db.Refresh();
            work.GameChanged();
        }
        Shelve();
        work.Log.Log($"{(again ? "Redid" : "Undid")} {change.Name}.");
    }

    private void Rebake()
    {
        if (_scene is { } scene)
            foreach (var (cx, cy) in _rebake) scene.InvalidateChunk(cx, cy);
        _rebake.Clear();
    }

    private void Push(IEdit edit)
    {
        if (_doc != null) PushTo(_doc, edit);
    }

    private void PushTo(Doc doc, IEdit edit)
    {
        doc.Undo.Add(edit);
        doc.Redo.Clear();
        if (!ReferenceEquals(doc, _doc) && doc.Map.Dirty) _unsaved[doc.Map.Id] = doc;
        int most = work.Settings.UndoSteps;
        while (most > 0 && doc.Undo.Count > most)
        {
            if (ReferenceEquals(doc.Undo[0], doc.SavedAt)) doc.SavedAt = null;
            else if (doc.SavedAt == null) doc.SavedLost = true;
            doc.Undo.RemoveAt(0);
        }
    }

    private void TakeBack()
    {
        if (Locked || _stroking || _doc is not { } doc) return;
        bool selectedOnly = _selection is { Edit: null };
        Deselect();
        if (selectedOnly || doc.Undo.Count == 0) return;
        var edit = doc.Undo[^1];
        if (edit is LinkedEdit linked)
        {
            Relink(linked.Change, again: false);
            return;
        }
        doc.Undo.RemoveAt(doc.Undo.Count - 1);
        edit.Apply(this, doc.Map, again: false);
        doc.Redo.Add(edit);
        Settle(doc);
    }

    private void MakeAgain()
    {
        if (Locked || _stroking || _doc is not { Redo.Count: > 0 } doc) return;
        Deselect();
        var edit = doc.Redo[^1];
        if (edit is LinkedEdit linked)
        {
            Relink(linked.Change, again: true);
            return;
        }
        doc.Redo.RemoveAt(doc.Redo.Count - 1);
        edit.Apply(this, doc.Map, again: true);
        doc.Undo.Add(edit);
        Settle(doc);
    }

    private void Settle(Doc doc)
    {
        if (doc.AtSaved) doc.Map.MarkUnchanged();
        Shelve();
    }

    private void EventsChanged(Map map)
    {
        if (!ReferenceEquals(map, Map)) return;
        _shownFor = default;
        _eventRows = null;
        _mapConditionsOf = null;
        _headEvent = _pagesOf = null;
        _factsOf = null;
        _facts = Facts(map);
        _chosen.RemoveWhere(id => !map.Events.ContainsKey(id));
        KeepSelected();
    }

    private static string Facts(Map map) => $"{map.Width} x {map.Height}, tileset {map.ChipsetId}, {Words.Counted(map.Events.Count, "event")}";

    private void Commit(Map map, MapEvent ev, MapEvent before, bool merge = true)
    {
        map.Touch(ev);
        var after = ev.Clone();
        var edit = new EventEdit(ev.Id, before, after) { Open = merge, Field = merge ? ImGuiP.GetActiveID() : 0 };
        bool folded = merge && _doc is { } doc && Fold(doc, [edit]);
        if (!folded && !before.Same(after)) Push(edit);
        else if (!folded && _doc is { } same) Settle(same);
        EventsChanged(map);
    }

    private bool Fold(Doc doc, List<EventEdit> edits)
    {
        if (doc.Undo.Count == 0 || ReferenceEquals(doc.Undo[^1], doc.SavedAt)) return false;
        List<EventEdit> last = doc.Undo[^1] switch { EventEdit one => [one], GroupEdit group => group.Edits, _ => [] };
        long now = Environment.TickCount64;
        if (last.Count != edits.Count) return false;
        for (int i = 0; i < edits.Count; i++)
            if (last[i] is not { Open: true } old || old.Id != edits[i].Id ||
                !(now - old.At < 1500 || (old.Field != 0 && (edits[i].Field == old.Field || edits[i].Field == 0)))) return false;
        for (int i = 0; i < edits.Count; i++) (last[i].After, last[i].At, last[i].Field) = (edits[i].After, now, edits[i].Field);
        doc.Redo.Clear();
        if (last.TrueForAll(old => old.Nothing))
        {
            doc.Undo.RemoveAt(doc.Undo.Count - 1);
            Settle(doc);
        }
        return true;
    }

    private void EndTyping()
    {
        if (_doc is { Undo: [.., EventEdit { Field: not 0 } typed] } && typed.Field != ImGuiP.GetActiveID()) typed.Field = 0;
    }

    private void ChangeSettings(Map map, MapSettings to)
    {
        var before = map.Settings;
        if (Locked || to == before) return;
        map.Set(to);
        Push(new SettingsEdit(before, to));
        _reshaped = true;
    }

    private void Resize(Map map, int width, int height)
    {
        width = Math.Clamp(width, 1, FileLimits.MapSide);
        height = Math.Clamp(height, 1, FileLimits.MapSide);
        if (Locked || width == map.Width && height == map.Height) return;
        Deselect();
        var (oldWidth, oldHeight, lower, upper) = (map.Width, map.Height, map.Lower, map.Upper);
        map.Resize(width, height, Autotile.Plain(TileId.LowerKind(_lowerBrush.Tiles[0])));
        Push(new SizeEdit(oldWidth, oldHeight, lower, upper, map.Width, map.Height, map.Lower, map.Upper));
        _reshaped = true;
    }

    private void GenerateDungeon(Map map, DungeonSettings settings)
    {
        if (Locked || _doc is not { } doc || !ReferenceEquals(doc.Map, map)) return;
        Deselect();
        var (lower, upper) = Dungeon.Generate(settings, map.Width, map.Height, new Random());
        var edit = new TileEdit();
        for (int i = 0; i < lower.Length; i++)
        {
            if (map.Lower[i] != lower[i]) edit.Cells.Add((i, false, map.Lower[i], lower[i]));
            if (map.Upper[i] != upper[i]) edit.Cells.Add((i, true, map.Upper[i], upper[i]));
        }
        var before = map.DungeonFields();
        map.SetDungeon(settings);
        edit.Apply(this, map, again: true);
        Push(new DungeonEdit(edit, before, map.DungeonFields()));
    }

    private void ShiftMap(Game game, Map map, int dx, int dy)
    {
        if (Locked || _doc is not { } doc || !ReferenceEquals(doc.Map, map)) return;
        Deselect();
        var outside = map.Events.Values.Where(e => !map.Holds(e.X, e.Y)).Select(e => (e.Id, e.X, e.Y)).ToArray();
        if (map.Shift(dx, dy))
        {
            Push(new ShiftEdit(dx, dy, outside));
            MoveStarts(map, dx, dy);
        }
        else game.Tree.ShiftStarts(map.Id, dx, dy, map.Width, map.Height);
        Redraw(map);
    }

    private void MoveStarts(Map map, int dx, int dy)
    {
        if (Locked || work.Game is not { } game || _doc is not { } doc || !ReferenceEquals(doc.Map, map)) return;
        game.Tree.ShiftStarts(map.Id, dx, dy, map.Width, map.Height);
        doc.StartShifts.Add((dx, dy, map.Width, map.Height));
    }

    private static void TakeBackStarts(Game game, Doc doc)
    {
        for (int i = doc.StartShifts.Count - 1; i >= 0; i--)
        {
            var (x, y, width, height) = doc.StartShifts[i];
            game.Tree.ShiftStarts(doc.Map.Id, -x, -y, width, height);
        }
        doc.StartShifts.Clear();
    }

    private void Redraw(Map map)
    {
        if (_scene is { } scene)
            for (int cy = 0; cy < scene.ChunksY; cy++)
                for (int cx = 0; cx < scene.ChunksX; cx++) scene.InvalidateChunk(cx, cy);
        EventsChanged(map);
    }

    private void Save(Map map)
    {
        if (!map.Dirty) return;
        if (SaveMap(map)) work.Reindex([map.Id]);
    }

    public void SaveAll()
    {
        Shelve();
        Save([.. _unsaved.Values.Select(doc => doc.Map)]);
    }

    private void Save(IReadOnlyList<Map> maps)
    {
        var saved = new List<int>();
        foreach (var map in maps)
            if (SaveMap(map)) saved.Add(map.Id);
        if (saved.Count > 0) work.Reindex(saved);
    }

    public void Discard()
    {
        if (work.Game is { } game)
        {
            foreach (int id in _unsaved.Keys.ToList()) DiscardMap(game, id);
            if (_doc is { Map.Dirty: true }) Revert(game);
            FlushTree(game);
        }
        _unsaved.Clear();
        _kept.Clear();
    }

    private void DiscardMap(Game game, int id)
    {
        if (_doc is { Map.Dirty: true } open && open.Map.Id == id) Revert(game);
        else if (_unsaved.Remove(id, out var doc)) TakeBackStarts(game, doc);
    }

    private void Revert(Game game)
    {
        if (Reread(game) is { } id) work.Log.Log($"Map {id:0000} was reverted to its saved file.");
    }

    private int? Reread(Game game)
    {
        if (_doc is not { } doc) return null;
        int id = doc.Map.Id;
        Map map;
        try { map = game.LoadMap(id); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException)
        {
            work.Log.LogError($"Could not read map {id:0000} again: {ex.Message}");
            return null;
        }
        _unsaved.Remove(id);
        _kept.Remove(id);
        TakeBackStarts(game, doc);
        Deselect();
        _doc = new Doc(map);
        _stroking = false;
        _strokeOld.Clear();
        Rebuild(game, map);
        return id;
    }

    public void Frame()
    {
        ApplyLeftHead();
        if (!work.Looking || work.Game is not { } game || !ReferenceEquals(_sceneGame, game)) return;
        foreach (var doc in _unsaved.Values)
            if (!ReferenceEquals(doc, _doc)) work.ChangedOutside(doc.Map.Path, doc.Map.Stamp, FileStamp.Of(doc.Map.Path, doc.Map.Under), dirty: true);
        if (_doc is not { } open || !work.ChangedOutside(open.Map.Path, open.Map.Stamp, FileStamp.Of(open.Map.Path, open.Map.Under), open.Map.Dirty)) return;
        string path = open.Map.Path;
        if (Reread(game) is not { } id) return;
        work.LogReloaded(path);
        work.Reindex([id]);
    }

    private static bool UpToDate(Doc doc) => FileStamp.Of(doc.Map.Path, doc.Map.Under) == doc.Map.Stamp;

    private void Rebuild(Game game, Map map)
    {
        _scene?.Dispose();
        _scene = new MapScene(game, map);
        _mapFactsOf = null;
        _settingsOf = null;
        _linksMap = -1;
        EventsChanged(map);
    }
}
