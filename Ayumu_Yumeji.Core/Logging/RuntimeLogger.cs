namespace Ayumu_Yumeji.Core;

internal sealed class RuntimeLogger : ILogger
{
    private readonly Lock _lock = new();

    private readonly Lock _fileLock = new();
    private double _progressPercent = -1;
    private int _progressCompleted, _progressTotal, _progressFailed, _progressActive;
    private string _progressStage = string.Empty;
    private TextWriter? _logWriter;
    private bool _closed;

    private readonly bool _consoleEnabled;
    private readonly bool _fileLoggingEnabled;

    private volatile int _levels = LogLevel.DefaultMask;
    private volatile int _debugAreas = DebugArea.DefaultMask;

    public RuntimeLogger(bool consoleEnabled = true, bool fileLogging = true)
    {
        _consoleEnabled = consoleEnabled;
        _fileLoggingEnabled = fileLogging;
    }

    public event Action<string, string>? LineLogged;

    public event Action? ProgressChanged;

    public int Levels { set => _levels = value; }

    public int DebugAreas { set => _debugAreas = value; }

    private bool ShowsProgress => _consoleEnabled && LogLevel.Shows(_levels, LogLevel.PrefixInfo);

    private TextWriter LogWriter => _logWriter ??= _fileLoggingEnabled && !_closed ? OpenLogWriter() : TextWriter.Null;

    private static TextWriter OpenLogWriter()
    {
        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        foreach (string path in new[]
        {
            Path.Combine(baseDir, "Ayumu_Yumeji.log"),
            Path.Combine(baseDir, $"Ayumu_Yumeji.{Environment.ProcessId}.log"),
        })
        {
            try
            {
                var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
                return new StreamWriter(stream) { AutoFlush = true };
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return TextWriter.Null;
    }

    public (double pct, int done, int total, int failed, int active, string stage, bool visible) GetProgress()
    {
        lock (_lock)
            return (_progressPercent < 0 ? 0 : _progressPercent, _progressCompleted, _progressTotal,
                    _progressFailed, _progressActive, _progressStage, _progressPercent >= 0);
    }

    private void Write(string level, string message)
    {
        if (!LogLevel.Shows(_levels, level)) return;

        string prefixPlain = $"[{level}] ";
        lock (_lock)
        {
            if (_consoleEnabled)
            {
                bool progressShown = ShowsProgress && _progressPercent >= 0;
                if (progressShown)
                    Console.Write("\r" + new string(' ', Console.WindowWidth - 1) + "\r");

                Console.Write(LogText.PrefixColor + prefixPlain + LogText.GrayColor + message + LogText.ResetColor + "\n");

                if (progressShown)
                    Console.Write(BuildProgressLine());
            }
        }
        if (_fileLoggingEnabled)
        {
            string line = LogText.FileLine(level, message);
            lock (_fileLock) LogWriter.WriteLine(line);
        }
        LineLogged?.Invoke(level, message);
    }

    private string BuildProgressLine()
    {
        int windowWidth = Math.Max(60, Console.WindowWidth - 1);

        string stageText = _progressActive > 1 ? $"{_progressActive} active" : _progressStage;

        string percentStr = $"{_progressPercent:0}%";
        string countStr = _progressFailed > 0
            ? $"{_progressCompleted}/{_progressTotal} ✗{_progressFailed}"
            : $"{_progressCompleted}/{_progressTotal}";
        var plainParts = new List<string> { percentStr, countStr };
        if (!string.IsNullOrEmpty(stageText)) plainParts.Add(stageText);

        const int prefixLen = 7;
        const int barBrackets = 2;
        string suffix = " | " + string.Join(" | ", plainParts);
        int barWidth = Math.Clamp(windowWidth - prefixLen - barBrackets - suffix.Length, 10, 60);
        if (barWidth == 10 && !string.IsNullOrEmpty(stageText))
        {
            plainParts.RemoveAt(plainParts.Count - 1);
            suffix = " | " + string.Join(" | ", plainParts);
            barWidth = Math.Clamp(windowWidth - prefixLen - barBrackets - suffix.Length, 10, 60);
            stageText = string.Empty;
        }

        int filled = (int)Math.Round(barWidth * Math.Clamp(_progressPercent / 100.0, 0, 1));
        string bar = new string('█', filled) + new string('░', barWidth - filled);

        string countColored = _progressFailed > 0
            ? $"{LogText.Green($"{_progressCompleted}/{_progressTotal}")} {LogText.Red($"✗{_progressFailed}")}"
            : LogText.Green(countStr);
        var coloredParts = new List<string> { LogText.Green(percentStr), countColored };
        if (!string.IsNullOrEmpty(stageText)) coloredParts.Add(LogText.White(stageText));

        string div = LogText.GrayColor + " | ";
        string coloredSuffix = div + string.Join(div, coloredParts);

        return $"{LogText.PrefixColor}[INFO] {LogText.ResetColor}{LogText.Green("[" + bar + "]")}{coloredSuffix}{LogText.ResetColor}";
    }

    public void SetProgress(double percent, int completed, int total, int failed, int active = 0, string? stageLabel = null)
    {
        lock (_lock)
        {
            _progressPercent = percent;
            _progressCompleted = completed;
            _progressTotal = total;
            _progressFailed = failed;
            _progressActive = active;
            _progressStage = stageLabel ?? string.Empty;

            if (ShowsProgress)
            {
                Console.Write("\r" + new string(' ', Console.WindowWidth - 1) + "\r");
                Console.Write(BuildProgressLine());
            }
        }
        ProgressChanged?.Invoke();
    }

    public void ClearProgress()
    {
        lock (_lock)
        {
            if (_progressPercent >= 0)
            {
                if (ShowsProgress)
                    Console.Write("\r" + new string(' ', Console.WindowWidth - 1) + "\r");
                _progressPercent = -1;
                _progressCompleted = _progressTotal = _progressFailed = _progressActive = 0;
                _progressStage = string.Empty;
            }
        }
        ProgressChanged?.Invoke();
    }

    public void LogDebug(string area, string message)
    {
        if ((_debugAreas & DebugArea.Bit(area)) != 0) Write(LogLevel.PrefixDebug, message);
    }

    public void Log(string message) => Write(LogLevel.PrefixInfo, message);
    public void LogWarning(string message) => Write(LogLevel.PrefixWarning, message);
    public void LogError(string message) => Write(LogLevel.PrefixError, message);

    public void Close()
    {
        lock (_fileLock)
        {
            _closed = true;
            _logWriter?.Close();
            _logWriter = TextWriter.Null;
        }
    }
}
