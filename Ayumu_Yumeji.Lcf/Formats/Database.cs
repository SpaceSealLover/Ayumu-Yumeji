using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed record ItemInfo(int Id, string Name, string Description, int Type, int Price);

public sealed record ActorInfo(int Id, string Name, string Title, string CharSet, int CharIndex, string Face, int FaceIndex,
                               int InitialLevel, short[] Equipment);

public sealed class CommonEvent
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public int Trigger { get; init; }
    public bool UsesSwitch { get; init; }
    public int SwitchId { get; init; }
    public EventCommand[] Commands { get; init; } = [];
}

public sealed class Chipset
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string File { get; init; } = "";
    public short[] Terrain { get; init; } = [];
    public byte[] PassLower { get; init; } = [];
    public byte[] PassUpper { get; init; } = [];
    public int AnimationType { get; init; }
    public int AnimationSpeed { get; init; }
}

public sealed record DbSection(string Key, string Label, int Chunk, string Struct, bool IsTable, bool Only2003 = false);

public static class DbSections
{
    public static readonly DbSection Actors = new("actors", "Actors", 0x0B, "Actor", true),
        Skills = new("skills", "Skills", 0x0C, "Skill", true), Items = new("items", "Items", 0x0D, "Item", true),
        Enemies = new("enemies", "Enemies", 0x0E, "Enemy", true), Troops = new("troops", "Troops", 0x0F, "Troop", true),
        Elements = new("elements", "Elements", 0x11, "Attribute", true), States = new("states", "States", 0x12, "State", true),
        Animations = new("animations", "Animations", 0x13, "Animation", true), Terrain = new("terrain", "Terrain", 0x10, "Terrain", true),
        Tilesets = new("tilesets", "Tilesets", 0x14, "Chipset", true), Terms = new("terms", "Terms", 0x15, "Terms", false),
        System = new("system", "System", 0x16, "System", false),
        CommonEvents = new("common", "Common Events", 0x19, "CommonEvent", true),
        Switches = new("switches", "Switches", 0x17, "Switch", true), Variables = new("variables", "Variables", 0x18, "Variable", true),
        StringVariables = new("strings", "String Variables", 0x21, "StringVariable", true),
        Classes = new("classes", "Classes", 0x1E, "Class", true, true), Battle = new("battle", "Battle", 0x1D, "BattleCommands", false, true),
        BattlerAnimations = new("battlers", "Battler Animations", 0x20, "BattlerAnimation", true, true);

    public static IReadOnlyList<DbSection> All { get; } =
        [Actors, Skills, Items, Enemies, Troops, Elements, States, Animations, Terrain, Tilesets, Terms, System, CommonEvents, Switches,
         Variables, StringVariables, Classes, Battle, BattlerAnimations];

    public static DbSection? Of(string structName)
    {
        foreach (var section in All)
            if (section.IsTable && section.Struct == structName) return section;
        return null;
    }

    public static bool Grows(DbSection section) => section == Switches || section == Variables || section == StringVariables;

    public static int Most(DbSection section) =>
        section == Actors || section == Items || section == Skills || section == Terrain ? PlayerLimits.MostShort : FileLimits.Names;
}

public sealed class Database
{
    private LcfFile _file = null!;
    private Encoding _encoding = Encoding.UTF8;
    public string Path { get; private set; } = "";
    public FileStamp Stamp { get; private set; } = FileStamp.None;
    internal string? Under { get; private set; }
    internal string ReadPath => Under == null || File.Exists(Path) ? Path : Under;

    internal void SaveTo(string path, string under) => (Path, Under, Stamp) = (path, under, FileStamp.Of(path));
    public bool ReadOnly { get; internal set; }
    public ChunkList Raw => _file.Top;
    public Encoding Encoding => _encoding;

    public string[] SwitchNames { get; private set; } = [""];
    public string[] VariableNames { get; private set; } = [""];
    public SortedDictionary<int, ItemInfo> Items { get; private set; } = [];
    public SortedDictionary<int, ActorInfo> Actors { get; private set; } = [];
    public SortedDictionary<int, string> Skills { get; private set; } = [];
    public SortedDictionary<int, CommonEvent> CommonEvents { get; private set; } = [];
    public SortedDictionary<int, Chipset> Chipsets { get; private set; } = [];
    public string[] BattleCommandNames { get; private set; } = [""];
    public bool Is2003 { get; private set; }
    public IPageState NewGame { get; private set; } = null!;

