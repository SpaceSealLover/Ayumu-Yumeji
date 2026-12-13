using System.Collections.Concurrent;
using System.Numerics;

using Ayumu_Yumeji.Core;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal readonly record struct Thumbnail(Texture Texture, int Sheet, Vector2 Uv0, Vector2 Uv1, int Width, int Height);

internal sealed class ExplorerThumbnails : IDisposable
{
    private const int SmallAcross = 32, SmallDown = 32, LargeAcross = 8, LargeDown = 8;
    private const int IdleFrames = 300;
    private const int SmallAFrame = 320, LargeAFrame = 12;

    private readonly Game _game;
    private readonly bool _whole;
    private readonly string _path;
    private readonly ILogger _log;
    private readonly MapThumbnails _renderer;

    private readonly record struct Made(int Map, Picture? Small, Picture? Large, bool Asked, int Drawn = 0, double Seconds = 0);
    private readonly ConcurrentQueue<Made> _made = new();

    private readonly Sheet _smallSheet = new(MapThumbnails.SmallWidth, MapThumbnails.SmallHeight, SmallAcross, SmallDown, 0);
    private readonly Sheet _largeSheet = new(MapThumbnails.Width, MapThumbnails.Height, LargeAcross, LargeDown, 64);
    private readonly Dictionary<int, (int Slot, int Width, int Height)> _small = [];
    private readonly Stack<int> _freeSmall = new();
    private int _smallSlots;
    private readonly Dictionary<int, (int Slot, int Width, int Height)> _large = [];
    private readonly List<int> _largeMap = [];
    private readonly List<long> _largeUsed = [];
    private readonly HashSet<int> _asked = [];
    private long _frame;
    private int _largeKept = 320;

    private readonly Lock _gate = new();
    private Dictionary<int, ThumbnailKey> _wanted = [];
    private readonly Dictionary<int, ThumbnailKey> _have = [];
    private readonly SortedSet<int> _needs = [];
    private int[] _first = [];
    private readonly Stack<int> _loads = new();
    private (int[] Ids, string[] Files, (int X, int Y)[] Squares, int[] Tilesets)? _sync;
    private int _total, _done, _drawing;
    private long _began;
    private bool _stop, _opened;
    private ThumbnailFile? _file;
    private readonly Thread[] _workers;
    private readonly SemaphoreSlim _work = new(0);

    public ExplorerThumbnails(Game game, bool whole, string folder, ILogger log)
    {
        (_game, _whole, _log) = (game, whole, log);
        _path = Path.Combine(folder, whole ? "whole.thumbs" : "arrival.thumbs");
        _renderer = new MapThumbnails(game);
        _workers = new Thread[Workers.Count];
        for (int i = 0; i < _workers.Length; i++)
        {
            _workers[i] = new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Explorer thumbnails" };
            _workers[i].Start();
        }
    }

    public bool Whole => _whole;

    public (int Done, int Total) Progress
    {
        get { lock (_gate) return (_done, _total); }
    }

    public void Sync(MapGraph graph)
    {
        var ids = (int[])graph.Ids.Clone();
        var files = new string[ids.Length];
        for (int i = 0; i < ids.Length; i++) files[i] = _game.MapFiles.GetValueOrDefault(ids[i], "");
        var gone = new List<int>();
        foreach (int map in _small.Keys)
            if (graph.NodeOf(map) < 0) gone.Add(map);
        foreach (int map in gone)
        {
            _freeSmall.Push(_small[map].Slot);
            _small.Remove(map);
            Drop(map);
        }
        lock (_gate) _sync = (ids, files, _whole ? new (int, int)[ids.Length] : ((int X, int Y)[])graph.Arrivals.Clone(), (int[])graph.Chipsets.Clone());
        _work.Release();
    }

    public Dictionary<int, ThumbnailKey> Keys(IEnumerable<int> maps)
    {
        lock (_gate) return maps.Where(_wanted.ContainsKey).ToDictionary(map => map, map => _wanted[map]);
    }

    public void First(ReadOnlySpan<int> maps)
    {
        lock (_gate)
        {
            if (_needs.Count == 0) return;
            _first = maps.ToArray();
        }
    }

    public bool Small(int map, out Thumbnail thumbnail)
    {
        if (_small.TryGetValue(map, out var held))
        {
            thumbnail = _smallSheet.At(held.Slot, held.Width, held.Height);
            return true;
        }
        thumbnail = default;
        return false;
    }

    public bool Large(int map, out Thumbnail thumbnail)
    {
        if (_large.TryGetValue(map, out var held))
        {
            _largeUsed[held.Slot] = _frame;
            thumbnail = _largeSheet.At(held.Slot, held.Width, held.Height);
            return true;
        }
        thumbnail = default;
        if (_small.ContainsKey(map) && _asked.Add(map))
        {
            lock (_gate) _loads.Push(map);
            _work.Release();
        }
        return false;
    }

