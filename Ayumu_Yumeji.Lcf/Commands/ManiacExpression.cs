using System.Globalization;

namespace Ayumu_Yumeji.Lcf;

public readonly record struct ExpressionError(int Position, string Text);

public enum ExpressionKind { Variable, Switch, Item, Actor, Event }

public sealed record ExpressionUses(IReadOnlyList<int> ReadVariables, IReadOnlyList<int> ReadSwitches, IReadOnlyList<int> ReadItems, IReadOnlyList<int> ReadActors,
                                    IReadOnlyList<int> ReadEvents, IReadOnlyList<int> WriteVariables, IReadOnlyList<int> WriteSwitches, IReadOnlyList<ExpressionKind> ByNumber);

public static partial class ManiacExpression
{
    private enum Op : byte
    {
        Null = 0,
        U8 = 1,
        U16 = 2,
        S32 = 3,
        UX8 = 4,
        UX16 = 5,
        SX32 = 6,
        Var = 8,
        Switch = 9,
        VarIndirect = 13,
        SwitchIndirect = 14,
        Array = 19,
        Negate = 24,
        Not = 25,
        Flip = 26,
        AssignInplace = 34,
        BitShiftRightInplace = 44,
        Add = 48,
        Sub = 49,
        Mul = 50,
        Div = 51,
        Mod = 52,
        BitOr = 53,
        BitAnd = 54,
        BitXor = 55,
        BitShiftLeft = 56,
        BitShiftRight = 57,
        Equal = 58,
        GreaterEqual = 59,
        LessEqual = 60,
        Greater = 61,
        Less = 62,
        NotEqual = 63,
        Or = 64,
        And = 65,
        Range = 66,
        Subscript = 67,
        Ternary = 72,
        Function = 78
    }

    private const int InplaceShift = 13;
    private const int LevelAssign = 1;
    private const int LevelTernary = 2;
    private const int LevelUnary = 14;
    private const int LevelPostfix = 15;
    private const int LevelPrimary = 16;
    private const int ItemFunction = 1;
    private const int EventFunction = 2;
    private const int MiscFunction = 6;
    private const int FirstArrayFunction = 20;
    private const int MaxDepth = 200;
    private const int MaxRange = 100000;
    private const int LongArray = 0x80;

    private static readonly (string Name, int Args)[] Functions =
    [
        ("rnd", 2), ("item", 2), ("event", 2), ("actor", 2), ("member", 2), ("enemy", 2), ("misc", 1), ("pow", 2),
        ("sqrt", 2), ("sin", 3), ("cos", 3), ("atan2", 3), ("min", 2), ("max", 2), ("abs", 1), ("clamp", 3),
        ("muldiv", 3), ("divmul", 3), ("between", 3), ("lerp", 4), ("sum", 2), ("amin", 2), ("amax", 2)
    ];

    private static readonly string[] OperandPrefixes = ["", "item", "ev", "actor", "member", "enemy", "sys"];

    private static readonly string[] ActorOperands =
    [
        "level", "exp", "hp", "mp", "mhp", "mmp", "atk", "def", "mag", "spd", "weapon", "shield", "armor", "helm",
        "accessory", "id", "gauge", "reqExp"
    ];

    private static readonly Dictionary<int, string[]> Operands = new()
    {
        [1] = ["count", "equipCount"],
        [2] = ["mapId", "x", "y", "dir", "scrx", "scry", "id"],
        [3] = ActorOperands,
        [4] = ActorOperands,
        [5] = ["hp", "mp", "mhp", "mmp", "atk", "def", "mag", "spd", "id", "gauge"],
        [MiscFunction] = ["money", "timer1", "memberCount", "saveCount", "battleCount", "winCount", "loseCount", "escapeCount",
                          "tick", "timer2", "date", "time", "frame", "version"]
    };

    private static readonly (Op Op, string Symbol, int Level)[] Binaries =
    [
        (Op.Or, "||", 4), (Op.And, "&&", 5), (Op.BitOr, "|", 6), (Op.BitXor, "^", 7), (Op.BitAnd, "&", 8),
        (Op.Equal, "==", 9), (Op.NotEqual, "!=", 9), (Op.Less, "<", 10), (Op.LessEqual, "<=", 10),
        (Op.Greater, ">", 10), (Op.GreaterEqual, ">=", 10), (Op.BitShiftLeft, "<<", 11), (Op.BitShiftRight, ">>", 11),
        (Op.Add, "+", 12), (Op.Sub, "-", 12), (Op.Mul, "*", 13), (Op.Div, "/", 13), (Op.Mod, "%", 13),
        (Op.Range, "..", 3)
    ];

