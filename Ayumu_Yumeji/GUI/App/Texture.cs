using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class Texture
{
    private readonly ImTextureDataPtr _data;
    private readonly uint _name;

    public int Width { get; }
    public int Height { get; }

    public Texture(uint[] pixels, int width, int height)
    {
        (Width, Height) = (width, height);
        _data = ImGui.ImTextureData();
        _data.Create(ImTextureFormat.Rgba32, width, height);
        unsafe
        {
            fixed (uint* source = pixels)
                Buffer.MemoryCopy(source, _data.GetPixels(), (long)width * height * 4, (long)width * height * 4);
        }
        _data.SetStatus(ImTextureStatus.WantCreate);
        ImGuiP.RegisterUserTexture(_data);
    }

    public Texture(Picture picture) : this(picture.Pixels, picture.Width, picture.Height) { }

    private Texture(uint name, int width, int height) => (_name, Width, Height) = (name, width, height);

    public static Texture OnCard(int width, int height) => new(CardTiles.NewTexture(width, height), width, height);

    public uint Name => _name;

    public unsafe Texture(int width, int height)
    {
        (Width, Height) = (width, height);
        _data = ImGui.ImTextureData();
        _data.Create(ImTextureFormat.Rgba32, width, height);
        new Span<byte>(_data.GetPixels(), width * height * 4).Clear();
        _data.SetStatus(ImTextureStatus.WantCreate);
        ImGuiP.RegisterUserTexture(_data);
    }

    public unsafe void Write(int x, int y, int wide, int tall, uint[] pixels)
    {
        if (_name != 0) throw new InvalidOperationException("A texture on the card has no pixels to write.");
        fixed (uint* source = pixels)
            for (int row = 0; row < tall; row++)
                Buffer.MemoryCopy(source + row * wide, _data.GetPixelsAt(x, y + row), (long)wide * 4, (long)wide * 4);
        Changed(x, y, wide, tall);
    }

    public unsafe Span<uint> Pixels => _name != 0 ? throw new InvalidOperationException("A texture on the card has no pixels here.") : new(_data.GetPixels(), Width * Height);

    public void Changed(int x, int y, int wide, int tall)
    {
        if (_name != 0) return;
        if (_data.Status == ImTextureStatus.WantCreate) return;
        ref var parts = ref _data.Updates;
        ref var around = ref _data.UpdateRect;
        if (_data.Status == ImTextureStatus.Ok)
        {
            parts.Resize(0);
            around = new ImTextureRect((ushort)x, (ushort)y, (ushort)wide, (ushort)tall);
        }
        else
        {
            int left = Math.Min(around.X, x), top = Math.Min(around.Y, y);
            around = new ImTextureRect((ushort)left, (ushort)top, (ushort)(Math.Max(around.X + around.W, x + wide) - left),
                                       (ushort)(Math.Max(around.Y + around.H, y + tall) - top));
        }
        if (parts.Size >= MostParts) parts.Resize(0);
        parts.PushBack(parts.Size == 0 && _data.Status != ImTextureStatus.Ok ? around : new ImTextureRect((ushort)x, (ushort)y, (ushort)wide, (ushort)tall));
        _data.SetStatus(ImTextureStatus.WantUpdates);
    }

    private const int MostParts = 24;

    public unsafe ImTextureRef Ref => _name != 0 ? new(null, new ImTextureID(_name)) : new(_data.Handle, default);

    // Window's thread only.
    private static readonly List<ImTextureDataPtr> Released = [];

    private static readonly List<(uint Name, int Calls)> ReleasedCard = [];

    public void Release()
    {
        if (_name != 0)
        {
            ReleasedCard.Add((_name, 0));
            return;
        }
        if (_data.TexID.Handle == 0)
        {
            Free(_data);
            return;
        }
        _data.SetStatus(ImTextureStatus.WantDestroy);
        Released.Add(_data);
    }

    public static void Collect()
    {
        for (int i = ReleasedCard.Count - 1; i >= 0; i--)
        {
            var (name, calls) = ReleasedCard[i];
            if (calls >= 1)
            {
                CardTiles.Delete(name);
                ReleasedCard.RemoveAt(i);
            }
            else ReleasedCard[i] = (name, calls + 1);
        }
        for (int i = Released.Count - 1; i >= 0; i--)
        {
            var data = Released[i];
            if (data.Status == ImTextureStatus.Destroyed)
            {
                Free(data);
                Released.RemoveAt(i);
            }
            else data.UnusedFrames++;
        }
    }

    private static void Free(ImTextureDataPtr data)
    {
        ImGuiP.UnregisterUserTexture(data);
        data.Destroy();
    }
}
