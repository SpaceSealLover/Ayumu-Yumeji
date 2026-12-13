namespace Ayumu_Yumeji.Lcf;

public static class GameCompare
{
    public static List<(int Map, string What)> Changes(GameSnapshot mine, GameSnapshot theirs, CancellationToken cancel = default)
    {
        var changes = new List<(int, string)>();
        bool moved = !Transcode.Same(theirs.Encoding, mine.Encoding);
        foreach (var section in DbSections.All)
        {
            ReadOnlyMemory<byte> here = Part(section, mine, mine, moved), there = Part(section, theirs, mine, moved);
            if (!here.Span.SequenceEqual(there.Span)) changes.Add((0, $"{section.Label} differ"));
        }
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
                here.Rewrite();
                here.ToBytes();
                there.Reencode(mine.Encoding, null);
                there.ToBytes();
            }
            var said = new List<string>();
            if (mine.Tree.Name(id) != theirs.Tree.Name(id)) said.Add($"named {theirs.Tree.Name(id)} in the other copy");
            said.AddRange(MapChanges(here, there, " in the other copy"));
            if (said.Count > 0) changes.Add((id, string.Join(", ", said)));
        }
        return changes;
    }

    public static List<string> MapChanges(Map here, Map there, string where)
    {
        var said = new List<string>();
        if ((here.Width, here.Height) != (there.Width, there.Height)) said.Add($"{there.Width} x {there.Height}{where}");
        else
        {
            int tiles = 0;
            for (int i = 0; i < here.Lower.Length; i++)
                if (here.Lower[i] != there.Lower[i] || here.Upper[i] != there.Upper[i]) tiles++;
            if (tiles > 0) said.Add($"tiles changed on {Words.Counted(tiles, "square")}");
        }
        if (here.Settings != there.Settings) said.Add("map settings changed");
        int added = there.Events.Keys.Count(e => !here.Events.ContainsKey(e)), gone = here.Events.Keys.Count(e => !there.Events.ContainsKey(e));
        int changed = here.Events.Count(e => there.Events.TryGetValue(e.Key, out var other) && !e.Value.Same(other));
        if (added > 0) said.Add($"{Words.Counted(added, "event")} added{where}");
        if (gone > 0) said.Add($"{Words.Counted(gone, "event")} removed{where}");
        if (changed > 0) said.Add($"{Words.Counted(changed, "event")} changed");
        return said;
    }

    private static ReadOnlyMemory<byte> Part(DbSection section, GameSnapshot of, GameSnapshot mine, bool rewrite) =>
        Transcode.DatabasePart(section, of.Database.Parts.GetValueOrDefault(section.Chunk), of.Encoding, mine.Encoding, null, rewrite) ?? ReadOnlyMemory<byte>.Empty;
}
