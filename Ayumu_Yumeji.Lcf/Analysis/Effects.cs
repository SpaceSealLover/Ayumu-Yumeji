namespace Ayumu_Yumeji.Lcf;

public sealed record Effect(int[] Items, int Switch, int CommonEvent, int Looks);

public static class Effects
{
    private const int SwitchItem = 10, Autorun = 3, Parallel = 4;
    private const string Worn = "Effect worn";

    public static List<Effect> Find(Database db)
    {
        var table = db.Table(DbSections.Items);
        var flag = LcfSchema.Struct("Item").Field("switch_id")!;
        var starts = db.CommonEvents.Values.Where(ce => ce.UsesSwitch && ce.Trigger is Autorun or Parallel).ToLookup(ce => ce.SwitchId);
        var found = new List<Effect>();
        foreach (var same in db.Items.Values.Where(i => i.Type == SwitchItem)
                     .GroupBy(i => table.TryGetValue(i.Id, out var record) ? LcfValue.Int(record, flag, db.Is2003) : 0))
            foreach (var started in starts[same.Key])
            {
                int looks = ChangesLook(db, started) ? started.Id
                    : started.Commands.Where(c => c.Code == Cmd.CallEvent && c.Arg(0) == 0).Select(c => c.Arg(1))
                        .FirstOrDefault(id => db.CommonEvents.TryGetValue(id, out var called) && ChangesLook(db, called));
                if (looks == 0) continue;
                found.Add(new Effect([.. same.Select(i => i.Id)], same.Key, started.Id, looks));
                break;
            }
        return found;
    }

    private static bool ChangesLook(Database db, CommonEvent ce) => ce.Commands.Any(c => c.Code == Cmd.HeroSprite && !IsOwnLook(db, c));

    public static bool IsOwnLook(Database db, EventCommand c) => OwnLook(db, c.Arg(0)) == (c.Text(db.Encoding), c.Arg(1));

    private static (string Name, int Place) OwnLook(Database db, int actor)
    {
        if (!db.Table(DbSections.Actors).TryGetValue(actor, out var record)) return ("", 0);
        var def = LcfSchema.Struct("Actor");
        return (record.Str(def.Field("character_name")!.Id, db.Encoding), LcfValue.Int(record, def.Field("character_index")!, db.Is2003));
    }

    public static int Make(Database db, GameIndex? index, string name, string graphic, int place, NumberRange? range, out bool outside)
    {
        var encoding = db.Encoding;
        int flag = Free(db, DbSections.Switches, db.SwitchCount, db.SwitchName, index?.Switches, range?.Of(switches: true));
        outside = range?.Holds(switches: true, flag) == false;
        Name(db, DbSections.Switches, flag, name);
        int worn = Enumerable.Range(1, db.VariableCount).FirstOrDefault(id => db.VariableName(id) == Worn);
        if (worn == 0)
        {
            Name(db, DbSections.Variables, worn = Free(db, DbSections.Variables, db.VariableCount, db.VariableName, index?.Variables, range?.Of(switches: false)), Worn);
            outside |= range?.Holds(switches: false, worn) == false;
        }

        int item = db.Count(DbSections.Items) + 1;
        db.Resize(DbSections.Items, item);
        var itemDef = LcfSchema.Struct("Item");
        var made = db.Table(DbSections.Items)[item];
        LcfValue.SetText(made, itemDef.Field("name")!, name, encoding);
        LcfValue.SetInt(made, itemDef.Field("type")!, SwitchItem);
        LcfValue.SetInt(made, itemDef.Field("uses")!, 0);
        LcfValue.SetInt(made, itemDef.Field("switch_id")!, flag);
        db.Touch(DbSections.Items);

        var (own, ownPlace) = OwnLook(db, 1);
        int common = db.Count(DbSections.CommonEvents) + 1;
        db.Resize(DbSections.CommonEvents, common);
        var def = LcfSchema.Struct("CommonEvent");
        var record = db.Table(DbSections.CommonEvents)[common];
        LcfValue.SetText(record, def.Field("name")!, name, encoding);
        LcfValue.SetInt(record, def.Field("trigger")!, Autorun);
        LcfValue.SetInt(record, def.Field("switch_flag")!, 1);
        LcfValue.SetInt(record, def.Field("switch_id")!, flag);
        LcfValue.SetCommands(record, def.Field("event_commands")!,
        [
            new(Cmd.Branch, 0, [], [1, worn, 0, item, 0, 1]),
            new(Cmd.HeroSprite, 1, encoding.GetBytes(own), [1, ownPlace, 0]),
            new(Cmd.Variable, 1, [], [0, worn, worn, 0, 0, 0]),
            new(Cmd.End, 1, [], []),
            new(Cmd.Else, 0, [], []),
            new(Cmd.HeroSprite, 1, encoding.GetBytes(graphic), [1, place, 0]),
            new(Cmd.Variable, 1, [], [0, worn, worn, 0, 0, item]),
            new(Cmd.End, 1, [], []),
            new(Cmd.EndBranch, 0, [], []),
            new(Cmd.Switch, 0, [], [0, flag, flag, 1]),
        ]);
        db.Touch(DbSections.CommonEvents);
        db.Refresh();
        return item;
    }

    private static int Free(Database db, DbSection section, int count, Func<int, string> named, Dictionary<int, List<Use>>? used, (int From, int To)? range)
    {
        bool Open(int id) => (id > count || named(id).Length == 0) && used?.ContainsKey(id) != true;
        int id = range is var (from, to) && to > 0 ? Enumerable.Range(Math.Max(1, from), Math.Max(0, to - Math.Max(1, from) + 1)).FirstOrDefault(Open) : 0;
        if (id == 0)
            for (id = 1; id <= count && !Open(id); id++) { }
        if (id > count) db.Resize(section, id);
        return id;
    }

    private static void Name(Database db, DbSection section, int id, string name)
    {
        db.Table(section)[id].Set(1, db.Encoding.GetBytes(name));
        db.Touch(section);
    }
}
