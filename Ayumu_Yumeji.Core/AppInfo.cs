using System.Reflection;

namespace Ayumu_Yumeji.Core;

internal static class AppInfo
{
    public const string Name = "Ayumu Yumeji";

    public static string Version { get; } = ReadVersion();

    public static string NameAndVersion => $"{Name} {Version}";

    private static string ReadVersion()
    {
        string informational = typeof(AppInfo).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "dev";
        int plus = informational.IndexOf('+');
        if (plus < 0) return informational;
        string commit = informational[(plus + 1)..];
        return commit.Length == 0 ? informational[..plus] : commit[..Math.Min(7, commit.Length)];
    }
}
