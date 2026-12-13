namespace Ayumu_Yumeji.Lcf;

public sealed class Numbers
{
    internal static int MostRuns { get; set; } = AnalysisLimits.Default.NumberRuns;
    private readonly List<(int From, int To)> _runs = [];

    public bool Anything { get; private set; }
    public IReadOnlyList<(int From, int To)> Runs => _runs;
    public long Size => _runs.Sum(r => (long)r.To - r.From + 1);

    public static Numbers Any() => new() { Anything = true };

    public static Numbers Of(int from, int to)
    {
        var numbers = new Numbers();
        numbers.Add(from, to);
        return numbers;
    }

    public Numbers Copy()
    {
        var copy = new Numbers { Anything = Anything };
        copy._runs.AddRange(_runs);
        return copy;
    }

    public bool Single(out int number)
    {
        bool single = !Anything && _runs.Count == 1 && _runs[0].From == _runs[0].To;
        number = single ? _runs[0].From : 0;
        return single;
    }

    public bool Contains(int number) => Anything || _runs.Exists(r => r.From <= number && number <= r.To);

    public bool Add(int from, int to)
    {
        if (Anything) return false;
        if (from > to) (from, to) = (to, from);
        int first = 0;
        while (first < _runs.Count && (long)_runs[first].To + 1 < from) first++;
        if (first < _runs.Count && _runs[first].From <= from && to <= _runs[first].To) return false;
        int last = first;
        while (last < _runs.Count && _runs[last].From <= (long)to + 1)
        {
            (from, to) = (Math.Min(from, _runs[last].From), Math.Max(to, _runs[last].To));
            last++;
        }
        _runs.RemoveRange(first, last - first);
        _runs.Insert(first, (from, to));
        if (_runs.Count > MostRuns)
        {
            var whole = (_runs[0].From, _runs[^1].To);
            _runs.Clear();
            _runs.Add(whole);
        }
        return true;
    }

    public bool Add(Numbers other)
    {
        if (Anything || ReferenceEquals(other, this)) return false;
        if (other.Anything)
        {
            Anything = true;
            _runs.Clear();
            return true;
        }
        bool added = false;
        foreach (var (from, to) in other._runs) added |= Add(from, to);
        return added;
    }
}
