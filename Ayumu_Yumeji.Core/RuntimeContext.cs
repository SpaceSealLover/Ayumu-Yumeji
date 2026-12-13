namespace Ayumu_Yumeji.Core;

internal sealed class RuntimeContext(ILogger log)
{
    public ILogger Log { get; } = log;

    private static readonly AsyncLocal<RuntimeContext?> _scoped = new();

    private static RuntimeContext _fallback = new(new RuntimeLogger(consoleEnabled: false, fileLogging: false));

    public static RuntimeContext Current => _scoped.Value ?? _fallback;

    public static void Install(RuntimeContext context) => _fallback = context;

}
