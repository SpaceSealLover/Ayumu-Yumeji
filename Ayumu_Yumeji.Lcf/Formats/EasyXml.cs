using System.Buffers.Binary;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public enum LcfPart
{
    Database,
    Tree,
    Map,
}

public static partial class EasyXml
{
    private sealed class XField
    {
        public int Id;
        public string Name = "";
        public char Kind;
        public string Of = "";
        public int Def, Def3;
        public int[] DefList = [];
        public string DefText = "";
        public bool Persist, Only2003;
        public int SizeId;
        public bool SizeCounts, SizePersist;
        public int Index;
    }

    private sealed class XStruct(string name)
    {
        public string Name { get; } = name;
        public XField[] Fields = [];
        public bool HasId;
        public readonly Dictionary<int, int> ById = [];
        public readonly Dictionary<string, int> ByName = [];
    }

    private sealed class XFlags(string name, string[] names, bool[] only2003)
    {
        public string Name { get; } = name;
        public string[] Names { get; } = names;
        public bool[] Only2003 { get; } = only2003;
    }

    private static readonly Dictionary<string, XStruct> Structs = [];
    private static readonly Dictionary<string, XFlags> FlagSets = [];

    static EasyXml()
    {
        XStruct? open = null;
        var fields = new List<XField>();
        string? flagsName = null;
        var flagNames = new List<string>();
        var flagOnly = new List<bool>();
        void Close()
        {
            if (open != null)
            {
                open.Fields = [.. fields];
                for (int i = 0; i < open.Fields.Length; i++)
                {
                    open.Fields[i].Index = i;
                    open.ById[open.Fields[i].Id] = i;
                    open.ByName[open.Fields[i].Name] = i;
                }
            }
            if (flagsName != null) FlagSets[flagsName] = new XFlags(flagsName, [.. flagNames], [.. flagOnly]);
            (open, flagsName) = (null, null);
            fields.Clear();
            flagNames.Clear();
            flagOnly.Clear();
        }
        foreach (string raw in Data.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            if (line[0] == '#')
            {
                Close();
                open = Structs[line[1..]] = new XStruct(line[1..]);
                continue;
            }
            if (line[0] == '&')
            {
                Close();
                flagsName = line[1..];
                continue;
            }
            string[] p = line.Split('|');
            if (flagsName != null)
            {
                flagNames.Add(p[0]);
                flagOnly.Add(p[1] == "1");
                continue;
            }
            char kind = p[2][0];
            var f = new XField
            {
                Id = int.Parse(p[0]), Name = p[1], Kind = kind, Of = p[3], Persist = p[6] == "1", Only2003 = p[7] == "1",
                SizeId = p[8].Length > 0 ? int.Parse(p[8]) : 0, SizeCounts = p[9] == "1", SizePersist = p[10] == "1",
            };
            if (kind == 'V') f.DefList = p[4].Length == 0 ? [] : [.. p[4].Split(',').Select(int.Parse)];
            else if (kind == 'T') f.DefText = p[4];
            else if (kind is 'I' or 'B') (f.Def, f.Def3) = (int.Parse(p[4]), int.Parse(p[5]));
            fields.Add(f);
        }
        Close();
        foreach (var s in Structs.Values)
            foreach (var f in s.Fields)
                if (f.Kind == 'A') Structs[f.Of].HasId = true;
        Structs["MapInfo"].HasId = true;
    }

    private sealed class SV(XStruct def)
    {
        public XStruct Def { get; } = def;
        public int Id;
        public readonly object?[] V = new object?[def.Fields.Length];
        public object? this[string name] => V[Def.ByName[name]];
    }

    private sealed record XCommand(int Code, int Indent, string Text, int[] Args);

    private sealed record XMove(int Code, string Text, int A, int B, int C);

    private sealed class TreeV
    {
        public List<SV> Maps = [];
        public int[] Order = [];
        public int Active;
        public SV Start = null!;
    }

