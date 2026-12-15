namespace Ayumu_Yumeji.Lcf;

public static partial class ManiacExpression
{
    private const int ActorFunction = 3;
    private const int MemberFunction = 4;
    private const int MinFunction = 12;
    private const int MaxFunction = 13;
    private const int AbsFunction = 14;
    private const int ClampFunction = 15;
    private const int CountField = 0;
    private const int EquipCountField = 1;
    private const int FirstEquipmentField = 10;
    private const int EquipmentSlots = 5;
    private const int IdField = 15;

    private static readonly Op[] Comparisons = [Op.Equal, Op.GreaterEqual, Op.LessEqual, Op.Greater, Op.Less, Op.NotEqual];

    private static readonly string[] StatWords =
        ["level", "experience", "HP", "MP", "maximum HP", "maximum MP", "attack", "defense", "mind", "agility"];

    private static readonly string[] MiscWords =
        ["money", "", "party size", "save count", "battle count", "win count", "loss count", "escape count"];

    private static Node[] Chain(Node node) => node.Op == Op.And ? [.. Chain(node.Kids[0]), .. Chain(node.Kids[1])] : [node];

    private static Node Constant(int value) => new(CanonicalLiteral(value), value, NoKids);

    public sealed class Condition : IEquatable<Condition>
    {
        private readonly Node _node;
        private readonly byte[] _bytes;
        private readonly int _hash;

        private Condition(Node node)
        {
            _node = node;
            _bytes = [.. Encode([node])];
            var hash = new HashCode();
            hash.AddBytes(_bytes);
            _hash = hash.ToHashCode();
        }

        public static Condition[]? Split(ReadOnlySpan<int> parameters)
        {
            try
            {
                var nodes = new Decoder(Bytes(parameters)).Read(false);
                return nodes.Count == 1 ? [.. Chain(nodes[0]).Select(node => new Condition(node))] : null;
            }
            catch (Failure)
            {
                return null;
            }
        }

        public static Condition Switch(int variable, bool on)
        {
            var pointed = new Node(Op.SwitchIndirect, Constant(variable));
            return new Condition(on ? pointed : new Node(Op.Not, pointed));
        }

        public static Condition Compare(int variable, bool pointer, int op, int mode, int operand)
        {
            var left = new Node(pointer ? Op.VarIndirect : Op.Var, Constant(variable));
            var right = mode switch
            {
                1 => new Node(Op.Var, Constant(operand)),
                2 => new Node(Op.VarIndirect, Constant(operand)),
                _ => Constant(operand),
            };
            return new Condition(new Node(Comparisons[Math.Clamp(op, 0, Comparisons.Length - 1)], left, right));
        }

        public bool Checkable => Knowable(_node);

        public Need? Classic => _node.Op switch
        {
            Op.Switch or Op.Var => Truthy(_node, true),
            Op.Not => Truthy(_node.Kids[0], false),
            _ => Compared() is var (left, op, value) ? Against(left, op, value) : null,
        };

        public bool? Holds(IPageState state) => Value(_node, state) is int value ? value != 0 : null;

        public string? Now(Database db, Translation? translation, IPageState state) =>
            Compared() is var (left, _, _) && Readable(left) && Value(left, state) is { } value ? $"{Subject(left, db, translation)} is {value}" : null;

        public IEnumerable<(NeedKind Kind, int Id)> Reads() => Reads(_node);

        public Condition Not() => new(_node.Op switch
        {
            Op.Not => _node.Kids[0],
            _ when Array.IndexOf(Comparisons, _node.Op) is var code and >= 0 => _node with { Op = Comparisons[Need.Opposite((byte)code)] },
            _ => new Node(Op.Not, _node),
        });

        public string Text(Database db, Translation? translation) =>
            Compared() is var (left, op, value) && Readable(left)
                ? $"{Subject(left, db, translation)} {Need.Phrase(op, value)}"
                : Print(_node, 0);

        public bool Equals(Condition? other) => other is not null && _bytes.AsSpan().SequenceEqual(other._bytes);

        public override bool Equals(object? other) => Equals(other as Condition);

        public override int GetHashCode() => _hash;

        private (Node Left, byte Op, int Value)? Compared()
        {
            int code = Array.IndexOf(Comparisons, _node.Op);
            if (code < 0) return null;
            var (left, right) = (_node.Kids[0], _node.Kids[1]);
            if (IsLiteral(right.Op)) return (left, (byte)code, right.Value);
            return IsLiteral(left.Op) ? (right, Mirrored((byte)code), left.Value) : null;
        }

        private static byte Mirrored(byte op) => (byte)(op switch { 1 => 2, 2 => 1, 3 => 4, 4 => 3, _ => op });

        private static int? Plain(Node read, Op op) =>
            read.Op == op && IsLiteral(read.Kids[0].Op) && read.Kids[0].Value >= 1 ? read.Kids[0].Value : null;

