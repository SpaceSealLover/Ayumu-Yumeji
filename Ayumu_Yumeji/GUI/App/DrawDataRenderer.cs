using System.Numerics;
using Hexa.NET.ImGui;
using Hexa.NET.OpenGL;

using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal sealed unsafe class DrawDataRenderer : IDisposable
{
    private const int Sets = 3;

    private const string VertexShader = """
        #version 330 core
        uniform mat4 ProjMtx;
        in vec2 Position;
        in vec2 UV;
        in vec4 Color;
        out vec2 Frag_UV;
        out vec4 Frag_Color;
        void main()
        {
            Frag_UV = UV;
            Frag_Color = Color;
            gl_Position = ProjMtx * vec4(Position.xy,0,1);
        }
        """;

    private const string FragmentShader = """
        #version 330 core
        uniform sampler2D Texture;
        in vec2 Frag_UV;
        in vec4 Frag_Color;
        out vec4 Out_Color;
        void main()
        {
            Out_Color = Frag_Color * texture(Texture, Frag_UV.st);
        }
        """;

    private const string LayerVertexShader = """
        #version 330 core
        void main()
        {
            vec2 corner = vec2(float((gl_VertexID << 1) & 2), float(gl_VertexID & 2));
            gl_Position = vec4(corner * 2.0 - 1.0, 0.0, 1.0);
        }
        """;

    private const string LayerFragmentShader = """
        #version 330 core
        uniform sampler2D Layer;
        uniform vec2 Size;
        uniform int Mode;
        uniform float Strength;
        uniform int Mask;
        uniform vec4 Screen;
        uniform vec4 Shape;
        out vec4 Out_Color;
        void main()
        {
            vec4 c = texelFetch(Layer, ivec2(gl_FragCoord.xy), 0);
            vec2 at = vec2(gl_FragCoord.x, Size.y - gl_FragCoord.y);
            vec2 g = (at - Screen.xy) / (Screen.zw - Screen.xy) * vec2(1080.0, 1920.0);
            bool taken = Mask == 1 || Mask == 2 && distance(g, Shape.xy) < Shape.z;
            if (Mask == 3)
            {
                float side = g.x < Shape.x ? Shape.z * pow((Shape.x - g.x) / 540.0, 2.0) : Shape.w * pow((g.x - Shape.x) / 540.0, 2.0);
                taken = g.y > Shape.y - side;
            }
            if (taken && c.a > 0.0 && Strength > 0.0)
            {
                vec3 rgb = c.rgb / c.a;
                if (Mode == 2) rgb = rgb + Strength * (1.0 - 2.0 * rgb);
                else if (Mode == 3) rgb = rgb + Strength * (1.0 - max(rgb.r, max(rgb.g, rgb.b)) - min(rgb.r, min(rgb.g, rgb.b)));
                c.rgb = clamp(rgb, 0.0, 1.0) * c.a;
            }
            Out_Color = c;
        }
        """;

    private readonly GL _gl;
    private readonly uint _program;
    private readonly int _textureUniform, _projectionUniform;

    private readonly uint _layerProgram, _layerArray;
    private readonly int _layerTexUniform, _layerSizeUniform, _layerModeUniform, _layerStrengthUniform, _layerMaskUniform,
                         _layerScreenUniform, _layerShapeUniform;
    private uint _layerTarget, _layerTexture;
    private int _layerWidth, _layerHeight, _frameTarget;
    private bool _capturing;
    private readonly uint[] _arrays = new uint[Sets], _vertexBuffers = new uint[Sets], _indexBuffers = new uint[Sets];
    private readonly long[] _vertexRoom = new long[Sets], _indexRoom = new long[Sets];
    private int _set;
    private bool _disposed;

    private byte[] _rows = [];

    private DrawDataRenderer(GL gl, uint program, uint layerProgram)
    {
        _gl = gl;
        _program = program;
        _layerProgram = layerProgram;
        if (layerProgram != 0)
        {
            _layerTexUniform = gl.GetUniformLocation(layerProgram, "Layer");
            _layerSizeUniform = gl.GetUniformLocation(layerProgram, "Size");
            _layerModeUniform = gl.GetUniformLocation(layerProgram, "Mode");
            _layerStrengthUniform = gl.GetUniformLocation(layerProgram, "Strength");
            _layerMaskUniform = gl.GetUniformLocation(layerProgram, "Mask");
            _layerScreenUniform = gl.GetUniformLocation(layerProgram, "Screen");
            _layerShapeUniform = gl.GetUniformLocation(layerProgram, "Shape");
            _layerArray = gl.GenVertexArray();
        }
        _textureUniform = gl.GetUniformLocation(program, "Texture");
        _projectionUniform = gl.GetUniformLocation(program, "ProjMtx");
        uint position = (uint)gl.GetAttribLocation(program, "Position");
        uint uv = (uint)gl.GetAttribLocation(program, "UV");
        uint color = (uint)gl.GetAttribLocation(program, "Color");
        for (int i = 0; i < Sets; i++)
        {
            _arrays[i] = gl.GenVertexArray();
            _vertexBuffers[i] = gl.GenBuffer();
            _indexBuffers[i] = gl.GenBuffer();
            gl.BindVertexArray(_arrays[i]);
            gl.BindBuffer(GLBufferTargetARB.ArrayBuffer, _vertexBuffers[i]);
            gl.BindBuffer(GLBufferTargetARB.ElementArrayBuffer, _indexBuffers[i]);
            gl.EnableVertexAttribArray(position);
            gl.EnableVertexAttribArray(uv);
            gl.EnableVertexAttribArray(color);
            gl.VertexAttribPointer(position, 2, GLVertexAttribPointerType.Float, false, sizeof(ImDrawVert), (void*)0);
            gl.VertexAttribPointer(uv, 2, GLVertexAttribPointerType.Float, false, sizeof(ImDrawVert), (void*)8);
            gl.VertexAttribPointer(color, 4, GLVertexAttribPointerType.UnsignedByte, true, sizeof(ImDrawVert), (void*)16);
        }
        gl.BindVertexArray(0);
    }

    public static DrawDataRenderer? TryCreate(GL gl, ILogger log)
    {
        int major = 0, minor = 0;
        gl.GetIntegerv(GLGetPName.MajorVersion, &major);
        gl.GetIntegerv(GLGetPName.MinorVersion, &minor);
        if (major * 10 + minor < 33)
        {
            log.LogDebug(DebugArea.Graphics, $"OpenGL {major}.{minor} is older than 3.3, so ImGui's own renderer draws the window.");
            return null;
        }
        uint program = Link(gl, VertexShader, FragmentShader, log);
        if (program == 0) return null;
        uint layerProgram = Link(gl, LayerVertexShader, LayerFragmentShader, log);
        var renderer = new DrawDataRenderer(gl, program, layerProgram);
        var io = ImGui.GetIO();
        io.BackendFlags |= ImGuiBackendFlags.RendererHasVtxOffset | ImGuiBackendFlags.RendererHasTextures;
        int largest = 0;
        gl.GetIntegerv(GLGetPName.MaxTextureSize, &largest);
        var platform = ImGui.GetPlatformIO();
        platform.RendererTextureMaxWidth = platform.RendererTextureMaxHeight = largest;
        return renderer;
    }

    internal static uint Link(GL gl, string vertexSource, string fragmentSource, ILogger log)
    {
        uint vertex = Compile(gl, GLShaderType.VertexShader, vertexSource, log);
        uint fragment = Compile(gl, GLShaderType.FragmentShader, fragmentSource, log);
        if (vertex == 0 || fragment == 0)
        {
            if (vertex != 0) gl.DeleteShader(vertex);
            if (fragment != 0) gl.DeleteShader(fragment);
            return 0;
        }
        uint program = gl.CreateProgram();
        gl.AttachShader(program, vertex);
        gl.AttachShader(program, fragment);
        gl.LinkProgram(program);
        gl.DetachShader(program, vertex);
        gl.DetachShader(program, fragment);
        gl.DeleteShader(vertex);
        gl.DeleteShader(fragment);
        int linked = 0;
        gl.GetProgramiv(program, GLProgramPropertyARB.LinkStatus, &linked);
        if (linked != 0) return program;
        log.LogDebug(DebugArea.Graphics, "A window shader did not link: " + gl.GetProgramInfoLog(program));
        gl.DeleteProgram(program);
        return 0;
    }

    private static uint Compile(GL gl, GLShaderType type, string source, ILogger log)
    {
        uint shader = gl.CreateShader(type);
        gl.ShaderSource(shader, source);
        gl.CompileShader(shader);
        int compiled = 0;
        gl.GetShaderiv(shader, GLShaderParameterName.CompileStatus, &compiled);
        if (compiled != 0) return shader;
        log.LogDebug(DebugArea.Graphics, $"The window's {type} did not compile, so ImGui's own renderer draws the window: " +
                     gl.GetShaderInfoLog(shader));
        gl.DeleteShader(shader);
        return 0;
    }

    public void Render(ImDrawDataPtr data)
    {
        int width = (int)(data.DisplaySize.X * data.FramebufferScale.X);
        int height = (int)(data.DisplaySize.Y * data.FramebufferScale.Y);
        if (width <= 0 || height <= 0) return;

        var textures = data.Textures;
        for (int i = 0; i < textures.Size; i++)
            if (textures.Data[i].Status != ImTextureStatus.Ok) UpdateTexture(textures.Data[i]);

        int set = _set;
        _set = (_set + 1) % Sets;
        Upload(data, set);
        _frameTarget = -1;
        _capturing = false;
        SetUp(data, width, height, set);

        var clipOffset = data.DisplayPos;
        var clipScale = data.FramebufferScale;
        long vertexBase = 0, indexBase = 0;
        bool pixels = false;
        for (int l = 0; l < data.CmdListsCount; l++)
        {
            var list = data.CmdLists.Data[l];
            for (int c = 0; c < list.CmdBuffer.Size; c++)
            {
                var cmd = &list.CmdBuffer.Data[c];
                if (cmd->UserCallback != null)
                {
                    if ((nint)cmd->UserCallback == -8) SetUp(data, width, height, set);
                    else if ((nint)cmd->UserCallback == ColorLayer.Pointer && cmd->UserCallbackData != null)
                        Layer(*(ColorLayer.Command*)cmd->UserCallbackData, data, width, height, set);
                    else if ((nint)cmd->UserCallback == Blend.AddPointer)
                        _gl.BlendFuncSeparate(GLBlendingFactor.SrcAlpha, GLBlendingFactor.One, GLBlendingFactor.One,
                                              GLBlendingFactor.OneMinusSrcAlpha);
                    else if ((nint)cmd->UserCallback == Blend.BackPointer)
                        _gl.BlendFuncSeparate(GLBlendingFactor.SrcAlpha, GLBlendingFactor.OneMinusSrcAlpha, GLBlendingFactor.One,
                                              GLBlendingFactor.OneMinusSrcAlpha);
                    else if ((nint)cmd->UserCallback == Sampling.PixelPointer) pixels = true;
                    else if ((nint)cmd->UserCallback == Sampling.SmoothPointer) pixels = false;
                    continue;
                }
                var clipMin = new Vector2((cmd->ClipRect.X - clipOffset.X) * clipScale.X, (cmd->ClipRect.Y - clipOffset.Y) * clipScale.Y);
                var clipMax = new Vector2((cmd->ClipRect.Z - clipOffset.X) * clipScale.X, (cmd->ClipRect.W - clipOffset.Y) * clipScale.Y);
                if (clipMax.X <= clipMin.X || clipMax.Y <= clipMin.Y) continue;
                // OpenGL counts rows from the bottom.
                _gl.Scissor((int)clipMin.X, (int)(height - clipMax.Y), (int)(clipMax.X - clipMin.X), (int)(clipMax.Y - clipMin.Y));
                _gl.BindTexture(GLTextureTarget.Texture2D, (uint)(ulong)ImGui.GetTexID(cmd).Handle);
                if (pixels)
                    _gl.TexParameteri(GLTextureTarget.Texture2D, GLTextureParameterName.MagFilter, (int)GLTextureMagFilter.Nearest);
                _gl.DrawElementsBaseVertex(GLPrimitiveType.Triangles, (int)cmd->ElemCount, GLDrawElementsType.UnsignedShort,
                                           (void*)((indexBase + cmd->IdxOffset) * sizeof(ushort)), (int)(vertexBase + cmd->VtxOffset));
            }
            vertexBase += list.VtxBuffer.Size;
            indexBase += list.IdxBuffer.Size;
        }
        if (_capturing) _gl.BindFramebuffer(GLFramebufferTarget.Framebuffer, (uint)_frameTarget);
        _gl.BindVertexArray(0);
        _gl.Disable(GLEnableCap.ScissorTest);
        _gl.Disable(GLEnableCap.Blend);
    }

    private void Layer(in ColorLayer.Command command, ImDrawDataPtr data, int width, int height, int set)
    {
        if (_layerProgram == 0) return;
        if (command.End == 0)
        {
            // Only queried when a layer is drawn, since glGet can stall until the driver catches up.
            if (_frameTarget < 0)
            {
                int target = 0;
                _gl.GetIntegerv(GLGetPName.DrawFramebufferBinding, &target);
                _frameTarget = target;
            }
            if (_layerWidth != width || _layerHeight != height) SizeLayer(width, height);
            _gl.BindFramebuffer(GLFramebufferTarget.Framebuffer, _layerTarget);
            _gl.Disable(GLEnableCap.ScissorTest);
            _gl.ClearColor(0f, 0f, 0f, 0f);
            _gl.Clear(GLClearBufferMask.ColorBufferBit);
            _gl.Enable(GLEnableCap.ScissorTest);
            _capturing = true;
            return;
        }
        if (!_capturing) return;
        _capturing = false;
        _gl.BindFramebuffer(GLFramebufferTarget.Framebuffer, (uint)_frameTarget);
        var area = Pixels(command.Area, data);
        var screen = Pixels(command.Screen, data);
        if (area.Z <= area.X || area.W <= area.Y || screen.Z <= screen.X || screen.W <= screen.Y)
        {
            SetUp(data, width, height, set);
            return;
        }
        _gl.UseProgram(_layerProgram);
        _gl.Uniform1i(_layerTexUniform, 0);
        _gl.Uniform2f(_layerSizeUniform, width, height);
        _gl.Uniform1i(_layerModeUniform, command.Mode);
        _gl.Uniform1f(_layerStrengthUniform, command.Strength);
        _gl.Uniform1i(_layerMaskUniform, (int)command.Mask);
        _gl.Uniform4f(_layerScreenUniform, screen.X, screen.Y, screen.Z, screen.W);
        _gl.Uniform4f(_layerShapeUniform, command.Shape.X, command.Shape.Y, command.Shape.Z, command.Shape.W);
        _gl.ActiveTexture(GLTextureUnit.Texture0);
        _gl.BindTexture(GLTextureTarget.Texture2D, _layerTexture);
        _gl.BlendFuncSeparate(GLBlendingFactor.One, GLBlendingFactor.OneMinusSrcAlpha, GLBlendingFactor.One, GLBlendingFactor.OneMinusSrcAlpha);
        _gl.Scissor((int)area.X, (int)(height - area.W), (int)(area.Z - area.X), (int)(area.W - area.Y));
        _gl.BindVertexArray(_layerArray);
        _gl.DrawArrays(GLPrimitiveType.Triangles, 0, 3);
        SetUp(data, width, height, set);
    }

    private static Vector4 Pixels(Vector4 rect, ImDrawDataPtr data)
    {
        var offset = data.DisplayPos;
        var scale = data.FramebufferScale;
        return new Vector4((rect.X - offset.X) * scale.X, (rect.Y - offset.Y) * scale.Y,
                           (rect.Z - offset.X) * scale.X, (rect.W - offset.Y) * scale.Y);
    }

    private void SizeLayer(int width, int height)
    {
        if (_layerTarget == 0)
        {
            _layerTarget = _gl.GenFramebuffer();
            _layerTexture = _gl.GenTexture();
        }
        _gl.BindTexture(GLTextureTarget.Texture2D, _layerTexture);
        _gl.TexParameteri(GLTextureTarget.Texture2D, GLTextureParameterName.MinFilter, (int)GLTextureMinFilter.Nearest);
        _gl.TexParameteri(GLTextureTarget.Texture2D, GLTextureParameterName.MagFilter, (int)GLTextureMagFilter.Nearest);
        _gl.TexImage2D(GLTextureTarget.Texture2D, 0, GLInternalFormat.Rgba8, width, height, 0, GLPixelFormat.Rgba, GLPixelType.UnsignedByte, null);
        _gl.BindFramebuffer(GLFramebufferTarget.Framebuffer, _layerTarget);
        _gl.FramebufferTexture2D(GLFramebufferTarget.Framebuffer, GLFramebufferAttachment.ColorAttachment0, GLTextureTarget.Texture2D, _layerTexture, 0);
        _gl.BindFramebuffer(GLFramebufferTarget.Framebuffer, (uint)_frameTarget);
        (_layerWidth, _layerHeight) = (width, height);
    }

    private void Upload(ImDrawDataPtr data, int set)
    {
        long vertexBytes = (long)data.TotalVtxCount * sizeof(ImDrawVert), indexBytes = (long)data.TotalIdxCount * sizeof(ushort);
        _gl.BindBuffer(GLBufferTargetARB.ArrayBuffer, _vertexBuffers[set]);
        if (vertexBytes > _vertexRoom[set])
        {
            _vertexRoom[set] = Math.Max(64 * 1024, vertexBytes + vertexBytes / 2);
            _gl.BufferData(GLBufferTargetARB.ArrayBuffer, (nint)_vertexRoom[set], (void*)null, GLBufferUsageARB.StreamDraw);
        }
        _gl.BindBuffer(GLBufferTargetARB.ElementArrayBuffer, _indexBuffers[set]);
        if (indexBytes > _indexRoom[set])
        {
            _indexRoom[set] = Math.Max(64 * 1024, indexBytes + indexBytes / 2);
            _gl.BufferData(GLBufferTargetARB.ElementArrayBuffer, (nint)_indexRoom[set], (void*)null, GLBufferUsageARB.StreamDraw);
        }
        long vertexAt = 0, indexAt = 0;
        for (int l = 0; l < data.CmdListsCount; l++)
        {
            var list = data.CmdLists.Data[l];
            long vertices = (long)list.VtxBuffer.Size * sizeof(ImDrawVert), indices = (long)list.IdxBuffer.Size * sizeof(ushort);
            if (vertices > 0)
                _gl.BufferSubData(GLBufferTargetARB.ArrayBuffer, (nint)vertexAt, (nint)vertices, list.VtxBuffer.Data);
            if (indices > 0)
                _gl.BufferSubData(GLBufferTargetARB.ElementArrayBuffer, (nint)indexAt, (nint)indices, list.IdxBuffer.Data);
            vertexAt += vertices;
            indexAt += indices;
        }
    }

    private void SetUp(ImDrawDataPtr data, int width, int height, int set)
    {
        _gl.Enable(GLEnableCap.Blend);
        _gl.BlendEquation(GLBlendEquationModeEXT.FuncAdd);
        _gl.BlendFuncSeparate(GLBlendingFactor.SrcAlpha, GLBlendingFactor.OneMinusSrcAlpha, GLBlendingFactor.One,
                              GLBlendingFactor.OneMinusSrcAlpha);
        _gl.Disable(GLEnableCap.CullFace);
        _gl.Disable(GLEnableCap.DepthTest);
        _gl.Disable(GLEnableCap.StencilTest);
        _gl.Enable(GLEnableCap.ScissorTest);
        _gl.Disable(GLEnableCap.PrimitiveRestart);
        _gl.PolygonMode(GLTriangleFace.FrontAndBack, GLPolygonMode.Fill);
        _gl.Viewport(0, 0, width, height);
        float l = data.DisplayPos.X, r = data.DisplayPos.X + data.DisplaySize.X;
        float t = data.DisplayPos.Y, b = data.DisplayPos.Y + data.DisplaySize.Y;
        float* projection = stackalloc float[16]
        {
            2f / (r - l), 0f, 0f, 0f,
            0f, 2f / (t - b), 0f, 0f,
            0f, 0f, -1f, 0f,
            (r + l) / (l - r), (t + b) / (b - t), 0f, 1f,
        };
        _gl.UseProgram(_program);
        _gl.Uniform1i(_textureUniform, 0);
        _gl.UniformMatrix4fv(_projectionUniform, 1, false, projection);
        _gl.BindSampler(0, 0);
        _gl.ActiveTexture(GLTextureUnit.Texture0);
        _gl.BindVertexArray(_arrays[set]);
    }

    private void UpdateTexture(ImTextureDataPtr texture)
    {
        if (texture.Status is ImTextureStatus.WantCreate or ImTextureStatus.WantUpdates)
        {
            _gl.PixelStorei(GLPixelStoreParameter.UnpackRowLength, 0);
            _gl.PixelStorei(GLPixelStoreParameter.UnpackAlignment, 1);
        }
        if (texture.Status == ImTextureStatus.WantCreate)
        {
            uint name = _gl.GenTexture();
            _gl.BindTexture(GLTextureTarget.Texture2D, name);
            _gl.TexParameteri(GLTextureTarget.Texture2D, GLTextureParameterName.MinFilter, (int)GLTextureMinFilter.Linear);
            _gl.TexParameteri(GLTextureTarget.Texture2D, GLTextureParameterName.MagFilter, (int)GLTextureMagFilter.Linear);
            _gl.TexParameteri(GLTextureTarget.Texture2D, GLTextureParameterName.WrapS, (int)GLTextureWrapMode.ClampToEdge);
            _gl.TexParameteri(GLTextureTarget.Texture2D, GLTextureParameterName.WrapT, (int)GLTextureWrapMode.ClampToEdge);
            _gl.TexImage2D(GLTextureTarget.Texture2D, 0, GLInternalFormat.Rgba, texture.Width, texture.Height, 0,
                           GLPixelFormat.Rgba, GLPixelType.UnsignedByte, texture.GetPixels());
            texture.SetTexID(new ImTextureID(name));
            texture.SetStatus(ImTextureStatus.Ok);
        }
        else if (texture.Status == ImTextureStatus.WantUpdates)
        {
            _gl.BindTexture(GLTextureTarget.Texture2D, (uint)(ulong)texture.TexID.Handle);
            for (int i = 0; i < texture.Updates.Size; i++)
            {
                var rect = texture.Updates.Data[i];
                int pitch = rect.W * texture.BytesPerPixel;
                if (_rows.Length < rect.H * pitch) _rows = new byte[rect.H * pitch];
                fixed (byte* into = _rows)
                {
                    for (int y = 0; y < rect.H; y++)
                        Buffer.MemoryCopy(texture.GetPixelsAt(rect.X, rect.Y + y), into + y * pitch, pitch, pitch);
                    _gl.TexSubImage2D(GLTextureTarget.Texture2D, 0, rect.X, rect.Y, rect.W, rect.H, GLPixelFormat.Rgba,
                                      GLPixelType.UnsignedByte, into);
                }
            }
            texture.SetStatus(ImTextureStatus.Ok);
        }
        else if (texture.Status == ImTextureStatus.WantDestroy && texture.UnusedFrames > 0)
        {
            Destroy(texture);
        }
    }

    private void Destroy(ImTextureDataPtr texture)
    {
        _gl.DeleteTexture((uint)(ulong)texture.TexID.Handle);
        texture.SetTexID(new ImTextureID(0));
        texture.SetStatus(ImTextureStatus.Destroyed);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var textures = ImGui.GetPlatformIO().Textures;
        for (int i = 0; i < textures.Size; i++)
            if (textures.Data[i].RefCount == 1 && textures.Data[i].TexID.Handle != 0) Destroy(textures.Data[i]);
        for (int i = 0; i < Sets; i++)
        {
            _gl.DeleteVertexArray(_arrays[i]);
            _gl.DeleteBuffer(_vertexBuffers[i]);
            _gl.DeleteBuffer(_indexBuffers[i]);
        }
        _gl.DeleteProgram(_program);
        if (_layerProgram != 0)
        {
            _gl.DeleteProgram(_layerProgram);
            _gl.DeleteVertexArray(_layerArray);
        }
        if (_layerTarget != 0)
        {
            _gl.DeleteFramebuffer(_layerTarget);
            _gl.DeleteTexture(_layerTexture);
        }
        var io = ImGui.GetIO();
        io.BackendFlags &= ~(ImGuiBackendFlags.RendererHasVtxOffset | ImGuiBackendFlags.RendererHasTextures);
    }
}
