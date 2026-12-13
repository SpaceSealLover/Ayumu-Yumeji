namespace Ayumu_Yumeji.Lcf;

public sealed record AnalysisLimits(
    int CallDepth,
    int CallCommands,
    int CalledPage,
    int HeldAtJump,
    int Runs,
    int ArrivalBytes,
    int PointerWrites,
    int PointerReads,
    int Targets,
    int NumberRuns)
{
    public static readonly AnalysisLimits Default = new(4, 16_384, 512, 256, 32, 16_384, 100_000, 1_000, 32, 64);
    public static readonly AnalysisLimits Safe = new(64, 1 << 20, 1 << 15, 1 << 14, 1 << 10, 1 << 20, 10_000_000, 1_000_000, 256, 1 << 12);

    private static AnalysisLimits _current = Default;

    public static AnalysisLimits Current
    {
        get => _current;
        set => (_current, Numbers.MostRuns) = (value, Math.Max(1, value.NumberRuns));
    }
}
