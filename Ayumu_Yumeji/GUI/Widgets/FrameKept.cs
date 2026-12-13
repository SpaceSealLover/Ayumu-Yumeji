namespace Ayumu_Yumeji.GUI;

internal sealed class FrameKept<TKey, TValue> where TKey : notnull
{
    private readonly Dictionary<TKey, (TValue Value, long Used)> _items = [];

    public bool TryGet(TKey key, long frame, out TValue value)
    {
        if (_items.TryGetValue(key, out var kept))
        {
            _items[key] = (kept.Value, frame);
            value = kept.Value;
            return true;
        }
        value = default!;
        return false;
    }

    public void Add(TKey key, TValue value, long frame, int most, Action<TValue>? release = null)
    {
        _items[key] = (value, frame);
        if (_items.Count <= most) return;
        var idle = new List<(long Used, TKey Key)>();
        foreach (var (k, kept) in _items)
            if (kept.Used < frame - 1) idle.Add((kept.Used, k));
        idle.Sort((a, b) => a.Used.CompareTo(b.Used));
        foreach (var (_, k) in idle)
        {
            if (_items.Count <= most) break;
            release?.Invoke(_items[k].Value);
            _items.Remove(k);
        }
    }

    public void Clear(Action<TValue>? release = null)
    {
        if (release != null)
            foreach (var (value, _) in _items.Values) release(value);
        _items.Clear();
    }
}
