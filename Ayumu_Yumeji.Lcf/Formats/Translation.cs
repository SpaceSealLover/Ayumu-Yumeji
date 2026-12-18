using System.Text;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class PoEntry
{
    public List<string> Notes { get; } = [];
    public string? Context { get; init; }
    public string Original { get; init; } = "";
    public string Text { get; private set; } = "";
    public bool Fuzzy { get; private set; }
    public string Previous { get; private set; } = "";
    public bool Edited { get; private set; }
    internal List<string> Comments { get; } = [];
    internal List<string> Flags { get; } = [];
    internal string Raw = "";
    private string _fromText = "";
    private bool _fromFuzzy, _rewrite;

    public bool Translated => Text.Length > 0;

    public bool Done => Wanted && Translated && !Fuzzy;

    public bool Wanted { get; internal set; } = true;

    [GeneratedRegex(@"\\(?:[A-Za-z](?:\[[^\]]*\])?|.)")]
    internal static partial Regex ControlCode();

    internal static bool HasText(string original, bool plainNeedsNone)
    {
        foreach (char c in ControlCode().Replace(original, ""))
            if (char.IsLetter(c) && (!plainNeedsNone || c > 0x7F)) return true;
        return false;
    }

    internal static PoEntry Fresh(string? context, string original, IEnumerable<string> notes)
    {
        var entry = new PoEntry { Context = context, Original = original };
        entry.Notes.AddRange(notes);
        entry.Edited = true;
        return entry;
    }

    internal PoEntry Carrying(PoEntry translated, PoEntry slot, bool changed)
    {
        var entry = new PoEntry { Context = Context, Original = Original };
        entry.Notes.AddRange(Notes);
        entry.Comments.AddRange(slot.Comments);
        entry.Flags.AddRange(translated.Flags);
        entry.Text = translated.Text;
        (entry.Fuzzy, entry.Previous) = changed ? (true, translated.Fuzzy && translated.Previous.Length > 0 ? translated.Previous : translated.Original)
                                                : (translated.Fuzzy, translated.Previous);
        entry.Edited = true;
        return entry;
    }

    internal void Loaded(string text, bool fuzzy, string previous, bool rewrite)
    {
        (Text, Fuzzy, Previous) = (text, fuzzy, previous);
        (_fromText, _fromFuzzy, _rewrite) = (text, fuzzy, rewrite);
        Edited = rewrite;
    }

    internal void Written()
    {
        Raw = Layout();
        (_fromText, _fromFuzzy, _rewrite, Edited) = (Text, Fuzzy, false, false);
    }

    public void SetText(string text)
    {
        text = text.Replace("\r", "");
        if (text == Text) return;
        Text = text;
        if (Fuzzy) Clear();
        Settle();
    }

    public void SetChanged(bool changed)
    {
        if (changed == Fuzzy) return;
        if (changed) Fuzzy = true;
        else Clear();
        Settle();
    }

    private void Clear()
    {
        (Fuzzy, Previous) = (false, "");
        Comments.RemoveAll(line => line.StartsWith("#|", StringComparison.Ordinal));
    }

    private void Settle() => Edited = _rewrite || Text != _fromText || Fuzzy != _fromFuzzy;

    internal static string Escape(string text) => text.Replace("\\", "\\\\").Replace("\"", "\\\"");

    internal static string Quoted(string key, string text, string lead = "")
    {
        var lines = text.Split('\n');
        if (lines.Length == 1) return $"{lead}{key} \"{Escape(text)}\"";
        var block = new StringBuilder(lead).Append(key).Append(" \"\"");
        for (int i = 0; i < lines.Length; i++)
            block.Append('\n').Append(lead).Append('"').Append(Escape(lines[i])).Append(i < lines.Length - 1 ? "\\n\"" : "\"");
        return block.ToString();
    }

    internal string Layout()
    {
        var text = new StringBuilder();
        foreach (string comment in Comments) text.Append(comment).Append('\n');
        foreach (string note in Notes) text.Append("#. ").Append(note).Append('\n');
        if (Fuzzy || Flags.Count > 0) text.Append("#, ").AppendJoin(", ", (Fuzzy ? new[] { "fuzzy" } : []).Concat(Flags)).Append('\n');
        if (Fuzzy && Previous.Length > 0) text.Append(Quoted("msgid", Previous, "#| ")).Append('\n');
        if (Context != null) text.Append("msgctxt \"").Append(Escape(Context)).Append("\"\n");
        return text.Append(Quoted("msgid", Original)).Append('\n').Append(Quoted("msgstr", Text)).ToString();
    }

    [GeneratedRegex(@"^ID (\d+)(?:, Page (\d+))?(?:, Line (\d+))?")]
    private static partial Regex PlaceNote();

    private (int Event, int Page, int Line)[]? _places;
    private int _command = -1;

    public IReadOnlyList<(int Event, int Page, int Line)> Places => _places ??=
    [
        .. Notes.Select(note => PlaceNote().Match(note)).Where(m => m.Success).Select(m =>
            (int.Parse(m.Groups[1].Value), m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0, m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0)),
    ];

    public (int Event, int Page, int Line) Place => Places.Count > 0 ? Places[0] : default;

    public int Command => _command >= 0 ? _command : _command = FindCommand();

    private int FindCommand()
    {
        if (Place.Line == 0) return 0;
        foreach (string note in Notes.Skip(1))
        {
            if (note.StartsWith("Choice", StringComparison.Ordinal)) return Cmd.ShowChoice;
            if (note.StartsWith("ChangeHeroName", StringComparison.Ordinal)) return Cmd.HeroName;
            if (note.StartsWith("ChangeHeroTitle", StringComparison.Ordinal)) return Cmd.HeroTitle;
            if (note.StartsWith("Condition", StringComparison.Ordinal)) return Cmd.Branch;
            if (note.StartsWith("Show String Picture", StringComparison.Ordinal)) return Cmd.ShowStringPicture;
        }
        return Cmd.ShowMessage;
    }
}

