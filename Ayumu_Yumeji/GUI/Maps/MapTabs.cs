using System.Numerics;

namespace Ayumu_Yumeji.GUI;

internal readonly record struct MapView(Vector2 Center, float Zoom, int[] Chosen, int Selected, int Page, int Anchor, int Area);

internal sealed class MapTabs
{
    internal sealed class Tab(int key, int map)
    {
        public int Key { get; } = key;
        public int Map { get; set; } = map;
        public MapView? View { get; set; }
    }

    private readonly record struct Replaced(int Key, int Map, MapView? View, double At);

    private readonly List<Tab> _tabs = [];
    private int _keys;
    private Replaced? _replaced;

    public IReadOnlyList<Tab> All => _tabs;

    public int Active { get; private set; } = -1;

    public Tab? Current => Active >= 0 ? _tabs[Active] : null;

    public IEnumerable<int> Maps => _tabs.Select(tab => tab.Map);

    public int IndexOf(int map) => _tabs.FindIndex(tab => tab.Map == map);

    public int IndexOfKey(int key) => _tabs.FindIndex(tab => tab.Key == key);

    public bool Holds(int map) => IndexOf(map) >= 0 || _replaced?.Map == map;

    public void Show(int map, double at)
    {
        if (IndexOf(map) >= 0 || Current is not { } tab)
        {
            Open(map);
            return;
        }
        _replaced = new Replaced(tab.Key, tab.Map, tab.View, at);
        (tab.Map, tab.View) = (map, null);
    }

    public void Open(int map)
    {
        _replaced = null;
        int at = IndexOf(map);
        if (at >= 0)
        {
            Active = at;
            return;
        }
        _tabs.Add(new Tab(++_keys, map));
        Active = _tabs.Count - 1;
    }

    public void OpenTwice(int map, double at, double within)
    {
        if (_replaced is { } was && Current is { } tab && tab.Key == was.Key && tab.Map == map && at - was.At <= within)
            (tab.Map, tab.View) = (was.Map, was.View);
        Open(map);
    }

    public void Activate(int index)
    {
        if (index < 0 || index >= _tabs.Count) return;
        _replaced = null;
        Active = index;
    }

    public int Beside(int by) => _tabs.Count == 0 ? -1 : ((Active + by) % _tabs.Count + _tabs.Count) % _tabs.Count;

    public void Close(int index)
    {
        if (index < 0 || index >= _tabs.Count) return;
        _replaced = null;
        _tabs.RemoveAt(index);
        if (index < Active || Active == _tabs.Count) Active--;
    }

    public void Reorder(List<int> keys)
    {
        if (keys.Count != _tabs.Count || !_tabs.TrueForAll(tab => keys.Contains(tab.Key))) return;
        var current = Current;
        _tabs.Sort((a, b) => keys.IndexOf(a.Key).CompareTo(keys.IndexOf(b.Key)));
        Active = current == null ? -1 : _tabs.IndexOf(current);
    }

    public void Restore(IEnumerable<int> maps, int active, Func<int, bool> exists)
    {
        Clear();
        foreach (int map in maps)
            if (exists(map) && IndexOf(map) < 0) _tabs.Add(new Tab(++_keys, map));
        if (exists(active)) Open(active);
        else Active = _tabs.Count > 0 ? 0 : -1;
    }

    public void Clear()
    {
        _tabs.Clear();
        (Active, _replaced) = (-1, null);
    }
}
