namespace Ayumu_Yumeji.Lcf;

public static class ActorStats
{
    public const int Slots = 5;

    public static int[] Of(Game game, int actor, int level, ReadOnlySpan<int> worn) =>
        game.Database.Table(DbSections.Actors).TryGetValue(actor, out var record)
            ? Of(game, LcfIO.Numbers<short>(record.Get(LcfSchema.Struct("Actor").Field("parameters")!.Id)), level, worn)
            : new int[RuntimeLimits.Curves.Length];

    public static int[] Of(Game game, ReadOnlySpan<short> curves, int level, ReadOnlySpan<int> worn)
    {
        var db = game.Database;
        var stats = new int[RuntimeLimits.Curves.Length];
        int levels = curves.Length / stats.Length;
        if (levels == 0) return stats;
        for (int stat = 0; stat < stats.Length; stat++) stats[stat] = (ushort)curves[stat * levels + Math.Clamp(level, 1, levels) - 1];

        var def = LcfSchema.Struct("Item");
        string[] points = ["atk_points1", "def_points1", "spi_points1", "agi_points1"];
        foreach (int id in worn)
        {
            if (!db.Table(DbSections.Items).TryGetValue(id, out var item)) continue;
            for (int i = 0; i < points.Length; i++) stats[2 + i] += LcfValue.Int(item, def.Field(points[i])!, db.Is2003);
        }
        var limits = game.Runtime;
        stats[0] = Math.Clamp(stats[0], 1, limits.Most(Measure.Hp));
        stats[1] = Math.Clamp(stats[1], 0, limits.Most(Measure.Mp));
        for (int stat = 2; stat < stats.Length; stat++) stats[stat] = Math.Clamp(stats[stat], 1, limits.Most(Measure.Parameter));
        return stats;
    }

    public static List<int>[] Wearable(Database db, int actor)
    {
        var lists = new List<int>[Slots];
        for (int slot = 0; slot < Slots; slot++) lists[slot] = [];
        var def = LcfSchema.Struct("Item");
        var users = def.Field("actor_set")!;
        foreach (var (id, item) in db.Table(DbSections.Items))
        {
            int kind = LcfValue.Int(item, def.Field("type")!, db.Is2003);
            if (kind < 1 || kind > Slots) continue;
            if (item.Get(users.Id) is { } set && actor >= 1 && actor <= set.Length && set.Span[actor - 1] == 0) continue;
            lists[kind - 1].Add(id);
        }
        return lists;
    }
}
