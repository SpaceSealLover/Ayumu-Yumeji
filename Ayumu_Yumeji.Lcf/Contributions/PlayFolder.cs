using System.Runtime.InteropServices;

namespace Ayumu_Yumeji.Lcf;

public static class PlayFolder
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string link, string existing, nint security);

    [DllImport("libc", EntryPoint = "link", SetLastError = true)]
    private static extern int UnixLink(string existing, string path);

    private static bool HardLink(string path, string source) =>
        OperatingSystem.IsWindows() ? CreateHardLink(path, source, 0) : UnixLink(source, path) == 0;

    private static readonly HashSet<string> Media = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".bmp", ".xyz", ".wav", ".mp3", ".ogg", ".oga", ".opus", ".flac", ".mid", ".midi", ".wma", ".avi", ".mpg", ".mpeg", ".mp4", ".webm",
        ".lmu", ".emu", ".ttf", ".otf", ".fon",
    };

    public static bool SameDrive(string folder, string other) =>
        string.Equals(Path.GetPathRoot(Path.GetFullPath(folder)), Path.GetPathRoot(Path.GetFullPath(other)), StringComparison.OrdinalIgnoreCase);

    public static void Seed(Game game, string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var (_, path) in Game.SaveFiles(game.Folder))
            if (Path.Combine(folder, Path.GetFileName(path)) is var copy && !File.Exists(copy)) File.Copy(path, copy);
    }

    public static void Sync(Game game, string folder)
    {
        var wanted = new Dictionary<string, (string Path, bool Shared)>(StringComparer.OrdinalIgnoreCase);
        foreach (string layer in game.Layers.Reverse())
            foreach (string file in Directory.EnumerateFiles(layer, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(layer, file);
                bool own = layer == game.Folder;
                if (SafeWrite.IsKept(file) || Game.IsSave(relative) || (!own && string.Equals(relative, DeltaFolder.MetadataFile, StringComparison.OrdinalIgnoreCase))) continue;
                wanted[relative] = (file, own && Media.Contains(Path.GetExtension(file)));
            }
        Seed(game, folder);
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            if (Path.GetRelativePath(folder, file) is var relative && !Game.IsSave(relative) && !wanted.ContainsKey(relative)) File.Delete(file);
        bool linking = SameDrive(game.Folder, folder);
        foreach (var (relative, (source, shared)) in wanted) Bring(source, Path.Combine(folder, relative), shared && linking);
    }

    public static void Bring(string source, string path, bool link)
    {
        var (have, from) = (new FileInfo(path), new FileInfo(source));
        if (have.Exists && have.Length == from.Length && have.LastWriteTimeUtc == from.LastWriteTimeUtc) return;
        Directory.CreateDirectory(have.DirectoryName!);
        if (have.Exists)
        {
            have.IsReadOnly = false;
            have.Delete();
        }
        if (!link || !HardLink(path, source)) File.Copy(source, path);
    }
}
