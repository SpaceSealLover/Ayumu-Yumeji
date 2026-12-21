using Hexa.NET.OpenGL;

using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal static unsafe class CardTiles
{
    private const string VertexShader = """
        #version 330 core
        uniform vec2 Size;
        uniform int Side;
        layout(location = 0) in ivec3 Cell;
        flat out ivec3 Info;
        void main()
        {
            vec2 corner = vec2(float(gl_VertexID & 1), float(gl_VertexID >> 1));
            vec2 at = (vec2(Cell.xy) + corner) * float(Side);
            gl_Position = vec4(at / Size * 2.0 - 1.0, 0.0, 1.0);
            Info = Cell;
        }
        """;

    private const string FragmentShader = """
        #version 330 core
        uniform sampler2D Atlas;
        uniform int Side;
        uniform int Detail;
        uniform int Layer;
        flat in ivec3 Info;
        out vec4 Out_Color;
        int Taken(int n)
        {
            return Detail == 0 ? n : ((n >> 1) << Detail) + (1 << (Detail - 1)) - 1 + (n & 1);
        }
        void main()
        {
            ivec2 p = ivec2(gl_FragCoord.xy) - Info.xy * Side;
            int i = Info.z * 512 + Layer * 256 + Taken(p.y) * 16 + Taken(p.x);
            Out_Color = texelFetch(Atlas, ivec2(i & 4095, i >> 12), 0);
        }
        """;

    private static GL? _gl;
    private static uint _program, _framebuffer, _array, _buffer;
    private static int _sizeUniform, _sideUniform, _detailUniform, _layerUniform, _atlasUniform;
    private static uint _window;

    public static bool Wanted { get; set; }

    public static bool Available => _gl != null;

    public static bool On => Wanted && _gl != null;

    internal static GL Gl => _gl!;

    public static int MostSide { get; private set; }

    public static void Start(GL gl, ILogger log)
    {
        if (_gl != null) return;
        uint program = DrawDataRenderer.Link(gl, VertexShader, FragmentShader, log);
        if (program == 0) return;
        int target = 0, largest = 0;
        gl.GetIntegerv(GLGetPName.DrawFramebufferBinding, &target);
        gl.GetIntegerv(GLGetPName.MaxTextureSize, &largest);
        uint framebuffer = gl.GenFramebuffer(), array = gl.GenVertexArray(), buffer = gl.GenBuffer();
        gl.BindVertexArray(array);
        gl.BindBuffer(GLBufferTargetARB.ArrayBuffer, buffer);
        gl.EnableVertexAttribArray(0);
        gl.VertexAttribIPointer(0, 3, GLVertexAttribIType.Int, 3 * sizeof(int), (void*)0);
        gl.VertexAttribDivisor(0, 1);
        gl.BindVertexArray(0);
        uint probe = gl.GenTexture();
        gl.BindTexture(GLTextureTarget.Texture2D, probe);
        gl.TexImage2D(GLTextureTarget.Texture2D, 0, GLInternalFormat.Rgba8, 16, 16, 0, GLPixelFormat.Rgba, GLPixelType.UnsignedByte, null);
        gl.BindFramebuffer(GLFramebufferTarget.Framebuffer, framebuffer);
        gl.FramebufferTexture2D(GLFramebufferTarget.Framebuffer, GLFramebufferAttachment.ColorAttachment0, GLTextureTarget.Texture2D, probe, 0);
        var status = gl.CheckFramebufferStatus(GLFramebufferTarget.Framebuffer);
        gl.FramebufferTexture2D(GLFramebufferTarget.Framebuffer, GLFramebufferAttachment.ColorAttachment0, GLTextureTarget.Texture2D, 0, 0);
        gl.BindFramebuffer(GLFramebufferTarget.Framebuffer, (uint)target);
        gl.DeleteTexture(probe);
        if (status != GLEnum.FramebufferComplete)
        {
            log.LogDebug(DebugArea.Graphics, $"The card cannot draw map blocks ({status}), so they are drawn on the processor.");
            gl.DeleteProgram(program);
            gl.DeleteFramebuffer(framebuffer);
            gl.DeleteVertexArray(array);
            gl.DeleteBuffer(buffer);
            return;
        }
        (_program, _framebuffer, _array, _buffer, _window, MostSide) = (program, framebuffer, array, buffer, (uint)target, largest);
        _sizeUniform = gl.GetUniformLocation(program, "Size");
        _sideUniform = gl.GetUniformLocation(program, "Side");
        _detailUniform = gl.GetUniformLocation(program, "Detail");
        _layerUniform = gl.GetUniformLocation(program, "Layer");
        _atlasUniform = gl.GetUniformLocation(program, "Atlas");
        _gl = gl;
    }

    public static void Stop()
    {
        if (_gl is not { } gl) return;
        _gl = null;
        gl.DeleteProgram(_program);
        gl.DeleteFramebuffer(_framebuffer);
        gl.DeleteVertexArray(_array);
        gl.DeleteBuffer(_buffer);
    }

    public static uint NewTexture(int width, int height)
    {
        var gl = _gl!;
        uint name = gl.GenTexture();
        gl.BindTexture(GLTextureTarget.Texture2D, name);
        gl.TexParameteri(GLTextureTarget.Texture2D, GLTextureParameterName.MinFilter, (int)GLTextureMinFilter.Linear);
        gl.TexParameteri(GLTextureTarget.Texture2D, GLTextureParameterName.MagFilter, (int)GLTextureMagFilter.Linear);
        gl.TexParameteri(GLTextureTarget.Texture2D, GLTextureParameterName.WrapS, (int)GLTextureWrapMode.ClampToEdge);
        gl.TexParameteri(GLTextureTarget.Texture2D, GLTextureParameterName.WrapT, (int)GLTextureWrapMode.ClampToEdge);
        gl.TexImage2D(GLTextureTarget.Texture2D, 0, GLInternalFormat.Rgba8, width, height, 0, GLPixelFormat.Rgba, GLPixelType.UnsignedByte, null);
        return name;
    }

    public static void Delete(uint name) => _gl?.DeleteTexture(name);

    public static void Clear(uint name)
    {
        var gl = _gl!;
        gl.Disable(GLEnableCap.ScissorTest);
        gl.BindFramebuffer(GLFramebufferTarget.Framebuffer, _framebuffer);
        gl.FramebufferTexture2D(GLFramebufferTarget.Framebuffer, GLFramebufferAttachment.ColorAttachment0, GLTextureTarget.Texture2D, name, 0);
        gl.ClearColor(0f, 0f, 0f, 0f);
        gl.Clear(GLClearBufferMask.ColorBufferBit);
        gl.BindFramebuffer(GLFramebufferTarget.Framebuffer, _window);
    }

    public static void Draw(CardAtlas atlas, uint below, uint above, int width, int height, int side, int detail, ReadOnlySpan<int> cells, int count)
    {
        var gl = _gl!;
        gl.Disable(GLEnableCap.Blend);
        gl.Disable(GLEnableCap.ScissorTest);
        gl.Disable(GLEnableCap.Dither);
        gl.BindFramebuffer(GLFramebufferTarget.Framebuffer, _framebuffer);
        gl.Viewport(0, 0, width, height);
        gl.UseProgram(_program);
        gl.Uniform2f(_sizeUniform, width, height);
        gl.Uniform1i(_sideUniform, side);
        gl.Uniform1i(_detailUniform, detail);
        gl.Uniform1i(_atlasUniform, 0);
        gl.ActiveTexture(GLTextureUnit.Texture0);
        gl.BindTexture(GLTextureTarget.Texture2D, atlas.Name);
        gl.BindVertexArray(_array);
        gl.BindBuffer(GLBufferTargetARB.ArrayBuffer, _buffer);
        fixed (int* data = cells)
            gl.BufferData(GLBufferTargetARB.ArrayBuffer, (nint)(count * 3 * sizeof(int)), data, GLBufferUsageARB.StreamDraw);
        for (int layer = 0; layer < (above != 0 ? 2 : 1); layer++)
        {
            gl.FramebufferTexture2D(GLFramebufferTarget.Framebuffer, GLFramebufferAttachment.ColorAttachment0, GLTextureTarget.Texture2D, layer == 0 ? below : above, 0);
            gl.Uniform1i(_layerUniform, layer);
            gl.DrawArraysInstanced(GLPrimitiveType.TriangleStrip, 0, 4, count);
        }
        gl.BindVertexArray(0);
        gl.BindFramebuffer(GLFramebufferTarget.Framebuffer, _window);
        gl.Enable(GLEnableCap.Dither);
    }
}

