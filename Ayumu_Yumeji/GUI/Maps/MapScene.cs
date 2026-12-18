using System.Numerics;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed record ChunkTextures(Texture? Below, Texture? Above, int Width, int Height);

internal readonly record struct Sprite(Texture Texture, Vector2 Uv0, Vector2 Uv1, int Width, int Height, uint Backing = 0);

internal sealed record TileArt(Chipset? Chipset, TileSet? Tiles, string? Problem)
{
    public static TileArt Load(Game game, Map map)
    {
        if (!game.Database.Chipsets.TryGetValue(map.ChipsetId, out var chipset))
            return new(null, null, $"The database has no tileset {map.ChipsetId}.");
        if (game.Asset("ChipSet", chipset.File) is not { } file)
            return new(chipset, null, chipset.File.Length == 0 ? $"Tileset {chipset.Id} has no picture yet. Pick one on the Database tab, under Tilesets." : $"ChipSet\\{chipset.File} is not in the game folder.");
        if (PictureFile.Load(file, keyed: true) is not { } picture)
            return new(chipset, null, $"ChipSet\\{Path.GetFileName(file)} could not be read.");
        return new(chipset, new TileSet(picture, chipset), null);
    }
}

internal sealed class MapScene : IDisposable
{
    public const int ChunkTiles = 32;
    public const int FrameBudget = 8 * ChunkTiles * ChunkTiles * (TileSet.Size * TileSet.Size + 1);
    public const int SeeThroughAlpha = 128;
    public static long MostBytes { get; set; } = 512L << 20;

    private readonly Game _game;
    private readonly Game? _beside;
    public Map Map { get; }
    public Chipset? Chipset { get; }
    public TileSet? Tiles { get; }
    public string? Problem { get; }

    private readonly int _chunksX, _chunksY;
    private readonly int[][] _waterCells, _animatedCells;
    private readonly Block?[]?[] _blocks = new Block?[2 * Details][];
    private long _bytes;
    private bool _card, _cardFailed;
    private CardAtlas? _atlas;
    private int[] _cells = [];
    private readonly Dictionary<string, (Texture Texture, Picture Picture, uint Key)?> _charSets = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(Picture Picture, int Num, int Den), Texture> _scaledSets = [];
    private readonly Dictionary<(string Name, int X, int Y, int Width, int Height), bool> _empty = [];
    private Texture? _chipsetTexture, _parallax;
    private bool _parallaxTried;
    private long _frame;

    public MapScene(Game game, Map map, TileArt? art = null, Game? beside = null)
    {
        (_game, _beside) = (game, beside);
        Map = map;
        _chunksX = (map.Width + ChunkTiles - 1) / ChunkTiles;
        _chunksY = (map.Height + ChunkTiles - 1) / ChunkTiles;
        _waterCells = new int[_chunksX * _chunksY][];
        _animatedCells = new int[_chunksX * _chunksY][];
        Array.Fill(_waterCells, []);
        Array.Fill(_animatedCells, []);

        (Chipset, Tiles, Problem) = art ?? TileArt.Load(game, map);
        if (Tiles != null) ScanAnimation();
    }

    private string? Asset(string folder, string name) => _game.Asset(folder, name) ?? _beside?.Asset(folder, name);

    private void ScanAnimation()
    {
        for (int cy = 0; cy < _chunksY; cy++)
            for (int cx = 0; cx < _chunksX; cx++) ScanBlock(cx, cy);
    }

    private readonly List<int> _scanWater = [], _scanAnimated = [];

    private void ScanBlock(int cx, int cy)
    {
        _scanWater.Clear();
        _scanAnimated.Clear();
        int tilesX = Math.Min(ChunkTiles, Map.Width - cx * ChunkTiles), tilesY = Math.Min(ChunkTiles, Map.Height - cy * ChunkTiles);
        for (int ty = 0; ty < tilesY; ty++)
            for (int tx = 0; tx < tilesX; tx++)
            {
                int id = Map.Lower[cx * ChunkTiles + tx + (cy * ChunkTiles + ty) * Map.Width];
                if (TileId.IsWater(id)) _scanWater.Add(tx + ty * ChunkTiles);
                else if (TileId.IsAnimated(id)) _scanAnimated.Add(tx + ty * ChunkTiles);
            }
        int index = cx + cy * _chunksX;
        _waterCells[index] = [.. _scanWater];
        _animatedCells[index] = [.. _scanAnimated];
    }

