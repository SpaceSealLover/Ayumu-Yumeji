using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.Yume2kki;

public sealed class Changes
{
    private readonly DatabaseView _db;
    internal RunState Before { get; }
    internal RunState After { get; }
    public int Entries { get; }
    public int Missed { get; }
    public IReadOnlyList<string> Also { get; }

    internal Changes(DatabaseView db, RunState before, RunState after, int entries, int missed, IReadOnlyList<string> also) =>
        (_db, Before, After, Entries, Missed, Also) = (db, before, after, entries, missed, also);

    public bool Any => Entries > 0;

    public void Apply(SaveFile save, Func<string, string> name)
    {
        for (int id = 1; id < After.Switches.Length; id++)
            if (After.Switches[id] != Before.Switches[id]) save.SetSwitch(id, After.Switches[id]);
        for (int id = 1; id < After.Variables.Length; id++)
            if (After.Variables[id] != Before.Variables[id]) save.SetVariable(id, After.Variables[id]);
        foreach (int id in After.Items.Keys.Union(Before.Items.Keys).Order().ToArray())
            if (After.Item(id) != Before.Item(id)) save.SetItem(id, After.Item(id));
        foreach (var (id, hero) in After.Heroes)
        {
            var was = Before.Hero(id);
            if (hero.Level != was.Level) save.SetActorLevel(id, hero.Level);
            if ((hero.HpBonus, hero.Hp) != (was.HpBonus, was.Hp)) save.SetActorHp(id, hero.HpBonus, hero.Hp);
            if (hero.Name != was.Name) save.SetActorName(id, _db.Actors.TryGetValue(id, out var actor) && actor.Name == hero.Name ? null : name(hero.Name));
            foreach (int skill in hero.Skills.Except(was.Skills).Order().ToArray()) save.SetSkill(id, skill, true);
            foreach (int skill in was.Skills.Except(hero.Skills).Order().ToArray()) save.SetSkill(id, skill, false);
        }
    }
}
