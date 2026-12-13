namespace Ayumu_Yumeji.Lcf;

public enum NeedKind : byte { Switch, Variable, Item, Actor, Other }

public readonly record struct Need(NeedKind Kind, int Id, byte Op = 0, int Value = 0)
{
    public bool Checkable => Kind != NeedKind.Other;

    public Need Not() => Kind switch
    {
        NeedKind.Variable => this with { Op = Op switch { 0 => 5, 1 => 4, 2 => 3, 3 => 2, 4 => 1, _ => 0 } },
        NeedKind.Other => this,
        _ => this with { Value = Value == 0 ? 1 : 0 },
    };

    public bool Holds(SaveFile save) => Kind switch
    {
        NeedKind.Switch => save.Switch(Id) == (Value != 0),
        NeedKind.Variable => Compare(save.Variable(Id), Op, Value),
        NeedKind.Item => save.ItemCount(Id) > 0 == (Value != 0),
        NeedKind.Actor => save.Party.Contains(Id) == (Value != 0),
        _ => false,
    };

    private static bool Compare(int value, byte op, int to) => op switch
    {
        0 => value == to,
        2 => value <= to,
        3 => value > to,
        4 => value < to,
        5 => value != to,
        _ => value >= to,
    };

    public static Need? Of(EventCommand branch) => branch.Arg(0) switch
    {
        0 => new Need(NeedKind.Switch, branch.Arg(1), 0, branch.Arg(2) == 0 ? 1 : 0),
        1 when branch.Arg(2) == 0 => new Need(NeedKind.Variable, branch.Arg(1), (byte)Math.Clamp(branch.Arg(4), 0, 5), branch.Arg(3)),
        4 => new Need(NeedKind.Item, branch.Arg(1), 0, branch.Arg(2) == 0 ? 1 : 0),
        5 when branch.Arg(2) == 0 => new Need(NeedKind.Actor, branch.Arg(1), 0, 1),
        5 => new Need(NeedKind.Other, 5, (byte)Math.Clamp(branch.Arg(2), 0, 255), branch.Arg(1)),
        6 when branch.Arg(1) == 10001 => null,
        8 => null,
        int kind => new Need(NeedKind.Other, kind, 0, branch.Arg(1)),
    };

    public string Text(Database db, Translation? translation)
    {
        string Named(string kind, int id, string name)
        {
            string shown = translation?.Term(name) ?? name;
            return shown.Length > 0 ? $"{kind} {id:0000} {shown}" : $"{kind} {id:0000}";
        }
        return Kind switch
        {
            NeedKind.Switch => $"{Named("switch", Id, db.SwitchName(Id))} {(Value != 0 ? "on" : "off")}",
            NeedKind.Variable => $"{Named("variable", Id, db.VariableName(Id))} " + Op switch
            {
                0 => $"at {Value}",
                2 => $"at {Value} or below",
                3 => $"above {Value}",
                4 => $"below {Value}",
                5 => $"other than {Value}",
                _ => $"at {Value} or above",
            },
            NeedKind.Item => $"{Named("item", Id, db.ItemName(Id))} {(Value != 0 ? "held" : "not held")}",
            NeedKind.Actor => $"{Named("actor", Id, db.ActorName(Id))} {(Value != 0 ? "in the party" : "not in the party")}",
            _ => Id switch
            {
                -1 or 2 => "the timer",
                -2 or 10 => "timer 2",
                3 => "money",
                1 => $"{Named("variable", Value, db.VariableName(Value))} against another variable",
                5 => $"{Named("actor", Value, db.ActorName(Value))}'s " + Op switch { 1 => "name", 2 => "level", 3 => "HP", 4 => "skills", 5 => "equipment", _ => "states" },
                6 => $"which way EV{Value:0000} faces",
                7 => "a vehicle",
                9 => "the BGM",
                _ => "another condition",
            },
        };
    }

    public static Need[] Of(PageCondition c, bool is2003)
    {
        if (!c.Any) return [];
        var needs = new List<Need>(2);
        if ((c.Flags & PageCondition.UsesSwitchA) != 0) needs.Add(new Need(NeedKind.Switch, c.SwitchA, 0, 1));
        if ((c.Flags & PageCondition.UsesSwitchB) != 0) needs.Add(new Need(NeedKind.Switch, c.SwitchB, 0, 1));
        if ((c.Flags & PageCondition.UsesVariable) != 0)
            needs.Add(new Need(NeedKind.Variable, c.Variable, (byte)(is2003 && c.Operator is >= 0 and <= 5 ? c.Operator : 1), c.Value));
        if ((c.Flags & PageCondition.UsesItem) != 0) needs.Add(new Need(NeedKind.Item, c.Item, 0, 1));
        if ((c.Flags & PageCondition.UsesActor) != 0) needs.Add(new Need(NeedKind.Actor, c.Actor, 0, 1));
        if ((c.Flags & PageCondition.UsesTimer) != 0) needs.Add(new Need(NeedKind.Other, -1));
        if ((c.Flags & PageCondition.UsesTimer2) != 0) needs.Add(new Need(NeedKind.Other, -2));
        return [.. needs];
    }
}