    // The game's 20x15 screen keeps the party on the 10th square across and the 8th down, and stops at the map's edges.
    // A square below 0 means unknown, and the middle of the map is used.
    public static (int Left, int Top, int Wide, int High) Screen(Map map, int x, int y)
    {
        bool known = x >= 0 && y >= 0;
        int centerX = known ? x : map.Width / 2, centerY = known ? y : map.Height / 2;
        int wide = Math.Min(20, map.Width), high = Math.Min(15, map.Height);
        return (Math.Clamp(centerX - 9, 0, map.Width - wide), Math.Clamp(centerY - 7, 0, map.Height - high), wide, high);
    }

    public void Prepare(int left, int top, int wide, int high, CancellationToken cancel)
    {
        if (Tiles == null) return;
        for (int cy = top / ChunkTiles; cy <= Math.Min(_chunksY - 1, (top + high - 1) / ChunkTiles); cy++)
            for (int cx = left / ChunkTiles; cx <= Math.Min(_chunksX - 1, (left + wide - 1) / ChunkTiles); cx++)
            {
                cancel.ThrowIfCancellationRequested();
                int tilesX = Math.Min(ChunkTiles, Map.Width - cx * ChunkTiles), tilesY = Math.Min(ChunkTiles, Map.Height - cy * ChunkTiles);
                for (int ty = 0; ty < tilesY; ty++)
                    for (int tx = 0; tx < tilesX; tx++)
                    {
                        int square = cx * ChunkTiles + tx + (cy * ChunkTiles + ty) * Map.Width;
                        Square(Map.Lower[square], Map.Upper[square], 0, 0);
                    }
            }
    }

    public int ChunksX => _chunksX;
    public int ChunksY => _chunksY;

    public bool SeeThrough { get; set; }

    private const int Details = 4;

    private static int DetailFor(float zoom) => zoom switch { 0.25f => 2, 0.125f => 3, _ => 0 };

    private static int Side(int detail) => detail == 0 ? TileSet.Size : 2 * TileSet.Size >> detail;

    private static int Taken(int detail, int n) => detail == 0 ? n : (n >> 1 << detail) + (1 << detail - 1) - 1 + (n & 1);

    private sealed class Block
    {
        public Texture? Below, Above;
        public ChunkTextures? Drawn;
        public int Water, Animated;
        public bool Stale;
        public long Used;
    }

    public void NextFrame()
    {
        _frame++;
        if (MostBytes > 0 && _bytes > MostBytes) Trim();
    }

    public ChunkTextures? Chunk(int cx, int cy, int waterFrame, int animatedFrame, float zoom, ref int budget)
    {
        if (Tiles == null || cx < 0 || cy < 0 || cx >= _chunksX || cy >= _chunksY) return null;
        if ((CardTiles.On && !_cardFailed) != _card)
        {
            Drop(null);
            _card = !_card;
            if (!_card) ReleaseAtlas();
        }
        int index = cx + cy * _chunksX, detail = DetailFor(zoom);
        var blocks = _blocks[SeeThrough ? Details + detail : detail] ??= new Block?[_chunksX * _chunksY];
        var block = blocks[index];
        if (block == null || block.Stale)
        {
            if (budget <= 0) return block?.Drawn ?? StandIn(index);
            block ??= blocks[index] = new Block();
            budget -= Paint(block, cx, cy, detail, null, waterFrame, animatedFrame);
            (block.Water, block.Animated, block.Stale) = (waterFrame, animatedFrame, false);
        }
        else
        {
            if (block.Water != waterFrame && budget > 0)
            {
                if (_waterCells[index].Length > 0) budget -= Paint(block, cx, cy, detail, _waterCells[index], waterFrame, animatedFrame);
                block.Water = waterFrame;
            }
            if (block.Animated != animatedFrame && budget > 0)
            {
                if (_animatedCells[index].Length > 0) budget -= Paint(block, cx, cy, detail, _animatedCells[index], waterFrame, animatedFrame);
                block.Animated = animatedFrame;
            }
        }
        block.Used = _frame;
        return block.Drawn;
    }

