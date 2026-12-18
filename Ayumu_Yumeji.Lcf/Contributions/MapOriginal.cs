using System.IO.Compression;
using System.Text;
using System.Text.Json.Serialization;

namespace Ayumu_Yumeji.Lcf;

public sealed record EventPrint(int Id, int X, int Y, string Name, List<string> Pages,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Rest = null)
{
    internal static EventPrint Of(MapEvent ev) =>
        new(ev.Id, ev.X, ev.Y, ev.Name, [.. ev.Pages.Select(page => DeltaFolder.Hash(page.Contents()))], ev.Rest is { Count: > 0 } rest ? DeltaFolder.Hash(LcfIO.StructBytes(rest)) : null);

    internal bool SamePlace(EventPrint other) => (X, Y) == (other.X, other.Y);

    internal bool SameContents(EventPrint other) => (Name, Rest) == (other.Name, other.Rest) && Pages.SequenceEqual(other.Pages);
}

public sealed record MapFingerprint(int Map, int Width, int Height, string Settings, string Tiles, List<int> Added, List<EventPrint> Events)
{
    internal static bool IsSound(MapFingerprint? print) => print is { Settings: not null, Tiles: not null, Added: not null, Events: not null } &&
        print.Events.TrueForAll(ev => ev is { Name: not null, Pages: not null } && !ev.Pages.Contains(null!));

    internal static MapFingerprint Of(Map was, Map now)
    {
        var tiles = MapOriginal.Against(now, was.Width, was.Height, [.. was.Lower, .. was.Upper]);
        return new MapFingerprint(was.Id, was.Width, was.Height, Convert.ToBase64String(LcfIO.StructBytes(was.Raw.Except(MapOriginal.NotSettings))),
            tiles.AsSpan().ContainsAnyExcept((ushort)0) ? Packed(LcfIO.NumberBytes<ushort>(tiles)) : "",
            [.. now.Events.Keys.Where(id => !was.Events.ContainsKey(id))],
            [.. was.Events.Values.Where(ev => !now.Events.TryGetValue(ev.Id, out var made) || !ev.Same(made)).Select(EventPrint.Of)]);
    }

    private static string Packed(byte[] bytes)
    {
        using var ms = new MemoryStream();
        using (var packing = new DeflateStream(ms, CompressionLevel.Optimal)) packing.Write(bytes);
        return Convert.ToBase64String(ms.ToArray());
    }

    internal ushort[]? Unpacked()
    {
        if (Width < 1 || Height < 1 || (long)Width * Height > FileLimits.MapSquares) return null;
        var bytes = new byte[Width * Height * 2 * sizeof(ushort)];
        if (Tiles.Length > 0)
        {
            using var packed = new DeflateStream(new MemoryStream(Convert.FromBase64String(Tiles)), CompressionMode.Decompress);
            packed.ReadExactly(bytes);
        }
        return LcfIO.Numbers<ushort>(bytes);
    }
}

internal sealed class MapOriginal
{
    public static readonly int[] NotSettings = [2, 3, 0x47, 0x48, 0x51, 0x5A, 0x5B];

    private readonly Map _events;
    private readonly Dictionary<int, EventPrint?> _prints = [];

    private MapOriginal(Map shape, Map events) => (Shape, _events) = (shape, events);

    public Map Shape { get; }
    public Map? Map => ReferenceEquals(Shape, _events) ? Shape : null;
    public IEnumerable<int> Ids => _events.Events.Keys.Concat(_prints.Keys);

    public static MapOriginal Of(Map map) => new(map, map);

    public static MapOriginal? Of(MapFingerprint print, Map made, Encoding encoding, bool is2003)
    {
        try
        {
            if (print.Unpacked() is not { } mixed) return null;
            var tiles = Against(made, print.Width, print.Height, mixed);
            int squares = print.Width * print.Height;
            var top = LcfIO.ReadStruct(Convert.FromBase64String(print.Settings));
            top.SetInt(2, print.Width);
            top.SetInt(3, print.Height);
            top.Set(0x47, LcfIO.NumberBytes<ushort>(tiles.AsSpan(0, squares)));
            top.Set(0x48, LcfIO.NumberBytes<ushort>(tiles.AsSpan(squares)));
            top.Set(0x51, [0]);
            var original = new MapOriginal(Lcf.Map.FromBytes(Lcf.Map.FileOf(top), "", made.Id, encoding, is2003), made);
            foreach (int id in print.Added) original._prints[id] = null;
            foreach (var ev in print.Events) original._prints[ev.Id] = ev;
            return original;
        }
        catch (Exception ex) when (ex is FormatException or IOException or InvalidDataException or ArgumentException or NullReferenceException) { return null; }
    }

    public EventPrint? Print(int id)
    {
        if (!_prints.TryGetValue(id, out var print)) _prints[id] = print = _events.Events.TryGetValue(id, out var ev) ? EventPrint.Of(ev) : null;
        return print;
    }

    public static ushort[] Against(Map map, int width, int height, ushort[] tiles)
    {
        ushort[] mixed = [.. tiles];
        for (int y = 0; y < Math.Min(height, map.Height); y++)
            for (int x = 0; x < Math.Min(width, map.Width); x++)
            {
                mixed[x + y * width] ^= map.LowerAt(x, y);
                mixed[width * height + x + y * width] ^= map.UpperAt(x, y);
            }
        return mixed;
    }
}