public sealed partial class PoFile
{
    public string Path { get; private set; } = "";
    public string Name => System.IO.Path.GetFileName(Path);
    public string? Under { get; private set; }
    public FileStamp Stamp { get; private set; } = FileStamp.None;
    public List<PoEntry> Entries { get; } = [];
    private string _header = "";
    private string _newline = "\n", _trailing = "\n\n";
    private readonly List<(int Before, string Block)> _kept = [];
    private Dictionary<string, string>? _lookup;

    private const string NewHeader = """
        msgid ""
        msgstr ""
        "Project-Id-Version: GAME_NAME 1.0\n"
        "Language-Team: YOUR NAME <mail@your.address>\n"
        "Language: \n"
        "MIME-Version: 1.0\n"
        "Content-Type: text/plain; charset=UTF-8\n"
        "Content-Transfer-Encoding: 8bit\n"
        "X-CreatedBy: LcfTrans"
        """;

    public bool Dirty => Entries.Any(e => e.Edited);
    public int Wanted => Entries.Count(e => e.Wanted);
    public int Done => Entries.Count(e => e.Done);

    internal static PoFile Fresh(string name, IEnumerable<PoEntry> entries)
    {
        var file = new PoFile { Path = name, _header = NewHeader.Replace("\r\n", "\n") };
        file.Entries.AddRange(entries);
        return file;
    }

