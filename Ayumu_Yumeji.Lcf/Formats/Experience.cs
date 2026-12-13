namespace Ayumu_Yumeji.Lcf;

public static class Experience
{
    public static int Levels(bool is2003) => RuntimeLimits.Official(Measure.Level, is2003);

    public static int Most(bool is2003) => is2003 ? 9999999 : 999999;

    public static int Total(int level, int start, int extra, int correction, bool is2003)
    {
        int steps = level - 1;
        long sum = 0;
        if (is2003)
        {
            for (int i = 1; i <= steps; i++) sum += start + (long)i * extra + correction;
        }
        else
        {
            // Keep the game's order of operations. Any other order rounds differently.
            double value = start, rate = 1.5 + extra * 0.01;
            for (int i = 0; i < steps; i++)
            {
                sum += (long)Math.Min(correction + value, int.MaxValue);
                value *= rate;
                rate = (level * 0.002 + 0.8) * (rate - 1) + 1;
            }
        }
        return (int)Math.Clamp(sum, int.MinValue, Most(is2003));
    }
}
