namespace Ayumu_Yumeji.Lcf;

public sealed class UndoList<T> where T : class
{
    private readonly List<T> _done = [], _undone = [];

    public T? Next(bool again) => (again ? _undone : _done).LastOrDefault();

    public void Add(T step, int most)
    {
        _done.Add(step);
        _undone.Clear();
        if (most > 0 && _done.Count > most) _done.RemoveRange(0, _done.Count - most);
    }

    public void Move(bool again)
    {
        var (from, to) = again ? (_undone, _done) : (_done, _undone);
        to.Add(from[^1]);
        from.RemoveAt(from.Count - 1);
    }

    public void Clear()
    {
        _done.Clear();
        _undone.Clear();
    }
}