    public static PoFile Load(string path, bool plainNeedsNone = false)
    {
        using var reader = new StreamReader(new MemoryStream(FileStamp.Read(path, out var stamp)), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        string text = reader.ReadToEnd();
        var file = new PoFile { Path = path, Stamp = stamp, _newline = text.Contains("\r\n") ? "\r\n" : "\n" };
        text = text.Replace("\r\n", "\n");
        file._trailing = text.EndsWith("\n\n", StringComparison.Ordinal) ? "\n\n" : "\n";
        foreach (string block in text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            string trimmed = block.Trim('\n');
            if (trimmed.Length == 0) continue;
            var entry = Parse(trimmed);
            if (entry == null) file._kept.Add((file.Entries.Count, trimmed));
            else if (entry.Original.Length == 0 && entry.Context == null && file._header.Length == 0 && file.Entries.Count == 0)
                file._header = trimmed;
            else
            {
                entry.Wanted = PoEntry.HasText(entry.Original, plainNeedsNone);
                file.Entries.Add(entry);
            }
        }
        return file;
    }

    [GeneratedRegex(@"(?<!\\)(?:\\\\)*\\[^\\n""]")]
    private static partial Regex UnsafeEscape();

    private static PoEntry? Parse(string block)
    {
        var notes = new List<string>();
        var comments = new List<string>();
        var flags = new List<string>();
        string? context = null;
        StringBuilder id = new(), str = new(), previous = new(), contextText = new();
        StringBuilder? into = null;
        bool sawId = false, inStr = false, fuzzy = false, rewrite = false;
        foreach (string line in block.Split('\n'))
        {
            if (line.StartsWith("#.", StringComparison.Ordinal))
            {
                into = null;
                notes.Add(line[2..].Trim());
            }
            else if (line.StartsWith("#,", StringComparison.Ordinal))
            {
                into = null;
                foreach (string flag in line[2..].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                    if (flag == "fuzzy") fuzzy = true;
                    else flags.Add(flag);
            }
            else if (line.StartsWith("#| msgid ", StringComparison.Ordinal))
            {
                into = previous;
                previous.Append(Unquote(line[9..]));
            }
            else if (line.StartsWith("#| \"", StringComparison.Ordinal) && into == previous) previous.Append(Unquote(line[3..]));
            else if (line.StartsWith('#'))
            {
                into = null;
                comments.Add(line);
            }
            else if (line.StartsWith("msgctxt ", StringComparison.Ordinal))
            {
                into = contextText;
                contextText.Append(Unquote(line[8..]));
                context = "";
            }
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
            if (inStr && UnsafeEscape().IsMatch(line)) rewrite = true;
        }
        if (!sawId) return null;
        var entry = new PoEntry { Context = context == null ? null : contextText.ToString(), Original = id.ToString(), Raw = block };
        entry.Notes.AddRange(notes);
        entry.Comments.AddRange(comments);
        entry.Flags.AddRange(flags);
        entry.Loaded(str.ToString(), fuzzy, previous.ToString(), rewrite);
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
            if (next != 'r') text.Append(next switch { 'n' => '\n', 't' => '\t', _ => next });
        }
        return text.ToString();
    }

    internal byte[] ToBytes()
    {
        var text = new StringBuilder();
        if (_header.Length > 0) text.Append(_header).Append("\n\n");
        int kept = 0;
        for (int i = 0; i <= Entries.Count; i++)
        {
            for (; kept < _kept.Count && (_kept[kept].Before <= i || i == Entries.Count); kept++) text.Append(_kept[kept].Block).Append("\n\n");
            if (i < Entries.Count) text.Append(Entries[i].Edited || Entries[i].Raw.Length == 0 ? Entries[i].Layout() : Entries[i].Raw).Append("\n\n");
        }
        string body = text.ToString().TrimEnd('\n') + _trailing;
        if (_newline != "\n") body = body.Replace("\n", _newline);
        return new UTF8Encoding(false).GetBytes(body);
    }

    public void Save(bool force = false)
    {
        byte[] bytes = ToBytes();
        FileStamp? expected = force ? null : Stamp;
        if (Under != null)
            Stamp = SafeWrite.Over(Path, Under, bytes, keep: 0, expected).Stamp;
        else
        {
            string backup = Path + ".bak";
            if (File.Exists(Path) && !File.Exists(backup)) File.Copy(Path, backup);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!);
            Stamp = SafeWrite.Write(Path, bytes, keep: 0, expected).Stamp;
        }
        foreach (var entry in Entries)
            if (entry.Edited || entry.Raw.Length == 0) entry.Written();
        _lookup = null;
    }