    private static readonly (Op Op, string Symbol)[] Unaries = [(Op.Negate, "-"), (Op.Not, "!"), (Op.Flip, "~")];

    private static readonly (Op Op, string Name)[] LiteralKinds =
        [(Op.U8, "u8"), (Op.U16, "u16"), (Op.S32, "s32"), (Op.UX8, "ux8"), (Op.UX16, "ux16"), (Op.SX32, "sx32")];

    private static readonly Dictionary<string, (Op Op, int Level)> BinaryBySymbol =
        Binaries.ToDictionary(b => b.Symbol, b => (b.Op, b.Level));

    private static readonly Dictionary<Op, (string Symbol, int Level)> BinaryByOp =
        Binaries.ToDictionary(b => b.Op, b => (b.Symbol, b.Level));

    private static readonly Dictionary<string, Op> AssignBySymbol = BuildAssignments();

    private static readonly Dictionary<Op, string> AssignByOp = AssignBySymbol.ToDictionary(a => a.Value, a => a.Key);

    private static readonly Dictionary<string, Op> UnaryBySymbol = Unaries.ToDictionary(u => u.Symbol, u => u.Op);

    private static readonly Dictionary<Op, string> UnaryByOp = Unaries.ToDictionary(u => u.Op, u => u.Symbol);

    private static readonly Dictionary<string, Op> LiteralByName = LiteralKinds.ToDictionary(k => k.Name, k => k.Op);

    private static readonly Dictionary<Op, string> LiteralByOp = LiteralKinds.ToDictionary(k => k.Op, k => k.Name);

    private static readonly Dictionary<string, int> FunctionByName =
        Functions.Select((f, i) => (f.Name, Id: i)).Concat([("ev", 2), ("sys", MiscFunction)]).ToDictionary(f => f.Item1, f => f.Item2);

    private static readonly string[] Symbols =
    [
        ">>=", "<<=", "+=", "-=", "*=", "/=", "%=", "|=", "&=", "^=", "==", "!=", "<=", ">=", "<<", ">>", "&&", "||", "..",
        ".", "+", "-", "*", "/", "%", "|", "&", "^", "<", ">", "!", "~", "?", ":", "(", ")", "[", "]", "{", "}", ",", ";", "="
    ];

    private static readonly Node[] NoKids = [];

    private sealed record Node(Op Op, int Value, Node[] Kids)
    {
        public Node(Op op, params Node[] kids) : this(op, 0, kids) { }
    }

    private sealed class Failure(int position, string text) : Exception(text)
    {
        public ExpressionError Error { get; } = new(position, text);
    }

    private enum TokenKind { Number, Name, Symbol, End }

    private readonly record struct Token(TokenKind Kind, string Text, int Start, int End);

    public static bool TryRead(ReadOnlySpan<int> parameters, bool many, out string text, out ExpressionError error)
    {
        text = "";
        try
        {
            var nodes = new Decoder(Bytes(parameters)).Read(many).Select(node => Print(node, 0));
            text = many ? $"[{string.Join(", ", nodes)}]" : string.Concat(nodes);
            error = default;
            return true;
        }
        catch (Failure failure)
        {
            error = failure.Error;
            return false;
        }
    }

    public static bool TryWrite(string text, bool many, out int[] parameters, out ExpressionError error)
    {
        parameters = [];
        try
        {
            parameters = Pack(Encode(new Parser(text).Read(many)));
            error = default;
            return true;
        }
        catch (Failure failure)
        {
            error = failure.Error;
            return false;
        }
    }

    public static int[]? Renumber(ReadOnlySpan<int> parameters, bool many, Func<ExpressionKind, int, int> number)
    {
        try
        {
            var nodes = new Decoder(Bytes(parameters)).Read(many);
            var was = Encode(nodes);
            var now = Encode(nodes.Select(node => Renumbered(node, number)));
            return was.SequenceEqual(now) ? null : Pack(now);
        }
        catch (Failure)
        {
            return null;
        }
    }

    public static ExpressionUses Uses(ReadOnlySpan<int> parameters, bool many)
    {
        var uses = new UseCollector();
        try
        {
            foreach (var node in new Decoder(Bytes(parameters)).Read(many)) uses.Visit(node);
        }
        catch (Failure)
        {
            return new UseCollector().Result();
        }
        return uses.Result();
    }

