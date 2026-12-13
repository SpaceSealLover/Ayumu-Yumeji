using System.Text;

namespace Ayumu_Yumeji.Lcf;

public static class ProjectFiles
{
    public static bool IsEasyRpg(string path) => Path.GetExtension(path).ToLowerInvariant() is ".edb" or ".emt" or ".emu";

    public static byte[] Read(string path, LcfPart part, Encoding encoding, bool is2003) => Read(path, part, encoding, is2003, out _);

    public static byte[] Read(string path, LcfPart part, Encoding encoding, bool is2003, out FileStamp stamp)
    {
        byte[] bytes = FileStamp.Read(path, out stamp);
        if (!IsEasyRpg(path)) return bytes;
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return EasyXml.ToLcf(part, reader.ReadToEnd(), encoding, is2003);
    }

    public static byte[] ForFile(string path, byte[] lcf, LcfPart part, Encoding encoding, bool is2003) =>
        IsEasyRpg(path) ? new UTF8Encoding(false).GetBytes(EasyXml.ToXml(part, lcf, encoding, is2003)) : lcf;
}

public static class EasyProject
{
    private static readonly string[] ResourceFolders =
        ["Backdrop", "Battle", "Battle2", "BattleCharSet", "BattleWeapon", "CharSet", "ChipSet", "FaceSet", "GameOver", "Monster", "Movie",
         "Music", "Panorama", "Picture", "Sound", "System", "System2", "Title"];

    public const string DatabaseFile = "EASY_RT.edb", TreeFile = "EASY_RT.emt";

    public sealed record Result(int Maps, int Files, int Pictures, IReadOnlyList<string> Failed);

    public static Result Import(string source, string target, bool convertXyz, int codePage = 0, Action<string>? status = null)
    {
        if (!Game.IsRpgMakerGame(source)) throw new InvalidDataException("This folder does not contain a valid RPG Maker project.");
        var game = Game.Open(source, codePage, readOnly: true);
        Directory.CreateDirectory(target);
        if (Directory.EnumerateFileSystemEntries(target).Any()) throw new IOException("The folder is not empty.");
        try
        {
            bool k3 = game.Database.Is2003;
            var utf8 = new UTF8Encoding(false);

            status?.Invoke("Importing database and map tree...");
            File.WriteAllText(Path.Combine(target, DatabaseFile), EasyXml.ToXml(LcfPart.Database, File.ReadAllBytes(game.Database.Path), game.Encoding, k3), utf8);
            File.WriteAllText(Path.Combine(target, TreeFile), EasyXml.ToXml(LcfPart.Tree, File.ReadAllBytes(game.Tree.Path), game.Encoding, k3), utf8);

            int done = 0;
            var maps = game.MapFiles.OrderBy(m => m.Key).ToArray();
            Parallel.ForEach(maps, Workers.Options(), m =>
            {
                string xml = EasyXml.ToXml(LcfPart.Map, File.ReadAllBytes(m.Value), game.Encoding, k3);
                File.WriteAllText(Path.Combine(target, $"Map{m.Key:0000}.emu"), xml, utf8);
                status?.Invoke($"Importing maps... {Interlocked.Increment(ref done)} of {maps.Length}");
            });

            status?.Invoke("Importing resources...");
            foreach (string folder in ResourceFolders) Directory.CreateDirectory(Path.Combine(target, folder));
            var converted = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.GetFileName(game.Database.Path), Path.GetFileName(game.Tree.Path) };
            foreach (string map in game.MapFiles.Values) converted.Add(Path.GetFileName(map));
            var failed = new List<string>();
            int files = 0, pictures = 0;
            string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
            foreach (string folder in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories))
                Directory.CreateDirectory(Path.Combine(target, Path.GetRelativePath(root, folder)));
            foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(root, file);
                string? directory = Path.GetDirectoryName(relative);
                if ((string.IsNullOrEmpty(directory) && converted.Contains(relative)) || IsOwnBackup(relative)) continue;
                string to = Path.Combine(target, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                string top = relative.Split(Path.DirectorySeparatorChar)[0];
                if (convertXyz && !string.IsNullOrEmpty(directory) && !top.Equals("Music", StringComparison.OrdinalIgnoreCase) &&
                    !top.Equals("Sound", StringComparison.OrdinalIgnoreCase) && IsXyz(file))
                {
                    byte[]? png = PictureFile.XyzToPng(File.ReadAllBytes(file));
                    if (png != null)
                    {
                        File.WriteAllBytes(Path.ChangeExtension(to, ".png"), png);
                        pictures++;
                        continue;
                    }
                    failed.Add(relative);
                }
                File.Copy(file, to);
                files++;
            }
            return new Result(maps.Length, files, pictures, failed);
        }
        catch
        {
            try { Directory.Delete(target, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
    }

    private static bool IsOwnBackup(string path)
    {
        string name = Path.GetFileName(path);
        if (!name.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)) return false;
        string kept = name[..^4];
        if (kept.EndsWith(".po", StringComparison.OrdinalIgnoreCase)) return true;
        const string time = "yyyyMMdd-HHmmss";
        return kept.Length > time.Length + 1 && kept[^(time.Length + 1)] == '.' &&
               DateTime.TryParseExact(kept[^time.Length..], time, System.Globalization.CultureInfo.InvariantCulture,
                                      System.Globalization.DateTimeStyles.None, out _);
    }

    private static bool IsXyz(string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> head = stackalloc byte[4];
        return stream.Read(head) == 4 && head.SequenceEqual("XYZ1"u8);
    }
}
