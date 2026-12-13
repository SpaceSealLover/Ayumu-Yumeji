namespace Ayumu_Yumeji.Core;

internal static class Logger
{
    private static ILogger Sink => RuntimeContext.Current.Log;

    public static void Log(string message) => Sink.Log(message);
    public static void LogWarning(string message) => Sink.LogWarning(message);

}
