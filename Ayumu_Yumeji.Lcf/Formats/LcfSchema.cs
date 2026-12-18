using System.Buffers.Binary;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public enum FieldKind
{
    Number,
    Flag,
    Text,
    Choice,
    Reference,
    Struct,
    Records,
    Numbers,
    Bits,
    Commands,
    Parameters,
    Equipment,
    Flags,
    Unknown,
}

public sealed class FieldDef
{
    public int Id { get; init; }
    public string Key { get; init; } = "";
    public string Label { get; init; } = "";
    public FieldKind Kind { get; init; }
    public string Of { get; init; } = "";
    public int Default { get; init; }
    public int Default2003 { get; init; }
    public string DefaultText { get; init; } = "";
    public int CountId { get; init; }
    public bool Only2003 { get; init; }
    public string Index { get; init; } = "";

    public int DefaultFor(bool is2003) => is2003 ? Default2003 : Default;
}

public sealed class StructDef(string name, IReadOnlyList<FieldDef> fields)
{
    public string Name { get; } = name;
    public IReadOnlyList<FieldDef> Fields { get; } = fields;
    private readonly Dictionary<string, FieldDef> _byKey = fields.ToDictionary(f => f.Key);
    private readonly Dictionary<int, FieldDef> _byNumber =
        fields.GroupBy(f => f.Id).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First());

    public FieldDef? Field(string key) => _byKey.GetValueOrDefault(key);

    public FieldDef? Field(int number) => _byNumber.GetValueOrDefault(number);
}

public static partial class LcfSchema
{
    private static readonly Dictionary<string, StructDef> Structs = [];
    private static readonly Dictionary<string, (string Label, bool Only2003)[]> FlagSets = [];
    private static readonly StructDef None = new("", []);

    public static StructDef Struct(string name) => Structs.GetValueOrDefault(name, None);

    public static IReadOnlyList<(string Label, bool Only2003)> Flags(string name) => FlagSets.GetValueOrDefault(name) ?? [];

    static LcfSchema()
    {
        string open = "";
        char kind = ' ';
        var fields = new List<FieldDef>();
        var flags = new List<(string, bool)>();
        void Close()
        {
            if (open.Length == 0) return;
            if (kind == '#') Structs[open] = new StructDef(open, [.. fields]);
            else if (kind == '&') FlagSets[open] = [.. flags];
            fields.Clear();
            flags.Clear();
        }
        foreach (string raw in Data.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            if (line[0] is '#' or '%' or '&')
            {
                Close();
                (kind, open) = (line[0], line[1..]);
                continue;
            }
            if (line[0] == '=') continue;
            if (kind == '%') continue;
            string[] part = line.Split('|');
            if (kind == '&') flags.Add((part[0], part[1] == "1"));
            else
            {
                var what = part[2] switch
                {
                    "I" => FieldKind.Number, "B" => FieldKind.Flag, "T" => FieldKind.Text, "E" => FieldKind.Choice, "R" => FieldKind.Reference,
                    "S" => FieldKind.Struct, "A" => FieldKind.Records, "V" => FieldKind.Numbers, "M" => FieldKind.Bits, "C" => FieldKind.Commands,
                    "P" => FieldKind.Parameters, "Q" => FieldKind.Equipment, "F" => FieldKind.Flags, _ => FieldKind.Unknown,
                };
                bool text = what is FieldKind.Text or FieldKind.Numbers;
                int first = !text && int.TryParse(part[4], out int a) ? a : 0;
                fields.Add(new FieldDef
                {
                    Id = int.Parse(part[0]), Key = part[1], Kind = what, Of = part[3], Default = first,
                    Default2003 = !text && int.TryParse(part[5], out int b) ? b : first, DefaultText = text ? part[4] : "",
                    CountId = int.TryParse(part[6], out int count) ? count : 0, Only2003 = part[7] == "1", Index = part[8], Label = part[9],
                });
            }
        }
        Close();
    }
}

public static class LcfValue
{
    public static int Int(ChunkList c, FieldDef f, bool is2003) => c.Int(f.Id, f.DefaultFor(is2003));

    public static bool IsDefault(FieldDef f, ReadOnlyMemory<byte> data, Encoding encoding, bool is2003) => f.Kind switch
    {
        FieldKind.Number or FieldKind.Flag or FieldKind.Choice or FieldKind.Reference => data.Length > 0 && Ber.ReadInt(data.Span) == f.DefaultFor(is2003),
        FieldKind.Text => encoding.GetString(data.Span) == f.DefaultText,
        _ => false,
    };

    public static void SetInt(ChunkList c, FieldDef f, int value) => c.SetInt(f.Id, value);

    public static void SetText(ChunkList c, FieldDef f, string value, Encoding encoding) => c.Set(f.Id, encoding.GetBytes(value));

    public static int Width(FieldDef f) => f.Of switch { "UInt8" or "Int8" or "Boolean" => 1, "Int16" or "UInt16" => 2, _ => 4 };

    public static int[] Numbers(ChunkList c, FieldDef f)
    {
        if (c.Get(f.Id) is not { } data)
            return f.DefaultText.Length > 2 ? [.. f.DefaultText[1..^1].Split(',').Select(int.Parse)] : [];
        int width = f.Kind == FieldKind.Bits ? 1 : Width(f);
        var bytes = data.Span;
        var values = new int[bytes.Length / width];
        for (int i = 0; i < values.Length; i++)
            values[i] = width switch
            {
                1 => f.Of == "Int8" ? (sbyte)bytes[i] : bytes[i],
                2 => BinaryPrimitives.ReadInt16LittleEndian(bytes[(i * 2)..]),
                _ => BinaryPrimitives.ReadInt32LittleEndian(bytes[(i * 4)..]),
            };
        return values;
    }

    public static void SetNumbers(ChunkList c, FieldDef f, ReadOnlySpan<int> values)
    {
        int width = f.Kind == FieldKind.Bits ? 1 : Width(f);
        var data = new byte[values.Length * width];
        for (int i = 0; i < values.Length; i++)
        {
            if (width == 1) data[i] = unchecked((byte)values[i]);
            else if (width == 2) BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(i * 2), unchecked((short)values[i]));
            else BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(i * 4), values[i]);
        }
        if (f.CountId > 0) c.SetInt(f.CountId, values.Length);
        c.Set(f.Id, data);
    }

    public static void SetCommands(ChunkList c, FieldDef f, EventCommand[] commands)
    {
        if (commands.Length == 0 || commands[^1].Code != Cmd.EmptyLine || commands[^1].Indent != 0)
            commands = [.. commands, new EventCommand(Cmd.EmptyLine, 0, [], [])];
        byte[] list = EventCommand.WriteList(commands);
        if (f.CountId > 0) c.SetInt(f.CountId, list.Length);
        c.Set(f.Id, list);
    }

    public static bool Bit(ChunkList c, FieldDef f, int bit) => c.Get(f.Id) is { } data && bit / 8 < data.Length && (data.Span[bit / 8] >> bit % 8 & 1) != 0;

    public static void SetBit(ChunkList c, FieldDef f, int bit, bool on, int bits)
    {
        var data = new byte[Math.Max((bits + 7) / 8, c.Get(f.Id)?.Length ?? 0)];
        if (c.Get(f.Id) is { } was) was.Span.CopyTo(data);
        if (on) data[bit / 8] |= (byte)(1 << bit % 8);
        else data[bit / 8] &= (byte)~(1 << bit % 8);
        c.Set(f.Id, data);
    }
}
