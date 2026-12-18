using System.Globalization;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed record Clip(string Kind, IReadOnlyList<string> Fields, int CodePage, bool Is2003, IReadOnlyList<byte[]> Items)
{
    private const string Head = "Ayumu Yumeji ";

    public static Clip From(Game game, string kind, IReadOnlyList<byte[]> items, params string[] fields) =>
        new(kind, fields, game.Encoding.CodePage, game.Database.Is2003, items);

    public string Text()
    {
        var text = new StringBuilder(Head).Append(Kind).Append('\n');
        foreach (string field in Fields) text.Append(field).Append('\n');
        text.Append("code page: ").Append(CodePage.ToString(CultureInfo.InvariantCulture)).Append('\n');
        text.Append("engine: ").Append(Is2003 ? "2003" : "2000").Append('\n');
        foreach (var item in Items) text.Append(Convert.ToBase64String(item)).Append('\n');
        return text.ToString();
    }

    public static Clip? Of(string? text)
    {
        if (text == null || !text.StartsWith(Head, StringComparison.Ordinal)) return null;
        string[] lines = text.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        int page = Array.FindIndex(lines, line => line.StartsWith("code page: ", StringComparison.Ordinal));
        if (page < 1 || page + 1 >= lines.Length || lines[page + 1] is not ("engine: 2000" or "engine: 2003") ||
            !int.TryParse(lines[page]["code page: ".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out int codePage)) return null;
        try
        {
            _ = Encoding.GetEncoding(codePage);
            return new Clip(lines[0][Head.Length..], lines[1..page], codePage, lines[page + 1] == "engine: 2003", [.. lines.Skip(page + 2).Select(Convert.FromBase64String)]);
        }
        catch (Exception ex) when (Unreadable(ex)) { return null; }
    }

    public Encoding Encoding => Encoding.GetEncoding(CodePage);

    public string? Field(string key) => Fields.FirstOrDefault(field => field.StartsWith(key + ": ", StringComparison.Ordinal))?[(key.Length + 2)..];

    public int Number(string key) => int.TryParse(Field(key), NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : 0;

    public static bool Unreadable(Exception ex) => ex is FormatException or InvalidDataException or IndexOutOfRangeException or ArgumentException or NotSupportedException;
}

public sealed record RecordClip(DbSection Section, int CodePage, bool Is2003, IReadOnlyList<ChunkList> Records)
{
    public const string Kind = "records";

    public Clip ToClip() => new(Kind, [$"section: {Section.Key}"], CodePage, Is2003, [.. Records.Select(record => LcfIO.StructBytes(record))]);

    public static RecordClip? Of(Clip clip)
    {
        if (clip.Kind != Kind || clip.Items.Count == 0 || DbSections.All.FirstOrDefault(section => section.Key == clip.Field("section")) is not { IsTable: true } found) return null;
        try { return new RecordClip(found, clip.CodePage, clip.Is2003, [.. clip.Items.Select(item => LcfIO.ReadStruct(item))]); }
        catch (Exception ex) when (Clip.Unreadable(ex)) { return null; }
    }

    public List<ChunkList>? For(Game game, ICollection<string> lost, ICollection<string> lacks)
    {
        var db = game.Database;
        try
        {
            List<ChunkList> records = [.. LcfIO.ReadArray(Transcode.DatabasePart(Section, LcfIO.ArrayBytes(Records), Encoding.GetEncoding(CodePage), db.Encoding, lost)).Values];
            if (Is2003 != db.Is2003)
                foreach (var field in LcfSchema.Struct(Section.Struct).Fields.Where(field => field.Default != field.Default2003))
                    foreach (var record in records)
                        if (record.Get(field.Id) == null) record.SetInt(field.Id, field.DefaultFor(Is2003));
            Lacking.Records(game, Section, records, lacks);
            return records;
        }
        catch (Exception ex) when (Clip.Unreadable(ex)) { return null; }
    }
}

public sealed record EventClip(Clip Source, MapEvent[] Events)
{
    public const string Kind = "events", PageKind = "event page";

    public static Clip Copy(Game game, Map map, IEnumerable<MapEvent> events) => Clip.From(game, Kind, [.. MapEdits.Copy(events).Select(map.EventBytes)]);

    public static Clip CopyPage(Game game, Map map, EventPage page)
    {
        var holder = new MapEvent();
        holder.Pages.Add(page.Clone());
        return Clip.From(game, PageKind, [map.EventBytes(holder)]);
    }

    public static EventClip? Of(Clip clip)
    {
        if (clip.Kind is not (Kind or PageKind) || clip.Items.Count == 0) return null;
        try
        {
            var encoding = clip.Encoding;
            MapEvent[] events = [.. clip.Items.Select(item => Map.EventOf(item, encoding) ?? throw new InvalidDataException())];
            return events[0].Pages.Count == 0 ? null : new EventClip(clip, events);
        }
        catch (Exception ex) when (Clip.Unreadable(ex)) { return null; }
    }

    public MapEvent[]? For(Game game, ICollection<string> lost, ICollection<string> lacks)
    {
        try
        {
            var found = Lacking.Set();
            MapEvent[] events = [.. Events.Select(ev => ev.Clone())];
            foreach (var ev in events)
            {
                Map.Reencode(ev, Source.Encoding, game.Encoding, lost);
                Lacking.Event(game, ev, found);
            }
            Lacking.Add(found, lacks);
            return events;
        }
        catch (Exception ex) when (Clip.Unreadable(ex)) { return null; }
    }
}

public sealed record CommandClip(Clip Source, EventCommand[] Commands)
{
    public const string Kind = "commands";

    public static Clip Copy(Game game, IEnumerable<EventCommand> commands, Encoding encoding) =>
        Clip.From(game, Kind, [EventCommand.WriteList(commands)]) with { CodePage = encoding.CodePage };

    public static CommandClip? Of(Clip clip) =>
        clip.Kind == Kind && clip.Items.Count == 1 && EventCommand.ReadList(clip.Items[0]) is { Length: > 0 } commands ? new CommandClip(clip, commands) : null;

    public EventCommand[]? For(Game game, ICollection<string> lost, ICollection<string> lacks)
    {
        try
        {
            var commands = Transcode.Commands(Commands, Source.Encoding, game.Encoding, lost);
            var found = Lacking.Set();
            Lacking.Commands(game, commands, found);
            Lacking.Add(found, lacks);
            return commands;
        }
        catch (Exception ex) when (Clip.Unreadable(ex)) { return null; }
    }
}

public sealed record MapClip(Clip Source, byte[] File, ChunkList Fields, int Id)
{
    public const string Kind = "map";

    public static Clip Copy(Game game, MapInfo info, byte[] file) => Clip.From(game, Kind, [file, LcfIO.StructBytes(info.Raw)], $"map: {info.Id}");

    public static MapClip? Of(Clip clip)
    {
        if (clip.Kind != Kind || clip.Items.Count != 2) return null;
        try { return new MapClip(clip, clip.Items[0], LcfIO.ReadStruct(clip.Items[1]), clip.Number("map")); }
        catch (Exception ex) when (Clip.Unreadable(ex)) { return null; }
    }

    public (byte[] File, ChunkList Fields, string Name)? For(Game game, ICollection<string> lost, ICollection<string> lacks)
    {
        try
        {
            var (from, to) = (Source.Encoding, game.Encoding);
            var map = Map.FromBytes(File, "", Id, from, Source.Is2003);
            byte[] file = File;
            if (!Transcode.Same(from, to))
            {
                map.Reencode(to, lost);
                file = map.ToBytes();
            }
            string name = Fields.Str(1, from);
            if (!Transcode.Fits(name, to)) lost.Add(name);
            var fields = Transcode.TreeFields(Fields, from, to, lost);
            var found = Lacking.Set();
            Lacking.Map(game, map, MapTree.Info(fields, to), found);
            Lacking.Add(found, lacks);
            return (file, fields, name);
        }
        catch (Exception ex) when (Clip.Unreadable(ex)) { return null; }
    }
}

public sealed record TroopPageClip(Clip Source, ChunkList Page)
{
    public const string Kind = "troop page";
    private const string Struct = "TroopPage";

    public static Clip Copy(Game game, ChunkList page) => Clip.From(game, Kind, [LcfIO.StructBytes(page)]);

    public static TroopPageClip? Of(Clip clip)
    {
        if (clip.Kind != Kind || clip.Items.Count != 1) return null;
        try { return new TroopPageClip(clip, LcfIO.ReadStruct(clip.Items[0])); }
        catch (Exception ex) when (Clip.Unreadable(ex)) { return null; }
    }

    public ChunkList? For(Game game, ICollection<string> lost, ICollection<string> lacks)
    {
        try
        {
            var page = Transcode.Record(Page, Struct, Source.Encoding, game.Encoding, lost);
            var (found, newer) = (Lacking.Set(), Lacking.Set());
            Lacking.Fields(game, page, LcfSchema.Struct(Struct), found, newer);
            Lacking.Newer(newer, found);
            Lacking.Add(found, lacks);
            return page;
        }
        catch (Exception ex) when (Clip.Unreadable(ex)) { return null; }
    }
}

public sealed record EncounterClip(Clip Source, int Troop)
{
    public const string Kind = "encounter";

    public static Clip Copy(Game game, int troop) => Clip.From(game, Kind, [], $"troop: {troop}");

    public static EncounterClip? Of(Clip clip) => clip.Kind == Kind && clip.Number("troop") is > 0 and var troop ? new EncounterClip(clip, troop) : null;

    public int For(Game game, ICollection<string> lacks)
    {
        var found = Lacking.Set();
        Lacking.Record(game, DbSections.Troops, Troop, found);
        Lacking.Add(found, lacks);
        return Troop;
    }
}

public sealed record TileBlock(int Width, int Height, ushort[] Lower, ushort[] Upper)
{
    public const string Kind = "tiles";

    public Clip ToClip(Game game) =>
        Clip.From(game, Kind, [Bytes(Lower), Bytes(Upper)], $"width: {Width}", $"height: {Height}");

    public static TileBlock? Of(Clip clip)
    {
        int width = clip.Number("width"), height = clip.Number("height");
        if (clip.Kind != Kind || clip.Items.Count != 2 || width <= 0 || height <= 0 || clip.Items.Any(item => item.Length != (long)width * height * 2)) return null;
        return new TileBlock(width, height, Tiles(clip.Items[0]), Tiles(clip.Items[1]));
    }

    private static byte[] Bytes(ushort[] tiles)
    {
        var bytes = new byte[tiles.Length * 2];
        for (int i = 0; i < tiles.Length; i++) (bytes[i * 2], bytes[i * 2 + 1]) = ((byte)tiles[i], (byte)(tiles[i] >> 8));
        return bytes;
    }

    private static ushort[] Tiles(byte[] bytes)
    {
        var tiles = new ushort[bytes.Length / 2];
        for (int i = 0; i < tiles.Length; i++) tiles[i] = (ushort)(bytes[i * 2] | bytes[i * 2 + 1] << 8);
        return tiles;
    }
}

public static class Lacking
{
    public static SortedSet<string> Set() => new(StringComparer.Ordinal);

    public static void Add(SortedSet<string> found, ICollection<string> lacks)
    {
        foreach (string lack in found) lacks.Add(lack);
    }

    public static void Records(Game game, DbSection section, IReadOnlyList<ChunkList> records, ICollection<string> lacks)
    {
        var db = game.Database;
        var (found, newer) = (Set(), Set());
        var parts = new Dictionary<int, ReadOnlyMemory<byte>?> { [section.Chunk] = LcfIO.ArrayBytes(records) };
        foreach (var use in ResourceUses.InDatabase(parts, db.Encoding, db.Is2003)) File(game, use.Folder, use.Name, found);
        foreach (var record in records)
        {
            Fields(game, record, LcfSchema.Struct(section.Struct), found, newer);
            if (section == DbSections.Tilesets)
                foreach (short terrain in LcfIO.Numbers<short>(record.Get(3)))
                    if (terrain > 0) Record(game, DbSections.Terrain, terrain, found);
        }
        Newer(newer, found);
        Add(found, lacks);
    }

    public static void Event(Game game, MapEvent ev, SortedSet<string> found)
    {
        ResourceUses.InEvent(ev, 0, game.Encoding, use => File(game, use.Folder, use.Name, found));
        foreach (var page in ev.Pages) References(game, page.Commands, found);
    }

    public static void Commands(Game game, EventCommand[] commands, SortedSet<string> found)
    {
        ResourceUses.InCommands(commands, game.Encoding, (folder, name, _) => File(game, folder, name, found));
        References(game, commands, found);
    }

    public static void Map(Game game, Map map, MapInfo info, SortedSet<string> found)
    {
        Record(game, DbSections.Tilesets, map.ChipsetId, found);
        ResourceUses.InMap(map, game.Encoding, use => File(game, use.Folder, use.Name, found));
        foreach (var use in ResourceUses.InMapSettings(map.Id, info.MusicType, info.Music, info.BackgroundType, info.Background)) File(game, use.Folder, use.Name, found);
        foreach (int troop in info.Encounters) Record(game, DbSections.Troops, troop, found);
        foreach (var ev in map.Events.Values)
            foreach (var page in ev.Pages) References(game, page.Commands, found);
    }

    public static void Fields(Game game, ChunkList record, StructDef def, SortedSet<string> found, SortedSet<string> newer)
    {
        bool is2003 = game.Database.Is2003;
        foreach (var field in def.Fields)
        {
            if (record.Get(field.Id) is not { } data) continue;
            if (field.Only2003 && !is2003 &&
                (field.Kind is FieldKind.Number or FieldKind.Flag or FieldKind.Choice or FieldKind.Reference ? LcfValue.Int(record, field, true) != field.Default2003 : data.Length > 0))
                newer.Add(field.Label);
            else if (field.Kind == FieldKind.Reference && DbSections.Of(field.Of) is { } table && LcfValue.Int(record, field, is2003) is > 0 and var id) Record(game, table, id, found);
            else if (field.Kind == FieldKind.Records)
                foreach (var (_, item) in LcfIO.ReadItems(data)) Fields(game, item, LcfSchema.Struct(field.Of), found, newer);
            else if (field.Kind == FieldKind.Struct) Fields(game, LcfIO.ReadStruct(data), LcfSchema.Struct(field.Of), found, newer);
            else if (field.Kind == FieldKind.Commands) Commands(game, EventCommand.ReadList(data), found);
        }
    }

    public static void Newer(SortedSet<string> newer, SortedSet<string> found)
    {
        if (newer.Count > 0) found.Add($"RPG Maker 2003 settings ({string.Join(", ", newer.Select(label => $"\"{label}\""))})");
    }

    public static void Record(Game game, DbSection section, int id, SortedSet<string> found)
    {
        if (!DbSections.Grows(section) && !game.Database.Table(section).ContainsKey(id)) found.Add($"{section.Label} {id:0000}");
    }

    private static void File(Game game, string folder, string name, SortedSet<string> found)
    {
        if (!ResourceUses.IsNone(name) && game.MediaPath(folder, name) == null) found.Add($"{folder}\\{name}");
    }

    private static void References(Game game, IEnumerable<EventCommand> commands, SortedSet<string> found)
    {
        bool is2003 = game.Runtime.Commands2003;
        foreach (var command in commands)
            foreach (var (kind, id) in CommandRules.References(command, is2003))
                if (kind != ParamKind.Place) Record(game, CommandRules.Table(kind)!, id, found);
                else if (!game.Tree.Maps.ContainsKey(id)) found.Add($"Map {id:0000}");
    }
}
