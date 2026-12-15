using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed class SaveActor
{
    public string? Name { get; set; }
    public string? Title { get; set; }
    public int Level { get; set; } = 1;
    public int Exp { get; set; }
    public int HpBonus { get; set; }
    public int Hp { get; set; }
    public List<short> Skills { get; set; } = [];
    public short[] Equipment { get; init; } = [];
    public ChunkList Raw { get; init; } = [];
}

public sealed class SaveFile : IPageState
{
    private const int TitleChunk = 0x64, SystemChunk = 0x65, LocationChunk = 0x68, ActorsChunk = 0x6C,
                      InventoryChunk = 0x6D, MapInfoChunk = 0x6F, EventStateChunk = 0x71;

    private LcfFile _file = null!;
    private ChunkList _system = [], _inventory = [], _location = [], _title = [];
    private Encoding _gameEncoding = Encoding.UTF8;
    private bool _utf8Names = true;
    private bool _systemDirty, _inventoryDirty, _locationDirty, _actorsDirty, _mapStateDropped;

    public string Path { get; private set; } = "";
    public FileStamp Stamp { get; private set; } = FileStamp.None;
    public bool[] Switches { get; private set; } = [false];
    public int[] Variables { get; private set; } = [0];
    public SortedDictionary<int, int> Items { get; } = [];
    private readonly Dictionary<int, byte> _itemUses = [];
    public List<int> Party { get; private set; } = [];
    public SortedDictionary<int, SaveActor> Actors { get; } = [];
    public int Gold { get; private set; }
    public int Steps { get; private set; }
    public int MapId { get; private set; }
    public int X { get; private set; }
    public int Y { get; private set; }
    public int SaveCount { get; private set; }
    public string HeroName { get; private set; } = "";
    public int HeroLevel { get; private set; }
    public DateTime? Written { get; private set; }

    public bool Dirty => _systemDirty || _inventoryDirty || _locationDirty || _actorsDirty || _mapStateDropped;

    private bool[] _fileSwitches = [false];
    private int[] _fileVariables = [0];
    private SortedDictionary<int, int> _fileItems = [];
    private Dictionary<int, byte> _fileUses = [];
    private int _fileGold;
    private int[] _fileParty = [];
    private (int Map, int X, int Y) _filePlace;
    private readonly Dictionary<int, (string? Name, int Level, int HpBonus, int Hp, short[] Skills)> _fileActors = [];

    private void Keep()
    {
        (_fileSwitches, _fileVariables) = ([.. Switches], [.. Variables]);
        (_fileItems, _fileUses, _fileGold, _fileParty) = (new(Items), new(_itemUses), Gold, [.. Party]);
        _filePlace = (MapId, X, Y);
        _fileActors.Clear();
        foreach (var (id, actor) in Actors) _fileActors[id] = (actor.Name, actor.Level, actor.HpBonus, actor.Hp, [.. actor.Skills]);
    }

    private static bool Same<T>(T[] now, T[] file) where T : struct, IEquatable<T>
    {
        int shared = Math.Min(now.Length, file.Length);
        if (!now.AsSpan(0, shared).SequenceEqual(file.AsSpan(0, shared))) return false;
        foreach (var past in now.AsSpan(shared))
            if (!past.Equals(default)) return false;
        foreach (var past in file.AsSpan(shared))
            if (!past.Equals(default)) return false;
        return true;
    }

    private void SystemChanged()
    {
        _systemDirty = !Same(Switches, _fileSwitches) || !Same(Variables, _fileVariables);
        if (_systemDirty) return;
        if (Switches.Length != _fileSwitches.Length) Switches = [.. _fileSwitches];
        if (Variables.Length != _fileVariables.Length) Variables = [.. _fileVariables];
    }

    private void InventoryChanged() =>
        _inventoryDirty = Gold != _fileGold || !Items.SequenceEqual(_fileItems) || !Party.SequenceEqual(_fileParty) ||
                          Items.Keys.Any(id => _itemUses.GetValueOrDefault(id) != _fileUses.GetValueOrDefault(id));