    private const int MoveSwitchOn = 32, MoveSwitchOff = 33, MoveChangeGraphic = 34, MovePlaySound = 35;

    private const int SystemField = 0x16, EngineField = 0x0A;

    public static bool IsDatabase2003(byte[] lcf)
    {
        int pos = 0;
        LcfIO.ReadHeader(lcf, ref pos);
        var top = LcfIO.ReadStruct(lcf, ref pos);
        return LcfIO.ReadStruct(top.Get(SystemField)).Int(EngineField) == 2003;
    }

    private static bool PersistsWhenDefault(XField f, XStruct s, bool k3)
    {
        // Terms 1 and 3 only exist in RPG Maker 2000.
        if (s.Name == "Terms" && k3 && f.Id is 1 or 3) return false;
        if (s.Name == "Database" && f.Name == "version") return k3;
        return f.Persist;
    }

    private static readonly Dictionary<(string, bool), SV> DefaultStructs = [];

    private static SV NewStruct(XStruct def, bool k3)
    {
        var v = new SV(def);
        foreach (var f in def.Fields) v.V[f.Index] = Default(f, k3);
        if (def.Name == "Actor") PadParameters(v, k3);
        return v;
    }

    private static SV DefaultStruct(XStruct def, bool k3)
    {
        lock (DefaultStructs)
        {
            if (!DefaultStructs.TryGetValue((def.Name, k3), out var v)) DefaultStructs[(def.Name, k3)] = v = NewStruct(def, k3);
            return v;
        }
    }

    private static object? Default(XField f, bool k3) => f.Kind switch
    {
        'I' or 'B' => k3 ? f.Def3 : f.Def,
        'T' => f.DefText,
        'S' => NewStruct(Structs[f.Of], k3),
        'A' => new List<SV>(),
        'V' => f.DefList,
        'C' => new List<XCommand>(),
        'M' => new List<XMove>(),
        'F' => new bool[FlagSets[f.Of].Names.Length],
        'P' => new int[6][] { [], [], [], [], [], [] },
        'Q' => new int[5],
        'R' => new int[4],
        _ => null,
    };

    private static void PadParameters(SV actor, bool k3)
    {
        int index = actor.Def.ByName["parameters"];
        var lists = (int[][])actor.V[index]!;
        int length = k3 ? 99 : 50;
        int[] fill = [1, 0, 1, 1, 1, 1];
        var padded = new int[6][];
        for (int i = 0; i < 6; i++)
        {
            padded[i] = lists[i].Length >= length ? lists[i] : [.. lists[i], .. Enumerable.Repeat(fill[i], length - lists[i].Length)];
        }
        actor.V[index] = padded;
    }

    private static bool Same(XField f, object? a, object? b)
    {
        switch (f.Kind)
        {
            case 'I' or 'B': return (int)a! == (int)b!;
            case 'T': return (string)a! == (string)b!;
            case 'S': return SameStruct((SV)a!, (SV)b!);
            case 'A':
                var (la, lb) = ((List<SV>)a!, (List<SV>)b!);
                return la.Count == lb.Count && la.Zip(lb).All(p => p.First.Id == p.Second.Id && SameStruct(p.First, p.Second));
            case 'V': return ((int[])a!).AsSpan().SequenceEqual((int[])b!);
            case 'F': return ((bool[])a!).AsSpan().SequenceEqual((bool[])b!);
            case 'Q' or 'R': return ((int[])a!).AsSpan().SequenceEqual((int[])b!);
            case 'P': return ((int[][])a!).Zip((int[][])b!).All(p => p.First.AsSpan().SequenceEqual(p.Second));
            case 'C':
                var (ca, cb) = ((List<XCommand>)a!, (List<XCommand>)b!);
                return ca.Count == cb.Count && ca.Zip(cb).All(p => p.First.Code == p.Second.Code && p.First.Indent == p.Second.Indent &&
                                                                    p.First.Text == p.Second.Text && p.First.Args.AsSpan().SequenceEqual(p.Second.Args));
            case 'M': return ((List<XMove>)a!).SequenceEqual((List<XMove>)b!);
            default: return true;
        }
    }