    private static Dictionary<string, Op> BuildAssignments()
    {
        var map = new Dictionary<string, Op> { ["="] = Op.AssignInplace };
        foreach (var (op, symbol, _) in Binaries)
            if (op is >= Op.Add and <= Op.BitShiftRight) map[symbol + "="] = op - InplaceShift;
        return map;
    }

    private static byte[] Bytes(ReadOnlySpan<int> parameters)
    {
        var bytes = new byte[parameters.Length * 4];
        for (int i = 0; i < parameters.Length; i++) BitConverter.TryWriteBytes(bytes.AsSpan(i * 4), parameters[i]);
        return bytes;
    }

    private static int[] Pack(List<byte> bytes)
    {
        while (bytes.Count % 4 != 0) bytes.Add(0);
        var array = bytes.ToArray();
        var parameters = new int[array.Length / 4];
        for (int i = 0; i < parameters.Length; i++) parameters[i] = BitConverter.ToInt32(array, i * 4);
        return parameters;
    }

    private static bool IsLiteral(Op op) => op is >= Op.U8 and <= Op.SX32;

    private static bool IsTarget(Op op) => op is Op.Var or Op.Switch or Op.VarIndirect or Op.SwitchIndirect;

    private static bool IsAssignment(Op op) => op is >= Op.AssignInplace and <= Op.BitShiftRightInplace;

    private static bool IsPlain(Node index) => IsLiteral(index.Op) || (index.Op == Op.Array && index.Kids.All(IsPlain));

    private static Op CanonicalLiteral(int value) => value is >= 0 and < 256 ? Op.U8 : value is >= 0 and < 65536 ? Op.U16 : Op.S32;

    private static Op Fitted(Op op, int was, int to) => op switch
    {
        _ when CanonicalLiteral(was) == op => CanonicalLiteral(to),
        Op.U16 => to is >= 0 and < 65536 ? Op.U16 : Op.S32,
        Op.UX8 => to is >= 0 and < 256 ? Op.UX8 : to is >= 0 and < 65536 ? Op.UX16 : Op.SX32,
        Op.UX16 => to is >= 0 and < 65536 ? Op.UX16 : Op.SX32,
        _ => op
    };

    private static Node Renumbered(Node node, Func<ExpressionKind, int, int> number)
    {
        var kids = node.Kids;
        switch (node.Op)
        {
            case Op.Var or Op.VarIndirect or Op.SwitchIndirect:
                return node with { Kids = [Moved(kids[0], ExpressionKind.Variable, number)] };
            case Op.Switch:
                return node with { Kids = [Moved(kids[0], ExpressionKind.Switch, number)] };
            case Op.Function when node.Value is ItemFunction or EventFunction or ActorFunction:
                var kind = node.Value switch { ItemFunction => ExpressionKind.Item, EventFunction => ExpressionKind.Event, _ => ExpressionKind.Actor };
                return node with { Kids = [Moved(kids[0], kind, number), .. kids[1..].Select(kid => Renumbered(kid, number))] };
            default:
                return kids.Length == 0 ? node : node with { Kids = [.. kids.Select(kid => Renumbered(kid, number))] };
        }
    }

    private static Node Moved(Node index, ExpressionKind kind, Func<ExpressionKind, int, int> number)
    {
        if (IsLiteral(index.Op))
        {
            int to = number(kind, index.Value);
            return to == index.Value ? index : index with { Op = Fitted(index.Op, index.Value, to), Value = to };
        }
        return index.Op == Op.Array ? index with { Kids = [.. index.Kids.Select(kid => Moved(kid, kind, number))] } : Renumbered(index, number);
    }

    private static List<byte> Encode(IEnumerable<Node> nodes)
    {
        var bytes = new List<byte>();
        foreach (var node in nodes) Emit(node, bytes);
        return bytes;
    }

