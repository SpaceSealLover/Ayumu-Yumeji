namespace Ayumu_Yumeji.GUI;

internal sealed class CutOffFit
{
    private const int Kept = 64, Needed = 16;

    private readonly long[] _lower = new long[Kept], _upper = new long[Kept];
    private int _lowerCount, _lowerNext, _upperCount, _upperNext;

    private long _feedTick, _feedBlank, _afterFeed;

    public void Add(long tick, long shownAt)
    {
        if (_feedBlank != 0 && _afterFeed == 0 && tick > _feedTick) _afterFeed = tick;
        if (shownAt == 0) return;
        if (shownAt > _feedBlank)
        {
            if (_feedBlank != 0)
            {
                Keep(_upper, ref _upperCount, ref _upperNext, _feedBlank - _feedTick);
                if (_afterFeed != 0 && _afterFeed < _feedBlank) Keep(_lower, ref _lowerCount, ref _lowerNext, _feedBlank - _afterFeed);
            }
            (_feedTick, _feedBlank, _afterFeed) = (tick, shownAt, 0);
        }
        else if (shownAt == _feedBlank && tick > _feedTick) (_feedTick, _afterFeed) = (tick, 0);
    }

    public double CutOff
    {
        get
        {
            if (_lowerCount < Needed || _upperCount < Needed) return double.NaN;
            long least = long.MaxValue;
            for (int i = 0; i < _upperCount; i++) least = Math.Min(least, _upper[i]);
            long highest = long.MinValue, second = long.MinValue;
            int under = 0;
            for (int i = 0; i < _lowerCount; i++)
            {
                long bound = _lower[i];
                if (bound >= least) continue;
                under++;
                if (bound > highest) (second, highest) = (highest, bound);
                else if (bound > second) second = bound;
            }
            return under < Needed ? double.NaN : second;
        }
    }

    private static void Keep(long[] ring, ref int count, ref int next, long value)
    {
        ring[next] = value;
        next = (next + 1) % Kept;
        count = Math.Min(count + 1, Kept);
    }
}