    public void Frame(int largeKept)
    {
        _frame++;
        _largeKept = largeKept;
        if ((_frame & 63) == 0) ShrinkLarge();
        int small = 0, large = 0;
        while (small < SmallAFrame && large < LargeAFrame && _made.TryDequeue(out var made))
        {
            if (made.Drawn > 0)
            {
                _log.Log($"Drew the thumbnails of {Words.Counted(made.Drawn, "map")} in {made.Seconds:0.0} s.");
                continue;
            }
            if (made.Small is { } picture)
            {
                if (!_small.TryGetValue(made.Map, out var held)) held.Slot = _freeSmall.Count > 0 ? _freeSmall.Pop() : _smallSlots++;
                _small[made.Map] = (held.Slot, picture.Width, picture.Height);
                _smallSheet.Write(held.Slot, picture);
                small++;
            }
            else if (!made.Asked && _small.Remove(made.Map, out var none))
            {
                _freeSmall.Push(none.Slot);
                Drop(made.Map);
            }
            if (made.Asked) _asked.Remove(made.Map);
            if (made.Large is { } larger && (made.Asked || _large.ContainsKey(made.Map)))
            {
                if (!_large.TryGetValue(made.Map, out var held) && !LargeSlot(out held.Slot)) continue;
                _large[made.Map] = (held.Slot, larger.Width, larger.Height);
                (_largeMap[held.Slot], _largeUsed[held.Slot]) = (made.Map, _frame);
                _largeSheet.Write(held.Slot, larger);
                large++;
            }
        }
    }

    private bool LargeSlot(out int slot)
    {
        if (_largeMap.Count < _largeKept)
        {
            slot = NewLargeSlot();
            return true;
        }
        slot = -1;
        for (int i = 0; i < _largeUsed.Count; i++)
            if (_largeUsed[i] < _frame - 1 && (slot < 0 || _largeUsed[i] < _largeUsed[slot])) slot = i;
        if (slot < 0) slot = NewLargeSlot();
        else if (_large.TryGetValue(_largeMap[slot], out var held) && held.Slot == slot) _large.Remove(_largeMap[slot]);
        return true;
    }

    private int NewLargeSlot()
    {
        _largeMap.Add(0);
        _largeUsed.Add(0);
        return _largeMap.Count - 1;
    }

    private void ShrinkLarge()
    {
        const int sheet = LargeAcross * LargeDown;
        while (_largeMap.Count > _largeKept)
        {
            int first = (_largeMap.Count - 1) / sheet * sheet;
            if (first < _largeKept) return;
            for (int i = first; i < _largeMap.Count; i++)
                if (_largeUsed[i] >= _frame - IdleFrames) return;
            for (int i = first; i < _largeMap.Count; i++)
                if (_large.TryGetValue(_largeMap[i], out var held) && held.Slot == i) _large.Remove(_largeMap[i]);
            _largeMap.RemoveRange(first, _largeMap.Count - first);
            _largeUsed.RemoveRange(first, _largeUsed.Count - first);
            _largeSheet.ReleaseFrom(first / sheet);
        }
    }

    private void Drop(int map)
    {
        if (_large.Remove(map, out var held)) (_largeMap[held.Slot], _largeUsed[held.Slot]) = (0, 0);
    }

    private sealed class Sheet(int wide, int tall, int across, int down, int number)
    {
        private readonly List<Texture> _textures = [];

        public void Write(int slot, Picture picture)
        {
            int texture = slot / (across * down), place = slot % (across * down);
            while (_textures.Count <= texture) _textures.Add(new Texture(across * wide, down * tall));
            _textures[texture].Write(place % across * wide, place / across * tall, picture.Width, picture.Height, picture.Pixels);
        }

        public Thumbnail At(int slot, int width, int height)
        {
            int texture = slot / (across * down), place = slot % (across * down);
            float x = place % across * wide, y = place / across * tall, fullWidth = across * wide, fullHeight = down * tall;
            return new Thumbnail(_textures[texture], number + texture, new Vector2((x + 0.5f) / fullWidth, (y + 0.5f) / fullHeight),
                                 new Vector2((x + width - 0.5f) / fullWidth, (y + height - 0.5f) / fullHeight), width, height);
        }

        public void Release() => ReleaseFrom(0);

        public void ReleaseFrom(int first)
        {
            for (int i = first; i < _textures.Count; i++) _textures[i].Release();
            if (first < _textures.Count) _textures.RemoveRange(first, _textures.Count - first);
        }
    }

    private void Work()
    {
        while (true)
        {
            _work.Wait();
            for (bool more = true; more;)
            {
                try { more = Next(); }
                catch (Exception ex)
                {
                    if (Interlocked.Exchange(ref _failed, 1) == 0) _log.LogError("Could not draw a thumbnail: " + ex.Message);
                }
            }
            lock (_gate)
                if (_stop) return;
        }
    }