    private static void Emit(Node node, List<byte> bytes)
    {
        bytes.Add((byte)node.Op);
        switch (node.Op)
        {
            case Op.U8 or Op.UX8:
                bytes.Add((byte)node.Value);
                return;
            case Op.U16 or Op.UX16:
                bytes.Add((byte)node.Value);
                bytes.Add((byte)(node.Value >> 8));
                return;
            case Op.S32 or Op.SX32:
                bytes.AddRange(BitConverter.GetBytes(node.Value));
                return;
            case Op.Array:
                if (node.Kids.Length < LongArray) bytes.Add((byte)node.Kids.Length);
                else
                {
                    bytes.Add(LongArray);
                    bytes.AddRange(BitConverter.GetBytes(node.Kids.Length));
                }
                break;
            case Op.Function:
                bytes.Add((byte)node.Value);
                bytes.Add((byte)node.Kids.Length);
                break;
        }
        foreach (var kid in node.Kids) Emit(kid, bytes);
    }

    private static string Print(Node node, int least)
    {
        string text = Raw(node);
        return Level(node) < least ? $"({text})" : text;
    }

    private static int Level(Node node)
    {
        if (IsAssignment(node.Op)) return LevelAssign;
        if (node.Op == Op.Ternary) return LevelTernary;
        if (BinaryByOp.TryGetValue(node.Op, out var binary)) return binary.Level;
        if (UnaryByOp.ContainsKey(node.Op)) return LevelUnary;
        return node.Op == Op.Subscript ? LevelPostfix : LevelPrimary;
    }

    private static string Raw(Node node)
    {
        var kids = node.Kids;
        switch (node.Op)
        {
            case Op.Null:
                return "null";
            case var literal when IsLiteral(literal):
                return CanonicalLiteral(node.Value) == literal
                    ? node.Value.ToString(CultureInfo.InvariantCulture)
                    : $"{LiteralByOp[literal]}({node.Value.ToString(CultureInfo.InvariantCulture)})";
            case Op.Var:
                return $"v[{Index(kids[0])}]";
            case Op.Switch:
                return $"s[{Index(kids[0])}]";
            case Op.VarIndirect:
                return $"v[v[{Index(kids[0])}]]";
            case Op.SwitchIndirect:
                return $"s[v[{Index(kids[0])}]]";
            case Op.Array:
                return "[" + string.Join(", ", kids.Select(kid => Print(kid, LevelAssign))) + "]";
            case Op.Function:
                return RawFunction(node);
            case Op.Subscript:
                return $"{Print(kids[0], LevelPostfix)}[{Print(kids[1], LevelAssign)}]";
            case Op.Ternary:
                return $"{Print(kids[0], LevelTernary + 1)} ? {Print(kids[1], LevelAssign)} : {Print(kids[2], LevelTernary)}";
            case var assign when IsAssignment(assign):
                return $"{Print(kids[0], LevelPrimary)} {AssignByOp[assign]} {Print(kids[1], LevelAssign)}";
            case var unary when UnaryByOp.ContainsKey(unary):
                return UnaryByOp[unary] + Operand(node);
            default:
                var (symbol, level) = BinaryByOp[node.Op];
                string gap = node.Op == Op.Range ? "" : " ";
                return $"{Print(kids[0], level)}{gap}{symbol}{gap}{Print(kids[1], level + 1)}";
        }
    }

    private static string RawFunction(Node node)
    {
        var kids = node.Kids;
        if (Operands.TryGetValue(node.Value, out var names) && kids[^1] is { Op: Op.U8 } code && code.Value < names.Length)
            return node.Value == MiscFunction
                ? $"{OperandPrefixes[node.Value]}.{names[code.Value]}"
                : $"{OperandPrefixes[node.Value]}[{Print(kids[0], LevelAssign)}].{names[code.Value]}";
        string name = node.Value < Functions.Length ? Functions[node.Value].Name : $"func{node.Value}";
        return $"{name}({string.Join(", ", kids.Select(kid => Print(kid, LevelAssign)))})";
    }

    private static string Operand(Node node)
    {
        string text = Print(node.Kids[0], LevelUnary);
        return node.Op == Op.Negate && (char.IsAsciiDigit(text[0]) || text[0] == '-') ? $"({text})" : text;
    }

    private static string Index(Node node) => node.Op == Op.Var ? $"({Raw(node)})" : Print(node, LevelAssign);

    private sealed class Decoder(byte[] data)
    {
        private int at;

        public List<Node> Read(bool many)
        {
            var nodes = new List<Node>();
            if (data.Length == 0) return nodes;
            do nodes.Add(ReadNode(0));
            while (many && at < data.Length && data[at] != 0);
            for (int i = at; i < data.Length; i++)
                if (data[i] != 0) throw new Failure(i, "There is more data after the expression");
            return nodes;
        }

