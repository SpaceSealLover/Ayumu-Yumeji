using System.Collections.Concurrent;
using System.Globalization;
using Tomlyn;
using Tomlyn.Model;
using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.Config;

internal static class ConfigToml
{
    internal static TomlTable? ParseToml(string path, bool recover, out bool startedOver)
    {
        startedOver = false;
        if (!File.Exists(path)) return null;
        var read = TryParse(path, recover ? LockedRetries : 0);
        if (read.Model != null) return read.Model;
        string backup = path + ".bak", name = Path.GetFileName(path), problem = read.Problem.TrimEnd('.');
        if (!recover) throw new IOException($"{name} could not be read ({problem})");
        string kept = !read.Locked && TryCopy(path, path + ".damaged") ? $" The damaged file is kept as {name}.damaged." : "";
        if (File.Exists(backup) && TryParse(backup, LockedRetries).Model is { } saved)
        {
            if (!read.Locked) TryCopy(backup, path);
            Note($"Could not read {name} ({problem}), so {name}.bak was read in its place.{kept}");
            return saved;
        }
        Note($"Could not read {name} ({problem}), so the defaults are used in its place.{kept}");
        startedOver = !read.Locked;
        return null;
    }

    private const int LockedRetries = 3, LockedWaitMs = 50;

    private static readonly ConcurrentQueue<string> Notes = new();
    private static volatile bool _notesTaken;

    private static readonly HashSet<string> Noted = [];

    private static void Note(string text)
    {
        lock (Noted)
            if (!Noted.Add(text)) return;
        Logger.LogWarning(text);
        if (!_notesTaken) Notes.Enqueue(text);
    }

    internal static List<string> TakeNotes()
    {
        _notesTaken = true;
        var taken = new List<string>();
        while (Notes.TryDequeue(out string? text)) taken.Add(text);
        return taken;
    }

    private static bool TryCopy(string from, string to)
    {
        try
        {
            File.Copy(from, to, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static (TomlTable? Model, string Problem, bool Locked) TryParse(string path, int retries)
    {
        string text;
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                text = File.ReadAllText(path);
                break;
            }
            catch (IOException ex) when (ex is not FileNotFoundException and not DirectoryNotFoundException &&
                                         attempt < retries)
            {
                Thread.Sleep(LockedWaitMs);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return (null, ex.Message, true);
            }
        }
        if (string.IsNullOrWhiteSpace(text) && File.Exists(path + ".bak")) return (null, "the file is empty", false);
        try { return (Toml.ToModel(text), "", false); }
        catch (Exception ex) { return (null, FirstError(ex.Message), false); }
    }

    private static string FirstError(string message)
    {
        string first = message.Split('\n')[0].Trim();
        var at = System.Text.RegularExpressions.Regex.Match(first, @"^\((\d+),\d+\)\s*:\s*error\s*:\s*(.*)$");
        return at.Success ? $"line {at.Groups[1].Value}: {at.Groups[2].Value}" : first;
    }

    internal static TomlArray StringArray(IEnumerable<string>? values)
    {
        var arr = new TomlArray();
        foreach (var v in values ?? [])
            arr.Add(v);
        return arr;
    }

    internal static List<string> StrList(TomlTable t, string k) =>
        t.TryGetValue(k, out var v) && v is TomlArray a
            ? [.. a.Select(AsString).Where(s => !string.IsNullOrEmpty(s)).Select(s => s!)]
            : [];

    internal static string? Str(TomlTable t, string k) => t.TryGetValue(k, out var v) ? AsString(v) : null;
    internal static double? Dbl(TomlTable t, string k) => t.TryGetValue(k, out var v) ? AsDouble(v) : null;
    internal static int? Int(TomlTable t, string k) => AsDouble(t.TryGetValue(k, out var v) ? v : null) is double d ? (int)d : null;
    internal static bool? Bool(TomlTable t, string k) => t.TryGetValue(k, out var v) ? AsBool(v) : null;

    internal static string? AsString(object? v) => v switch
    {
        null => null,
        string s => s,
        bool b => b ? "true" : "false",
        long l => l.ToString(CultureInfo.InvariantCulture),
        double d => d.ToString(CultureInfo.InvariantCulture),
        _ => v.ToString()
    };
    internal static double? AsDouble(object? v) => v switch
    {
        long l => l,
        double d => d,
        string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double r) => r,
        _ => null
    };
    internal static bool? AsBool(object? v) => v switch
    {
        bool b => b,
        string s when bool.TryParse(s, out bool r) => r,
        _ => null
    };
}