    private int _failed;

    private bool Next()
    {
        (int[] Ids, string[] Files, (int X, int Y)[] Squares, int[] Tilesets)? sync;
        int load = 0, map = 0;
        ThumbnailKey key = default;
        lock (_gate)
        {
            if (_stop) return false;
            sync = _sync;
            _sync = null;
            if (sync != null) _drawing++;
            else if (_loads.Count > 0) load = _loads.Pop();
            else if (_opened && _needs.Count > 0)
            {
                foreach (int wanted in _first)
                    if (_needs.Contains(wanted))
                    {
                        map = wanted;
                        break;
                    }
                if (map == 0) map = _needs.Min;
                _needs.Remove(map);
                key = _wanted[map];
                _drawing++;
            }
            else return false;
        }

        if (sync is { } graph)
        {
            try { Take(graph.Ids, graph.Files, graph.Squares, graph.Tilesets); }
            finally { Finished(0); }
            _work.Release(_workers.Length);
        }
        else if (load != 0) _made.Enqueue(new Made(load, null, _file?.Large(load), Asked: true));
        else
        {
            try
            {
                Workers.Enter();
                (Picture Large, Picture Small)? made;
                try { made = _renderer.Render(map, _whole, key.X, key.Y); }
                finally { Workers.Leave(); }
                try
                {
                    if (made is { } pictures) _file?.Add(map, key, pictures.Large, pictures.Small);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                lock (_gate)
                    if (_wanted.TryGetValue(map, out var now) && now == key) _have[map] = key;
                _made.Enqueue(new Made(map, made?.Small, made?.Large, Asked: false));
            }
            catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException) { }
            finally { Finished(1); }
        }
        return true;
    }

    private void Finished(int drawn)
    {
        int all;
        lock (_gate)
        {
            _done += drawn;
            if (--_drawing > 0 || _needs.Count > 0 || _sync != null) return;
            all = _done;
            if (all >= 50)
                _made.Enqueue(new Made(0, null, null, false, all, (System.Diagnostics.Stopwatch.GetTimestamp() - _began) / (double)System.Diagnostics.Stopwatch.Frequency));
            (_done, _total) = (0, 0);
        }
        _renderer.Forget();
        if (all >= 200) Helper.ReclaimMemory();
    }

    private void Take(int[] ids, string[] files, (int X, int Y)[] squares, int[] tilesets)
    {
        Dictionary<int, (ThumbnailKey Key, Picture Picture)>? stored = null;
        if (!_opened)
        {
            stored = [];
            for (int attempt = 0; _file == null; attempt++)
            {
                try { _file = ThumbnailFile.Open(_path, (map, key, picture) => stored[map] = (key, picture)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (attempt < 20 && ex is IOException)
                    {
                        Thread.Sleep(100);
                        continue;
                    }
                    _log.LogWarning($"Could not open {_path}: {ex.Message} Thumbnails will be redrawn each time the game is opened.");
                    break;
                }
            }
        }

        var wanted = new Dictionary<int, ThumbnailKey>(ids.Length);
        var looks = new Dictionary<int, long>();
        for (int i = 0; i < ids.Length; i++)
        {
            if (files[i].Length == 0) continue;
            try
            {
                var info = new FileInfo(files[i]);
                if (!info.Exists) continue;
                if (!looks.TryGetValue(tilesets[i], out long look)) looks[tilesets[i]] = look = _renderer.Tileset(tilesets[i]);
                wanted[ids[i]] = new ThumbnailKey(info.Length, info.LastWriteTimeUtc.Ticks, squares[i].X, squares[i].Y, look);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        lock (_gate)
        {
            _wanted = wanted;
            _opened = true;
            int before = _needs.Count;
            _needs.Clear();
            foreach (var (map, from) in wanted)
            {
                if (_have.TryGetValue(map, out var have) && have == from) continue;
                if (stored != null && stored.TryGetValue(map, out var kept) && kept.Key == from)
                {
                    _have[map] = from;
                    _made.Enqueue(new Made(map, kept.Picture, null, Asked: false));
                }
                else _needs.Add(map);
            }
            if (_total == 0) _began = System.Diagnostics.Stopwatch.GetTimestamp();
            _total = Math.Max(0, _total - before) + _needs.Count;
            if (_total == _needs.Count) _done = 0;
        }
        try { _file?.Tidy((map, from) => wanted.TryGetValue(map, out var now) && now == from); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_stop) return;
            _stop = true;
        }
        _work.Release(_workers.Length);
        _smallSheet.Release();
        _largeSheet.Release();
        var (workers, file, renderer) = (_workers, this, _renderer);
        _ = Task.Run(() =>
        {
            foreach (var worker in workers) worker.Join();
            file._file?.Dispose();
            renderer.Forget();
        });
    }
}