        private byte Next()
        {
            if (at >= data.Length) throw new Failure(at, "The expression ends too early");
            return data[at++];
        }

        private int Number(int count)
        {
            uint value = 0;
            for (int i = 0; i < count; i++) value |= (uint)Next() << (8 * i);
            return (int)value;
        }

        private Node ReadNode(int depth)
        {
            if (depth > MaxDepth) throw new Failure(at, "The expression is nested too deeply");
            int start = at;
            var op = (Op)Next();
            switch (op)
            {
                case Op.Null:
                    return new Node(op, 0, NoKids);
                case Op.U8 or Op.UX8:
                    return new Node(op, Number(1), NoKids);
                case Op.U16 or Op.UX16:
                    return new Node(op, Number(2), NoKids);
                case Op.S32 or Op.SX32:
                    return new Node(op, Number(4), NoKids);
                case Op.Var or Op.Switch or Op.VarIndirect or Op.SwitchIndirect or Op.Negate or Op.Not or Op.Flip:
                    return new Node(op, ReadNode(depth + 1));
                case Op.Array:
                    return new Node(op, 0, Elements(ArrayCount(), depth));
                case Op.Ternary:
                    return new Node(op, 0, Elements(3, depth));
                case Op.Subscript or Op.Range:
                    return new Node(op, 0, Elements(2, depth));
                case Op.Function:
                    return ReadFunction(depth);
                case var inplace when IsAssignment(inplace):
                    return ReadAssignment(inplace, depth);
                case var binary when BinaryByOp.ContainsKey(binary):
                    return new Node(op, 0, Elements(2, depth));
                default:
                    throw new Failure(start, $"Operation {(byte)op} is not one the Maniac Patch has");
            }
        }

        private Node[] Elements(int count, int depth)
        {
            var kids = new Node[count];
            for (int i = 0; i < count; i++) kids[i] = ReadNode(depth + 1);
            return kids;
        }

        private int ArrayCount()
        {
            int count = Next();
            if ((count & LongArray) == 0) return count;
            count = Number(4);
            if (count < 0 || count > data.Length - at) throw new Failure(at, "The array has more values than the data holds");
            return count;
        }

        private Node ReadAssignment(Op op, int depth)
        {
            int start = at;
            var target = ReadNode(depth + 1);
            if (!IsTarget(target.Op)) throw new Failure(start, "Only a variable or switch can be assigned to");
            return new Node(op, 0, [target, ReadNode(depth + 1)]);
        }

        private Node ReadFunction(int depth)
        {
            int start = at - 1;
            int id = Next();
            int count = Next();
            if ((count & LongArray) != 0) throw new Failure(start, "A function with that many values isn't supported");
            if (id < Functions.Length && Functions[id].Args != count)
                throw new Failure(start, $"{Functions[id].Name} takes {Functions[id].Args} values, not {count}");
            return new Node(Op.Function, id, Elements(count, depth));
        }
    }

    private sealed class Parser
    {
        private readonly string text;
        private readonly List<Token> tokens = [];
        private int at;
        private int depth;

        public Parser(string text)
        {
            this.text = text;
            Tokenize();
        }

        private Token Current => tokens[at];

        private void Deepen()
        {
            if (++depth > MaxDepth) throw new Failure(Current.Start, "The expression is nested too deeply");
        }

        public List<Node> Read(bool many)
        {
            var nodes = new List<Node>();
            if (Current.Kind == TokenKind.End) return nodes;
            if (many && !Is("[")) throw new Failure(Current.Start, "A list goes in [ ]");
            if (many) at++;
            if (!many || !Is("]"))
                while (true)
                {
                    int start = Current.Start;
                    var node = ParseAssignment();
                    if (nodes.Count > 0 && node.Op == Op.Null)
                        throw new Failure(start, "null can't start an expression after the first");
                    nodes.Add(node);
                    if (!many || !Is(",")) break;
                    at++;
                }
            if (many) Expect("]");
            if (Current.Kind == TokenKind.End) return nodes;
            throw Is(",") && !many ? new Failure(Current.Start, "Only one expression can go here") : Unexpected();
        }