        private static int? Counted(Node read) =>
            read is { Op: Op.Function, Value: ItemFunction, Kids: [{ Op: var index } item, { Op: Op.U8, Value: CountField }] } && IsLiteral(index) && item.Value >= 1
                ? item.Value
                : null;

        private static Need? Truthy(Node read, bool yes) =>
            Plain(read, Op.Switch) is int number ? new Need(NeedKind.Switch, number, 0, yes ? 1 : 0)
            : Plain(read, Op.Var) is int variable ? new Need(NeedKind.Variable, variable, (byte)(yes ? 5 : 0))
            : Counted(read) is int item ? new Need(NeedKind.Item, item, 0, yes ? 1 : 0)
            : null;

        private static Need? Against(Node read, byte op, int value)
        {
            if (Plain(read, Op.Var) is int variable) return new Need(NeedKind.Variable, variable, op, value);
            if (Plain(read, Op.Switch) is int number)
                return (op, value) switch
                {
                    (0, 1) or (5, 0) => new Need(NeedKind.Switch, number, 0, 1),
                    (0, 0) or (5, 1) => new Need(NeedKind.Switch, number, 0, 0),
                    _ => null,
                };
            if (Counted(read) is not int item) return null;
            return (op, value) switch
            {
                (3, 0) or (1, 1) or (5, 0) => new Need(NeedKind.Item, item, 0, 1),
                (0, 0) or (4, 1) or (2, 0) => new Need(NeedKind.Item, item, 0, 0),
                _ => null,
            };
        }

        private static bool Numbered(Node read) =>
            read.Kids is [{ Op: var index } first, _] && IsLiteral(index) && first.Value >= 0;

        private static bool Readable(Node read) =>
            read is { Op: Op.Function, Kids: [.., { Op: Op.U8, Value: var field }] } && read.Value switch
            {
                MiscFunction => field < MiscWords.Length && MiscWords[field].Length > 0,
                ItemFunction => Numbered(read) && field is CountField or EquipCountField,
                ActorFunction or MemberFunction => Numbered(read) && field < StatWords.Length,
                _ => false,
            };

        private static string Subject(Node read, Database db, Translation? translation)
        {
            int field = read.Kids[^1].Value, who = read.Kids[0].Value;
            return read.Value switch
            {
                MiscFunction => MiscWords[field],
                ItemFunction => $"{Need.Named(translation, "item", who, db.ItemName(who))} {(field == CountField ? "held" : "equipped")}",
                ActorFunction => $"{Need.Named(translation, "actor", who, db.ActorName(who))}'s {StatWords[field]}",
                _ => $"party member {who + 1}'s {StatWords[field]}",
            };
        }

        private static bool Knowable(Node node) => node.Op switch
        {
            var literal when IsLiteral(literal) => true,
            Op.Var or Op.Switch or Op.VarIndirect or Op.SwitchIndirect or Op.Negate or Op.Not or Op.Flip or Op.Ternary => Array.TrueForAll(node.Kids, Knowable),
            Op.Function => KnowableCall(node),
            var binary when binary != Op.Range && BinaryByOp.ContainsKey(binary) => Array.TrueForAll(node.Kids, Knowable),
            _ => false,
        };

        private static bool KnowableCall(Node call) => (call.Value, call.Kids) switch
        {
            (ItemFunction, [var item, { Op: Op.U8, Value: CountField or EquipCountField }]) => Knowable(item),
            (ActorFunction or MemberFunction, [var who, { Op: Op.U8, Value: var field }]) =>
                field is <= 2 or (>= FirstEquipmentField and <= IdField) && Knowable(who),
            (MiscFunction, [{ Op: Op.U8, Value: 0 or 2 or 3 }]) => true,
            (MinFunction or MaxFunction or AbsFunction or ClampFunction, var kids) => Array.TrueForAll(kids, Knowable),
            _ => false,
        };

        private static int? Value(Node node, IPageState state)
        {
            var kids = node.Kids;
            switch (node.Op)
            {
                case var literal when IsLiteral(literal):
                    return node.Value;
                case Op.Var:
                    return Value(kids[0], state) is int id ? state.Variable(id) : null;
                case Op.Switch:
                    return Value(kids[0], state) is int number ? state.Switch(number) ? 1 : 0 : null;
                case Op.VarIndirect:
                    return Value(kids[0], state) is int pointer ? state.Variable(state.Variable(pointer)) : null;
                case Op.SwitchIndirect:
                    return Value(kids[0], state) is int held ? state.Switch(state.Variable(held)) ? 1 : 0 : null;
                case Op.Negate:
                    return -Value(kids[0], state);
                case Op.Not:
                    return Value(kids[0], state) is int operand ? operand == 0 ? 1 : 0 : null;
                case Op.Flip:
                    return ~Value(kids[0], state);
                case Op.Ternary:
                    return Value(kids[0], state) is int chosen ? Value(kids[chosen != 0 ? 1 : 2], state) : null;
                case Op.And:
                    return Logical(kids, state, 0);
                case Op.Or:
                    return Logical(kids, state, 1);
                case Op.Function:
                    return Called(node, state);
                case var binary when binary != Op.Range && BinaryByOp.ContainsKey(binary):
                    return Both(kids[0], kids[1], state, (x, y) => Arithmetic(binary, x, y));
                default:
                    return null;
            }
        }