public sealed class Guard(Need[] needs, Need[][] unless)
{
    public static readonly Guard None = new([], []);

    public Need[] Needs { get; } = needs;
    public Need[][] Unless { get; } = unless;

    public bool Any => Needs.Length > 0 || Unless.Length > 0;

    public bool Checkable => Array.TrueForAll(Needs, need => need.Checkable);

    public int Size
    {
        get
        {
            int size = Needs.Length;
            foreach (var page in Unless) size += Math.Max(1, page.Length);
            return size;
        }
    }

    public bool Holds(SaveFile save) =>
        Array.TrueForAll(Needs, need => need.Holds(save)) && !Array.Exists(Unless, page => Array.TrueForAll(page, need => need.Holds(save)));

    public static Guard Both(Guard a, Guard b)
    {
        if (!b.Any) return a;
        if (!a.Any) return b;
        var needs = new List<Need>(a.Needs);
        foreach (var need in b.Needs)
            if (!needs.Contains(need)) needs.Add(need);
        var unless = new List<Need[]>(a.Unless);
        foreach (var page in b.Unless)
            if (!unless.Exists(known => known.AsSpan().SequenceEqual(page))) unless.Add(page);
        return new Guard([.. needs], [.. unless]);
    }

    public string Text(Database db, Translation? translation, SaveFile? save = null)
    {
        var (needs, unless, others) = (new List<string>(), new List<string>(), new List<string>());
        foreach (var need in Needs)
            if (!need.Checkable) others.Add(need.Text(db, translation));
            else if (save == null || !need.Holds(save)) needs.Add(need.Text(db, translation));
        foreach (var page in Unless)
        {
            if (save != null && !Array.TrueForAll(page, need => need.Holds(save))) continue;
            if (page.Length == 1) needs.Add(page[0].Not().Text(db, translation));
            else unless.Add(string.Join(" and ", page.Select(need => need.Text(db, translation))));
        }
        var parts = new List<string>(3);
        if (needs.Count > 0) parts.Add("needs " + string.Join(", ", needs.Distinct()));
        if (unless.Count > 0) parts.Add("unless " + string.Join(", or ", unless.Distinct()));
        if (others.Count > 0) parts.Add("depends on " + string.Join(", ", others.Distinct()));
        return string.Join("; ", parts);
    }
}

internal sealed class GuardTable
{
    private readonly List<Guard> _guards = [Guard.None];
    private readonly Dictionary<Guard, int> _ids = new(Same.Instance) { [Guard.None] = 0 };

    public Guard this[int id] => _guards[id];

    public int Id(Guard guard)
    {
        if (!guard.Any) return 0;
        if (_ids.TryGetValue(guard, out int id)) return id;
        _ids[guard] = id = _guards.Count;
        _guards.Add(guard);
        return id;
    }

    public Guard[] ToArray() => [.. _guards];

    private sealed class Same : IEqualityComparer<Guard>
    {
        public static readonly Same Instance = new();

        public bool Equals(Guard? a, Guard? b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || !a.Needs.AsSpan().SequenceEqual(b.Needs) || a.Unless.Length != b.Unless.Length) return false;
            for (int i = 0; i < a.Unless.Length; i++)
                if (!a.Unless[i].AsSpan().SequenceEqual(b.Unless[i])) return false;
            return true;
        }

        public int GetHashCode(Guard guard)
        {
            var hash = new HashCode();
            foreach (var need in guard.Needs) hash.Add(need);
            foreach (var page in guard.Unless)
            {
                hash.Add(page.Length);
                foreach (var need in page) hash.Add(need);
            }
            return hash.ToHashCode();
        }
    }
}