    internal void SaveTo(string path, string? under) => (Path, Under, Stamp) = (path, under, FileStamp.Of(path, under));

    internal static string StaleName(string name) => System.IO.Path.ChangeExtension(name, ".stale.po");

    internal void Reheader(PoFile from)
    {
        if (from._header.Length > 0) _header = from._header;
        (_newline, _trailing) = (from._newline, from._trailing);
    }

    internal void Keep(PoFile from) => _kept.AddRange(from._kept.Select(kept => (Math.Min(kept.Before, Entries.Count), kept.Block)));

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

public sealed record LanguageMeta(string Name, string Description, string Code);

public sealed record TranslationUpdate(IReadOnlyList<string> Files, int Added, int Changed, int Stale);

public sealed class Translation
{
    public const string DatabaseFile = "RPG_RT.ldb.po", CommonFile = "RPG_RT.ldb.common.po", BattleFile = "RPG_RT.ldb.battle.po", TreeFile = "RPG_RT.lmt.po";
    public static readonly string[] FontCodes = ["ja_JP", "ko_KR", "zh_CN", "zh_TW", "ru_RU"];

    public string Folder => _sources[0];
    public string Code { get; }
    public string Name => Meta.Name.Length > 0 ? Meta.Name : Code;
    public LanguageMeta Meta { get; }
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
        var ini = ReadMeta(PathOf("meta.ini"));
        Meta = new(ini.Get("Language", "Name", Encoding.UTF8) ?? "", ini.Get("Language", "Description", Encoding.UTF8) ?? "",
                   ini.Get("Language", "Code", Encoding.UTF8) ?? "");
    }

    private static IniText ReadMeta(string path)
    {
        try { return IniText.Of(File.Exists(path) ? File.ReadAllBytes(path) : []); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return IniText.Of([]); }
    }

    private static void WriteMeta(string folder, string from, LanguageMeta meta)
    {
        var ini = ReadMeta(from);
        foreach (var (key, value) in (ReadOnlySpan<(string, string)>)[("Name", meta.Name), ("Description", meta.Description), ("Code", meta.Code)])
            if (value.Length > 0 || ini.Get("Language", key, Encoding.UTF8) != null) ini.Set("Language", key, Encoding.UTF8.GetBytes(value));
        Directory.CreateDirectory(folder);
        SafeWrite.Write(System.IO.Path.Combine(folder, "meta.ini"), ini.ToBytes(), keep: 0);
    }

    public void SaveMeta(LanguageMeta meta) => WriteMeta(Folder, PathOf("meta.ini"), meta);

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

