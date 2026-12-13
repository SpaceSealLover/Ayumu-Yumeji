namespace Ayumu_Yumeji.GUI;

internal sealed partial class DisplayVBlank
{
    private const double EarliestHandOver = 0.0015, SlowFrame = 0.0027;

    private const double SameRate = 0.01;

    private const double LatestHandOver = 0.0005;

    // SDL.DelayNS can wake up to half a millisecond late.
    private const double HandOverEarly = 0.0003;

    private const double ClearOfBlank = 0.0015;

    private const double Lead = 0.0005;

    private const double DefaultCutOff = 0.45;

    internal static bool EveryTickBand(double period, double tick) => period - tick >= tick * SameRate && period < 2 * tick;

    internal static int EveryTick(double period, double tick, double last, double cutOff,
                                  Span<(double Tick, double Start, double HandOver, double Show)> frames)
    {
        double afterTick = AfterTick(tick);
        double t = last + Math.Ceiling((-2 * Lead - afterTick - last) / tick - 1e-9) * tick;
        int count = 0;
        for (; t + afterTick < period - Lead && count < frames.Length; t += tick)
            frames[count++] = (t, Math.Max(0, Math.Min(t + afterTick, period - ClearOfBlank)), t + EarliestHandOver,
                               Math.Ceiling((t + tick + cutOff) / period - 1e-9) * period);
        return count;
    }

    private const double LeastCollection = 0.0005;

    internal static double Budget(double period, double tick, int divider, double cutOff)
    {
        bool band = EveryTickBand(period, tick);
        if (divider == 1 && (band || period - tick < tick * SameRate))
            return Math.Max(0, tick - AfterTick(tick) - LatestHandOver + Math.Min(LeastCollection, tick / 4));
        double stretch = divider * period;
        return Math.Max(0, band ? stretch - period + tick - cutOff - LatestHandOver : stretch - tick / 2 - LatestHandOver);
    }

    private const double LongestStretch = 1.0;

    private const double Headroom = 0.8, StepDown = 0.6;

    internal static int Divide(int divider, double cost, double period, double tick, double cutOff, double sinceChange)
    {
        int most = Math.Max(1, (int)Math.Min(LongestStretch / period, int.MaxValue / 2));
        int next = Math.Clamp(divider, 1, most);
        while (next < most && !(Budget(period, tick, next, cutOff) * Headroom > cost)) next++;
        if (next == divider && sinceChange >= 1)
            while (next > 1 && cost < StepDown * Budget(period, tick, next - 1, cutOff)) next--;
        return next;
    }

    private static double AfterTick(double period) =>
        Math.Max(EarliestHandOver, Math.Min(period / 2, period - SlowFrame));

    internal static (double Start, double HandOver, double Show) Schedule(double period, double tick, double last, int divider = 1)
    {
        if (divider == 1 && period - tick < tick * SameRate)
        {
            double phase = last % period;
            double start = Math.Max(0, Math.Min((phase + period + AfterTick(period)) % period, period - ClearOfBlank));
            double before = last + Math.Floor((start - last) / tick) * tick;
            double shown = Math.Ceiling((before + tick * 1.5) / period - 1e-9) * period;
            return (start, Math.Max(start, before + EarliestHandOver), shown);
        }
        double stretch = divider * period, show = 2 * stretch;
        return (stretch - tick, Math.Min(Math.Max(show - period / 2 - tick - HandOverEarly, Feeding(show - period, last, tick) + EarliestHandOver),
                                         Feeding(show, last, tick) - LatestHandOver), show);
    }

    internal static (double Start, double HandOver, double Show) ScheduleInBand(double period, double tick, double last, int divider,
                                                                               double cutOff)
    {
        double stretch = divider * period, show = 2 * stretch, before = Feeding(show - period, last, tick, cutOff);
        return (stretch - tick, Math.Min(before + EarliestHandOver, before + tick - LatestHandOver), show);
    }

    internal static double Feeding(double blankAt, double last, double tick) => Feeding(blankAt, last, tick, tick / 2);

    internal static double Feeding(double blankAt, double last, double tick, double cutOff) =>
        last + Math.Floor((blankAt - cutOff - last) / tick) * tick;
}