        private void Tokenize()
        {
            int i = 0;
            while (true)
            {
                while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
                if (i >= text.Length) break;
                int start = i;
                char c = text[i];
                if (char.IsAsciiDigit(c))
                {
                    bool hex = c == '0' && i + 1 < text.Length && text[i + 1] is 'x' or 'X';
                    i += hex ? 2 : 0;
                    int first = i;
                    bool Digit(int pos) => pos < text.Length && (hex ? char.IsAsciiHexDigit(text[pos]) : char.IsAsciiDigit(text[pos]));
                    while (Digit(i) || (i > first && i < text.Length && text[i] == '_' && Digit(i + 1))) i++;
                    if (hex && i == start + 2) throw new Failure(start, "Hex digits are missing after 0x");
                    tokens.Add(new Token(TokenKind.Number, text[start..i], start, i));
                }
                else if (char.IsAsciiLetter(c) || c == '_')
                {
                    while (i < text.Length && (char.IsAsciiLetterOrDigit(text[i]) || text[i] == '_')) i++;
                    tokens.Add(new Token(TokenKind.Name, text[start..i], start, i));
                }
                else
                {
                    string symbol = Symbols.FirstOrDefault(s => string.CompareOrdinal(text, start, s, 0, s.Length) == 0)
                        ?? throw new Failure(start, $"'{c}' isn't something an expression can use");
                    i += symbol.Length;
                    tokens.Add(new Token(TokenKind.Symbol, symbol, start, i));
                }
            }
            tokens.Add(new Token(TokenKind.End, "", text.Length, text.Length));
        }

        private bool Is(string symbol) => Current.Kind == TokenKind.Symbol && Current.Text == symbol;

        private Failure Unexpected() => Current.Kind switch
        {
            TokenKind.End => new Failure(Current.Start, "The expression ends too early"),
            TokenKind.Symbol => new Failure(Current.Start, $"Unexpected {Current.Text}"),
            _ => new Failure(Current.Start, $"An operator is missing before {Current.Text}")
        };

        private void Expect(string symbol)
        {
            if (!Is(symbol)) throw Current.Kind == TokenKind.End ? new Failure(Current.Start, $"Missing {symbol}") : Unexpected();
            at++;
        }

        private Node ParseAssignment()
        {
            Deepen();
            var left = ParseTernary();
            if (Current.Kind == TokenKind.Symbol && AssignBySymbol.TryGetValue(Current.Text, out var op))
            {
                if (!IsTarget(left.Op)) throw new Failure(Current.Start, $"The left side of {Current.Text} must be V[...] or S[...]");
                at++;
                left = new Node(op, left, ParseAssignment());
            }
            depth--;
            return left;
        }

        private Node ParseTernary()
        {
            var condition = ParseBinary(LevelTernary + 1);
            if (!Is("?")) return condition;
            at++;
            var whenTrue = ParseAssignment();
            Expect(":");
            Deepen();
            var whenFalse = ParseTernary();
            depth--;
            return new Node(Op.Ternary, condition, whenTrue, whenFalse);
        }

        private Node ParseBinary(int least)
        {
            var left = ParseUnary();
            int chain = 0;
            while (Current.Kind == TokenKind.Symbol && BinaryBySymbol.TryGetValue(Current.Text, out var binary) && binary.Level >= least)
            {
                at++;
                Deepen();
                chain++;
                left = new Node(binary.Op, left, ParseBinary(binary.Level + 1));
            }
            depth -= chain;
            return left;
        }

        private Node ParseUnary()
        {
            if (Current.Kind == TokenKind.Symbol && UnaryBySymbol.TryGetValue(Current.Text, out var op))
            {
                if (op == Op.Negate && tokens[at + 1].Kind == TokenKind.Number && tokens[at + 1].Start == Current.End)
                {
                    at++;
                    return ParsePostfix(Literal(true));
                }
                at++;
                Deepen();
                var operand = ParseUnary();
                depth--;
                return new Node(op, operand);
            }
            return ParsePostfix(ParsePrimary());
        }

        private Node ParsePostfix(Node node)
        {
            int chain = 0;
            while (Is("["))
            {
                at++;
                Deepen();
                chain++;
                var index = ParseAssignment();
                Expect("]");
                node = new Node(Op.Subscript, node, index);
            }
            depth -= chain;
            return node;
        }

        private Node Literal(bool negative)
        {
            var token = Current;
            string digits = token.Text.Replace("_", "");
            bool hex = digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
            if (!long.TryParse(hex ? digits.AsSpan(2) : digits, hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None,
                    CultureInfo.InvariantCulture, out long value)
                || value > (hex ? uint.MaxValue : int.MaxValue + (negative ? 1L : 0L)))
                throw new Failure(token.Start, "That number is too big");
            at++;
            int signed = hex ? (negative ? -(int)(uint)value : (int)(uint)value) : (int)(negative ? -value : value);
            return new Node(CanonicalLiteral(signed), signed, NoKids);
        }

