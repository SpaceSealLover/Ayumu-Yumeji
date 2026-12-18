using System.Text;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class Game
{
    public string Folder { get; private init; } = "";
    public Encoding Encoding { get; private set; } = Encoding.UTF8;
    public Encoding IniEncoding { get; private init; } = Encoding.UTF8;
    public bool IsEasyRpg { get; private init; }
    public int CodePage => IsEasyRpg ? 0 : Encoding.CodePage;
    public Database Database { get; private set; } = null!;
    public MapTree Tree { get; private set; } = null!;
    public string Title { get; private set; } = "";
    public bool FullPackage { get; private init; }
    public bool ReadOnly
    {
        get => _readOnly;
        set => _readOnly = Database.ReadOnly = Tree.ReadOnly = value;
    }
    public IReadOnlyList<string> Deltas { get; private init; } = [];
    public IReadOnlyList<string> Layers { get; private init; } = [];
    public string? Delta => Deltas.Count > 0 ? Deltas[^1] : null;
    public string WriteFolder => Delta ?? Folder;
    public RuntimeLimits Runtime => _runtime ??= RuntimeLimits.Detect(this);
    private RuntimeLimits? _runtime;
    public Players? Players
    {
        get => _players;
        set => (_players, _runtime) = (value, null);
    }
    private Players? _players;
    private bool _readOnly;
    private Encoding? _stored;
    private readonly HashSet<string> _lost = [];

    internal bool Converted => _stored != null;
    internal IReadOnlySet<string> Lost => _lost;

    private readonly MapPaths _mapFiles = new();
    private readonly Dictionary<string, Dictionary<string, string>> _assets = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _assetLock = new();

    public IReadOnlyDictionary<int, string> MapFiles => _mapFiles;

    static Game() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static bool LooksLikeGame(string folder) =>
        IsRpgMakerGame(folder) || (Directory.Exists(folder) && Find(folder, "EASY_RT.edb") != null && Find(folder, "EASY_RT.emt") != null);

    public static bool IsRpgMakerGame(string folder) =>
        Directory.Exists(folder) && Find(folder, "RPG_RT.ldb") != null && Find(folder, "RPG_RT.lmt") != null;

    public static Game Open(string folder, int codePage = 0, bool readOnly = false, IReadOnlyList<string>? deltas = null)
    {
        Rtp.Forget();
        deltas ??= [];
        string[] layers = [.. deltas.Reverse(), folder];
        string? Layered(string name) => layers.Select(layer => Find(layer, name)).FirstOrDefault(found => found != null);
        string? ldb = Layered("RPG_RT.ldb"), lmt = Layered("RPG_RT.lmt");
        bool easy = ldb == null || lmt == null;
        if (easy)
        {
            ldb = Layered("EASY_RT.edb") ?? throw new FileNotFoundException("The folder has no RPG_RT.ldb.");
            lmt = Layered("EASY_RT.emt") ?? throw new FileNotFoundException("The folder has no RPG_RT.lmt.");
        }
        var ini = ReadIni(Layered("RPG_RT.ini"), out bool utf8);
        if (codePage == 0 && ini.TryGetValue("encoding", out string? named) && int.TryParse(named, out int fromIni))
            codePage = fromIni;
        byte[] sample = codePage != 0 || easy ? [] : Sample(lmt!, ldb!);
        Encoding iniEncoding = codePage != 0 ? Encoding.GetEncoding(codePage) : Guess(sample);
        Encoding encoding = easy ? Encoding.UTF8 : iniEncoding;

        string title = Path.GetFileName(folder.TrimEnd('\\', '/'));
        if (ini.TryGetValue("gametitle", out string? raw) && raw.Length > 0)
        {
            bool known = codePage != 0 || sample.Any(b => b >= 0x80);
            byte[] bytes = Encoding.Latin1.GetBytes(raw);
            title = (utf8 ? Encoding.UTF8 : known ? iniEncoding : Guess(bytes)).GetString(bytes);
        }
        var database = Database.Load(ldb!, encoding);
        var game = new Game
        {
            Folder = folder,
            Deltas = deltas,
            Layers = layers,
            Encoding = encoding,
            IniEncoding = utf8 ? Encoding.UTF8 : iniEncoding,
            IsEasyRpg = easy,
            Database = database,
            Tree = MapTree.Load(lmt!, encoding, database.Is2003),
            Title = title,
            FullPackage = ini.TryGetValue("fullpackageflag", out string? full) && full == "1",
        };
        game.ReadOnly = readOnly;
        game._mapFiles.Layers = layers;
        game.FindMapFiles();
        if (deltas.Count > 0)
        {
            string name = Path.GetFileName(game.Database.Path);
            game.Database.SaveTo(Path.Combine(game.WriteFolder, name), game.Under(name));
            name = Path.GetFileName(game.Tree.Path);
            game.Tree.SaveTo(Path.Combine(game.WriteFolder, name), game.Under(name));
        }
        game.Tree.Taken = id => game.FileOf(game.FileNameOf(id)) != null;
        return game;
    }

    public static Game OpenCopy(string folder, Game of, int codePage = 0)
    {
        var copy = Open(folder, codePage, readOnly: true);
        return Transcode.Same(copy.Encoding, of.Encoding) || !SharesNames(copy, of) ? copy : Open(folder, of.CodePage, readOnly: true);
    }

    private static bool SharesNames(Game copy, Game of)
    {
        int same = 0, other = 0;
        void Compare(ChunkList? a, ChunkList? b)
        {
            if (a?.Get(1) is not { } x || b?.Get(1) is not { } y || !x.Span.ContainsAnyInRange((byte)0x80, (byte)0xFF) || !y.Span.ContainsAnyInRange((byte)0x80, (byte)0xFF)) return;
            if (x.Span.SequenceEqual(y.Span)) same++;
            else other++;
        }
        foreach (var section in (DbSection[])[DbSections.Switches, DbSections.Variables, DbSections.Items, DbSections.Actors, DbSections.CommonEvents])
            foreach (var (id, record) in copy.Database.Table(section)) Compare(record, of.Database.Table(section).GetValueOrDefault(id));
        foreach (var (id, node) in copy.Tree.Maps) Compare(node.Raw, of.Tree.Maps.GetValueOrDefault(id)?.Raw);
        return same > 0 && same >= other;
    }

    internal void Reencode(Encoding to)
    {
        if (Transcode.Same(Encoding, to)) return;
        _stored = Encoding;
        Database.Reencode(to, _lost);
        Tree.Reencode(to, _lost);
        Encoding = to;
    }

    private void FindMapFiles()
    {
        var found = new Dictionary<int, string>();
        foreach (string place in Layers.Reverse())
            foreach (string file in Directory.EnumerateFiles(place, IsEasyRpg ? "*.emu" : "*.lmu"))
                if (MapFileName().Match(Path.GetFileName(file)) is { Success: true } m) found.TryAdd(int.Parse(m.Groups[1].Value), file);
        _mapFiles.Found(found);
    }

    public string? FileOf(string relative) => Resolve(relative, 0);

    private string Under(string relative) => Resolve(relative, 1) ?? Path.Combine(Folder, relative);

    private string? Resolve(string relative, int skip)
    {
        foreach (string layer in Layers.Skip(skip))
            if (Path.Combine(layer, relative) is var path && File.Exists(path)) return path;
        return null;
    }

    public string? Put(string relative, byte[] bytes, int keep)
    {
        string target = Path.Combine(WriteFolder, relative);
        if (Delta == null) Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        return SafeWrite.Over(target, Delta == null ? null : Under(relative), bytes, keep, null).Backup;
    }

    internal void WriteMap(int id, byte[] lcf, int keep)
    {
        string name = _mapFiles.TryGetValue(id, out string? path) ? Path.GetFileName(path) : FileNameOf(id);
        Put(name, ProjectFiles.ForFile(name, lcf, LcfPart.Map, Encoding, Database.Is2003), keep);
        if (!_mapFiles.ContainsKey(id)) _mapFiles.Put(id, Path.Combine(WriteFolder, name));
    }

    public bool IsBaseFile(string path) =>
        Delta != null && !path.StartsWith(Path.TrimEndingDirectorySeparator(Delta) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    internal string? Discard(string path, bool keepDeleted)
    {
        if (keepDeleted && Delta == null) return SafeWrite.SetAside(path);
        if (IsBaseFile(path)) throw new IOException($"{Path.GetFileName(path)} is part of the base game, which collaboration mode leaves as it is.");
        File.Delete(path);
        return null;
    }

    private sealed class MapPaths : IReadOnlyDictionary<int, string>
    {
        private Dictionary<int, string> _paths = [];
        public IReadOnlyList<string> Layers { get; set; } = [];

        public void Found(Dictionary<int, string> paths) => _paths = paths;
        public void Set(int map, string path) => _paths.TryAdd(map, path);
        public void Put(int map, string path) => _paths[map] = path;
        public void Remove(int map) => _paths.Remove(map);

        private string Resolve(string path)
        {
            if (Layers.Count < 2) return path;
            foreach (string layer in Layers)
                if (Path.Combine(layer, Path.GetFileName(path)) is var over && File.Exists(over)) return over;
            return path;
        }

        public string this[int map] => Resolve(_paths[map]);
        public IEnumerable<int> Keys => _paths.Keys;
        public IEnumerable<string> Values => _paths.Values.Select(Resolve);
        public int Count => _paths.Count;
        public bool ContainsKey(int map) => _paths.ContainsKey(map);

        public bool TryGetValue(int map, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out string path)
        {
            if (!_paths.TryGetValue(map, out path)) return false;
            path = Resolve(path);
            return true;
        }

        public IEnumerator<KeyValuePair<int, string>> GetEnumerator() =>
            _paths.Select(pair => KeyValuePair.Create(pair.Key, Resolve(pair.Value))).GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [GeneratedRegex(@"^map(\d{4})\.(?:lmu|emu)$", RegexOptions.IgnoreCase)]
    private static partial Regex MapFileName();

    private static byte[] Sample(string lmt, string ldb)
    {
        using var ms = new MemoryStream();
        void Add(SortedDictionary<int, ChunkList> items)
        {
            foreach (var c in items.Values)
                if (c.Get(1) is { Length: > 0 } name)
                {
                    ms.Write(name.Span);
                    ms.WriteByte(10);
                }
        }
        try
        {
            byte[] tree = File.ReadAllBytes(lmt);
            int pos = 0;
            LcfIO.ReadHeader(tree, ref pos);
            Add(LcfIO.ReadArray(tree, ref pos));
            var db = LcfFile.Read(File.ReadAllBytes(ldb), "LcfDataBase", "RPG_RT.ldb").Top;
            foreach (int chunk in (ReadOnlySpan<int>)[0x17, 0x18, 0x0D, 0x0B, 0x19]) Add(LcfIO.ReadArray(db.Get(chunk)));
        }
        catch (Exception ex) when (ex is InvalidDataException or IndexOutOfRangeException or ArgumentException) { }
        return ms.ToArray();
    }

    private static string? Find(string folder, string name)
    {
        string direct = Path.Combine(folder, name);
        if (File.Exists(direct)) return direct;
        try
        {
            return Directory.EnumerateFiles(folder).FirstOrDefault(
                f => string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase));
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    // Read as Latin-1 to keep the raw bytes. The game's code page isn't known yet, so the title is decoded later.
    internal static Dictionary<string, string> ReadIni(string? path, out bool utf8)
    {
        var keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        utf8 = false;
        if (path == null) return keys;
        byte[] bytes;
        try { bytes = File.ReadAllBytes(path); }
        catch (IOException) { return keys; }
        utf8 = LooksUtf8(bytes);
        foreach (string line in Encoding.Latin1.GetString(bytes).Split('\n'))
        {
            int eq = line.IndexOf('=');
            if (eq > 0) keys[line[..eq].Trim().ToLowerInvariant()] = line[(eq + 1)..].Trim(IniBlanks);
        }
        return keys;
    }

    private static readonly char[] IniBlanks = [' ', '\t', '\r'];

    public IniText Ini(string name) => IniText.Of(FileOf(name) is { } path ? FileStamp.Read(path, out _) : []);

    public void EditIni(string name, Action<IniText> edit, int keep)
    {
        if (ReadOnly) throw new ReadOnlyGameException();
        name = Find(Folder, name) is { } found ? Path.GetFileName(found) : name;
        string path = FileOf(name) ?? Path.Combine(Folder, name), target = Path.Combine(WriteFolder, name);
        var stamp = FileStamp.None;
        var ini = IniText.Of(File.Exists(path) ? FileStamp.Read(path, out stamp) : []);
        edit(ini);
        SafeWrite.Over(target, Delta == null ? null : Under(name), ini.ToBytes(), keep, stamp);
        _runtime = null;
    }

    public void SetTitle(string title, int keep)
    {
        EditIni("RPG_RT.ini", ini => ini.Set("RPG_RT", "GameTitle", IniEncoding.GetBytes(title)), keep);
        Tree.Rename(0, title);
        Title = title;
    }

    private static bool LooksUtf8(byte[] bytes)
    {
        if (bytes.All(b => b < 0x80)) return false;
        try
        {
            new UTF8Encoding(false, true).GetCharCount(bytes);
            return true;
        }
        catch (DecoderFallbackException) { return false; }
    }

    // Tried in this order. A multi-byte code page rarely decodes text that isn't its own without errors.
    private static readonly int[] MultiByte = [932, 949, 936, 950];

    public static Encoding Guess(byte[] sample)
    {
        if (sample.All(b => b < 0x80)) return Encoding.GetEncoding(1252);
        foreach (int page in MultiByte)
        {
            var strict = Encoding.GetEncoding(page, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            try
            {
                strict.GetCharCount(sample);
                return Encoding.GetEncoding(page);
            }
            catch (DecoderFallbackException) { }
        }
        return Encoding.GetEncoding(1252);
    }

    public void ReloadDatabase()
    {
        var (path, under) = (Database.Path, Database.Under);
        var database = Database.Load(Database.ReadPath, Encoding);
        database.ReadOnly = ReadOnly;
        if (under != null) database.SaveTo(path, under);
        Database = database;
    }

    public void ReloadTree()
    {
        var tree = MapTree.Load(Tree.ReadPath, Encoding, Database.Is2003);
        if (Tree.Under is { } under) tree.SaveTo(Tree.Path, under);
        tree.ReadOnly = ReadOnly;
        tree.Taken = Tree.Taken;
        Tree = tree;
        FindMapFiles();
    }

    public MapInfo CreateMap(int parent, string name, int chipset, int width, int height, int keep, ushort lower = 0, bool force = false) =>
        AddMap(parent, name, Map.NewFile(chipset, width, height, lower), null, keep, force);

    public MapInfo PasteMap(int parent, string name, byte[] file, ChunkList fields, int keep, bool force = false)
    {
        if (name.Length == 7 && name.StartsWith("MAP", StringComparison.Ordinal) && name.AsSpan(3).IndexOfAnyExceptInRange('0', '9') < 0)
            name = $"MAP{Tree.FreeId():0000}";
        return AddMap(parent, name, file, fields, keep, force);
    }

    private MapInfo AddMap(int parent, string name, byte[] file, ChunkList? fields, int keep, bool force) =>
        ChangeMaps(files =>
        {
            var info = Tree.Add(parent, name, fields);
            files.Create(info.Id, file);
            return info;
        }, keep, force);

    public List<int> DeleteMaps(int id, int keep, bool keepDeleted, bool force = false) =>
        ChangeMaps(files =>
        {
            var gone = Tree.Remove(id);
            foreach (int map in gone) files.Delete(map);
            return gone;
        }, keep, force, keepDeleted);

    public sealed class MapFileChange
    {
        private readonly Game _game;
        internal readonly List<(int Map, string Path)> Created = [];
        internal readonly List<int> Deleted = [];
        internal readonly List<(string From, string To)> SetAside = [];

        internal MapFileChange(Game game) => _game = game;

        public void Create(int map, byte[] lcf)
        {
            string name = _game.FileNameOf(map), path = Path.Combine(_game.WriteFolder, name);
            if (_game.FileOf(name) != null) throw new IOException($"{name} already exists in the game folder, though the map tree doesn't list it.");
            SafeWrite.Write(path, ProjectFiles.ForFile(path, lcf, LcfPart.Map, _game.Encoding, _game.Database.Is2003), keep: 0, FileStamp.None);
            Created.Add((map, path));
        }

        public void Delete(int map) => Deleted.Add(map);

        internal void SetAsideAll()
        {
            foreach (int map in Deleted)
                if (_game._mapFiles.TryGetValue(map, out string? path) && File.Exists(path) && !_game.IsBaseFile(path))
                    SetAside.Add((path, SafeWrite.SetAside(path)));
        }

        internal void Undo()
        {
            for (int i = SetAside.Count - 1; i >= 0; i--)
                try { File.Move(SetAside[i].To, SetAside[i].From, overwrite: false); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            foreach (var (_, path) in Created)
                try { File.Delete(path); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    public T ChangeMaps<T>(Func<MapFileChange, T> change, int keep, bool force = false, bool keepDeleted = false)
    {
        if (ReadOnly) throw new ReadOnlyGameException();
        var before = Tree.Take();
        var files = new MapFileChange(this);
        T result;
        try
        {
            result = change(files);
            if (Tree.Dirty) Tree.Save(keep, force);
        }
        catch
        {
            files.Undo();
            Tree.Restore(before);
            throw;
        }
        try { files.SetAsideAll(); }
        catch
        {
            files.Undo();
            Tree.Restore(before);
            try { Tree.Save(0, force: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Tree.MarkChanged(); }
            throw;
        }
        foreach (var (map, path) in files.Created) _mapFiles.Put(map, path);
        foreach (int map in files.Deleted) _mapFiles.Remove(map);
        if (!keepDeleted || Delta != null)
            foreach (var (_, aside) in files.SetAside)
                try { File.Delete(aside); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return result;
    }

    public Map LoadMap(int id)
    {
        var map = _mapFiles.TryGetValue(id, out string? path)
            ? Map.Load(path, id, _stored ?? Encoding, Database.Is2003)
            : Map.FromBytes(EmptyMap(id), Path.Combine(WriteFolder, FileNameOf(id)), id, Encoding, Database.Is2003);
        if (_stored != null)
        {
            var lost = new List<string>();
            map.Reencode(Encoding, lost);
            lock (_lost) _lost.UnionWith(lost);
        }
        if (Delta != null && path != null) map.SaveTo(Path.Combine(Delta, Path.GetFileName(path)), Under(Path.GetFileName(path)));
        return map;
    }

    public byte[] ReadMapBytes(int id) =>
        _mapFiles.TryGetValue(id, out string? path) ? _stored == null ? ProjectFiles.Read(path, LcfPart.Map, Encoding, Database.Is2003) : LoadMap(id).ToBytes() : EmptyMap(id);

    public bool HasMap(int id) => _mapFiles.ContainsKey(id) || (Tree.Maps.TryGetValue(id, out var info) && info.IsMap);

    public string? SaveMap(Map map, int keep, bool force = false)
    {
        if (ReadOnly) throw new ReadOnlyGameException();
        string? backup = map.Save(keep, force);
        _mapFiles.Set(map.Id, map.Path);
        return backup;
    }

    private byte[] EmptyMap(int id) =>
        HasMap(id) ? Map.NewFile(1, 20, 15) : throw new FileNotFoundException($"Map {id:0000} has no file in the game folder.");

    internal string MapTarget(int map) => Path.Combine(WriteFolder, _mapFiles.TryGetValue(map, out string? path) ? Path.GetFileName(path) : FileNameOf(map));

    internal string FileNameOf(int map) => $"Map{map:0000}.{(IsEasyRpg ? "emu" : "lmu")}";

    public string? Asset(string folder, string name) =>
        name.Length > 0 && Resources.Place(folder, name) is { } place ? Lookup(place.Folder, place.Name, Assets(place.Folder)) : null;

    public string? MediaPath(string folder, string name) => Resources.IsSound(folder) ? FilePath(folder, name) : Asset(folder, name);

    public string? RtpFolder => FullPackage ? null : Rtp.Folder(Database.Is2003);

    public NameList AssetNames(string folder) => Listed(Assets(folder));

    public NameList FileNames(string folder)
    {
        lock (_assetLock) return Listed(Files(folder, fresh: true));
    }

    private NameList Listed(Dictionary<string, string> files)
    {
        var names = new NameList();
        names.AddRange(files.Keys);
        names.Sort(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, path) in files)
            if (IsRtpFile(path)) names.Rtp.Add(name);
        return names;
    }

    public bool IsRtpFile(string path) =>
        RtpFolder is { } rtp && path.StartsWith(Path.TrimEndingDirectorySeparator(rtp) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private readonly Dictionary<string, Dictionary<string, string>> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<string, string>> _rtpFiles = new(StringComparer.OrdinalIgnoreCase);
    private string? _rtpSeen;

    public void RefreshFiles()
    {
        lock (_assetLock)
        {
            _files.Clear();
            _assets.Clear();
            _rtpFiles.Clear();
        }
    }

    private void SyncRtp()
    {
        if (string.Equals(_rtpSeen, RtpFolder, StringComparison.OrdinalIgnoreCase)) return;
        _rtpSeen = RtpFolder;
        _files.Clear();
        _assets.Clear();
        _rtpFiles.Clear();
    }

    public string? FilePath(string folder, string name)
    {
        if (name.Length == 0 || Resources.Place(folder, name) is not { } place) return null;
        lock (_assetLock) return Lookup(place.Folder, place.Name, Files(place.Folder, fresh: false));
    }

    private string? Lookup(string folder, string name, Dictionary<string, string> files) =>
        files.GetValueOrDefault(name) ?? (Rtp.Twin(folder, name, Database.Is2003) is { } twin ? RtpFiles(folder).GetValueOrDefault(twin) : null);

    private Dictionary<string, string> RtpFiles(string folder)
    {
        lock (_assetLock)
        {
            SyncRtp();
            if (_rtpFiles.TryGetValue(folder, out var files)) return files;
            files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (RtpFolder is { } rtp && Path.Combine(rtp, folder) is var dir && Directory.Exists(dir))
                foreach (string file in Directory.EnumerateFiles(dir))
                    if (!SafeWrite.IsKept(file)) files.TryAdd(Path.GetFileNameWithoutExtension(file), file);
            return _rtpFiles[folder] = files;
        }
    }

    private Dictionary<string, string> Files(string folder, bool fresh)
    {
        SyncRtp();
        if (!fresh && _files.TryGetValue(folder, out var files)) return files;
        files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string dir in Roots(folder))
            if (Directory.Exists(dir))
                foreach (string file in Directory.EnumerateFiles(dir))
                    if (Resources.Counts(picture: false, file)) files.TryAdd(Path.GetFileNameWithoutExtension(file), file);
        return _files[folder] = files;
    }

    private Dictionary<string, string> Assets(string folder)
    {
        lock (_assetLock)
        {
            SyncRtp();
            if (_assets.TryGetValue(folder, out var files)) return files;
            files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string dir in Roots(folder))
            {
                var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (Directory.Exists(dir))
                    foreach (string file in Directory.EnumerateFiles(dir))
                    {
                        if (!Resources.Counts(picture: true, file)) continue;
                        string key = Path.GetFileNameWithoutExtension(file);
                        if (!found.ContainsKey(key) || Path.GetExtension(file).Equals(".png", StringComparison.OrdinalIgnoreCase)) found[key] = file;
                    }
                foreach (var (key, file) in found) files.TryAdd(key, file);
            }
            return _assets[folder] = files;
        }
    }

    private IEnumerable<string> Roots(string folder)
    {
        foreach (string layer in Layers) yield return Path.Combine(layer, folder);
        if (RtpFolder is { } rtp) yield return Path.Combine(rtp, folder);
    }

    public static IEnumerable<(int Slot, string Path)> SaveFiles(string folder)
    {
        if (!Directory.Exists(folder)) yield break;
        foreach (string file in Directory.EnumerateFiles(folder, "Save*.lsd").Order())
            if (SaveFileName().Match(Path.GetFileName(file)) is { Success: true } m)
                yield return (int.Parse(m.Groups[1].Value), file);
    }

    public static bool IsSave(string relative) => SaveFileName().IsMatch(relative);

    [GeneratedRegex(@"^save(\d{2})\.lsd$", RegexOptions.IgnoreCase)]
    private static partial Regex SaveFileName();
}
