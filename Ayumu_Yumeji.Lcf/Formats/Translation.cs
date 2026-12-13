using System.Text;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class PoEntry
{
    public List<string> Notes { get; } = [];
    public string? Context { get; init; }
    public string Original { get; init; } = "";
    public string Text { get; private set; } = "";
    public bool Changed { get; private set; }
    internal string Head = "";
    internal string Raw = "";

    public bool Translated => Text.Length > 0;

    public bool Wanted { get; internal set; } = true;

    [GeneratedRegex(@"\\(?:[A-Za-z](?:\[[^\]]*\])?|.)")]
    private static partial Regex ControlCode();

    internal static bool HasText(string original, bool plainNeedsNone)
    {
        foreach (char c in ControlCode().Replace(original, ""))
            if (char.IsLetter(c) && (!plainNeedsNone || c > 0x7F)) return true;
        return false;
    }

    private string _fromFile = "";

    public void SetText(string text)
    {
        if (text == Text) return;
        Text = text;
        Changed = text != _fromFile;
    }

    internal void Loaded(string text) => Text = _fromFile = text;
    internal void Written(string raw) => (Raw, Changed, _fromFile) = (raw, false, Text);

    public (int Event, int Page, int Line) Place
    {
        get
        {
            foreach (string note in Notes)
                if (PlaceNote().Match(note) is { Success: true } m)
                    return (int.Parse(m.Groups[1].Value), m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0,
                            m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0);
            return (0, 0, 0);
        }
    }

    [GeneratedRegex(@"^ID (\d+)(?:, Page (\d+))?(?:, Line (\d+))?")]
    private static partial Regex PlaceNote();
}

public sealed class PoFile
{
    public string Path { get; private set; } = "";
    internal string? Under { get; private set; }
    public List<PoEntry> Entries { get; } = [];
    private string _header = "";
    private string _newline = "\n";
    private Dictionary<string, string>? _lookup;

    public bool Dirty => Entries.Any(e => e.Changed);
    public int Translated => Entries.Count(e => e.Translated);
    public int Wanted => Entries.Count(e => e.Wanted);
    public int Done => Entries.Count(e => e.Wanted && e.Translated);

    public static PoFile Load(string path, bool plainNeedsNone = false)
    {
        string text = File.ReadAllText(path, Encoding.UTF8);
        var file = new PoFile { Path = path, _newline = text.Contains("\r\n") ? "\r\n" : "\n" };
        string[] blocks = text.Replace("\r\n", "\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
        foreach (string block in blocks)
        {
            string trimmed = block.Trim('\n');
            if (trimmed.Length == 0) continue;
            var entry = Parse(trimmed);
            if (entry == null) continue;
            if (entry.Original.Length == 0 && entry.Context == null && file._header.Length == 0 && file.Entries.Count == 0)
                file._header = trimmed;
            else
            {
                entry.Wanted = PoEntry.HasText(entry.Original, plainNeedsNone);
                file.Entries.Add(entry);
            }
        }
        return file;
    }

    private static PoEntry? Parse(string block)
    {
        var notes = new List<string>();
        string? context = null;
        StringBuilder id = new(), str = new(), head = new();
        StringBuilder? into = null;
        bool sawId = false, inStr = false;
        foreach (string line in block.Split('\n'))
        {
            if (!inStr && !line.StartsWith("msgstr", StringComparison.Ordinal)) head.Append(line).Append('\n');
            if (line.StartsWith("#.", StringComparison.Ordinal)) notes.Add(line[2..].Trim());
            else if (line.StartsWith('#')) continue;
            else if (line.StartsWith("msgctxt ", StringComparison.Ordinal)) context = Unquote(line[8..]);
            else if (line.StartsWith("msgid ", StringComparison.Ordinal))
            {
                sawId = true;
                into = id;
                id.Append(Unquote(line[6..]));
            }
            else if (line.StartsWith("msgstr ", StringComparison.Ordinal))
            {
                inStr = true;
                into = str;
                str.Append(Unquote(line[7..]));
            }
            else if (line.StartsWith('"') && into != null) into.Append(Unquote(line));
        }
        if (!sawId) return null;
        var entry = new PoEntry { Context = context, Original = id.ToString(), Head = head.ToString(), Raw = block };
        entry.Notes.AddRange(notes);
        entry.Loaded(str.ToString());
        return entry;
    }

    private static string Unquote(string quoted)
    {
        quoted = quoted.Trim();
        if (quoted.Length < 2 || quoted[0] != '"' || quoted[^1] != '"') return "";
        var text = new StringBuilder(quoted.Length);
        for (int i = 1; i < quoted.Length - 1; i++)
        {
            char c = quoted[i];
            if (c != '\\' || i + 1 >= quoted.Length - 1)
            {
                text.Append(c);
                continue;
            }
            char next = quoted[++i];
            text.Append(next switch { 'n' => '\n', 't' => '\t', 'r' => '\r', _ => next });
        }
        return text.ToString();
    }

    private static string Quote(string text) =>
        "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\t", "\\t").Replace("\r", "\\r") + "\"";

    private static string Format(string text)
    {
        if (!text.Contains('\n')) return "msgstr " + Quote(text);
        var lines = text.Split('\n');
        var block = new StringBuilder("msgstr \"\"");
        for (int i = 0; i < lines.Length; i++)
        {
            bool last = i == lines.Length - 1;
            if (last && lines[i].Length == 0) break;
            string quoted = Quote(lines[i]);
            block.Append('\n').Append(last ? quoted : quoted[..^1] + "\\n\"");
        }
        return block.ToString();
    }

