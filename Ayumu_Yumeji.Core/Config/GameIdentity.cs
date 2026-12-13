using System.Globalization;
using System.Text;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.Config;

internal static class GameIdentity
{
    private const string FileName = "games.txt", Head = "Ayumu Yumeji games 1";
    private const double AtFolder = 0.3, Elsewhere = 0.8;
    private const int Hashes = 32;

    private sealed record Entry(string Key, string Folder, uint[] Print);

    public static string KeyOf(Game game, string configDir)
    {
        string folder = Full(game.Folder);
        var entries = Read(configDir);
        uint[] print = Fingerprint(game);
        var here = entries.Find(e => string.Equals(e.Folder, folder, StringComparison.OrdinalIgnoreCase));
        Entry? found = here != null && Similarity(here.Print, print) >= AtFolder ? here
            : entries.Where(e => !Directory.Exists(e.Folder) && Similarity(e.Print, print) >= Elsewhere)
                     .OrderByDescending(e => Similarity(e.Print, print)).FirstOrDefault();
        string key = found?.Key ?? (here == null && Legacy(folder, configDir) is { } old ? old : NewKey(folder));
        entries.RemoveAll(e => e.Key == key || string.Equals(e.Folder, folder, StringComparison.OrdinalIgnoreCase));
        entries.Add(new Entry(key, folder, print));
        Write(configDir, entries);
        return key;
    }

    public static void Moved(string configDir, string from, string to)
    {
        var entries = Read(configDir);
        int at = entries.FindIndex(e => string.Equals(e.Folder, Full(from), StringComparison.OrdinalIgnoreCase));
        if (at < 0) return;
        entries[at] = entries[at] with { Folder = Full(to) };
        Write(configDir, entries);
    }

    private static string Full(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));

    private static string? Legacy(string folder, string configDir)
    {
        string key = Named(folder, Hash(folder.ToLowerInvariant()).ToString("x8"));
        return Directory.Exists(Path.Combine(configDir, "explorer", key)) || Directory.Exists(Path.Combine(configDir, "templates", key)) ? key : null;
    }

    private static string NewKey(string folder) => Named(folder, Random.Shared.Next().ToString("x8"));

    private static string Named(string folder, string digits)
    {
        var name = new StringBuilder();
        foreach (char c in Path.GetFileName(folder))
            if (name.Length < 40) name.Append(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? char.ToLowerInvariant(c) : '_');
        return $"{name}-{digits}";
    }

    private static uint Hash(string text)
    {
        uint hash = 2166136261;
        foreach (char c in text) hash = (hash ^ c) * 16777619;
        return hash;
    }

    private static uint[] Fingerprint(Game game)
    {
        var print = new uint[Hashes];
        Array.Fill(print, uint.MaxValue);
        print[0] = game.Database.Is2003 ? 2003u : 2000u;
        foreach (var info in game.Tree.Maps.Values)
        {
            if (info.Id == 0) continue;
            ulong hash = Hash($"{info.Id}:{info.Name}");
            for (int i = 1; i < Hashes; i++)
            {
                ulong mixed = (hash ^ (0x9E3779B97F4A7C15UL * (ulong)i)) * 0xBF58476D1CE4E5B9UL;
                uint value = (uint)(mixed >> 32);
                if (value < print[i]) print[i] = value;
            }
        }
        return print;
    }

    private static double Similarity(uint[] a, uint[] b)
    {
        if (a.Length != Hashes || b.Length != Hashes || a[0] != b[0]) return 0;
        int agree = 0;
        for (int i = 1; i < Hashes; i++)
            if (a[i] == b[i]) agree++;
        return agree / (double)(Hashes - 1);
    }

    private static List<Entry> Read(string configDir)
    {
        var entries = new List<Entry>();
        try
        {
            string path = Path.Combine(configDir, FileName);
            if (!File.Exists(path)) return entries;
            string[] lines = File.ReadAllLines(path);
            if (lines.Length == 0 || lines[0] != Head) return entries;
            foreach (string line in lines.AsSpan(1))
                if (line.Split('\t') is [var key, var folder, var print] &&
                    print.Split(',').Select(n => uint.TryParse(n, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v) ? v : 0u).ToArray() is { Length: Hashes } numbers)
                    entries.Add(new Entry(key, folder, numbers));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return entries;
    }

    private static void Write(string configDir, List<Entry> entries)
    {
        var text = new StringBuilder(Head).Append('\n');
        foreach (var e in entries) text.Append(e.Key).Append('\t').Append(e.Folder).Append('\t').AppendJoin(',', e.Print.Select(n => n.ToString("x8"))).Append('\n');
        try { SafeWrite.Write(Path.Combine(configDir, FileName), Encoding.UTF8.GetBytes(text.ToString()), keep: 0); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