    private ChunkTextures? StandIn(int index)
    {
        for (int n = 0; n < _blocks.Length; n++)
            if (_blocks[(n + (SeeThrough ? Details : 0)) % _blocks.Length]?[index] is { Drawn: { } drawn } other)
            {
                other.Used = _frame;
                return drawn;
            }
        return null;
    }

    private int Paint(Block block, int cx, int cy, int detail, int[]? only, int waterFrame, int animatedFrame)
    {
        if (_card) return PaintOnCard(block, cx, cy, detail, only, waterFrame, animatedFrame);
        int tilesX = Math.Min(ChunkTiles, Map.Width - cx * ChunkTiles), tilesY = Math.Min(ChunkTiles, Map.Height - cy * ChunkTiles);
        int side = Side(detail), width = tilesX * side, height = tilesY * side;
        if (block.Below == null)
        {
            block.Below = new Texture(width, height);
            _bytes += (long)width * height * 4;
            block.Drawn = new ChunkTextures(block.Below, block.Above, tilesX * TileSet.Size, tilesY * TileSet.Size);
        }
        var below = block.Below.Pixels;
        var above = block.Above != null ? block.Above.Pixels : default;
        int count = only?.Length ?? tilesX * tilesY, left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        for (int n = 0; n < count; n++)
        {
            int at = only?[n] ?? n % tilesX + n / tilesX * ChunkTiles, tx = at % ChunkTiles, ty = at / ChunkTiles;
            int square = cx * ChunkTiles + tx + (cy * ChunkTiles + ty) * Map.Width, lower = Map.Lower[square];
            int slot = Square(lower, Map.Upper[square], TileId.IsWater(lower) ? waterFrame : 0, TileId.IsAnimated(lower) ? animatedFrame : 0);
            Put(_squarePixels.AsSpan(slot * 2 * SquarePixels, SquarePixels), below, width, tx * side, ty * side, detail);
            if (block.Above == null && _squareAbove[slot])
            {
                block.Above = new Texture(width, height);
                _bytes += (long)width * height * 4;
                block.Drawn = new ChunkTextures(block.Below, block.Above, tilesX * TileSet.Size, tilesY * TileSet.Size);
                above = block.Above.Pixels;
            }
            if (block.Above != null) Put(_squarePixels.AsSpan(slot * 2 * SquarePixels + SquarePixels, SquarePixels), above, width, tx * side, ty * side, detail);
            (left, top, right, bottom) = (Math.Min(left, tx), Math.Min(top, ty), Math.Max(right, tx), Math.Max(bottom, ty));
        }
        if (count > 0)
        {
            block.Below.Changed(left * side, top * side, (right - left + 1) * side, (bottom - top + 1) * side);
            block.Above?.Changed(left * side, top * side, (right - left + 1) * side, (bottom - top + 1) * side);
        }
        return count * (side * side + 1);
    }

    private const int CardSquare = 64, CardBlock = 128;

