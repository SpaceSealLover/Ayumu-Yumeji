namespace Ayumu_Yumeji.Lcf;

public enum ResourceKind { Picture, Music, Sound, Movie }

public sealed record ResourceFolder(string Name, string Label, ResourceKind Kind, string Extensions, int MinWidth = 0, int MaxWidth = 0,
                                    int MinHeight = 0, int MaxHeight = 0)
{
    public bool IsPicture => Kind == ResourceKind.Picture;

    public string SizeText => $"{Range(MinWidth, MaxWidth)}x{Range(MinHeight, MaxHeight)}";

    private static string Range(int least, int most) => least == most ? $"{least}" : $"{least} to {most}";
}

public static class Resources
{
    private const string PictureTypes = "*.png;*.bmp;*.xyz";

    public static IReadOnlyList<ResourceFolder> Folders { get; } =
    [
        new("Backdrop", "Backdrop", ResourceKind.Picture, PictureTypes, 320, 320, 160, 160),
        new("Battle", "Battle (Animations)", ResourceKind.Picture, PictureTypes, 480, 480, 96, 480),
        new("CharSet", "CharSet (Characters)", ResourceKind.Picture, PictureTypes, 288, 288, 256, 256),
        new("ChipSet", "ChipSet (Tilesets)", ResourceKind.Picture, PictureTypes, 480, 480, 256, 256),
        new("FaceSet", "FaceSet", ResourceKind.Picture, PictureTypes, 192, 192, 192, 192),
        new("GameOver", "GameOver", ResourceKind.Picture, PictureTypes, 320, 320, 240, 240),
        new("Monster", "Monster (Battlers)", ResourceKind.Picture, PictureTypes, 16, 200, 16, 240),
        new("Movie", "Movie", ResourceKind.Movie, "*.avi;*.mpg"),
        new("Music", "Music (BGM)", ResourceKind.Music, "*.mid;*.midi;*.wav;*.mp3"),
        new("Panorama", "Panorama (Parallax)", ResourceKind.Picture, PictureTypes, 80, 640, 80, 480),
        new("Picture", "Picture", ResourceKind.Picture, PictureTypes, 1, 640, 1, 480),
        new("Sound", "Sound (SE)", ResourceKind.Sound, "*.wav"),
        new("System", "System", ResourceKind.Picture, PictureTypes, 160, 160, 80, 80),
        new("Title", "Title", ResourceKind.Picture, PictureTypes, 320, 320, 240, 240),
    ];

    public static IReadOnlyList<ResourceFolder> Folders2003 { get; } =
    [
        .. Folders.Select(folder => folder.Name == "Backdrop" ? folder with { MinHeight = 240, MaxHeight = 240 } : folder).Concat(
        [
            new("Battle2", "Battle2", ResourceKind.Picture, PictureTypes, 640, 640, 128, 640),
            new("BattleCharSet", "BattleCharSet", ResourceKind.Picture, PictureTypes, 144, 144, 384, 384),
            new("BattleWeapon", "BattleWeapon", ResourceKind.Picture, PictureTypes, 192, 192, 512, 512),
            new("Frame", "Frame", ResourceKind.Picture, PictureTypes, 320, 320, 240, 240),
            new("System2", "System2", ResourceKind.Picture, PictureTypes, 80, 80, 96, 96),
        ]).OrderBy(folder => folder.Name, StringComparer.OrdinalIgnoreCase),
    ];

    public static IReadOnlyList<ResourceFolder> FoldersOf(Game game) => game.Database.Is2003 ? Folders2003 : Folders;

    public static string Importable(ResourceFolder folder, Players players) => players != Players.EasyRpg ? folder.Extensions : folder.Name switch
    {
        "Music" => folder.Extensions + ";*.ogg;*.oga;*.opus;*.flac",
        "Sound" => folder.Extensions + ";*.mp3;*.ogg;*.oga;*.opus;*.flac",
        _ => folder.Extensions,
    };

    public sealed record Entry(string File, string Path, bool Rtp);

    public static bool IsSound(string folder) => folder is "Music" or "Sound" or "Movie";