    public static string? FolderProblem(Game game, string name)
    {
        if (name.Length == 0 || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.')) || name.All(c => c == '.')) return "Letters, digits, underscores, hyphens and dots only.";
        if (name.Equals("default", StringComparison.OrdinalIgnoreCase)) return "default is the game's own language.";
        if (Folders(game).Any(folder => System.IO.Path.GetFileName(folder).Equals(name, StringComparison.OrdinalIgnoreCase))) return "A translation with that folder exists.";
        return null;
    }

    private static string LanguageRoot(Game game) =>
        Directory.EnumerateDirectories(game.WriteFolder).FirstOrDefault(dir => System.IO.Path.GetFileName(dir).Equals("language", StringComparison.OrdinalIgnoreCase))
        ?? System.IO.Path.Combine(game.WriteFolder, "language");

    public static Translation Create(Game game, string name, LanguageMeta meta, IEnumerable<PoFile> files)
    {
        string root = LanguageRoot(game);
        string folder = Directory.Exists(root) ? Directory.EnumerateDirectories(root).FirstOrDefault(dir => System.IO.Path.GetFileName(dir).Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? System.IO.Path.Combine(root, name) : System.IO.Path.Combine(root, name);
        WriteMeta(folder, "", meta);
        foreach (var file in files)
        {
            file.SaveTo(System.IO.Path.Combine(folder, file.Name), null);
            file.Save();
        }
        return Of(game, folder);
    }

    public TranslationUpdate Update(IReadOnlyList<PoFile> fresh)
    {
        var touched = new List<string>();
        int added = 0, changed = 0, stale = 0;
        foreach (var file in fresh)
        {
            string staleName = PoFile.StaleName(file.Name);
            var merged = PoMerge.Run(file, Load(file.Name), Load(staleName));
            (added, changed, stale) = (added + merged.Added, changed + merged.Changed, stale + merged.Stale);
            foreach (var (name, result) in (ReadOnlySpan<(string, PoFile?)>)[(file.Name, merged.File), (staleName, merged.StaleFile)])
                if (result != null && Saved(name, result)) touched.Add(name);
        }
        return new(touched, added, changed, stale);
    }

    private PoFile? Load(string name)
    {
        string path = PathOf(name);
        try { return File.Exists(path) ? PoFile.Load(path, _plainNeedsNone) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private bool Saved(string name, PoFile file)
    {
        string path = PathOf(name);
        if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(file.ToBytes())) return false;
        Place(file, name);
        file.Save();
        Reread(name);
        return true;
    }

    private void Place(PoFile file, string name) =>
        file.SaveTo(System.IO.Path.Combine(Folder, name),
                    _sources.Length > 1 ? _sources.Skip(1).Select(source => System.IO.Path.Combine(source, name)).FirstOrDefault(File.Exists) ?? System.IO.Path.Combine(_sources[^1], name) : null);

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
            if (file != null) Place(file, name);
            return _files[name] = file;
        }
    }

    public int Rereads { get; private set; }

    public void Reread(string name)
    {
        lock (_lock)
        {
            _files.Remove(name);
            Rereads++;
        }
    }

    public List<(string Name, PoFile? File)> Loaded()
    {
        lock (_lock) return [.. _files.Select(pair => (pair.Key, pair.Value))];
    }

    public Dictionary<string, FileStamp> Stamps()
    {
        var stamps = new Dictionary<string, FileStamp>(StringComparer.OrdinalIgnoreCase);
        foreach (string source in _sources.Where(Directory.Exists))
            foreach (var file in new DirectoryInfo(source).EnumerateFiles("*.po"))
                stamps.TryAdd(file.Name, new FileStamp(file.Length, file.LastWriteTimeUtc));
        return stamps;
    }

    public string? Message(int mapId, string original) =>
        original.Length == 0 ? null : File_(mapId == 0 ? CommonFile : MapFile(mapId))?.Lookup(original);

    public string? BattleMessage(string original) => original.Length == 0 ? null : File_(BattleFile)?.Lookup(original);

    public string? MapName(string original) => original.Length == 0 ? null : File_(TreeFile)?.Lookup(original);

    public string? Term(string original) => original.Length == 0 ? null : File_(DatabaseFile)?.Lookup(original);
}

internal sealed record MergeResult(PoFile File, PoFile? StaleFile, int Added, int Changed, int Stale);

internal static class PoMerge
{
    private static void Index<TKey>(Dictionary<TKey, List<PoEntry>> map, TKey key, PoEntry entry) where TKey : notnull
    {
        if (!map.TryGetValue(key, out var list)) map[key] = list = [];
        list.Add(entry);
    }

    private static (string Context, string Where) PlaceKey(PoEntry entry) => (entry.Context ?? "", string.Join('\n', entry.Notes));

    private static (string Context, int Event, int Page, int Command) GroupKey(PoEntry entry) =>
        (entry.Context ?? "", entry.Place.Event, entry.Place.Page, entry.Command);

