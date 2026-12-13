using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Core;

internal static class LogText
{
    internal const string GrayColor = "\u001b[38;2;170;170;170m";
    internal const string PrefixColor = "\u001b[38;2;100;100;100m";
    internal const string ResetColor = "\u001b[0m";

    private static readonly Regex _ansiRegex = new(@"\x1B\[[0-9;]*m", RegexOptions.Compiled);

    public static string StripAnsi(string text) => _ansiRegex.Replace(text, string.Empty);

    public static string FileLine(string level, string message) =>
        $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {StripAnsi(message)}";

    internal static string HexColor(string hex) =>
        $"\u001b[38;2;{Convert.ToInt32(hex.Substring(1, 2), 16)};{Convert.ToInt32(hex.Substring(3, 2), 16)};{Convert.ToInt32(hex.Substring(5, 2), 16)}m";

    public static string Color(string text, string hex) => HexColor(hex) + text + GrayColor;

    public static string White(string text) => Color(text, "#FFFFFF");
    public static string Green(string text) => Color(text, "#00FF00");
    public static string Red(string text) => Color(text, "#FF0000");

}