    private void ActorsChanged() =>
        _actorsDirty = Actors.Any(a => !_fileActors.TryGetValue(a.Key, out var file) || a.Value.Name != file.Name ||
                                       a.Value.Level != file.Level || a.Value.HpBonus != file.HpBonus || a.Value.Hp != file.Hp ||
                                       !a.Value.Skills.SequenceEqual(file.Skills));

    public int SwitchCount => Switches.Length - 1;
    public int VariableCount => Variables.Length - 1;

    public static SaveFile Load(string path, Encoding gameEncoding)
    {
        byte[] data = FileStamp.Read(path, out var stamp);
        var save = new SaveFile
        {
            Path = path,
            Stamp = stamp,
            _gameEncoding = gameEncoding,
            _file = LcfFile.Read(data, "LcfSaveData", System.IO.Path.GetFileName(path)),
        };
        save.Read();
        return save;
    }

    private ChunkList Top => _file.Top;

    private void Read()
    {
        _title = LcfIO.ReadStruct(Top.Get(TitleChunk));
        _system = LcfIO.ReadStruct(Top.Get(SystemChunk));
        _inventory = LcfIO.ReadStruct(Top.Get(InventoryChunk));
        _location = LcfIO.ReadStruct(Top.Get(LocationChunk));

        var switches = _system.Get(0x20) is { } on ? on.Span : [];
        Switches = new bool[switches.Length + 1];
        for (int i = 0; i < switches.Length; i++) Switches[i + 1] = switches[i] != 0;
        int[] variables = LcfIO.Numbers<int>(_system.Get(0x22));
        Variables = new int[variables.Length + 1];
        variables.CopyTo(Variables, 1);
        SaveCount = _system.Int(0x83);

        short[] ids = LcfIO.Numbers<short>(_inventory.Get(0x0C));
        var counts = _inventory.Get(0x0D) is { } held ? held.Span : [];
        var uses = _inventory.Get(0x0E) is { } used ? used.Span : [];
        for (int i = 0; i < ids.Length; i++)
        {
            Items[ids[i]] = i < counts.Length ? counts[i] : 0;
            _itemUses[ids[i]] = i < uses.Length ? uses[i] : (byte)0;
        }
        Party = [.. LcfIO.Numbers<short>(_inventory.Get(0x02)).Select(id => (int)id)];
        Gold = _inventory.Int(0x15);
        Steps = _inventory.Int(0x2A);

        MapId = _location.Int(0x0B);
        X = _location.Int(0x0C);
        Y = _location.Int(0x0D);

        _utf8Names = true;
        var actors = LcfIO.ReadArray(Top.Get(ActorsChunk));
        foreach (var c in actors.Values)
            foreach (int field in (ReadOnlySpan<int>)[1, 2])
                if (c.Get(field) is { Length: > 0 } raw && !IsDefaultMark(raw.Span) && !ValidUtf8(raw.Span)) _utf8Names = false;
        foreach (var (id, c) in actors)
            Actors[id] = new SaveActor
            {
                Name = Name(c.Get(1)),
                Title = Name(c.Get(2)),
                Level = c.Int(0x1F, 1),
                Exp = c.Int(0x20),
                HpBonus = c.Int(0x21),
                Hp = c.Int(0x47),
                Skills = [.. LcfIO.Numbers<short>(c.Get(0x34))],
                Equipment = LcfIO.Numbers<short>(c.Get(0x3D)),
                Raw = c,
            };

        HeroName = _title.Get(0x0B) is { } hero ? Decode(hero.Span) : "";
        HeroLevel = _title.Int(0x0C);
        if (_title.Get(1) is { Length: 8 } stamp)
        {
            double days = BitConverter.ToDouble(stamp.Span);
            if (double.IsFinite(days) && days is > 1 and < 2958465) Written = DateTime.FromOADate(days);
        }
        Keep();
    }

    private static readonly byte[] DefaultMark = [1];

    private static bool IsDefaultMark(ReadOnlySpan<byte> raw) => raw.Length == 1 && raw[0] == 1;

    private string? Name(ReadOnlyMemory<byte>? raw) => raw is not { } bytes || IsDefaultMark(bytes.Span) ? null : Decode(bytes.Span);