    private int PaintOnCard(Block block, int cx, int cy, int detail, int[]? only, int waterFrame, int animatedFrame)
    {
        int tilesX = Math.Min(ChunkTiles, Map.Width - cx * ChunkTiles), tilesY = Math.Min(ChunkTiles, Map.Height - cy * ChunkTiles);
        int side = Side(detail), width = tilesX * side, height = tilesY * side;
        int count = only?.Length ?? tilesX * tilesY;
        if (_cells.Length < count * 3) _cells = new int[count * 3];
        bool above = false;
        for (int n = 0; n < count; n++)
        {
            int at = only?[n] ?? n % tilesX + n / tilesX * ChunkTiles, tx = at % ChunkTiles, ty = at / ChunkTiles;
            int square = cx * ChunkTiles + tx + (cy * ChunkTiles + ty) * Map.Width, lower = Map.Lower[square];
            int slot = Square(lower, Map.Upper[square], TileId.IsWater(lower) ? waterFrame : 0, TileId.IsAnimated(lower) ? animatedFrame : 0);
            (_cells[n * 3], _cells[n * 3 + 1], _cells[n * 3 + 2]) = (tx, ty, slot);
            above |= _squareAbove[slot];
        }
        if (!(_atlas ??= new CardAtlas()).Sync(_squarePixels, _squares.Count))
        {
            _cardFailed = true;
            _card = false;
            Drop(block);
            Release(block);
            ReleaseAtlas();
            return Paint(block, cx, cy, detail, null, waterFrame, animatedFrame);
        }
        if (block.Below == null)
        {
            block.Below = Texture.OnCard(width, height);
            _bytes += (long)width * height * 4;
            block.Drawn = new ChunkTextures(block.Below, block.Above, tilesX * TileSet.Size, tilesY * TileSet.Size);
        }
        if (block.Above == null && above)
        {
            block.Above = Texture.OnCard(width, height);
            _bytes += (long)width * height * 4;
            if (only != null) CardTiles.Clear(block.Above.Name);
            block.Drawn = new ChunkTextures(block.Below, block.Above, tilesX * TileSet.Size, tilesY * TileSet.Size);
        }
        CardTiles.Draw(_atlas, block.Below.Name, block.Above?.Name ?? 0, width, height, side, detail, _cells, count);
        return (count + CardBlock) * CardSquare;
    }

    private static void Put(ReadOnlySpan<uint> square, Span<uint> picture, int width, int x, int y, int detail)
    {
        if (detail == 0)
        {
            for (int row = 0; row < TileSet.Size; row++)
                square.Slice(row * TileSet.Size, TileSet.Size).CopyTo(picture.Slice((y + row) * width + x, TileSet.Size));
            return;
        }
        int side = Side(detail);
        for (int row = 0; row < side; row++)
        {
            var from = square.Slice(Taken(detail, row) * TileSet.Size, TileSet.Size);
            var to = picture.Slice((y + row) * width + x, side);
            for (int col = 0; col < side; col++) to[col] = from[Taken(detail, col)];
        }
    }

    private const int SquarePixels = TileSet.Size * TileSet.Size;
    private readonly Dictionary<long, int> _squares = [];
    private uint[] _squarePixels = new uint[256 * 2 * SquarePixels];
    private bool[] _squareAbove = new bool[256];
    private readonly uint[] _belowSquare = new uint[SquarePixels], _aboveSquare = new uint[SquarePixels], _upperSquare = new uint[SquarePixels];

    private int Square(int lower, int upper, int waterFrame, int animatedFrame)
    {
        long key = (long)lower << 32 | (long)(ushort)upper << 8 | (long)(waterFrame << 4 | animatedFrame) | (SeeThrough ? 1L << 24 : 0L);
        if (_squares.TryGetValue(key, out int slot)) return slot;
        slot = _squares.Count;
        if ((slot + 1) * 2 * SquarePixels > _squarePixels.Length)
        {
            Array.Resize(ref _squarePixels, _squarePixels.Length * 2);
            Array.Resize(ref _squareAbove, _squareAbove.Length * 2);
        }
        Array.Clear(_belowSquare);
        Array.Clear(_aboveSquare);
        bool lowerAbove = Tiles!.LowerAbove(lower), upperAbove = Tiles.UpperAbove(upper);
        Tiles.Draw(lowerAbove ? _aboveSquare : _belowSquare, TileSet.Size, 0, 0, lower, waterFrame, animatedFrame);
        var upperPart = upperAbove ? _aboveSquare : _belowSquare;
        if (SeeThrough)
        {
            Array.Clear(_upperSquare);
            Tiles.Draw(_upperSquare, TileSet.Size, 0, 0, upper, waterFrame, animatedFrame);
            for (int i = 0; i < SquarePixels; i++)
                if (_upperSquare[i] >> 24 != 0) upperPart[i] = Picture.Over(_upperSquare[i], upperPart[i], SeeThroughAlpha);
        }
        else Tiles.Draw(upperPart, TileSet.Size, 0, 0, upper, waterFrame, animatedFrame);
        _belowSquare.CopyTo(_squarePixels, slot * 2 * SquarePixels);
        _aboveSquare.CopyTo(_squarePixels, slot * 2 * SquarePixels + SquarePixels);
        _squareAbove[slot] = (lowerAbove || upperAbove) && _aboveSquare.AsSpan().ContainsAnyExcept(0u);
        _squares[key] = slot;
        return slot;
    }