    public static bool Counts(bool picture, string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".png" or ".bmp" or ".xyz" ? picture : !picture && !SafeWrite.IsKept(path);

    private static readonly char[] Separators = ['/', '\\'];

    public static (string Folder, string Name)? Place(string folder, string name)
    {
        int cut = name.LastIndexOfAny(Separators);
        if (cut < 0) return (folder, name);
        var parts = new List<string>();
        foreach (string part in $"{folder}/{name[..cut]}".Split(Separators))
            if (part == "..")
            {
                if (parts.Count == 0) return null;
                parts.RemoveAt(parts.Count - 1);
            }
            else if (part is not ("" or ".")) parts.Add(part);
        string file = name[(cut + 1)..];
        return file.Length == 0 ? null : (string.Join(Path.DirectorySeparatorChar, parts), file);
    }

    public static List<Entry> List(Game game, ResourceFolder folder)
    {
        var entries = new List<Entry>();
        var own = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string dir in Dirs(game, folder))
            foreach (string file in Directory.EnumerateFiles(dir).Where(f => Counts(folder.IsPicture, f)))
                if (own.Add(Path.GetFileNameWithoutExtension(file))) entries.Add(new Entry(Path.GetFileName(file), file, false));
        if (game.RtpFolder is { } rtp && Path.Combine(rtp, folder.Name) is { } rtpDir && Directory.Exists(rtpDir))
            foreach (string file in Directory.EnumerateFiles(rtpDir).Where(f => Counts(folder.IsPicture, f)))
                if (!own.Contains(Path.GetFileNameWithoutExtension(file)))
                    entries.Add(new Entry(Path.GetFileName(file), file, true));
        entries.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.File, b.File));
        return entries;
    }

    public static List<string> Existing(Game game, ResourceFolder folder, string name)
    {
        return [.. Dirs(game, folder).SelectMany(Directory.EnumerateFiles).Where(f => Counts(folder.IsPicture, f) &&
                string.Equals(Path.GetFileNameWithoutExtension(f), name, StringComparison.OrdinalIgnoreCase))];
    }

    private static IEnumerable<string> Dirs(Game game, ResourceFolder folder) =>
        game.Layers.Select(root => Path.Combine(root, folder.Name)).Where(Directory.Exists);

    public static void ImportFile(Game game, ResourceFolder folder, string source, bool replace, int keep, bool keepDeleted) =>
        Write(game, folder, Path.GetFileNameWithoutExtension(source), Path.GetFileName(source), File.ReadAllBytes(source), replace, keep, keepDeleted);

    public static void ImportPicture(Game game, ResourceFolder folder, string name, byte[] bytes, bool xyz, bool replace, int keep, bool keepDeleted) =>
        Write(game, folder, name, name + (xyz ? ".xyz" : ".png"), bytes, replace, keep, keepDeleted);

    private static void Write(Game game, ResourceFolder folder, string name, string file, byte[] bytes, bool replace, int keep, bool keepDeleted)
    {
        if (game.ReadOnly) throw new ReadOnlyGameException();
        var old = Existing(game, folder, name);
        if (old.Count > 0 && !replace) throw new IOException($"{Path.GetFileName(old[0])} already exists in {folder.Name}.");
        if (old.Find(path => game.IsBaseFile(path) && !string.Equals(Path.GetExtension(path), Path.GetExtension(file), StringComparison.OrdinalIgnoreCase)) is { } shadowed)
            throw new IOException($"The game folder has {Path.GetFileName(shadowed)}. To replace it in collaboration mode, import a {Path.GetExtension(shadowed)} file.");
        string target = Path.Combine(game.WriteFolder, folder.Name, file);
        game.Put(Path.Combine(folder.Name, file), bytes, keep);
        foreach (string path in old)
            if (!string.Equals(path, target, StringComparison.OrdinalIgnoreCase) && !game.IsBaseFile(path)) game.Discard(path, keepDeleted);
        game.RefreshFiles();
    }

    public static string? Delete(Game game, string path, bool keepDeleted)
    {
        if (game.ReadOnly) throw new ReadOnlyGameException();
        string? aside = game.Discard(path, keepDeleted);
        game.RefreshFiles();
        return aside == null ? null : Path.GetFileName(aside);
    }

    public sealed record Prepared(Picture Picture, uint Transparent);

    public static Prepared? Prepare(byte[] data, string file, ResourceFolder folder, out string error)
    {
        error = "";
        if (PictureFile.Decode(data, keyed: false) is not { } picture)
        {
            error = $"{file} is not a PNG, BMP, or XYZ picture, or cannot be read.";
            return null;
        }
        if (picture.Width < folder.MinWidth || picture.Width > folder.MaxWidth || picture.Height < folder.MinHeight || picture.Height > folder.MaxHeight)
        {
            error = $"{file} was not imported: it is {picture.Width}x{picture.Height}, and a picture in {folder.Name} is {folder.SizeText}.";
            return null;
        }
        int colors = Colors(picture).Count;
        if (colors > 256)
        {
            error = $"{file} was not imported. The image has {colors} colors, and RPG Maker takes 256 at most.";
            return null;
        }
        return new Prepared(picture, Guess(picture, data));
    }

    private static HashSet<uint> Colors(Picture picture)
    {
        var colors = new HashSet<uint>();
        foreach (uint pixel in picture.Pixels)
            if (pixel >> 24 >= 128) colors.Add(pixel & 0xFFFFFF);
        return colors;
    }

    private static uint Guess(Picture picture, byte[] data)
    {
        foreach (uint pixel in picture.Pixels)
            if (pixel >> 24 < 128) return pixel & 0xFFFFFF;
        if (PictureFile.Decode(data, keyed: true) is { } keyed)
            for (int i = 0; i < keyed.Pixels.Length; i++)
                if (keyed.Pixels[i] >> 24 == 0 && picture.Pixels[i] >> 24 == 255) return picture.Pixels[i] & 0xFFFFFF;
        return picture.Pixels[0] & 0xFFFFFF;
    }

    public static byte[]? Encode(Picture picture, uint transparent, bool xyz)
    {
        transparent &= 0xFFFFFF;
        var palette = new byte[768];
        var index = new Dictionary<uint, byte> { [transparent] = 0 };
        (palette[0], palette[1], palette[2]) = ((byte)transparent, (byte)(transparent >> 8), (byte)(transparent >> 16));
        var indices = new byte[picture.Pixels.Length];
        for (int i = 0; i < indices.Length; i++)
        {
            uint pixel = picture.Pixels[i];
            if (pixel >> 24 < 128) continue;
            uint color = pixel & 0xFFFFFF;
            if (!index.TryGetValue(color, out byte at))
            {
                if (index.Count == 256) return null;
                at = (byte)index.Count;
                index[color] = at;
                (palette[at * 3], palette[at * 3 + 1], palette[at * 3 + 2]) = ((byte)color, (byte)(color >> 8), (byte)(color >> 16));
            }
            indices[i] = at;
        }
        return xyz ? PictureFile.EncodeXyz(indices, palette, picture.Width, picture.Height)
                   : PngWriter.EncodeIndexed(indices, palette, picture.Width, picture.Height);
    }
}
