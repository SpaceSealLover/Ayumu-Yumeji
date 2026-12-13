using System.Diagnostics;

namespace Ayumu_Yumeji.GUI;

internal sealed class BlankGrid
{
    private const int Recent = 64, Stretch = 16, Anchors = 32, MinAnchors = 8, MovesWithin = 256;

    private static readonly long Drift = Stopwatch.Frequency / 2000;
    private static readonly double Clean = Stopwatch.Frequency / 4000.0;
    private readonly long _early;

    private readonly long[] _wakes = new long[Recent], _numbers = new long[Recent];
    private readonly long[] _anchorWakes = new long[Anchors], _anchorNumbers = new long[Anchors];
    private readonly double[] _slopes = new double[Anchors * (Anchors - 1) / 2], _residuals = new double[Anchors];
    private readonly double _nominal;
    private double _period;
    private bool _established, _started;
    private int _count, _next, _anchorCount, _anchorNext, _inStretch;
    private long _number, _blank;
    private long _bestWake, _bestNumber;
    private long _movedBefore = -MovesWithin, _movedLast = -MovesWithin;

    public BlankGrid(double period)
    {
        _nominal = _period = period;
        _early = Math.Min(Stopwatch.Frequency / 4000, (long)(period / 8));
    }

    public long Number => _number;

    public long Add(long wake)
    {
        if (_started)
        {
            double steps = _established ? Math.Floor((wake - _blank + _early) / _period) : Math.Round((wake - _blank) / _period);
            if (steps < 1) Moved();
            else _number += (long)steps;
        }
        _started = true;
        Keep(wake);
        if (!_established) return _blank = wake;
        long blank = Earliest(wake);
        if (_count >= Stretch && LeastLate(blank) > Drift)
        {
            Moved();
            Keep(wake);
            blank = wake;
        }
        return _blank = blank;
    }

    private void Keep(long wake)
    {
        _wakes[_next] = wake;
        _numbers[_next] = _number;
        _next = (_next + 1) % Recent;
        _count = Math.Min(_count + 1, Recent);
        if (_inStretch == 0 || wake - _bestWake < (_number - _bestNumber) * _period)
            (_bestWake, _bestNumber) = (wake, _number);
        if (++_inStretch < Stretch) return;
        _inStretch = 0;
        _anchorWakes[_anchorNext] = _bestWake;
        _anchorNumbers[_anchorNext] = _bestNumber;
        _anchorNext = (_anchorNext + 1) % Anchors;
        _anchorCount = Math.Min(_anchorCount + 1, Anchors);
        if (_anchorCount >= MinAnchors) Fit();
    }

    private void Fit()
    {
        int count = 0;
        for (int a = 0; a < _anchorCount; a++)
            for (int b = a + 1; b < _anchorCount; b++)
                _slopes[count++] = (double)(_anchorWakes[b] - _anchorWakes[a]) / (_anchorNumbers[b] - _anchorNumbers[a]);
        var slopes = _slopes.AsSpan(0, count);
        slopes.Sort();
        double period = count % 2 == 1 ? slopes[count / 2] : (slopes[count / 2 - 1] + slopes[count / 2]) / 2;
        var residuals = _residuals.AsSpan(0, _anchorCount);
        for (int i = 0; i < _anchorCount; i++)
            residuals[i] = _anchorWakes[i] - _anchorWakes[0] - (_anchorNumbers[i] - _anchorNumbers[0]) * period;
        residuals.Sort();
        double middle = residuals[_anchorCount / 2];
        int on = 0;
        foreach (double r in residuals)
            if (Math.Abs(r - middle) <= Clean) on++;
        if (on * 4 < _anchorCount * 3) return;
        _period = period;
        _established = true;
    }

    private long Earliest(long wake)
    {
        double earliest = 0;
        for (int i = 0; i < _count; i++)
            earliest = Math.Min(earliest, _wakes[i] - wake + (_number - _numbers[i]) * _period);
        return wake + (long)Math.Floor(earliest);
    }

    private double LeastLate(long blank)
    {
        double least = double.MaxValue;
        for (int i = 1; i <= Stretch; i++)
        {
            int k = (_next - i + Recent) % Recent;
            least = Math.Min(least, _wakes[k] - blank - (_numbers[k] - _number) * _period);
        }
        return least;
    }

    private void Moved()
    {
        _count = _next = _anchorCount = _anchorNext = _inStretch = 0;
        if (_number - _movedBefore < MovesWithin)
        {
            _established = false;
            _period = _nominal;
            _movedBefore = _movedLast = _number - MovesWithin;
            return;
        }
        (_movedBefore, _movedLast) = (_movedLast, _number);
    }
}