    private void Trim()
    {
        var idle = new List<(long Used, int Slot, int Index)>();
        for (int slot = 0; slot < _blocks.Length; slot++)
            if (_blocks[slot] is { } blocks)
                for (int i = 0; i < blocks.Length; i++)
                    if (blocks[i] is { } block && block.Used < _frame - 1) idle.Add((block.Used, slot, i));
        idle.Sort();
        foreach (var (_, slot, index) in idle)
        {
            if (_bytes <= MostBytes * 3 / 4) break;
            Release(_blocks[slot]![index]!);
            _blocks[slot]![index] = null;
        }
    }

    private void Drop(Block? keep)
    {
        foreach (var blocks in _blocks)
            if (blocks != null)
                for (int i = 0; i < blocks.Length; i++)
                    if (blocks[i] is { } block && block != keep)
                    {
                        Release(block);
                        blocks[i] = null;
                    }
    }

    private void ReleaseAtlas()
    {
        _atlas?.Dispose();
        _atlas = null;
    }

    private void Release(Block block)
    {
        Release(block.Below);
        Release(block.Above);
        (block.Below, block.Above, block.Drawn) = (null, null, null);
    }

    private void Release(Texture? texture)
    {
        if (texture == null) return;
        _bytes -= (long)texture.Width * texture.Height * 4;
        texture.Release();
    }

    public void InvalidateChunk(int cx, int cy)
    {
        if (cx < 0 || cy < 0 || cx >= _chunksX || cy >= _chunksY) return;
        int index = cx + cy * _chunksX;
        foreach (var blocks in _blocks)
            if (blocks?[index] is { } block) block.Stale = true;
        ScanBlock(cx, cy);
    }

    public const int PaletteColumns = 6;
    private Texture? _lowerPalette, _upperPalette;

    public Texture? Palette(bool upper)
    {
        if (Tiles == null) return null;
        ref Texture? kept = ref (upper ? ref _upperPalette : ref _lowerPalette);
        return kept ??= new Texture(Tiles.Palette(upper, PaletteColumns));
    }

    private readonly Dictionary<string, Task<Picture?>> _reading = new(StringComparer.OrdinalIgnoreCase);

    private (Texture Texture, Picture Picture, uint Key)? CharSet(string name)
    {
        if (_charSets.TryGetValue(name, out var sheet)) return sheet;
        if (!_reading.TryGetValue(name, out var task))
        {
            string? file = Asset("CharSet", name);
            if (file != null) _reading[name] = Task.Run(() => PictureFile.Load(file, keyed: true));
            else _charSets[name] = null;
            return null;
        }
        if (!task.IsCompleted) return null;
        _reading.Remove(name);
        sheet = null;
        if (task.Result is { } picture)
        {
            int clear = Array.FindIndex(picture.Pixels, pixel => pixel >> 24 == 0);
            sheet = (new Texture(picture), picture, clear < 0 ? 0u : picture.Pixels[clear] | 0xFF000000u);
        }
        _charSets[name] = sheet;
        return sheet;
    }

    public (Texture Texture, Picture Picture, uint Key)? Sheet(string name) => CharSet(name);

    private bool Empty(string name, Picture picture, int x, int y, int width, int height)
    {
        var key = (name, x, y, width, height);
        if (_empty.TryGetValue(key, out bool empty)) return empty;
        empty = true;
        for (int row = y; row < y + height && empty; row++)
            empty = !AnyOpaque(picture.Pixels.AsSpan(row * picture.Width + x, width));
        return _empty[key] = empty;
    }

    private static bool AnyOpaque(ReadOnlySpan<uint> pixels)
    {
        foreach (uint pixel in pixels)
            if (pixel >> 24 != 0) return true;
        return false;
    }

    public Texture? ChipsetTexture => _chipsetTexture ??= Tiles == null ? null : new Texture(Tiles.Picture);

    private Task<Picture?>? _parallaxReading;

