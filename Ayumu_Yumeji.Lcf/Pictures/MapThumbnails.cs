using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed class MapThumbnails(Game game)
{
    public const int Width = 160, Height = 120;
    public const int SmallWidth = Width / 4, SmallHeight = Height / 4;
    private const int ScreenTiles = 20, ScreenRows = 15;

    public static int PicturesKept { get; set; } = 64;
    private readonly Dictionary<string, (Picture? Picture, long Used)> _pictures = new(StringComparer.OrdinalIgnoreCase);
    private long _clock;
    private readonly Lock _lock = new();

    private Picture? Load(string folder, string name, bool keyed)
    {
        if (game.Asset(folder, name) is not { } path) return null;
        lock (_lock)
            if (_pictures.TryGetValue(path, out var known))
            {
                _pictures[path] = (known.Picture, ++_clock);
                return known.Picture;
            }
        var picture = PictureFile.Load(path, keyed);
        lock (_lock)
        {
            _pictures[path] = (picture, ++_clock);
            int kept = Math.Max(1, PicturesKept);
            if (_pictures.Count > kept)
                foreach (string old in _pictures.OrderBy(p => p.Value.Used).Take(_pictures.Count - kept * 3 / 4).Select(p => p.Key).ToList())
                    _pictures.Remove(old);
        }
        return picture;
    }

    public void Forget()
    {
        lock (_lock) _pictures.Clear();
    }

    public (Picture Large, Picture Small)? Render(int id, bool whole, int atX, int atY)
    {
        try { return Draw(game.LoadMap(id), whole, atX, atY); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public long Tileset(int id)
    {
        if (!game.Database.Chipsets.TryGetValue(id, out var chipset)) return 0;
        var file = game.Asset("ChipSet", chipset.File) is { } path ? new FileInfo(path) : null;
        string picture = file is { Exists: true } ? $"{file.FullName}|{file.Length}|{file.LastWriteTimeUtc.Ticks}" : chipset.File;
        byte[] above = [.. chipset.PassLower.Concat(chipset.PassUpper).Select(flags => (byte)(flags & Pass.Above))];
        return BinaryPrimitives.ReadInt64LittleEndian(SHA256.HashData([.. Encoding.UTF8.GetBytes(picture), .. above]));
    }

    private (Picture Large, Picture Small) Draw(Map map, bool whole, int atX, int atY)
    {
        var scene = new MapPicture.Scene(game, map, game.Database.NewGame, Load);

        Picture large;
        if (whole)
        {
            int fullWidth = map.Width * TileSet.Size, fullHeight = map.Height * TileSet.Size;
            float scale = MathF.Min(Width / (float)fullWidth, Height / (float)fullHeight);
            var fitted = new Shrunk(fullWidth, fullHeight, Math.Clamp((int)MathF.Round(fullWidth * scale), 1, Width), Math.Clamp((int)MathF.Round(fullHeight * scale), 1, Height));
            var band = new uint[fullWidth * Math.Min(ScreenRows * TileSet.Size, fullHeight)];
            for (int top = 0; top < fullHeight; top += ScreenRows * TileSet.Size)
            {
                int height = Math.Min(ScreenRows * TileSet.Size, fullHeight - top);
                scene.Region(band, 0, top, fullWidth, height);
                fitted.Add(band, 0, top, fullWidth, height);
            }
            large = fitted.Picture();
        }
        else
        {
            if (atX < 0 || atY < 0) (atX, atY) = (map.Width / 2, map.Height / 2);
            int left = atX - 9, top = atY - 7;
            if (!map.LoopsHorizontally) left = Math.Clamp(left, 0, Math.Max(0, map.Width - ScreenTiles));
            if (!map.LoopsVertically) top = Math.Clamp(top, 0, Math.Max(0, map.Height - ScreenRows));
            int width = ScreenTiles * TileSet.Size, height = ScreenRows * TileSet.Size;
            var halved = new Shrunk(width, height, Width, Height);
            var screen = new uint[width * height];
            scene.Region(screen, left * TileSet.Size, top * TileSet.Size, width, height);
            halved.Add(screen, 0, 0, width, height);
            large = halved.Picture();
        }
        var small = new Shrunk(large.Width, large.Height, Math.Max(1, large.Width / 4), Math.Max(1, large.Height / 4));
        small.Add(large.Pixels, 0, 0, large.Width, large.Height);
        return (large, small.Picture());
    }

    private sealed class Shrunk(int fromWidth, int fromHeight, int width, int height)
    {
        private readonly int[] _red = new int[width * height], _green = new int[width * height], _blue = new int[width * height], _count = new int[width * height];
        private readonly int _step = Math.Max(1, Math.Min(fromWidth / width, fromHeight / height) / 4);

        public void Add(uint[] pixels, int left, int top, int wide, int tall)
        {
            for (int y = (_step - top % _step) % _step; y < tall; y += _step)
            {
                int row = (int)((long)(top + y) * height / fromHeight) * width;
                for (int x = (_step - left % _step) % _step; x < wide; x += _step)
                {
                    uint pixel = pixels[y * wide + x];
                    int at = row + (int)((long)(left + x) * width / fromWidth);
                    _red[at] += (int)(pixel & 0xFF);
                    _green[at] += (int)(pixel >> 8 & 0xFF);
                    _blue[at] += (int)(pixel >> 16 & 0xFF);
                    _count[at]++;
                }
            }
        }

        public Picture Picture()
        {
            var pixels = new uint[width * height];
            for (int i = 0; i < pixels.Length; i++)
            {
                int n = Math.Max(1, _count[i]);
                pixels[i] = (uint)(_red[i] / n | _green[i] / n << 8 | _blue[i] / n << 16) | 0xFF000000;
            }
            return new Picture(width, height, pixels);
        }
    }
}