internal sealed unsafe class CardAtlas : IDisposable
{
    public const int Width = 4096;
    public uint Name { get; private set; }
    private int _rows, _slots;

    public bool Sync(uint[] pixels, int slots)
    {
        var gl = CardTiles.Gl;
        int rows = pixels.Length / Width;
        if (rows > CardTiles.MostSide) return false;
        if (Name == 0 || rows != _rows)
        {
            if (Name != 0) gl.DeleteTexture(Name);
            Name = gl.GenTexture();
            gl.BindTexture(GLTextureTarget.Texture2D, Name);
            gl.TexParameteri(GLTextureTarget.Texture2D, GLTextureParameterName.MinFilter, (int)GLTextureMinFilter.Nearest);
            gl.TexParameteri(GLTextureTarget.Texture2D, GLTextureParameterName.MagFilter, (int)GLTextureMagFilter.Nearest);
            gl.TexImage2D(GLTextureTarget.Texture2D, 0, GLInternalFormat.Rgba8, Width, rows, 0, GLPixelFormat.Rgba, GLPixelType.UnsignedByte, null);
            (_rows, _slots) = (rows, 0);
        }
        if (slots == _slots) return true;
        int first = _slots / 8, last = (slots + 7) / 8;
        gl.BindTexture(GLTextureTarget.Texture2D, Name);
        fixed (uint* data = &pixels[first * Width])
            gl.TexSubImage2D(GLTextureTarget.Texture2D, 0, 0, first, Width, last - first, GLPixelFormat.Rgba, GLPixelType.UnsignedByte, data);
        _slots = slots;
        return true;
    }

    public void Dispose()
    {
        if (Name != 0) CardTiles.Delete(Name);
        Name = 0;
    }
}