        private static int? Logical(Node[] kids, IPageState state, int decisive)
        {
            var first = Value(kids[0], state);
            if (first is int left && (left != 0) == (decisive == 1)) return decisive;
            var second = Value(kids[1], state);
            if (second is int right && (right != 0) == (decisive == 1)) return decisive;
            return first is null || second is null ? null : 1 - decisive;
        }

        private static int? Both(Node a, Node b, IPageState state, Func<int, int, int?> combine) =>
            Value(a, state) is int x && Value(b, state) is int y ? combine(x, y) : null;

        private static int? Arithmetic(Op op, int x, int y) => op switch
        {
            Op.Add => Saturated((long)x + y),
            Op.Sub => Saturated((long)x - y),
            Op.Mul => Saturated((long)x * y),
            Op.Div => y == 0 ? null : (int)((long)x / y),
            Op.Mod => y == 0 ? null : (int)((long)x % y),
            Op.BitOr => x | y,
            Op.BitAnd => x & y,
            Op.BitXor => x ^ y,
            Op.BitShiftLeft => y is >= 0 and < 32 ? x << y : null,
            Op.BitShiftRight => y is >= 0 and < 32 ? x >> y : null,
            Op.Equal => x == y ? 1 : 0,
            Op.NotEqual => x != y ? 1 : 0,
            Op.GreaterEqual => x >= y ? 1 : 0,
            Op.LessEqual => x <= y ? 1 : 0,
            Op.Greater => x > y ? 1 : 0,
            _ => x < y ? 1 : 0,
        };

        private static IEnumerable<(NeedKind Kind, int Id)> Reads(Node node)
        {
            if (node.Kids.Length > 0 && node.Kids[0] is { } first && IsLiteral(first.Op) && node.Op is Op.Var or Op.Switch or Op.VarIndirect or Op.SwitchIndirect)
                yield return (node.Op is Op.Switch ? NeedKind.Switch : NeedKind.Variable, first.Value);
            foreach (var kid in node.Kids)
                foreach (var read in Reads(kid)) yield return read;
        }

        private static int Saturated(long value) => (int)Math.Clamp(value, int.MinValue, int.MaxValue);

        private static int? Called(Node call, IPageState state) => (call.Value, call.Kids) switch
        {
            (ItemFunction, [var item, { Op: Op.U8, Value: var field }]) => Value(item, state) is int number ? Items(number, field, state) : null,
            (ActorFunction or MemberFunction, [var who, { Op: Op.U8, Value: var field }]) =>
                Value(who, state) is int index ? Stat(call.Value == MemberFunction, index, field, state) : null,
            (MiscFunction, [{ Op: Op.U8, Value: var field }]) => PageRules.SaveBeneath(state) is { } save ? field switch { 0 => save.Gold, 2 => save.Party.Count, 3 => save.SaveCount, _ => null } : null,
            (MinFunction, [var a, var b]) => Both(a, b, state, (x, y) => Math.Min(x, y)),
            (MaxFunction, [var a, var b]) => Both(a, b, state, (x, y) => Math.Max(x, y)),
            (AbsFunction, [var a]) => Value(a, state) is int x ? (int)Math.Abs((long)x) : null,
            (ClampFunction, [var a, var low, var high]) =>
                Value(a, state) is int x && Value(low, state) is int least && Value(high, state) is int most ? Math.Min(Math.Max(x, least), most) : null,
            _ => null,
        };

        private static int? Items(int item, int field, IPageState state)
        {
            if (PageRules.SaveBeneath(state) is not { } save) return null;
            if (field == CountField) return save.ItemCount(item);
            if (field != EquipCountField) return null;
            int worn = 0;
            foreach (int member in save.Party)
            {
                if (!save.Actors.TryGetValue(member, out var actor)) return null;
                worn += actor.Equipment.Count(slot => slot == item);
            }
            return worn;
        }

        private static int? Stat(bool member, int index, int field, IPageState state)
        {
            if (PageRules.SaveBeneath(state) is not { } save) return null;
            int id = member ? (index >= 0 && index < save.Party.Count ? save.Party[index] : -1) : index;
            if (!save.Actors.TryGetValue(id, out var actor)) return null;
            return field switch
            {
                0 => actor.Level,
                1 => actor.Exp,
                2 => actor.Hp,
                IdField => id,
                >= FirstEquipmentField and < FirstEquipmentField + EquipmentSlots when field - FirstEquipmentField < actor.Equipment.Length =>
                    actor.Equipment[field - FirstEquipmentField],
                _ => null,
            };
        }
    }
}
