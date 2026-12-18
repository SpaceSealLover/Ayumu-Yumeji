using System.Text;

namespace Ayumu_Yumeji.Lcf;

public static class GameCompare
{
    public static List<(int Map, string What)> Changes(GameSnapshot mine, GameSnapshot theirs, CancellationToken cancel = default)
    {
        var changes = new List<(int, string)>();
        bool moved = !Transcode.Same(theirs.Encoding, mine.Encoding);
        foreach (var section in DbSections.All)
            if (!Same(section, mine, theirs)) changes.Add((0, $"{section.Label} differ"));
        foreach (int id in mine.MapFiles.Keys.Union(theirs.MapFiles.Keys).Order())
        {
            cancel.ThrowIfCancellationRequested();
            if (!theirs.MapFiles.ContainsKey(id)) { changes.Add((id, "Only in this copy")); continue; }
            if (!mine.MapFiles.ContainsKey(id)) { changes.Add((id, "Only in the other copy")); continue; }
            Map here, there;
            try { (here, there) = (mine.LoadMap(id), theirs.LoadMap(id)); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException) { continue; }
            if (moved)
            {
                here.Reencode(Encoding.UTF8, null);
                there.Reencode(Encoding.UTF8, null);
            }
            var said = new List<string>();
            if (mine.Tree.Name(id) != theirs.Tree.Name(id)) said.Add($"named {theirs.Tree.Name(id)} in the other copy");
            said.AddRange(MapChanges(here, there, " in the other copy"));
            if (said.Count > 0) changes.Add((id, Words.Capital(string.Join(", ", said))));
        }
        return changes;
    }

    public static List<string> MapChanges(Map here, Map there, string where)
    {
        bool sized = (here.Width, here.Height) != (there.Width, there.Height);
        int tiles = 0;
        for (int i = 0; !sized && i < here.Lower.Length; i++)
            if (here.Lower[i] != there.Lower[i] || here.Upper[i] != there.Upper[i]) tiles++;
        var deeds = here.Events.Keys.Union(there.Events.Keys).Select(id => MapMerge.Deed(here.Events.GetValueOrDefault(id), there.Events.GetValueOrDefault(id)));
        var said = Counted(tiles, MapMerge.Differing(here, there).Exists(field => field != MapField.Size), [.. deeds.OfType<EventDeed>()], where);
        if (sized) said.Insert(0, $"{there.Width} x {there.Height}{where}");
        return said;
    }

    internal static List<string> Counted(int tiles, bool settings, IReadOnlyList<EventDeed> deeds, string where)
    {
        var said = new List<string>();
        if (tiles > 0) said.Add($"tiles changed on {Words.Counted(tiles, "square")}");
        if (settings) said.Add("map settings changed");
        void Say(string what, params ReadOnlySpan<EventDeed> which)
        {
            int count = 0;
            foreach (var deed in deeds)
                if (which.Contains(deed)) count++;
            if (count > 0) said.Add($"{Words.Counted(count, "event")} {what}");
        }
        Say("added" + where, EventDeed.Added);
        Say("removed" + where, EventDeed.Removed);
        Say("moved", EventDeed.Moved);
        Say("changed", EventDeed.Changed, EventDeed.MovedAndChanged);
        return said;
    }

    private static bool Same(DbSection section, GameSnapshot mine, GameSnapshot theirs)
    {
        var (here, there) = (mine.Database.Parts.GetValueOrDefault(section.Chunk), theirs.Database.Parts.GetValueOrDefault(section.Chunk));
        return Transcode.Same(mine.Encoding, theirs.Encoding) && here is { } a && there is { } b && a.Span.SequenceEqual(b.Span) || Told(mine, here).AsSpan().SequenceEqual(Told(theirs, there));

        byte[] Told(GameSnapshot of, ReadOnlyMemory<byte>? part)
        {
            part = Transcode.DatabasePart(section, part, of.Encoding, Encoding.UTF8, null);
            var def = LcfSchema.Struct(section.Struct);
            if (section.IsTable) return Plain(LcfIO.ReadArray(part), def, of.Is2003);
            var single = LcfIO.ReadStruct(part);
            if (section == DbSections.System) single.Drop(DeltaFolder.SaveCount);
            return LcfIO.StructBytes(Plain(single, def, of.Is2003));
        }
    }

    private static IEnumerable<short> Statistics(int count) => Enumerable.Range(0, count).Select(at => (short)(at * 6 / count == 1 ? 0 : 1));

    private static byte[] Plain(SortedDictionary<int, ChunkList> records, StructDef def, bool is2003)
    {
        foreach (int id in records.Keys.ToList()) records[id] = Plain(records[id], def, is2003);
        return LcfIO.ArrayBytes(records);
    }

    private static ChunkList Plain(ChunkList record, StructDef def, bool is2003)
    {
        var plain = new ChunkList();
        foreach (var chunk in record)
        {
            if (def.Field(chunk.Id) is not { } field)
            {
                if (!def.Fields.Any(other => other.CountId == chunk.Id)) plain.Add(chunk);
                continue;
            }
            var data = field.Kind switch
            {
                FieldKind.Struct => LcfIO.StructBytes(Plain(LcfIO.ReadStruct(chunk.Data), LcfSchema.Struct(field.Of), is2003)),
                FieldKind.Records => Plain(LcfIO.ReadArray(chunk.Data), LcfSchema.Struct(field.Of), is2003),
                _ => chunk.Data,
            };
            bool said = field.Kind switch
            {
                FieldKind.Number or FieldKind.Flag or FieldKind.Choice or FieldKind.Reference or FieldKind.Text => !LcfValue.IsDefault(field, data, Encoding.UTF8, is2003),
                FieldKind.Struct or FieldKind.Records or FieldKind.Commands or FieldKind.Equipment => data.Span.ContainsAnyExcept((byte)0),
                FieldKind.Parameters => !LcfIO.Numbers<short>(data).SequenceEqual(Statistics(data.Length / sizeof(short))),
                _ => data.Length > 0,
            };
            if (said) plain.Add(new Chunk(chunk.Id, data));
        }
        return plain;
    }
}
