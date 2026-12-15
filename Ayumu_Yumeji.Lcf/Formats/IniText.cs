using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed class IniText
{
    private static readonly byte[] CrLf = "\r\n"u8.ToArray(), Lf = "\n"u8.ToArray();

    private readonly List<byte[]> _lines = [];

    public static IniText Of(byte[] bytes)
    {
        var ini = new IniText();
        for (int start = 0; start < bytes.Length;)
        {
            int end = Array.IndexOf(bytes, (byte)'\n', start);
            int next = end < 0 ? bytes.Length : end + 1;
            ini._lines.Add(bytes[start..next]);
            start = next;
        }
        return ini;
    }

    public byte[] ToBytes() => [.. _lines.SelectMany(line => line)];

    public string? Get(string section, string key, Encoding encoding)
    {
        string? found = null;
        string current = "";
        foreach (byte[] line in _lines)
        {
            if (Heading(line) is { } name) current = name;
            else if (current.Equals(section, StringComparison.OrdinalIgnoreCase) && KeyOf(line) is { } named && named.Equals(key, StringComparison.OrdinalIgnoreCase))
                found = encoding.GetString(line, Assign(line) + 1, Body(line).Length - Assign(line) - 1).Trim();
        }
        return found;
    }

    public void Set(string section, string key, ReadOnlySpan<byte> value)
    {
        string current = "";
        int heading = -1, last = -1, at = -1;
        for (int i = 0; i < _lines.Count; i++)
        {
            if (Heading(_lines[i]) is { } name)
            {
                current = name;
                if (heading < 0 && current.Equals(section, StringComparison.OrdinalIgnoreCase)) heading = last = i;
                continue;
            }
            if (!current.Equals(section, StringComparison.OrdinalIgnoreCase)) continue;
            if (KeyOf(_lines[i]) is not { } named) continue;
            last = i;
            if (named.Equals(key, StringComparison.OrdinalIgnoreCase)) at = i;
        }
        if (at >= 0)
        {
            byte[] line = _lines[at];
            _lines[at] = [.. line[..(Assign(line) + 1)], .. value, .. line[Body(line).Length..]];
            return;
        }
        byte[] ending = Ending();
        if (heading < 0)
        {
            Terminate(_lines.Count - 1, ending);
            _lines.Add([.. "["u8, .. Encoding.ASCII.GetBytes(section), .. "]"u8, .. ending]);
            last = _lines.Count - 1;
        }
        else Terminate(last, ending);
        _lines.Insert(last + 1, [.. Encoding.ASCII.GetBytes(key), .. "="u8, .. value, .. ending]);
    }

    private void Terminate(int at, byte[] ending)
    {
        if (at >= 0 && _lines[at][^1] != (byte)'\n') _lines[at] = [.. _lines[at], .. ending];
    }

    private byte[] Ending()
    {
        var first = _lines.FirstOrDefault(line => line[^1] == (byte)'\n');
        return first == null || first.Length > 1 && first[^2] == (byte)'\r' ? CrLf : Lf;
    }

    private static ReadOnlySpan<byte> Body(byte[] line) => ((ReadOnlySpan<byte>)line).TrimEnd("\r\n"u8);

    private static string? Heading(byte[] line)
    {
        var text = Body(line).Trim((byte)' ');
        return text.Length > 1 && text[0] == (byte)'[' && text.IndexOf((byte)']') is >= 0 and var close ? Encoding.Latin1.GetString(text[1..close]).Trim() : null;
    }

    private static int Assign(byte[] line)
    {
        var text = Body(line);
        int eq = text.IndexOf((byte)'=');
        return eq > 0 && text.TrimStart((byte)' ')[0] is not ((byte)';' or (byte)'#') ? eq : -1;
    }

    private static string? KeyOf(byte[] line) => Assign(line) is >= 0 and var eq ? Encoding.Latin1.GetString(line, 0, eq).Trim() : null;
}