    public static int[] InitialParty(ReadOnlyMemory<byte>? field) => field is { } party ? [.. LcfIO.Numbers<short>(party).Select(id => (int)id)] : [1];

    public int SwitchCount => SwitchNames.Length - 1;
    public int VariableCount => VariableNames.Length - 1;

    public string SwitchName(int id) => id > 0 && id < SwitchNames.Length ? SwitchNames[id] : "";
    public string VariableName(int id) => id > 0 && id < VariableNames.Length ? VariableNames[id] : "";
    public string ItemName(int id) => Items.TryGetValue(id, out var item) ? item.Name : "";
    public string ActorName(int id) => Actors.TryGetValue(id, out var actor) ? actor.Name : "";
    public string SkillName(int id) => Skills.GetValueOrDefault(id, "");
    public string CommonEventName(int id) => CommonEvents.TryGetValue(id, out var ce) ? ce.Name : "";
    public int BattleCommandCount => BattleCommandNames.Length - 1;
    public string BattleCommandName(int id) => id > 0 && id < BattleCommandNames.Length ? BattleCommandNames[id] : "";

    public static Database Load(string path, Encoding encoding)
    {
        byte[] data = ProjectFiles.Read(path, LcfPart.Database, encoding, false, out var stamp);
        var db = new Database { Path = path, Stamp = stamp, _encoding = encoding, _file = LcfFile.Read(data, "LcfDataBase", System.IO.Path.GetFileName(path)) };
        db.Read();
        return db;
    }

    // Each list is built in full and then swapped in, so other threads never see one change under them.
    private void Read()
    {
        var enc = _encoding;
        SwitchNames = Names(Raw.Get(0x17), enc);
        VariableNames = Names(Raw.Get(0x18), enc);

        var items = new SortedDictionary<int, ItemInfo>();
        foreach (var (id, c) in LcfIO.ReadItems(Raw.Get(0x0D)))
            items[id] = new ItemInfo(id, c.Str(1, enc), c.Str(2, enc), c.Int(3), c.Int(5));
        Items = items;
        var actors = new SortedDictionary<int, ActorInfo>();
        foreach (var (id, c) in LcfIO.ReadItems(Raw.Get(0x0B)))
            actors[id] = new ActorInfo(id, c.Str(1, enc), c.Str(2, enc), c.Str(3, enc), c.Int(4), c.Str(0x0F, enc),
                                       c.Int(0x10), c.Int(7, 1), LcfIO.Numbers<short>(c.Get(0x33)));
        Actors = actors;
        var skills = new SortedDictionary<int, string>();
        foreach (var (id, c) in LcfIO.ReadItems(Raw.Get(0x0C)))
            skills[id] = c.Str(1, enc);
        Skills = skills;
        var events = new SortedDictionary<int, CommonEvent>();
        foreach (var (id, c) in LcfIO.ReadItems(Raw.Get(0x19)))
            events[id] = new CommonEvent
            {
                Id = id,
                Name = c.Str(1, enc),
                Trigger = c.Int(0x0B, 5),
                UsesSwitch = c.Flag(0x0C),
                SwitchId = c.Int(0x0D, 1),
                Commands = EventCommand.ReadList(c.Get(0x16)),
            };
        CommonEvents = events;
        var chipsets = new SortedDictionary<int, Chipset>();
        foreach (var (id, c) in LcfIO.ReadItems(Raw.Get(0x14)))
            chipsets[id] = new Chipset
            {
                Id = id,
                Name = c.Str(1, enc),
                File = c.Str(2, enc),
                Terrain = Padded(LcfIO.Numbers<short>(c.Get(3)), 162, (short)1),
                PassLower = Padded(c.Get(4)?.ToArray() ?? [], 162, (byte)0x0F),
                PassUpper = UpperPass(c.Get(5)),
                AnimationType = c.Int(0x0B),
                AnimationSpeed = c.Int(0x0C),
            };
        Chipsets = chipsets;

        var system = LcfIO.ReadStruct(Raw.Get(0x16));
        Is2003 = system.Int(0x0A) == 2003;
        NewGame = PageRules.NewGame(InitialParty(system.Get(0x16)), actors, items);
        BattleCommandNames = Names(LcfIO.ReadStruct(Raw.Get(DbSections.Battle.Chunk)).Get(0x0A), enc);
    }

    private static byte[] UpperPass(ReadOnlyMemory<byte>? data)
    {
        if (data is { } bytes) return Padded(bytes.ToArray(), 144, (byte)0x0F);
        var pass = new byte[144];
        Array.Fill(pass, (byte)0x0F);
        pass[0] = 0x1F;
        return pass;
    }