    private static bool SameStruct(SV a, SV b)
    {
        foreach (var f in a.Def.Fields)
            if (!Same(f, a.V[f.Index], b.V[f.Index])) return false;
        return true;
    }

    private const char RawMark = '\uF8FF', RawByte = '\uF700';

    private static string Decode(Encoding enc, ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty) return "";
        string text = enc.GetString(bytes);
        if (!Ascii.IsValid(bytes) && !Encode(enc, text).AsSpan().SequenceEqual(bytes))
        {
            var sb = new StringBuilder(bytes.Length + 1).Append(RawMark);
            foreach (byte b in bytes) sb.Append((char)(RawByte + b));
            return sb.ToString();
        }
        return text;
    }

    private static byte[] Encode(Encoding enc, string text)
    {
        if (text.Length > 0 && text[0] == RawMark && text.AsSpan(1).IndexOfAnyExceptInRange(RawByte, (char)(RawByte + 255)) < 0)
            return [.. text.Skip(1).Select(c => (byte)(c - RawByte))];
        return enc.GetBytes(text);
    }

    private static SV ReadStruct(XStruct def, ReadOnlySpan<byte> data, ref int pos, bool k3, Encoding enc, List<string>? notes)
    {
        var v = NewStruct(def, k3);
        while (pos < data.Length)
        {
            int id = Ber.Read(data, ref pos);
            if (id == 0) break;
            int length = Ber.Read(data, ref pos);
            if (length < 0 || pos + length > data.Length) throw new InvalidDataException($"Field {id} of {def.Name} runs past the end of its data.");
            var chunk = data.Slice(pos, length);
            pos += length;
            if (def.ById.TryGetValue(id, out int at)) v.V[at] = ReadValue(def.Fields[at], chunk, k3, enc, notes);
            else if (!def.Fields.Any(f => f.SizeId == id)) notes?.Add($"{def.Name} field 0x{id:X2}, {length} bytes, is not one liblcf knows");
        }
        if (def.Name == "Actor") PadParameters(v, k3);
        return v;
    }

    private static object? ReadValue(XField f, ReadOnlySpan<byte> d, bool k3, Encoding enc, List<string>? notes)
    {
        switch (f.Kind)
        {
            case 'I': return d.Length == 0 ? 0 : Ber.ReadInt(d);
            case 'B': return d.Length > 0 && Ber.ReadInt(d) > 0 ? 1 : 0;
            case 'T': return Decode(enc, d);
            case 'S':
                int p = 0;
                return ReadStruct(Structs[f.Of], d, ref p, k3, enc, notes);
            case 'A':
                var list = new List<SV>();
                int at = 0;
                int count = d.Length == 0 ? 0 : Ber.Read(d, ref at);
                for (int i = 0; i < count && at < d.Length; i++)
                {
                    int id = Ber.Read(d, ref at);
                    var item = ReadStruct(Structs[f.Of], d, ref at, k3, enc, notes);
                    item.Id = id;
                    list.Add(item);
                }
                return list;
            case 'V':
                var numbers = new int[f.Of is "u8" or "b" ? d.Length : f.Of == "i16" ? d.Length / 2 : d.Length / 4];
                for (int i = 0; i < numbers.Length; i++)
                    numbers[i] = f.Of switch
                    {
                        "u8" => d[i],
                        "b" => d[i] > 0 ? 1 : 0,
                        "i16" => BinaryPrimitives.ReadInt16LittleEndian(d[(i * 2)..]),
                        _ => BinaryPrimitives.ReadInt32LittleEndian(d[(i * 4)..]),
                    };
                return numbers;
            case 'C': return ReadCommands(d, enc);
            case 'M': return ReadMoves(d, enc);
            case 'F':
                var flags = new bool[FlagSets[f.Of].Names.Length];
                int bit = 0, index = 0;
                for (int i = 0; i < flags.Length && d.Length > 0; i++)
                {
                    if (bit == 8)
                    {
                        if (++index >= d.Length) break;
                        bit = 0;
                    }
                    flags[i] = (d[index] >> bit++ & 1) != 0;
                }
                return flags;
            case 'P':
                var lists = new int[6][];
                int n = d.Length / 12;
                for (int i = 0; i < 6; i++)
                {
                    lists[i] = new int[n];
                    for (int j = 0; j < n; j++) lists[i][j] = BinaryPrimitives.ReadInt16LittleEndian(d[((i * n + j) * 2)..]);
                }
                return lists;
            case 'Q':
                var worn = new int[5];
                if (d.Length == 10)
                    for (int i = 0; i < 5; i++) worn[i] = BinaryPrimitives.ReadInt16LittleEndian(d[(i * 2)..]);
                return worn;
            case 'R':
                var sides = new int[4];
                if (d.Length == 16)
                    for (int i = 0; i < 4; i++) sides[i] = BinaryPrimitives.ReadInt32LittleEndian(d[(i * 4)..]);
                return sides;
            default: return null;
        }
    }

    private static List<XCommand> ReadCommands(ReadOnlySpan<byte> d, Encoding enc)
    {
        var list = new List<XCommand>();
        int pos = 0;
        while (pos < d.Length)
        {
            int code = Ber.Read(d, ref pos);
            if (code == 0) break;
            int indent = Ber.Read(d, ref pos);
            int length = Ber.Read(d, ref pos);
            if (length < 0 || pos + length > d.Length) break;
            string text = Decode(enc, d.Slice(pos, length));
            pos += length;
            int count = Ber.Read(d, ref pos);
            if (count < 0 || count > d.Length - pos) break;
            var args = new int[count];
            for (int i = 0; i < count; i++) args[i] = Ber.Read(d, ref pos);
            list.Add(new XCommand(code, indent, text, args));
        }
        return list;
    }

    private static List<XMove> ReadMoves(ReadOnlySpan<byte> d, Encoding enc)
    {
        var list = new List<XMove>();
        int pos = 0;
        while (pos < d.Length)
        {
            int code = Ber.Read(d, ref pos);
            string text = "";
            int a = 0, b = 0, c = 0;
            switch (code)
            {
                case MoveSwitchOn or MoveSwitchOff:
                    a = Ber.Read(d, ref pos);
                    break;
                case MoveChangeGraphic or MovePlaySound:
                    int length = Ber.Read(d, ref pos);
                    text = Decode(enc, d.Slice(pos, length));
                    pos += length;
                    a = Ber.Read(d, ref pos);
                    if (code == MovePlaySound) (b, c) = (Ber.Read(d, ref pos), Ber.Read(d, ref pos));
                    break;
            }
            list.Add(new XMove(code, text, a, b, c));
        }
        return list;
    }

    private static void WriteStruct(XStruct def, SV v, Stream to, bool k3, Encoding enc, bool terminate = true)
    {
        var reference = DefaultStruct(def, k3);
        foreach (var f in def.Fields)
        {
            object? value = v.V[f.Index];
            bool isDefault = Same(f, value, reference.V[f.Index]);
            if (f.Only2003 && !k3 && isDefault) continue;
            if (f.SizeId != 0)
            {
                int items = f.Kind switch { 'V' => ((int[])value!).Length, 'C' => ((List<XCommand>)value!).Count, _ => ((List<XMove>)value!).Count };
                int itemsDefault = f.Kind == 'V' ? ((int[])reference.V[f.Index]!).Length : 0;
                if (f.SizePersist || items != itemsDefault)
                {
                    int size = f.SizeCounts ? items : Bytes(f, value, k3, enc).Length;
                    Ber.Write(to, f.SizeId);
                    Ber.Write(to, Ber.Bytes(size).Length);
                    Ber.Write(to, size);
                }
            }
            if (isDefault && !PersistsWhenDefault(f, def, k3)) continue;
            byte[] data = Bytes(f, value, k3, enc);
            Ber.Write(to, f.Id);
            if (def.Name == "Database" && f.Name == "version" && (int)value! == 0) data = [];
            Ber.Write(to, data.Length);
            to.Write(data);
        }
        if (terminate) to.WriteByte(0);
    }

    private static byte[] Bytes(XField f, object? value, bool k3, Encoding enc)
    {
        using var ms = new MemoryStream();
        switch (f.Kind)
        {
            case 'I' or 'B':
                Ber.Write(ms, (int)value!);
                break;
            case 'T':
                ms.Write(Encode(enc, (string)value!));
                break;
            case 'S':
                WriteStruct(Structs[f.Of], (SV)value!, ms, k3, enc);
                break;
            case 'A':
                var list = (List<SV>)value!;
                Ber.Write(ms, list.Count);
                foreach (var item in list)
                {
                    Ber.Write(ms, item.Id);
                    WriteStruct(item.Def, item, ms, k3, enc);
                }
                break;
            case 'V':
                foreach (int x in (int[])value!)
                {
                    if (f.Of is "u8" or "b") ms.WriteByte(unchecked((byte)x));
                    else if (f.Of == "i16") ms.Write(LcfIO.NumberBytes<short>([unchecked((short)x)]));
                    else ms.Write(LcfIO.NumberBytes<int>([x]));
                }
                break;
            case 'C':
                foreach (var c in (List<XCommand>)value!)
                {
                    Ber.Write(ms, c.Code);
                    Ber.Write(ms, c.Indent);
                    byte[] text = Encode(enc, c.Text);
                    Ber.Write(ms, text.Length);
                    ms.Write(text);
                    Ber.Write(ms, c.Args.Length);
                    foreach (int a in c.Args) Ber.Write(ms, a);
                }
                for (int i = 0; i < 4; i++) ms.WriteByte(0);
                break;
            case 'M':
                foreach (var m in (List<XMove>)value!)
                {
                    Ber.Write(ms, m.Code);
                    if (m.Code is MoveSwitchOn or MoveSwitchOff) Ber.Write(ms, m.A);
                    else if (m.Code is MoveChangeGraphic or MovePlaySound)
                    {
                        byte[] text = Encode(enc, m.Text);
                        Ber.Write(ms, text.Length);
                        ms.Write(text);
                        Ber.Write(ms, m.A);
                        if (m.Code == MovePlaySound)
                        {
                            Ber.Write(ms, m.B);
                            Ber.Write(ms, m.C);
                        }
                    }
                }
                break;
            case 'F':
                var set = FlagSets[f.Of];
                var flags = (bool[])value!;
                int bit = 0;
                byte b = 0;
                for (int i = 0; i < flags.Length; i++)
                {
                    if (set.Only2003[i] && !k3) continue;
                    if (flags[i]) b |= (byte)(1 << bit);
                    if (++bit == 8)
                    {
                        ms.WriteByte(b);
                        (bit, b) = (0, 0);
                    }
                }
                if (bit != 0) ms.WriteByte(b);
                break;
            case 'P':
                foreach (var list6 in (int[][])value!)
                    ms.Write(LcfIO.NumberBytes<short>([.. list6.Select(x => unchecked((short)x))]));
                break;
            case 'Q':
                ms.Write(LcfIO.NumberBytes<short>([.. ((int[])value!).Select(x => unchecked((short)x))]));
                break;
            case 'R':
                ms.Write(LcfIO.NumberBytes<int>((int[])value!));
                break;
        }
        return ms.ToArray();
    }

    private static TreeV ReadTree(byte[] lcf, bool k3, Encoding enc, List<string>? notes)
    {
        int pos = 0;
        string header = LcfIO.ReadHeader(lcf, ref pos);
        if (header != "LcfMapTree") throw new InvalidDataException("The file is not a map tree.");
        var tree = new TreeV();
        ReadOnlySpan<byte> data = lcf;
        int count = Ber.Read(data, ref pos);
        var info = Structs["MapInfo"];
        for (int i = 0; i < count && pos < data.Length; i++)
        {
            int id = Ber.Read(data, ref pos);
            var map = ReadStruct(info, data, ref pos, k3, enc, notes);
            map.Id = id;
            tree.Maps.Add(map);
        }
        int orders = pos < data.Length ? Ber.Read(data, ref pos) : 0;
        var order = new List<int>();
        for (int i = 0; i < orders && pos < data.Length; i++) order.Add(Ber.Read(data, ref pos));
        tree.Order = [.. order];
        tree.Active = pos < data.Length ? Ber.Read(data, ref pos) : 0;
        tree.Start = pos < data.Length ? ReadStruct(Structs["Start"], data, ref pos, k3, enc, notes) : NewStruct(Structs["Start"], k3);
        return tree;
    }

    private static byte[] WriteTree(TreeV tree, bool k3, Encoding enc)
    {
        using var ms = new MemoryStream();
        LcfIO.WriteHeader(ms, "LcfMapTree");
        Ber.Write(ms, tree.Maps.Count);
        foreach (var map in tree.Maps)
        {
            Ber.Write(ms, map.Id);
            WriteStruct(map.Def, map, ms, k3, enc);
        }
        Ber.Write(ms, tree.Order.Length);
        foreach (int id in tree.Order) Ber.Write(ms, id);
        Ber.Write(ms, tree.Active);
        WriteStruct(tree.Start.Def, tree.Start, ms, k3, enc);
        return ms.ToArray();
    }

    private static string HeaderOf(LcfPart part) => part switch { LcfPart.Database => "LcfDataBase", LcfPart.Tree => "LcfMapTree", _ => "LcfMapUnit" };

    public static string ToXml(LcfPart part, byte[] lcf, Encoding encoding, bool is2003, List<string>? notes = null)
    {
        if (part == LcfPart.Tree) return WriteXml(ReadTree(lcf, is2003, encoding, notes), is2003);
        int pos = 0;
        string header = LcfIO.ReadHeader(lcf, ref pos);
        if (header != HeaderOf(part)) throw new InvalidDataException($"The file does not start with {HeaderOf(part)}.");
        bool k3 = part == LcfPart.Database ? IsDatabase2003(lcf) : is2003;
        var root = ReadStruct(Structs[part == LcfPart.Database ? "Database" : "Map"], lcf, ref pos, k3, encoding, notes);
        if (part == LcfPart.Database) SetupActors(root, k3);
        return WriteXml(part, root, k3);
    }

    private static void SetupActors(SV db, bool k3)
    {
        foreach (var actor in (List<SV>)db["actors"]!) PadParameters(actor, k3);
    }

    public static byte[] ToLcf(LcfPart part, string xml, Encoding encoding, bool is2003)
    {
        var root = ParseXml(xml);
        if (part == LcfPart.Tree)
        {
            var tree = ReadTreeXml(root, is2003);
            return WriteTree(tree, is2003, encoding);
        }
        var def = Structs[part == LcfPart.Database ? "Database" : "Map"];
        var node = Child(root, def.Name) ?? throw new InvalidDataException($"The XML has no {def.Name} element.");
        bool k3 = part == LcfPart.Database ? DatabaseIs2003(node) : is2003;
        var v = ReadNode(def, node, k3);
        if (part == LcfPart.Database) SetupActors(v, k3);
        using var ms = new MemoryStream();
        LcfIO.WriteHeader(ms, HeaderOf(part));
        WriteStruct(def, v, ms, k3, encoding, terminate: part == LcfPart.Map);
        return ms.ToArray();
    }

    private static bool DatabaseIs2003(XNode database)
    {
        var id = Child(Child(Child(database, "system"), "System"), "ldb_id");
        return id != null && ParseInt(id.Text) == 2003;
    }
}