    public void Save()
    {
        var text = new StringBuilder();
        if (_header.Length > 0) text.Append(_header).Append("\n\n");
        foreach (var entry in Entries)
        {
            string raw = entry.Changed ? entry.Head + Format(entry.Text) : entry.Raw;
            if (entry.Changed) entry.Written(raw);
            text.Append(raw).Append("\n\n");
        }
        string body = text.ToString().TrimEnd('\n') + "\n";
        if (_newline != "\n") body = body.Replace("\n", _newline);
        byte[] bytes = new UTF8Encoding(false).GetBytes(body);
        if (Under != null)
        {
            SafeWrite.Over(Path, Under, bytes, keep: 0, expected: null);
            _lookup = null;
            return;
        }
        string backup = Path + ".bak";
        if (File.Exists(Path) && !File.Exists(backup)) File.Copy(Path, backup);
        SafeWrite.Write(Path, bytes, keep: 0);
        _lookup = null;
    }

    internal void SaveTo(string path, string under) => (Path, Under) = (path, under);

    public string? Lookup(string original)
    {
        var lookup = _lookup;
        if (lookup == null)
        {
            lookup = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in Entries)
                if (entry.Translated) lookup.TryAdd(entry.Original, entry.Text);
            _lookup = lookup;
        }
        return lookup.GetValueOrDefault(original);
    }

    public void Forget() => _lookup = null;
}

public sealed class Translation
{
    public const string DatabaseFile = "RPG_RT.ldb.po", CommonFile = "RPG_RT.ldb.common.po", BattleFile = "RPG_RT.ldb.battle.po", TreeFile = "RPG_RT.lmt.po";

    public string Folder => _sources[0];
    public string Code { get; }
    public string Name { get; }
    private readonly Dictionary<string, PoFile?> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _lock = new();
    private readonly bool _plainNeedsNone;
    private readonly string[] _sources;

    public static Translation Of(Game game, string folder)
    {
        string code = System.IO.Path.GetFileName(folder.TrimEnd('\\', '/')), parent = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(folder.TrimEnd('\\', '/'))!);
        return new([.. game.Layers.Select(layer => System.IO.Path.Combine(layer, parent, code))],
                   !game.Encoding.IsSingleByte && code.StartsWith("en", StringComparison.OrdinalIgnoreCase));
    }

    private Translation(string[] sources, bool plainNeedsNone)
    {
        (_sources, _plainNeedsNone) = (sources, plainNeedsNone);
        Code = System.IO.Path.GetFileName(sources[0]);
        Name = Code;
        if (PathOf("meta.ini") is var meta && File.Exists(meta))
            foreach (string line in File.ReadLines(meta, Encoding.UTF8))
                if (line.StartsWith("Name=", StringComparison.OrdinalIgnoreCase) && line.Length > 5) Name = line[5..].Trim();
    }

    private static readonly string[] LanguageFolders = ["language", "Language", "languages"];

    public static List<string> Folders(Game game)
    {
        string? name = LanguageFolders.SelectMany(dir => game.Layers.Reverse().Where(Directory.Exists).SelectMany(Directory.EnumerateDirectories)
                .Select(path => System.IO.Path.GetFileName(path)).Where(found => string.Equals(found, dir, StringComparison.OrdinalIgnoreCase)))
            .FirstOrDefault();
        if (name == null) return [];
        return [.. game.Layers.Select(layer => System.IO.Path.Combine(layer, name)).Where(Directory.Exists)
            .SelectMany(Directory.EnumerateDirectories).Where(sub => Directory.EnumerateFiles(sub, "*.po").Any())
            .Select(sub => System.IO.Path.GetFileName(sub)).Distinct(StringComparer.OrdinalIgnoreCase).Order()
            .Select(code => System.IO.Path.Combine(game.WriteFolder, name, code))];
    }

    public string PathOf(string name) =>
        _sources.Select(source => System.IO.Path.Combine(source, name)).FirstOrDefault(File.Exists) ?? System.IO.Path.Combine(Folder, name);

    public IEnumerable<string> FileNames() =>
        _sources.Where(Directory.Exists).SelectMany(source => Directory.EnumerateFiles(source, "*.po")).Select(f => System.IO.Path.GetFileName(f))
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase);

    public static string MapFile(int mapId) => $"Map{mapId:0000}.po";

    public PoFile? File_(string name)
    {
        lock (_lock)
        {
            if (_files.TryGetValue(name, out var file)) return file;
            string path = PathOf(name);
            try { file = File.Exists(path) ? PoFile.Load(path, _plainNeedsNone) : null; }
            catch (IOException) { file = null; }
            catch (UnauthorizedAccessException) { file = null; }
            if (file != null && _sources.Length > 1)
                file.SaveTo(System.IO.Path.Combine(Folder, name),
                            _sources.Skip(1).Select(source => System.IO.Path.Combine(source, name)).FirstOrDefault(File.Exists) ?? System.IO.Path.Combine(_sources[^1], name));
            return _files[name] = file;
        }
    }

    public void Reread(string name)
    {
        lock (_lock) _files.Remove(name);
    }

    public string? Message(int mapId, string original) =>
        original.Length == 0 ? null : File_(mapId == 0 ? CommonFile : MapFile(mapId))?.Lookup(original);

    public string? BattleMessage(string original) => original.Length == 0 ? null : File_(BattleFile)?.Lookup(original);

    public string? MapName(string original) => original.Length == 0 ? null : File_(TreeFile)?.Lookup(original);

    public string? Term(string original) => original.Length == 0 ? null : File_(DatabaseFile)?.Lookup(original);
}
