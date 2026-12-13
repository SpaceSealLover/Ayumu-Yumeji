namespace Ayumu_Yumeji.Lcf;

public static class MapPicture
{
    public static Picture Render(Game game, Map map, IPageState pages)
    {
        int width = map.Width * TileSet.Size, height = map.Height * TileSet.Size;
        if ((long)width * height > FileLimits.MapPicturePixels) throw new InvalidOperationException("The map is too large to save as one picture.");
        var read = new Dictionary<string, Picture?>(StringComparer.OrdinalIgnoreCase);
        Picture? Load(string folder, string name, bool keyed)
        {
            if (game.Asset(folder, name) is not { } path) return null;
            if (!read.TryGetValue(path, out var picture)) read[path] = picture = PictureFile.Load(path, keyed);
            return picture;
        }
        var canvas = new uint[width * height];
        new Scene(game, map, pages, Load).Region(canvas, 0, 0, width, height);
        return new Picture(width, height, canvas);
    }

    public static (int X, int Y) CharSetFrame(int index, int step, int direction) => (index % 4 * 72 + step * 24, index / 4 * 128 + direction * 32);

    private static void Sprite(uint[] canvas, int wide, int tall, int dx, int dy, Picture sheet, EventPage page)
    {
        var (pattern, direction) = page.Shown(0);
        var (sx, sy) = CharSetFrame(page.CharIndex, pattern, direction);
        for (int y = 0; y < 32; y++)
        {
            int ty = dy + y, fy = sy + y;
            if (ty < 0 || ty >= tall || fy < 0 || fy >= sheet.Height) continue;
            for (int x = 0; x < 24; x++)
            {
                int tx = dx + x, fx = sx + x;
                if (tx < 0 || tx >= wide || fx < 0 || fx >= sheet.Width) continue;
                uint pixel = sheet.Pixels[fy * sheet.Width + fx];
                if (pixel >> 24 == 0) continue;
                canvas[ty * wide + tx] = page.Translucent ? Picture.Over(pixel, canvas[ty * wide + tx], EventPage.TranslucentAlpha) : pixel | 0xFF000000;
            }
        }
    }

    internal sealed class Scene
    {
        private readonly Map _map;
        private readonly TileSet? _tiles;
        private readonly Picture? _back;
        private readonly (MapEvent Event, EventPage Page, Picture? Sheet)[] _events;

        public Scene(Game game, Map map, IPageState pages, Func<string, string, bool, Picture?> load)
        {
            _map = map;
            if (game.Database.Chipsets.TryGetValue(map.ChipsetId, out var chipset) && load("ChipSet", chipset.File, true) is { } chips)
                _tiles = new TileSet(chips, chipset);
            _back = map.HasParallax ? load("Panorama", map.ParallaxName, false) : null;
            var events = new List<(MapEvent, EventPage, Picture?)>();
            foreach (var ev in map.Events.Values.OrderBy(e => e.Y).ThenBy(e => e.Id))
            {
                if (PageRules.Active(ev, pages, game.Database.Is2003) is not { } page) continue;
                if (page.UsesTile)
                {
                    if (page.CharIndex > 0) events.Add((ev, page, null));
                }
                else if (load("CharSet", page.CharSet, true) is { } sheet) events.Add((ev, page, sheet));
            }
            _events = [.. events];
        }

        private static int Wrap(int value, int size) => (value % size + size) % size;

        public void Region(uint[] canvas, int left, int top, int wide, int tall)
        {
            const int size = TileSet.Size;
            int mapWidth = _map.Width * size, mapHeight = _map.Height * size;
            if (_back is { } back)
                for (int y = 0; y < tall; y++)
                {
                    int from = Wrap(top + y, back.Height) * back.Width;
                    for (int x = 0; x < wide; x++) canvas[y * wide + x] = back.Pixels[from + Wrap(left + x, back.Width)] | 0xFF000000;
                }
            else Array.Fill(canvas, 0xFF000000, 0, wide * tall);

            int across = wide / size, down = tall / size, firstX = left / size, firstY = top / size;
            if (left < 0 && left % size != 0) firstX--;
            if (top < 0 && top % size != 0) firstY--;
            int Column(int x) => _map.LoopsHorizontally ? Wrap(firstX + x, _map.Width) : firstX + x >= 0 && firstX + x < _map.Width ? firstX + x : -1;
            int Row(int y) => _map.LoopsVertically ? Wrap(firstY + y, _map.Height) : firstY + y >= 0 && firstY + y < _map.Height ? firstY + y : -1;
            var tiles = _tiles;

            void Layer(bool above)
            {
                if (tiles == null) return;
                for (int y = 0; y < down; y++)
                {
                    int row = Row(y);
                    if (row < 0) continue;
                    for (int x = 0; x < across; x++)
                    {
                        int column = Column(x);
                        if (column < 0) continue;
                        int lower = _map.LowerAt(column, row), upper = _map.UpperAt(column, row);
                        if (tiles.LowerAbove(lower) == above) tiles.Draw(canvas, wide, x * size, y * size, lower, 0, 0);
                        if (tiles.UpperAbove(upper) == above) tiles.Draw(canvas, wide, x * size, y * size, upper, 0, 0);
                    }
                }
            }

            void Events(bool above)
            {
                foreach (var (ev, page, sheet) in _events)
                {
                    if (page.Layer >= 2 != above) continue;
                    for (int turnY = _map.LoopsVertically ? -1 : 0; turnY <= (_map.LoopsVertically ? 1 : 0); turnY++)
                        for (int turnX = _map.LoopsHorizontally ? -1 : 0; turnX <= (_map.LoopsHorizontally ? 1 : 0); turnX++)
                        {
                            int x = ev.X * size + turnX * mapWidth - left, y = ev.Y * size + turnY * mapHeight - top;
                            if (sheet == null)
                            {
                                if (tiles != null && x >= 0 && y >= 0 && x + size <= wide && y + size <= tall) tiles.Draw(canvas, wide, x, y, TileId.Upper + page.CharIndex, 0, 0);
                                continue;
                            }
                            if (x - 4 >= wide || y - 16 >= tall || x + 20 <= 0 || y + 16 <= 0) continue;
                            Sprite(canvas, wide, tall, x - 4, y - 16, sheet, page);
                        }
                }
            }

            Layer(above: false);
            Events(above: false);
            Layer(above: true);
            Events(above: true);
        }
    }
}
