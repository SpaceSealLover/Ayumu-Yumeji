namespace Ayumu_Yumeji.Lcf;

public sealed class RecordEdit(DbSection section, (int Id, ChunkList? Before, ChunkList? After)[] records)
{
    public DbSection Section => section;
    public int[] Ids => [.. records.Select(r => r.Id)];

    public static RecordEdit? Between(DbSection section, ReadOnlyMemory<byte>? before, ReadOnlyMemory<byte>? after)
    {
        var (was, now) = (Read(section, before), Read(section, after));
        var changed = was.Keys.Union(now.Keys).Order()
            .Select(id => (Id: id, Before: was.GetValueOrDefault(id), After: now.GetValueOrDefault(id)))
            .Where(r => r.Before is not { } old || r.After is not { } current || !old.Same(current))
            .Select(r => (r.Id, Before: Copy(r.Before), After: Copy(r.After)))
            .ToArray();
        return changed.Length > 0 ? new RecordEdit(section, changed) : null;
    }

    private static ChunkList? Copy(ChunkList? record) =>
        record == null ? null : new ChunkList(record.Select(chunk => chunk with { Data = chunk.Data.ToArray() }));

    private static SortedDictionary<int, ChunkList> Read(DbSection section, ReadOnlyMemory<byte>? bytes) =>
        section.IsTable ? LcfIO.ReadArray(bytes) : new() { [0] = LcfIO.ReadStruct(bytes) };

    public bool Holds(Database db, bool after) =>
        Array.TrueForAll(records, r => (after ? r.After : r.Before, section.IsTable ? db.Record(section, r.Id) : db.Single(section)) switch
        {
            (null, null) => true,
            ({ } wanted, { } now) => now.Same(wanted),
            _ => false,
        });

    public void Apply(Database db, bool again) => db.Restore(section, records.Select(r => (r.Id, again ? r.After : r.Before)));
}