        private Node ParsePrimary()
        {
            var token = Current;
            switch (token.Kind)
            {
                case TokenKind.Number:
                    return Literal(false);
                case TokenKind.Name:
                    at++;
                    return ParseName(token);
            }
            if (Is("("))
            {
                at++;
                var inner = ParseAssignment();
                Expect(")");
                return inner;
            }
            if (Is("[")) return ParseArray();
            throw Unexpected();
        }

        private Node ParseArray()
        {
            at++;
            var items = new List<Node>();
            if (!Is("]"))
                do items.Add(ParseAssignment());
                while (Is(",") && ++at > 0);
            Expect("]");
            return new Node(Op.Array, 0, items.ToArray());
        }

        private Node ParseName(Token token)
        {
            string name = token.Text.ToLowerInvariant();
            if (name == "null") return new Node(Op.Null, 0, NoKids);
            if (name is "v" or "s") return ParseBracketed(name == "v");
            if (LiteralByName.TryGetValue(name, out var kind)) return ParseKindLiteral(token, kind);
            if (FunctionByName.TryGetValue(name, out int id))
                return Operands.ContainsKey(id) && Is(id == MiscFunction ? "." : "[") ? ParseOperand(id) : ParseFunction(token, id);
            if (name.StartsWith("func") && int.TryParse(name.AsSpan(4), NumberStyles.None, CultureInfo.InvariantCulture, out id) && id < 256)
                return ParseFunction(token, id);
            throw new Failure(token.Start, $"'{token.Text}' isn't a function or V or S");
        }

        private Node ParseBracketed(bool variable)
        {
            Expect("[");
            bool pointer = Current.Kind == TokenKind.Name && Current.Text.Equals("v", StringComparison.OrdinalIgnoreCase)
                           && tokens[at + 1].Text == "[";
            var index = ParseAssignment();
            Expect("]");
            if (pointer && index.Op == Op.Var) return new Node(variable ? Op.VarIndirect : Op.SwitchIndirect, index.Kids[0]);
            return new Node(variable ? Op.Var : Op.Switch, index);
        }

        private Node ParseKindLiteral(Token token, Op kind)
        {
            Expect("(");
            int start = Current.Start;
            bool negative = Is("-");
            if (negative) at++;
            if (Current.Kind != TokenKind.Number) throw Current.Kind == TokenKind.End ? Unexpected() : new Failure(Current.Start, "A number goes here");
            var number = Literal(negative);
            Expect(")");
            long limit = kind is Op.U8 or Op.UX8 ? 255 : kind is Op.U16 or Op.UX16 ? 65535 : int.MaxValue;
            long least = kind is Op.S32 or Op.SX32 ? int.MinValue : 0;
            if (number.Value < least || number.Value > limit)
                throw new Failure(start, $"{token.Text} holds {least} to {limit}");
            return new Node(kind, number.Value, NoKids);
        }

        private Node ParseOperand(int id)
        {
            var kids = new List<Node>();
            at++;
            if (id != MiscFunction)
            {
                kids.Add(ParseAssignment());
                Expect("]");
                Expect(".");
            }
            var token = Current;
            int code = token.Kind == TokenKind.Name ? Array.FindIndex(Operands[id], n => n.Equals(token.Text, StringComparison.OrdinalIgnoreCase)) : -1;
            if (code < 0) throw token.Kind == TokenKind.Name
                ? new Failure(token.Start, $"{Functions[id].Name} has no '{token.Text}'")
                : Unexpected();
            at++;
            kids.Add(new Node(Op.U8, code, NoKids));
            return new Node(Op.Function, id, kids.ToArray());
        }

        private Node ParseFunction(Token token, int id)
        {
            Expect("(");
            var args = new List<Node>();
            if (!Is(")"))
                do args.Add(ParseAssignment());
                while (Is(",") && ++at > 0);
            Expect(")");
            if (id < Functions.Length && Functions[id].Args != args.Count)
                throw new Failure(token.Start, $"{Functions[id].Name} takes {Functions[id].Args} values, not {args.Count}");
            if (args.Count >= LongArray) throw new Failure(token.Start, $"A function takes up to {LongArray - 1} values");
            return new Node(Op.Function, id, args.ToArray());
        }
    }