    public static MergeResult Run(PoFile fresh, PoFile? old, PoFile? stale)
    {
        List<PoEntry> pool = [.. old?.Entries ?? [], .. stale?.Entries ?? []];
        var byKey = new Dictionary<(string, string), List<PoEntry>>();
        var byText = new Dictionary<string, List<PoEntry>>();
        foreach (var entry in pool)
        {
            Index(byKey, (entry.Context ?? "", entry.Original), entry);
            if (entry.Translated) Index(byText, entry.Original, entry);
        }
        var used = new HashSet<PoEntry>(ReferenceEqualityComparer.Instance);
        var merged = new PoEntry?[fresh.Entries.Count];
        var left = new List<int>();
        for (int i = 0; i < merged.Length; i++)
        {
            var entry = fresh.Entries[i];
            byKey.TryGetValue((entry.Context ?? "", entry.Original), out var same);
            if (same != null) used.UnionWith(same);
            var slot = same?[0];
            PoEntry? source = same?.FirstOrDefault(e => e.Translated);
            if (source == null && byText.TryGetValue(entry.Original, out var alike)) source = alike.FirstOrDefault(e => e.Context == entry.Context) ?? alike[0];
            source ??= slot;
            if (source == null)
            {
                left.Add(i);
                continue;
            }
            used.Add(source);
            merged[i] = slot != null && ReferenceEquals(slot, source) && slot.Notes.SequenceEqual(entry.Notes) ? slot : entry.Carrying(source, slot ?? source, changed: false);
        }

        var unused = pool.Where(e => e.Translated && !used.Contains(e)).ToList();
        var atPlace = new Dictionary<(string, string), List<PoEntry>>();
        var inGroup = new Dictionary<(string, int, int, int), List<PoEntry>>();
        foreach (var entry in unused)
        {
            Index(atPlace, PlaceKey(entry), entry);
            if (entry.Place.Line > 0) Index(inGroup, GroupKey(entry), entry);
        }
        foreach (var list in inGroup.Values) list.Sort((a, b) => a.Place.Line.CompareTo(b.Place.Line));
        var floors = new Dictionary<(string, int, int, int), int>();
        int added = 0, changed = 0;
        foreach (int i in left)
        {
            var entry = fresh.Entries[i];
            var found = atPlace.GetValueOrDefault(PlaceKey(entry))?.FirstOrDefault(e => !used.Contains(e));
            if (found == null && entry.Place.Line > 0 && inGroup.TryGetValue(GroupKey(entry), out var group))
            {
                int line = entry.Place.Line, from = floors.GetValueOrDefault(GroupKey(entry)), best = -1;
                for (int j = from; j < group.Count; j++)
                    if (!used.Contains(group[j]) && (best < 0 || Math.Abs(group[j].Place.Line - line) < Math.Abs(group[best].Place.Line - line))) best = j;
                if (best >= 0)
                {
                    found = group[best];
                    floors[GroupKey(entry)] = best + 1;
                }
            }
            if (found == null)
            {
                merged[i] = entry;
                added++;
                continue;
            }
            used.Add(found);
            merged[i] = entry.Carrying(found, found, changed: true);
            changed++;
        }

        var result = PoFile.Fresh(fresh.Name, merged!);
        if (old != null)
        {
            result.Reheader(old);
            result.Keep(old);
        }
        var gone = pool.Where(e => e.Translated && !used.Contains(e)).ToList();
        var lost = stale?.Entries.Where(e => !used.Contains(e)).ToList() ?? [];
        var fromOld = new HashSet<PoEntry>(old?.Entries ?? [], ReferenceEqualityComparer.Instance);
        var arrivals = gone.Where(fromOld.Contains).DistinctBy(e => (e.Context, e.Original, e.Text)).ToList();
        PoFile? stalefile = null;
        if (arrivals.Count > 0 || stale != null)
        {
            stalefile = PoFile.Fresh(PoFile.StaleName(fresh.Name), [.. lost, .. arrivals.Where(e => !lost.Any(l => l.Context == e.Context && l.Original == e.Original && l.Text == e.Text))]);
            if (stale != null)
            {
                stalefile.Reheader(stale);
                stalefile.Keep(stale);
            }
            else if (old != null) stalefile.Reheader(old);
        }
        return new(result, stalefile, added, changed, arrivals.Count);
    }
}
