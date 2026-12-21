using Microsoft.Win32;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public static partial class RpgMakerInstall
{
    public const string Database = "rpg_rt.ldb.dat", Runtime = "rpg_rt.exe.dat", RuntimeLibrary = "ultimate_rt_eb.dll.dat", ProjectExtension = ".r3proj";
    public const int TextCodePage = 932;

    private static readonly string[] Companies = ["KADOKAWA", "Enterbrain", "ASCII"];

    public static IEnumerable<object> Settings(bool is2003, string name)
    {
        if (!OperatingSystem.IsWindows()) yield break;
        string program = is2003 ? "RPG2003" : "RPG2000";
        foreach (var (hive, view) in new[] { (RegistryHive.CurrentUser, RegistryView.Default), (RegistryHive.LocalMachine, RegistryView.Registry64),
                                             (RegistryHive.LocalMachine, RegistryView.Registry32) })
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            foreach (string company in Companies)
                if (Setting(root, $@"Software\{company}\{program}", name) is { } value) yield return value;
        }
    }

    public static string? Folder(bool is2003)
    {
        string game = is2003 ? "RPG Maker 2003" : "RPG Maker 2000";
        var runtimePackages = Rtp.Registered(is2003).Prepend(is2003 ? Rtp.Override2003 : Rtp.Override2000).Select(Parent);
        var candidates = Settings(is2003, "ApplicationPath").OfType<string>().Concat(runtimePackages)
                                                            .Concat(SteamLibraries().Select(library => Path.Combine(library, "steamapps", "common", game)));
        foreach (string candidate in candidates)
            if (candidate.Trim().Trim('"') is { Length: > 0 } folder && File.Exists(Path.Combine(folder, Database))) return folder;
        return null;
    }

    private static string Parent(string folder) =>
        folder.Trim().Trim('"') is { Length: > 0 } trimmed ? Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(trimmed)) ?? "" : "";

    public static string? KnownVersion(bool is2003) => Settings(is2003, "KnownVersion").OfType<string>().FirstOrDefault(version => version.Length > 0);

    public static string? ProjectHeader() =>
        KnownVersion(true) is { } known && long.TryParse(known, out long packed)
            ? $"RPG2003 v{packed >> 48 & 0xFFFF}.{(packed >> 32 & 0xFFFF) * 10 + (packed >> 16 & 0xFFFF):D2}{Revision(packed & 0xFFFF)}\r\n"
            : null;

    private static string Revision(long number) => number > 0 ? ((char)('a' + number - 1)).ToString() : "";

    [SupportedOSPlatform("windows")]
    private static object? Setting(RegistryKey root, string path, string name)
    {
        try
        {
            using var key = root.OpenSubKey(path);
            return key?.GetValue(name);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return null; }
    }

    private static IEnumerable<string> SteamLibraries()
    {
        var roots = new List<string>();
        if (OperatingSystem.IsWindows())
        {
            using var steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            if (steam?.GetValue("SteamPath") is string path) roots.Add(path);
        }
        else if (OperatingSystem.IsMacOS())
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (home.Length > 0) roots.Add(Path.Combine(home, "Library", "Application Support", "Steam"));
        }
        foreach (string root in roots.ToList())
        {
            string list = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(list)) continue;
            foreach (Match match in LibraryPath().Matches(File.ReadAllText(list)))
                roots.Add(match.Groups[1].Value.Replace(@"\\", @"\"));
        }
        return roots;
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")]
    private static partial Regex LibraryPath();
}
