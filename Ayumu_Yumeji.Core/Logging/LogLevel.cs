namespace Ayumu_Yumeji.Core;

internal static class LogLevel
{
    public const string Debug = "debug";
    public const string Info = "info";
    public const string Warning = "warning";
    public const string Error = "error";

    public static readonly string[] All = [Debug, Info, Warning, Error];

    public const string PrefixDebug = "DEBUG";
    public const string PrefixInfo = "INFO";
    public const string PrefixWarning = "WARN";
    public const string PrefixError = "ERROR";

    public static readonly string[] Default = [Info, Warning, Error];

    public static int Bit(string? level) => level switch
    {
        Debug or PrefixDebug => 1,
        Info or PrefixInfo => 2,
        Warning or PrefixWarning => 4,
        Error or PrefixError => 8,
        _ => 0,
    };

    public static int Mask(IEnumerable<string>? levels) => Flags.Mask(levels, Bit);

    public static readonly int DefaultMask = Mask(Default);

    public static List<string> Values(int mask) => Flags.Values(All, mask, Bit);

    public static bool Shows(int mask, string prefix) => (mask & Bit(prefix)) != 0;
}