    public Texture? Parallax
    {
        get
        {
            if (_parallaxTried) return _parallax;
            if (_parallaxReading == null)
            {
                string? file = Map.HasParallax ? Asset("Panorama", Map.ParallaxName) : null;
                if (file == null) return null;
                _parallaxReading = Task.Run(() => PictureFile.Load(file, keyed: false));
                return null;
            }
            if (!_parallaxReading.IsCompleted) return null;
            _parallaxTried = true;
            if (_parallaxReading.Result is { } picture) _parallax = new Texture(picture);
            return _parallax;
        }
    }

    private (Texture Sheet, Picture Picture, uint Key, int X, int Y)? Frame(EventPage page, int step, int direction)
    {
        if (page.CharIndex is < 0 or > 7 || CharSet(page.CharSet) is not { } found) return null;
        var (x, y) = MapPicture.CharSetFrame(page.CharIndex, step, direction);
        return x + 24 > found.Texture.Width || y + 32 > found.Texture.Height ? null : (found.Texture, found.Picture, found.Key, x, y);
    }

    private static (int X, int Y)? UpperTile(EventPage page)
    {
        if (page.CharIndex is <= 0 or > 143) return null;
        int n = page.CharIndex;
        var (col, row) = n < 48 ? (18 + n % 6, 8 + n / 6) : (24 + (n - 48) % 6, (n - 48) / 6);
        return (col * 16, row * 16);
    }

    private static Sprite Cut(Texture texture, int x, int y, int width, int height) =>
        new(texture, new Vector2((float)x / texture.Width, (float)y / texture.Height),
            new Vector2((float)(x + width) / texture.Width, (float)(y + height) / texture.Height), width, height);

    public Sprite? GameSprite(EventPage page, long ticks)
    {
        if (page.UsesTile)
            return UpperTile(page) is { } tile && ChipsetTexture is { } chips ? Cut(chips, tile.X, tile.Y, 16, 16) : null;
        var (step, direction) = page.Shown(ticks);
        if (Frame(page, step, direction) is not { } frame || Empty(page.CharSet, frame.Picture, frame.X, frame.Y, 24, 32)) return null;
        return Cut(frame.Sheet, frame.X, frame.Y, 24, 32);
    }

    public bool DrawsNothing(EventPage page)
    {
        if (page.UsesTile) return UpperTile(page) == null || ChipsetTexture == null;
        foreach (var (step, direction) in page.ShownFrames())
            if (Frame(page, step, direction) is { } frame && !Empty(page.CharSet, frame.Picture, frame.X, frame.Y, 24, 32)) return false;
        return true;
    }

    public Sprite? EditorSprite(EventPage page, int num, int den)
    {
        if (page.UsesTile)
        {
            if (UpperTile(page) is not { } tile || ChipsetTexture is not { } chips || Tiles == null ||
                Empty("", Tiles.Picture, tile.X + 2, tile.Y + 2, 12, 12)) return null;
            return Cut(chips, tile.X + 2, tile.Y + 2, 12, 12);
        }
        if (Frame(page, Math.Clamp(page.Pattern, 0, 2), Math.Clamp(page.Direction, 0, 3)) is not { } frame) return null;
        int x = frame.X, y = frame.Y + 4;
        if (Empty(page.CharSet, frame.Picture, x, y, 24, 24)) return null;
        if (den == 1) return Cut(frame.Sheet, x, y, 24, 24) with { Backing = frame.Key };
        if (!_scaledSets.TryGetValue((frame.Picture, num, den), out var scaled))
            _scaledSets[(frame.Picture, num, den)] = scaled = new Texture(frame.Picture.Scaled(num, den));
        return Cut(scaled, x * num / den, y * num / den, 24 * num / den, 24 * num / den) with { Backing = frame.Key };
    }

    public void Dispose()
    {
        Drop(null);
        ReleaseAtlas();
        foreach (var sheet in _charSets.Values) sheet?.Texture.Release();
        _charSets.Clear();
        foreach (var scaled in _scaledSets.Values) scaled.Release();
        _scaledSets.Clear();
        _chipsetTexture?.Release();
        _parallax?.Release();
        _lowerPalette?.Release();
        _upperPalette?.Release();
        _chipsetTexture = _parallax = _lowerPalette = _upperPalette = null;
    }
}