    private string Decode(ReadOnlySpan<byte> raw) => (_utf8Names && ValidUtf8(raw) ? Encoding.UTF8 : _gameEncoding).GetString(raw);

    private byte[] Encode(string text) => (_utf8Names ? Encoding.UTF8 : _gameEncoding).GetBytes(text);

    private static bool ValidUtf8(ReadOnlySpan<byte> raw)
    {
        try
        {
            new UTF8Encoding(false, throwOnInvalidBytes: true).GetCharCount(raw);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    public bool Switch(int id) => id > 0 && id < Switches.Length && Switches[id];

    public int Variable(int id) => id > 0 && id < Variables.Length ? Variables[id] : 0;

    public int ItemCount(int id) => Items.GetValueOrDefault(id);

    public bool Held(int item) =>
        ItemCount(item) > 0 || (item > 0 && Party.Exists(id => Actors.TryGetValue(id, out var actor) && Array.Exists(actor.Equipment, worn => worn == item)));

    public bool InParty(int actor) => Party.Contains(actor);

    public const int MostParty = 4;

    public bool SetInParty(int actor, bool on)
    {
        if (actor <= 0 || InParty(actor) == on) return true;
        if (on && Party.Count >= MostParty) return false;
        if (on) Party.Add(actor);
        else Party.Remove(actor);
        InventoryChanged();
        return true;
    }

    public int TimerSeconds(int timer) => _inventory.Int(timer == 2 ? 0x1B : 0x17) / 60;

    public void SetSwitch(int id, bool on)
    {
        if (id <= 0 || Switch(id) == on) return;
        if (id >= Switches.Length)
        {
            var grown = new bool[id + 1];
            Switches.CopyTo(grown, 0);
            Switches = grown;
        }
        Switches[id] = on;
        SystemChanged();
    }

    public void SetVariable(int id, int value)
    {
        if (id <= 0 || Variable(id) == value) return;
        if (id >= Variables.Length)
        {
            var grown = new int[id + 1];
            Variables.CopyTo(grown, 0);
            Variables = grown;
        }
        Variables[id] = value;
        SystemChanged();
    }

    public void SetItem(int id, int count)
    {
        count = Math.Clamp(count, 0, PlayerLimits.MostByte);
        if (id <= 0 || ItemCount(id) == count) return;
        if (count == 0)
        {
            Items.Remove(id);
            _itemUses.Remove(id);
        }
        else
        {
            if (!Items.ContainsKey(id) && _fileUses.TryGetValue(id, out byte uses)) _itemUses[id] = uses;
            Items[id] = count;
        }
        InventoryChanged();
    }

    public void SetGold(int gold)
    {
        gold = Math.Max(0, gold);
        if (gold == Gold) return;
        Gold = gold;
        InventoryChanged();
    }

    public void SetActorLevel(int id, int level)
    {
        if (!Actors.TryGetValue(id, out var actor) || actor.Level == level) return;
        actor.Level = level;
        ActorsChanged();
    }

    public void SetActorName(int id, string? name)
    {
        if (!Actors.TryGetValue(id, out var actor) || actor.Name == name) return;
        actor.Name = name;
        ActorsChanged();
    }

    public void SetActorHp(int id, int bonus, int hp)
    {
        if (!Actors.TryGetValue(id, out var actor) || (actor.HpBonus, actor.Hp) == (bonus, hp)) return;
        (actor.HpBonus, actor.Hp) = (bonus, hp);
        ActorsChanged();
    }

    public void SetSkill(int actorId, int skill, bool learned)
    {
        if (!Actors.TryGetValue(actorId, out var actor) || actor.Skills.Contains((short)skill) == learned) return;
        if (learned)
        {
            actor.Skills.Add((short)skill);
            actor.Skills.Sort();
        }
        else actor.Skills.Remove((short)skill);
        ActorsChanged();
    }

    public void MoveParty(int mapId, int x, int y, int mapWidth, int mapHeight)
    {
        (MapId, X, Y) = (mapId, x, y);
        _locationDirty = _mapStateDropped = (MapId, X, Y) != _filePlace;
        _panX = Math.Clamp(x - 9, 0, Math.Max(0, mapWidth - 20)) * 256;
        _panY = Math.Clamp(y - 7, 0, Math.Max(0, mapHeight - 15)) * 256;
    }

    private int _panX, _panY;

    public byte[] ToBytes()
    {
        if (_systemDirty)
        {
            var switches = new byte[SwitchCount];
            for (int i = 0; i < switches.Length; i++) switches[i] = Switches[i + 1] ? (byte)1 : (byte)0;
            _system.SetInt(0x1F, switches.Length);
            _system.Set(0x20, switches);
            _system.SetInt(0x21, VariableCount);
            _system.Set(0x22, LcfIO.NumberBytes<int>(Variables.AsSpan(1)));
            Top.Set(SystemChunk, LcfIO.StructBytes(_system));
        }
        if (_inventoryDirty)
        {
            var ids = new short[Items.Count];
            var counts = new byte[Items.Count];
            var uses = new byte[Items.Count];
            int i = 0;
            foreach (var (id, count) in Items)
            {
                ids[i] = (short)id;
                counts[i] = (byte)count;
                uses[i] = _itemUses.GetValueOrDefault(id);
                i++;
            }
            _inventory.SetInt(0x01, Party.Count);
            _inventory.Set(0x02, LcfIO.NumberBytes<short>(Party.Select(id => (short)id).ToArray()));
            _inventory.SetInt(0x0B, ids.Length);
            _inventory.Set(0x0C, LcfIO.NumberBytes<short>(ids));
            _inventory.Set(0x0D, counts);
            _inventory.Set(0x0E, uses);
            _inventory.SetInt(0x15, Gold);
            Top.Set(InventoryChunk, LcfIO.StructBytes(_inventory));
        }
        if (_locationDirty)
        {
            _location.SetInt(0x0B, MapId);
            _location.SetInt(0x0C, X);
            _location.SetInt(0x0D, Y);
            _location.SetInt(0x83, -1);
            foreach (int pan in (ReadOnlySpan<int>)[0x6F, 0x70, 0x71, 0x72, 0x73]) _location.Drop(pan);
            Top.Set(LocationChunk, LcfIO.StructBytes(_location));
        }
        if (_mapStateDropped)
        {
            var info = LcfIO.ReadStruct(Top.Get(MapInfoChunk));
            info.SetInt(0x01, _panX);
            info.SetInt(0x02, _panY);
            foreach (int field in (ReadOnlySpan<int>)[0x05, 0x0B, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26]) info.Drop(field);
            Top.Set(MapInfoChunk, LcfIO.StructBytes(info));
            Top.Drop(EventStateChunk);
        }
        if (_actorsDirty)
        {
            var actors = new SortedDictionary<int, ChunkList>();
            foreach (var (id, actor) in Actors)
            {
                var c = actor.Raw;
                if (actor.Name != null) c.Set(1, Encode(actor.Name));
                else if (c.Get(1) is { } named && !IsDefaultMark(named.Span)) c.Set(1, DefaultMark);
                if (actor.Title != null) c.Set(2, Encode(actor.Title));
                c.SetInt(0x1F, actor.Level);
                c.SetInt(0x20, actor.Exp);
                if (_fileActors.TryGetValue(id, out var file))
                {
                    if (actor.HpBonus != file.HpBonus) c.SetInt(0x21, actor.HpBonus);
                    if (actor.Hp != file.Hp) c.SetInt(0x47, actor.Hp);
                }
                c.SetInt(0x33, actor.Skills.Count);
                c.Set(0x34, LcfIO.NumberBytes<short>(actor.Skills.ToArray()));
                actors[id] = c;
            }
            Top.Set(ActorsChunk, LcfIO.ArrayBytes(actors));
        }
        return _file.ToBytes();
    }

    public string? Write(string path, int keep, bool force = false)
    {
        bool own = string.Equals(System.IO.Path.GetFullPath(path), System.IO.Path.GetFullPath(Path), StringComparison.OrdinalIgnoreCase);
        var written = SafeWrite.Write(path, ToBytes(), keep, own && !force ? Stamp : null);
        (Path, Stamp) = (path, written.Stamp);
        _systemDirty = _inventoryDirty = _locationDirty = _actorsDirty = _mapStateDropped = false;
        Keep();
        return written.Backup;
    }
}
