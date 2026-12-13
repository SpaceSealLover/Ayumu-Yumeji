namespace Ayumu_Yumeji.Core;

internal interface ILogger
{
    int Levels { set; }

    int DebugAreas { set; }

    void LogDebug(string area, string message);
    void Log(string message);
    void LogWarning(string message);
    void LogError(string message);

    event Action<string, string>? LineLogged;

    event Action? ProgressChanged;

    (double pct, int done, int total, int failed, int active, string stage, bool visible) GetProgress();

    void SetProgress(double percent, int completed, int total, int failed, int active = 0, string? stageLabel = null);

    void ClearProgress();

    void Close();
}
