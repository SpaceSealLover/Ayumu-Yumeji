using System.Numerics;
using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class Previews
{
    public int Most { get; set; } = 96;

    private readonly FrameKept<(string Path, bool Keyed, int Hue), Texture?> _kept = new();

    public Texture? Get(Game game, string folder, string name, bool keyed = false, int hue = 0)
    {
        if (name.Length == 0 || game.Asset(folder, name) is not { } path) return null;
        return File(path, keyed, hue);
    }

    internal Func<long> Frames { get; init; } = () => ImGui.GetFrameCount();

    private sealed class Loading
    {
        public long Asked;
        public volatile bool Dropped;
        public Task<Picture?> Task = null!;
    }

    private readonly Dictionary<(string Path, bool Keyed, int Hue), Loading> _loading = [];
    private long _swept = -1;

    public Texture? File(string path, bool keyed = false, int hue = 0)
    {
        long frame = Frames();
        var key = (path, keyed, hue);
        if (_kept.TryGet(key, frame, out var kept)) return kept;
        if (frame != _swept) Sweep(frame);
        if (_loading.TryGetValue(key, out var load))
        {
            load.Asked = frame;
            if (!load.Task.IsCompleted) return null;
            _loading.Remove(key);
            var picture = load.Task.Result;
            var texture = picture != null ? new Texture(picture) : null;
            _kept.Add(key, texture, frame, Most, old => old?.Release());
            return texture;
        }
        var started = new Loading { Asked = frame };
        started.Task = Task.Run(() =>
        {
            if (started.Dropped) return null;
            var picture = PictureFile.Load(path, keyed);
            return picture != null && hue != 0 ? picture.HueShifted(hue) : picture;
        });
        _loading[key] = started;
        return null;
    }

    private void Sweep(long frame)
    {
        _swept = frame;
        List<(string, bool, int)>? stale = null;
        foreach (var (key, load) in _loading)
            if (load.Asked < frame - 1) (stale ??= []).Add(key);
        if (stale == null) return;
        foreach (var key in stale)
        {
            _loading[key].Dropped = true;
            _loading.Remove(key);
        }
    }

    public void Clear()
    {
        foreach (var load in _loading.Values) load.Dropped = true;
        _loading.Clear();
        _kept.Clear(texture => texture?.Release());
    }

    public static void DrawFitted(ImDrawListPtr dl, Texture texture, Vector2 at, Vector2 box)
    {
        float scale = MathF.Min(box.X / texture.Width, box.Y / texture.Height);
        bool whole = scale >= 1f;
        if (whole) scale = MathF.Min(MathF.Floor(scale), UI.PixelZoom(4f));
        Vector2 size = new Vector2(texture.Width, texture.Height) * scale, min = at + (box - size) * 0.5f;
        min = new Vector2(MathF.Round(min.X), MathF.Round(min.Y));
        if (whole) Sampling.Pixel(dl);
        dl.AddImage(texture.Ref, min, min + size);
        if (whole) Sampling.Smooth(dl);
    }
}