    private static T[] Padded<T>(T[] values, int length, T fill)
    {
        if (values.Length >= length) return values;
        var padded = new T[length];
        Array.Fill(padded, fill);
        values.CopyTo(padded, 0);
        return padded;
    }

    private static string[] Names(ReadOnlyMemory<byte>? data, Encoding enc)
    {
        var items = LcfIO.ReadArray(data);
        int most = 0;
        foreach (int id in items.Keys)
            if (id <= FileLimits.Names) most = Math.Max(most, id);
        var names = new string[most + 1];
        Array.Fill(names, "");
        foreach (var (id, c) in items)
            if (id >= 0 && id <= most) names[id] = c.Str(1, enc);
        return names;
    }

    private readonly Dictionary<int, SortedDictionary<int, ChunkList>> _tables = [];
    private readonly Dictionary<int, ChunkList> _singles = [];
    private readonly HashSet<int> _changed = [];
    private bool _stale;
    private sealed class FilePart(DbSection section, ReadOnlyMemory<byte>? bytes)
    {
        public readonly DbSection Section = section;
        public readonly ReadOnlyMemory<byte>? Bytes = bytes;
        private SortedDictionary<int, ChunkList>? _records;
        private ChunkList? _single;

        public SortedDictionary<int, ChunkList> Records => _records ??= LcfIO.ReadArray(Bytes);
        public ChunkList Single => _single ??= LcfIO.ReadStruct(Bytes);
    }

    private readonly Dictionary<int, FilePart> _fromFile = [];
    private readonly Dictionary<int, (DbSection Section, ReadOnlyMemory<byte>? Bytes)> _before = [];
    private bool _recording;
    private bool _dirty;
    private int _dirtyAt;

    public bool Dirty
    {
        get
        {
            if (_dirtyAt == Version) return _dirty;
            Commit();
            foreach (var (chunk, part) in _fromFile.ToList())
                if (part.Bytes is { } was && Raw.Get(chunk) is { } now && now.Span.SequenceEqual(was.Span)) _fromFile.Remove(chunk);
            (_dirtyAt, _dirty) = (Version, _fromFile.Count > 0);
            return _dirty;
        }
    }

    public int Version { get; private set; }

    public void SetRecording(bool on)
    {
        if (on && !_recording) Commit();
        _recording = on;
    }

    public bool Recorded => _before.Count > 0;

    public List<RecordEdit> TakeEdits()
    {
        Commit();
        List<RecordEdit> edits = [.. _before.Values.Select(was => RecordEdit.Between(was.Section, was.Bytes, Raw.Get(was.Section.Chunk))).OfType<RecordEdit>()];
        _before.Clear();
        return edits;
    }

    public SortedDictionary<int, ChunkList> Table(DbSection section)
    {
        if (!_tables.TryGetValue(section.Chunk, out var table)) _tables[section.Chunk] = table = LcfIO.ReadArray(Raw.Get(section.Chunk));
        return table;
    }

    public ChunkList Single(DbSection section)
    {
        if (!_singles.TryGetValue(section.Chunk, out var single)) _singles[section.Chunk] = single = LcfIO.ReadStruct(Raw.Get(section.Chunk));
        return single;
    }

    public void Touch(DbSection section)
    {
        if (_recording) _before.TryAdd(section.Chunk, (section, Raw.Get(section.Chunk)));
        _changed.Add(section.Chunk);
        if (!_fromFile.ContainsKey(section.Chunk)) _fromFile[section.Chunk] = new FilePart(section, Raw.Get(section.Chunk));
        _stale = true;
        Version++;
    }

    public string Name(DbSection section, int id) => Table(section).TryGetValue(id, out var record) ? record.Str(1, _encoding) : "";

    public int Count(DbSection section)
    {
        if (_counts.TryGetValue(section.Chunk, out var kept) && kept.Version == Version) return kept.Count;
        var table = Table(section);
        int count = table.Count == 0 ? 0 : table.Keys.Max();
        _counts[section.Chunk] = (Version, count);
        return count;
    }

    private readonly Dictionary<int, (int Version, int Count)> _counts = [];

    public void Resize(DbSection section, int count)
    {
        var table = Table(section);
        count = Math.Clamp(count, 1, Math.Max(Count(section), DbSections.Most(section)));
        foreach (int id in table.Keys.Where(id => id > count).ToList()) table.Remove(id);
        for (int id = 1; id <= count; id++) table.TryAdd(id, NewRecord(section));
        Touch(section);
    }

