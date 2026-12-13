using Microsoft.Win32;

namespace Ayumu_Yumeji.Lcf;

public static partial class Rtp
{
    public static string Override2000 { get; set; } = "";
    public static string Override2003 { get; set; } = "";

    private static readonly Dictionary<string, Dictionary<string, string>> Twins2000 = Twins(Names2000), Twins2003 = Twins(Names2003);

    public static string? Twin(string folder, string name, bool is2003) => (is2003 ? Twins2003 : Twins2000).GetValueOrDefault(folder)?.GetValueOrDefault(name);

    private static Dictionary<string, Dictionary<string, string>> Twins(string table)
    {
        var twins = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in table.Split('\n'))
            if (line.TrimEnd('\r').Split('\t') is [var folder, var japanese, var english])
            {
                if (!twins.TryGetValue(folder, out var names)) twins[folder] = names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                names[japanese] = english;
                names[english] = japanese;
            }
        return twins;
    }

    private const string Value = "RuntimePackagePath";

    // Registry keys under Software. The Steam edition of RPG Maker 2000 uses KADOKAWA, older editions Enterbrain or ASCII.
    private static readonly string[] Companies = ["KADOKAWA", "Enterbrain", "ASCII"];

    private static readonly string[] Variables2000 = ["RPG2K_RTP_PATH", "RPG_RTP_PATH"], Variables2003 = ["RPG2K3_RTP_PATH", "RPG_RTP_PATH"];

    private static readonly Lock Gate = new();
    private static string? _found2000, _found2003;
    private static bool _looked2000, _looked2003;

    public static string? Folder(bool is2003)
    {
        string chosen = is2003 ? Override2003 : Override2000;
        if (chosen.Length > 0) return Directory.Exists(chosen) ? chosen : null;
        lock (Gate)
        {
            if (is2003 ? _looked2003 : _looked2000) return is2003 ? _found2003 : _found2000;
            string? found = Find(is2003);
            if (is2003) (_found2003, _looked2003) = (found, true);
            else (_found2000, _looked2000) = (found, true);
            return found;
        }
    }

    private static string? Find(bool is2003)
    {
        if (OperatingSystem.IsWindows())
        {
            string program = is2003 ? "RPG2003" : "RPG2000";
            foreach (var (hive, view) in new[] { (RegistryHive.CurrentUser, RegistryView.Default), (RegistryHive.LocalMachine, RegistryView.Registry64),
                                                 (RegistryHive.LocalMachine, RegistryView.Registry32) })
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                foreach (string company in Companies)
                {
                    try
                    {
                        using var key = root.OpenSubKey($@"Software\{company}\{program}");
                        if (key?.GetValue(Value) is string path && path.Trim().Trim('"') is { Length: > 0 } folder && Directory.Exists(folder))
                            return folder;
                    }
                    catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
                }
            }
        }
        foreach (string name in is2003 ? Variables2003 : Variables2000)
            if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } path && Directory.Exists(path)) return path;
        return null;
    }
}
