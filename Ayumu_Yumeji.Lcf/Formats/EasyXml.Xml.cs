using System.Globalization;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public static partial class EasyXml
{
    private sealed class XmlOut
    {
        public readonly StringBuilder Text = new("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
        private int _indent;
        private bool _atStart = true;

        private void NewLine()
        {
            if (_atStart) return;
            Text.Append('\n');
            _atStart = true;
        }

        private void Indent()
        {
            if (!_atStart) return;
            Text.Append(' ', _indent);
            _atStart = false;
        }

        public void Begin(string name, int? id = null)
        {
            NewLine();
            Indent();
            Text.Append('<').Append(name);
            if (id != null) Text.Append(" id=\"").Append(id.Value.ToString("0000", CultureInfo.InvariantCulture)).Append('"');
            Text.Append('>');
            _indent++;
        }

        public void End(string name)
        {
            _indent--;
            Indent();
            Text.Append("</").Append(name).Append('>');
            NewLine();
        }

        public void Raw(string value)
        {
            Indent();
            Text.Append(value);
        }

        public void Str(string value)
        {
            Indent();
            foreach (char c in value)
            {
                switch (c)
                {
                    case '<': Text.Append("&lt;"); break;
                    case '>': Text.Append("&gt;"); break;
                    case '&': Text.Append("&amp;"); break;
                    case '\n' or '\r' or '\t': Text.Append(c); break;
                    case < ' ': Text.Append("&#x").Append((0xE000 + c).ToString("x4", CultureInfo.InvariantCulture)).Append(';'); break;
                    default: Text.Append(c); break;
                }
            }
        }

        public void Node(string name, string value)
        {
            Begin(name);
            Raw(value);
            End(name);
        }

        public void Node(string name, int value) => Node(name, value.ToString(CultureInfo.InvariantCulture));
    }

    private static string Join(IEnumerable<int> values) => string.Join(' ', values.Select(v => v.ToString(CultureInfo.InvariantCulture)));

    private static string YesNo(bool on) => on ? "T" : "F";

    private static string WriteXml(LcfPart part, SV root, bool k3)
    {
        var w = new XmlOut();
        string name = part == LcfPart.Database ? "LDB" : "LMU";
        w.Begin(name);
        WriteStructXml(w, root, k3);
        w.End(name);
        return w.Text.ToString();
    }

    private static string WriteXml(TreeV tree, bool k3)
    {
        var w = new XmlOut();
        w.Begin("LMT");
        w.Begin("TreeMap");
        w.Begin("maps");
        foreach (var map in tree.Maps) WriteStructXml(w, map, k3);
        w.End("maps");
        w.Begin("tree_order");
        w.Raw(Join(tree.Order));
        w.End("tree_order");
        w.Node("active_node", tree.Active);
        w.Begin("start");
        WriteStructXml(w, tree.Start, k3);
        w.End("start");
        w.End("TreeMap");
        w.End("LMT");
        return w.Text.ToString();
    }

    private static void WriteStructXml(XmlOut w, SV s, bool k3)
    {
        w.Begin(s.Def.Name, s.Def.HasId ? s.Id : null);
        foreach (var f in s.Def.Fields)
        {
            if (f.Kind == 'X') continue;
            w.Begin(f.Name);
            WriteFieldXml(w, f, s.V[f.Index], k3);
            w.End(f.Name);
        }
        w.End(s.Def.Name);
    }

    private static void WriteFieldXml(XmlOut w, XField f, object? value, bool k3)
    {
        switch (f.Kind)
        {
            case 'I': w.Raw(((int)value!).ToString(CultureInfo.InvariantCulture)); break;
            case 'B': w.Raw(YesNo((int)value! != 0)); break;
            case 'T': w.Str((string)value!); break;
            case 'S': WriteStructXml(w, (SV)value!, k3); break;
            case 'A':
                foreach (var item in (List<SV>)value!) WriteStructXml(w, item, k3);
                break;
            case 'V':
                var numbers = (int[])value!;
                w.Raw(f.Of switch
                {
                    "b" => string.Join(' ', numbers.Select(n => YesNo(n != 0))),
                    "u32" => string.Join(' ', numbers.Select(n => ((uint)n).ToString(CultureInfo.InvariantCulture))),
                    _ => Join(numbers),
                });
                break;
            case 'C':
                foreach (var c in (List<XCommand>)value!)
                {
                    w.Begin("EventCommand");
                    w.Node("code", c.Code);
                    w.Node("indent", c.Indent);
                    w.Begin("string");
                    w.Str(c.Text);
                    w.End("string");
                    w.Node("parameters", Join(c.Args));
                    w.End("EventCommand");
                }
                break;
            case 'M':
                foreach (var m in (List<XMove>)value!)
                {
                    w.Begin("MoveCommand");
                    w.Node("command_id", m.Code);
                    if (m.Code is MoveSwitchOn or MoveSwitchOff) w.Node("parameter_a", m.A);
                    else if (m.Code is MoveChangeGraphic or MovePlaySound)
                    {
                        w.Begin("parameter_string");
                        w.Str(m.Text);
                        w.End("parameter_string");
                        w.Node("parameter_a", m.A);
                        if (m.Code == MovePlaySound)
                        {
                            w.Node("parameter_b", m.B);
                            w.Node("parameter_c", m.C);
                        }
                    }
                    w.End("MoveCommand");
                }
                break;
            case 'F':
                var set = FlagSets[f.Of];
                var flags = (bool[])value!;
                w.Begin(set.Name);
                for (int i = 0; i < flags.Length; i++)
                    if (k3 || !set.Only2003[i]) w.Node(set.Names[i], YesNo(flags[i]));
                w.End(set.Name);
                break;
            case 'P':
                w.Begin("Parameters");
                var lists = (int[][])value!;
                for (int i = 0; i < 6; i++) w.Node(ParameterNames[i], Join(lists[i]));
                w.End("Parameters");
                break;
            case 'Q':
                w.Begin("Equipment");
                var worn = (int[])value!;
                for (int i = 0; i < 5; i++) w.Node(EquipmentNames[i], worn[i]);
                w.End("Equipment");
                break;
            case 'R':
                w.Begin("Rect");
                var sides = (int[])value!;
                for (int i = 0; i < 4; i++) w.Node(RectNames[i], sides[i]);
                w.End("Rect");
                break;
        }
    }

    private static readonly string[] ParameterNames = ["maxhp", "maxsp", "attack", "defense", "spirit", "agility"];
    private static readonly string[] EquipmentNames = ["weapon_id", "shield_id", "armor_id", "helmet_id", "accessory_id"];
    private static readonly string[] RectNames = ["l", "t", "r", "b"];

    private sealed class XNode
    {
        public string Name = "";
        public int Id;
        public readonly StringBuilder Content = new();
        public readonly List<XNode> Kids = [];
        public string Text => Content.ToString();
    }

    private static XNode? Child(XNode? node, string name) => node?.Kids.FirstOrDefault(k => k.Name == name);

    private static XNode ParseXml(string s)
    {
        var stack = new Stack<XNode>();
        XNode? root = null;
        int i = 0;
        if (s.Length > 0 && s[0] == '\uFEFF') i = 1;
        while (i < s.Length)
        {
            if (s[i] != '<')
            {
                int end = s.IndexOf('<', i);
                if (end < 0) end = s.Length;
                if (stack.Count > 0) Unescape(s.AsSpan(i, end - i), stack.Peek().Content);
                i = end;
                continue;
            }
            if (string.CompareOrdinal(s, i, "<?", 0, 2) == 0) i = Skip(s, i, "?>");
            else if (string.CompareOrdinal(s, i, "<!--", 0, 4) == 0) i = Skip(s, i, "-->");
            else if (string.CompareOrdinal(s, i, "<![CDATA[", 0, 9) == 0)
            {
                int end = s.IndexOf("]]>", i, StringComparison.Ordinal);
                if (end < 0) throw new InvalidDataException("The XML has a CDATA section that never ends.");
                if (stack.Count > 0) stack.Peek().Content.Append(s, i + 9, end - i - 9);
                i = end + 3;
            }
            else if (string.CompareOrdinal(s, i, "<!", 0, 2) == 0) i = Skip(s, i, ">");
            else if (i + 1 < s.Length && s[i + 1] == '/')
            {
                if (stack.Count == 0) throw new InvalidDataException("The XML has an end tag with nothing open.");
                stack.Pop();
                i = Skip(s, i, ">");
            }
            else
            {
                int j = i + 1;
                while (j < s.Length && !char.IsWhiteSpace(s[j]) && s[j] != '/' && s[j] != '>') j++;
                var node = new XNode { Name = s[(i + 1)..j] };
                bool selfClosing = false;
                while (true)
                {
                    while (j < s.Length && char.IsWhiteSpace(s[j])) j++;
                    if (j >= s.Length) throw new InvalidDataException("The XML ends inside a tag.");
                    if (s[j] == '>') break;
                    if (s[j] == '/')
                    {
                        selfClosing = true;
                        j++;
                        continue;
                    }
                    int eq = s.IndexOf('=', j);
                    if (eq < 0) throw new InvalidDataException("The XML has an attribute without a value.");
                    string attribute = s[j..eq].Trim();
                    int open = eq + 1;
                    while (open < s.Length && char.IsWhiteSpace(s[open])) open++;
                    char quote = open < s.Length ? s[open] : '\0';
                    int close = quote is '"' or '\'' ? s.IndexOf(quote, open + 1) : -1;
                    if (close < 0) throw new InvalidDataException("The XML has an attribute without a closing quote.");
                    if (attribute == "id") node.Id = ParseInt(s[(open + 1)..close]);
                    j = close + 1;
                }
                if (stack.Count > 0) stack.Peek().Kids.Add(node);
                else root ??= node;
                if (!selfClosing) stack.Push(node);
                i = j + 1;
            }
        }
        return root ?? throw new InvalidDataException("The XML has no element.");
    }

    private static int Skip(string s, int from, string end)
    {
        int at = s.IndexOf(end, from, StringComparison.Ordinal);
        if (at < 0) throw new InvalidDataException("The XML ends inside a tag.");
        return at + end.Length;
    }

    private static void Unescape(ReadOnlySpan<char> text, StringBuilder into)
    {
        int amp = text.IndexOf('&');
        while (amp >= 0)
        {
            into.Append(text[..amp]);
            int semi = text[amp..].IndexOf(';');
            if (semi < 0) throw new InvalidDataException("The XML has an & that no ; ends.");
            var entity = text.Slice(amp + 1, semi - 1);
            if (entity.SequenceEqual("lt")) into.Append('<');
            else if (entity.SequenceEqual("gt")) into.Append('>');
            else if (entity.SequenceEqual("amp")) into.Append('&');
            else if (entity.SequenceEqual("quot")) into.Append('"');
            else if (entity.SequenceEqual("apos")) into.Append('\'');
            else if (entity.Length > 1 && entity[0] == '#')
            {
                bool hex = entity[1] is 'x' or 'X';
                if (!int.TryParse(entity[(hex ? 2 : 1)..], hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out int code) ||
                    code < 0 || code > 0x10FFFF || code is >= 0xD800 and <= 0xDFFF)
                    throw new InvalidDataException("The XML has a character reference that is not a character.");
                into.Append(char.ConvertFromUtf32(code));
            }
            else throw new InvalidDataException($"The XML has an entity, &{entity}; , that it does not define.");
            text = text[(amp + semi + 1)..];
            amp = text.IndexOf('&');
        }
        into.Append(text);
    }

    private static int ParseInt(string text)
    {
        int i = 0;
        while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
        bool negative = i < text.Length && text[i] == '-';
        if (i < text.Length && text[i] is '-' or '+') i++;
        long value = 0;
        for (; i < text.Length && text[i] is >= '0' and <= '9'; i++) value = unchecked(value * 10 + (text[i] - '0'));
        return unchecked((int)(negative ? -value : value));
    }

    private static string[] Tokens(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private static int[] Numbers(string text, string kind) =>
        [.. Tokens(text).Select(t => kind == "b" ? (t == "T" ? 1 : 0) : ParseInt(t))];

    private static string Restore(string text)
    {
        if (text.AsSpan().IndexOfAnyInRange('\uE000', '\uE03F') < 0) return text;
        var sb = new StringBuilder(text.Length);
        foreach (char c in text) sb.Append(c is >= '\uE000' and <= '\uE03F' ? (char)(c - 0xE000) : c);
        return sb.ToString();
    }

    private static SV ReadNode(XStruct def, XNode node, bool k3)
    {
        var v = NewStruct(def, k3);
        v.Id = node.Id;
        foreach (var kid in node.Kids)
            if (def.ByName.TryGetValue(kid.Name, out int at)) v.V[at] = ReadFieldXml(def.Fields[at], kid, k3, v.V[at]);
        return v;
    }

    private static object? ReadFieldXml(XField f, XNode node, bool k3, object? fallback)
    {
        switch (f.Kind)
        {
            case 'I': return ParseInt(node.Text);
            case 'B': return Tokens(node.Text) is [var first, ..] && first == "T" ? 1 : 0;
            case 'T': return Restore(node.Text);
            case 'S': return Child(node, f.Of) is { } inner ? ReadNode(Structs[f.Of], inner, k3) : fallback;
            case 'A': return node.Kids.Where(k => k.Name == f.Of).Select(k => ReadNode(Structs[f.Of], k, k3)).ToList();
            case 'V': return Numbers(node.Text, f.Of);
            case 'C':
                return node.Kids.Where(k => k.Name == "EventCommand").Select(k => new XCommand(
                    ParseInt(Child(k, "code")?.Text ?? ""), ParseInt(Child(k, "indent")?.Text ?? ""), Restore(Child(k, "string")?.Text ?? ""),
                    Numbers(Child(k, "parameters")?.Text ?? "", "i"))).ToList();
            case 'M':
                return node.Kids.Where(k => k.Name == "MoveCommand").Select(k => new XMove(
                    ParseInt(Child(k, "command_id")?.Text ?? ""), Restore(Child(k, "parameter_string")?.Text ?? ""),
                    ParseInt(Child(k, "parameter_a")?.Text ?? ""), ParseInt(Child(k, "parameter_b")?.Text ?? ""),
                    ParseInt(Child(k, "parameter_c")?.Text ?? ""))).ToList();
            case 'F':
                if (Child(node, f.Of) is not { } flagsNode) return fallback;
                var set = FlagSets[f.Of];
                var flags = new bool[set.Names.Length];
                foreach (var kid in flagsNode.Kids)
                {
                    int at = Array.IndexOf(set.Names, kid.Name);
                    if (at >= 0) flags[at] = Tokens(kid.Text) is [var t, ..] && t == "T";
                }
                return flags;
            case 'P':
                if (Child(node, "Parameters") is not { } parameters) return fallback;
                return ParameterNames.Select(n => Numbers(Child(parameters, n)?.Text ?? "", "i")).ToArray();
            case 'Q':
                if (Child(node, "Equipment") is not { } equipment) return fallback;
                return EquipmentNames.Select(n => ParseInt(Child(equipment, n)?.Text ?? "")).ToArray();
            case 'R':
                if (Child(node, "Rect") is not { } rect) return fallback;
                return RectNames.Select(n => ParseInt(Child(rect, n)?.Text ?? "")).ToArray();
            default: return null;
        }
    }

    private static TreeV ReadTreeXml(XNode root, bool k3)
    {
        var node = Child(root, "TreeMap") ?? throw new InvalidDataException("The XML has no TreeMap element.");
        var tree = new TreeV { Start = NewStruct(Structs["Start"], k3) };
        foreach (var kid in node.Kids)
        {
            switch (kid.Name)
            {
                case "maps":
                    tree.Maps = [.. kid.Kids.Where(k => k.Name == "MapInfo").Select(k => ReadNode(Structs["MapInfo"], k, k3))];
                    break;
                case "tree_order": tree.Order = Numbers(kid.Text, "i"); break;
                case "active_node": tree.Active = ParseInt(kid.Text); break;
                case "start":
                    if (Child(kid, "Start") is { } start) tree.Start = ReadNode(Structs["Start"], start, k3);
                    break;
            }
        }
        return tree;
    }
}