    private ChunkList NewRecord(DbSection section)
    {
        var record = new ChunkList();
        if (section != DbSections.Actors || !Is2003) return record;
        var actor = LcfSchema.Struct("Actor");
        record.Set(actor.Field("parameters")!.Id, LcfIO.NumberBytes<short>(new short[Experience.Levels(true) * 6]));
        record.Set(actor.Field("initial_equipment")!.Id, LcfIO.NumberBytes<short>(new short[5]));
        record.Set(actor.Field("skills")!.Id, LcfIO.ArrayBytes(new SortedDictionary<int, ChunkList>()));
        record.Set(actor.Field("state_ranks")!.Id, []);
        record.Set(actor.Field("attribute_ranks")!.Id, []);
        record.Set(actor.Field("battle_commands")!.Id, LcfIO.NumberBytes<int>(Enumerable.Repeat(-1, Game.BattleCommandSlots + 1).ToArray()));
        return record;
    }

    public ChunkList? Record(DbSection section, int id) => Table(section).TryGetValue(id, out var record) ? new ChunkList(record) : null;

    public List<int> SetName(DbSection section, int id, string name)
    {
        var table = Table(section);
        var changed = new List<int>();
        for (int add = Count(section) + 1; add < id; add++)
        {
            table[add] = [];
            changed.Add(add);
        }
        if (!table.TryGetValue(id, out var record)) table[id] = record = [];
        record.Set(1, _encoding.GetBytes(name));
        changed.Add(id);
        Touch(section);
        return changed;
    }

    public void Restore(DbSection section, IEnumerable<(int Id, ChunkList? State)> records)
    {
        if (section.IsTable)
        {
            var table = Table(section);
            foreach (var (id, state) in records)
            {
                if (state == null) table.Remove(id);
                else table[id] = new ChunkList(state);
            }
        }
        else
        {
            var single = Single(section);
            foreach (var (_, state) in records)
            {
                single.Clear();
                single.AddRange(state ?? []);
            }
        }
        Touch(section);
    }

    private void Commit()
    {
        foreach (int chunk in _changed)
        {
            LeaveOut(chunk);
            if (_tables.TryGetValue(chunk, out var table)) Raw.Set(chunk, LcfIO.ArrayBytes(table));
            else if (_singles.TryGetValue(chunk, out var single)) Raw.Set(chunk, LcfIO.StructBytes(single));
        }
        _changed.Clear();
    }

    private void LeaveOut(int chunk)
    {
        if (!_fromFile.TryGetValue(chunk, out var part) || part.Bytes == null) return;
        var fields = LcfSchema.Struct(part.Section.Struct);
        if (_tables.TryGetValue(chunk, out var table))
        {
            foreach (var (id, record) in table)
                if (part.Records.TryGetValue(id, out var was)) LeaveOut(record, was, fields);
        }
        else if (_singles.TryGetValue(chunk, out var single)) LeaveOut(single, part.Single, fields);
    }

    private void LeaveOut(ChunkList record, ChunkList was, StructDef fields)
    {
        for (int i = record.Count - 1; i >= 0; i--)
        {
            var (id, data) = record[i];
            if (was.Has(id) || fields.Field(id) is not { } field) continue;
            bool missing = field.Kind switch
            {
                FieldKind.Number or FieldKind.Flag or FieldKind.Choice or FieldKind.Reference =>
                    data.Length > 0 && Ber.ReadInt(data.Span) == field.DefaultFor(Is2003),
                FieldKind.Text => _encoding.GetString(data.Span) == field.DefaultText,
                _ => false,
            };
            if (missing) record.RemoveAt(i);
        }
    }

    public bool Refresh()
    {
        if (!_stale) return false;
        _stale = false;
        Commit();
        Read();
        return true;
    }

    public byte[] ToBytes()
    {
        Commit();
        return _file.ToBytes();
    }

    public string? Save(int keep, bool force = false)
    {
        if (ReadOnly) throw new ReadOnlyGameException();
        Refresh();
        var written = SafeWrite.Over(Path, Under, ProjectFiles.ForFile(Path, ToBytes(), LcfPart.Database, _encoding, Is2003), keep, force ? null : Stamp);
        Stamp = written.Stamp;
        _fromFile.Clear();
        (_dirtyAt, _dirty) = (Version, false);
        return written.Backup;
    }
}