    private sealed class UseCollector
    {
        private readonly SortedSet<int> readVariables = [];
        private readonly SortedSet<int> readSwitches = [];
        private readonly SortedSet<int> readItems = [];
        private readonly SortedSet<int> readActors = [];
        private readonly SortedSet<int> readEvents = [];
        private readonly SortedSet<int> writeVariables = [];
        private readonly SortedSet<int> writeSwitches = [];
        private readonly SortedSet<ExpressionKind> byNumber = [];

        public ExpressionUses Result() =>
            new(readVariables.ToArray(), readSwitches.ToArray(), readItems.ToArray(), readActors.ToArray(), readEvents.ToArray(), writeVariables.ToArray(),
                writeSwitches.ToArray(), byNumber.ToArray());

        public void Visit(Node node)
        {
            var kids = node.Kids;
            switch (node.Op)
            {
                case Op.Var:
                    Add(readVariables, Indexed(kids[0], ExpressionKind.Variable));
                    break;
                case Op.Switch:
                    Add(readSwitches, Indexed(kids[0], ExpressionKind.Switch));
                    break;
                case Op.VarIndirect or Op.SwitchIndirect:
                    Add(readVariables, Indexed(kids[0], ExpressionKind.Variable));
                    byNumber.Add(node.Op == Op.VarIndirect ? ExpressionKind.Variable : ExpressionKind.Switch);
                    break;
                case var assign when IsAssignment(assign):
                    VisitTarget(kids[0], assign != Op.AssignInplace);
                    Visit(kids[1]);
                    return;
                case Op.Function when node.Value >= FirstArrayFunction && node.Value < Functions.Length:
                    Add(readVariables, Block(kids));
                    byNumber.Add(ExpressionKind.Variable);
                    break;
                case Op.Function when node.Value == ItemFunction:
                    Add(readItems, Indexed(kids[0], ExpressionKind.Item));
                    break;
                case Op.Function when node.Value == EventFunction:
                    Add(readEvents, Constants(kids[0]));
                    break;
                case Op.Function when node.Value == ActorFunction:
                    Add(readActors, Indexed(kids[0], ExpressionKind.Actor));
                    break;
            }
            foreach (var kid in kids) Visit(kid);
        }

        private void VisitTarget(Node target, bool alsoRead)
        {
            var ids = Indexed(target.Kids[0], target.Op == Op.Switch ? ExpressionKind.Switch : ExpressionKind.Variable);
            switch (target.Op)
            {
                case Op.Var:
                    Add(writeVariables, ids);
                    if (alsoRead) Add(readVariables, ids);
                    break;
                case Op.Switch:
                    Add(writeSwitches, ids);
                    if (alsoRead) Add(readSwitches, ids);
                    break;
                default:
                    Add(readVariables, ids);
                    byNumber.Add(target.Op == Op.VarIndirect ? ExpressionKind.Variable : ExpressionKind.Switch);
                    break;
            }
            Visit(target.Kids[0]);
        }

        private int[]? Indexed(Node index, ExpressionKind kind)
        {
            if (!IsPlain(index)) byNumber.Add(kind);
            return Constants(index);
        }

        private static void Add(SortedSet<int> set, int[]? ids)
        {
            if (ids is null) return;
            foreach (int id in ids)
                if (id >= 1) set.Add(id);
        }

        private static int[]? Block(Node[] kids)
        {
            if (Constants(kids[0]) is not [int first] || Constants(kids[1]) is not [int length]) return null;
            return length is >= 1 and <= MaxRange ? Enumerable.Range(0, length).Select(i => (long)first + i).Where(id => id <= int.MaxValue).Select(id => (int)id).ToArray() : null;
        }

        private static int[]? Constants(Node node)
        {
            switch (node.Op)
            {
                case var literal when IsLiteral(literal):
                    return [node.Value];
                case Op.Array:
                    var parts = node.Kids.Select(Constants).ToList();
                    return parts.Any(part => part is null) ? null : parts.SelectMany(part => part!).ToArray();
                case Op.Range:
                    if (Constants(node.Kids[0]) is not [int first] || Constants(node.Kids[1]) is not [int last]) return null;
                    long count = Math.Abs((long)last - first) + 1;
                    if (count > MaxRange) return null;
                    return Enumerable.Range(0, (int)count).Select(i => first <= last ? first + i : first - i).ToArray();
                default:
                    return null;
            }
        }
    }
}
