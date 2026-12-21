using System.Runtime.InteropServices;
using Hexa.NET.SDL3;

namespace Ayumu_Yumeji.GUI;

// Chooses the window's pixel format before SDL does. Drivers with WGL_EXT_colorspace, NVIDIA's among them, list each
// format twice, linear first, and SDL takes the first. With Windows' automatic colour management on, a window marked
// linear gets its sRGB colours converted again and dark colours turn grey.
internal sealed unsafe class WindowPixelFormat : IDisposable
{
    private const int NumberPixelFormats = 0x2000, Colorspace = 0x309D, ColorspaceSrgb = 0x3089, ColorspaceLinear = 0x308A;

    private const uint Popup = 0x80000000, OwnDC = 0x20;

    private const uint Wanted = 0x1 | 0x4 | 0x20, Generic = 0x40;
    private const byte Rgba = 0;

    private static readonly int[] Layout =
        [0x2001, 0x2003, 0x2007, 0x2010, 0x2011, 0x2012, 0x2013, 0x2014, 0x2015, 0x2016, 0x2017, 0x2018,
         0x2019, 0x201A, 0x201B, 0x201C, 0x201D, 0x2022, 0x2023, 0x2024];

    private static readonly int[] Multisample = [0x2041, 0x2042], SrgbCapable = [0x20A9];

    private struct PixelFormatDescriptor
    {
        public ushort Size, Version;
        public uint Flags;
        public byte PixelType, ColorBits;
        private fixed byte _rest[30];
    }

    private struct WindowClass
    {
        public uint Size, Style;
        public nint Procedure;
        public int ClassExtra, WindowExtra;
        public nint Instance, Icon, Cursor, Background;
        public char* Menu, Name;
        public nint SmallIcon;
    }

    [DllImport("gdi32.dll")]
    private static extern int GetPixelFormat(nint dc);

    [DllImport("gdi32.dll")]
    private static extern int DescribePixelFormat(nint dc, int format, uint size, PixelFormatDescriptor* descriptor);

    [DllImport("gdi32.dll")]
    private static extern bool SetPixelFormat(nint dc, int format, PixelFormatDescriptor* descriptor);

    [DllImport("user32.dll")]
    private static extern ushort RegisterClassExW(WindowClass* windowClass);

    [DllImport("user32.dll")]
    private static extern nint CreateWindowExW(uint exStyle, char* className, char* name, uint style, int x, int y, int width,
                                               int height, nint parent, nint menu, nint instance, nint parameter);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(nint window);

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint window, nint dc);

    [DllImport("kernel32.dll")]
    private static extern nint GetModuleHandleW(char* name);

    [DllImport("opengl32.dll")]
    private static extern nint wglCreateContext(nint dc);

    [DllImport("opengl32.dll")]
    private static extern bool wglMakeCurrent(nint dc, nint context);

    [DllImport("opengl32.dll")]
    private static extern bool wglDeleteContext(nint context);

    private SDLWindowPtr _probe;

    public nint Source { get; private set; }

    private WindowPixelFormat(SDLWindowPtr probe, nint source)
    {
        _probe = probe;
        Source = source;
    }

    public static WindowPixelFormat Find()
    {
        if (!OperatingSystem.IsWindows()) return new WindowPixelFormat(default, 0);
        var probe = SDL.CreateWindow("", 1, 1, (ulong)(SDLWindowFlags.Opengl | SDLWindowFlags.Hidden));
        if (probe.Handle == null) return new WindowPixelFormat(default, 0);
        var context = SDL.GLCreateContext(probe);
        int twin = context.Handle != 0 ? Twin(Handle(probe, SDL.SDL_PROP_WINDOW_WIN32_HDC_POINTER)) : 0;
        if (context.Handle != 0) SDL.GLDestroyContext(context);
        return new WindowPixelFormat(probe, twin > 0 ? Carrier(twin) : 0);
    }

    // The first OpenGL context loads the driver, about 70 ms of the 100 ms SDL spends on its first window. Starting it here
    // overlaps that with reading settings and fonts. Nothing waits on it, and if it fails the window opens as usual.
    public static void LoadDriver()
    {
        if (!OperatingSystem.IsWindows()) return;
        new Thread(() =>
        {
            try { LoadDriverHere(); }
            catch { }
        }) { IsBackground = true, Name = "OpenGL driver load" }.Start();
    }

    public static bool? MarkedSrgb(SDLWindowPtr window)
    {
        if (!OperatingSystem.IsWindows()) return null;
        nint dc = Handle(window, SDL.SDL_PROP_WINDOW_WIN32_HDC_POINTER);
        var attributes = Attributes();
        if (dc == 0 || attributes == null || !Extensions(dc).Contains("WGL_EXT_colorspace")) return null;
        int name = Colorspace, value = 0;
        if (attributes(dc, GetPixelFormat(dc), 0, 1, &name, &value) == 0) return null;
        return value == ColorspaceSrgb ? true : value == ColorspaceLinear ? false : null;
    }

    public void Dispose()
    {
        if (Source != 0) DestroyWindow(Source);
        if (_probe.Handle != null) SDL.DestroyWindow(_probe);
        Source = 0;
        _probe = default;
    }

    private static int Twin(nint dc)
    {
        var attributes = Attributes();
        if (dc == 0 || attributes == null) return 0;
        var extensions = Extensions(dc);
        if (!extensions.Contains("WGL_EXT_colorspace")) return 0;
        List<int> names = [.. Layout];
        if (extensions.Contains("WGL_ARB_multisample")) names.AddRange(Multisample);
        if (extensions.Contains("WGL_ARB_framebuffer_sRGB") || extensions.Contains("WGL_EXT_framebuffer_sRGB"))
            names.AddRange(SrgbCapable);
        names.Add(Colorspace);
        int[] asked = [.. names], picked = new int[asked.Length], other = new int[asked.Length];
        int last = asked.Length - 1, countName = NumberPixelFormats, count = 0, markName = Colorspace, mark = 0;
        fixed (int* n = asked, p = picked, o = other)
        {
            int format = GetPixelFormat(dc);
            if (format <= 0 || attributes(dc, format, 0, (uint)asked.Length, n, p) == 0 || picked[last] != ColorspaceLinear ||
                attributes(dc, 0, 0, 1, &countName, &count) == 0)
                return 0;
            for (int candidate = 1; candidate <= count; candidate++)
                if (attributes(dc, candidate, 0, 1, &markName, &mark) != 0 && mark == ColorspaceSrgb &&
                    attributes(dc, candidate, 0, (uint)asked.Length, n, o) != 0 &&
                    other.AsSpan(0, last).SequenceEqual(picked.AsSpan(0, last)))
                    return candidate;
        }
        return 0;
    }

    private static nint Carrier(int format)
    {
        nint window = HiddenWindow();
        if (window == 0) return 0;
        nint dc = GetDC(window);
        PixelFormatDescriptor descriptor;
        bool set = dc != 0 && DescribePixelFormat(dc, format, (uint)sizeof(PixelFormatDescriptor), &descriptor) != 0 &&
                   SetPixelFormat(dc, format, &descriptor);
        if (dc != 0) ReleaseDC(window, dc);
        if (set) return window;
        DestroyWindow(window);
        return 0;
    }

    private static void LoadDriverHere()
    {
        nint window = HiddenWindow();
        if (window == 0) return;
        nint dc = GetDC(window);
        PixelFormatDescriptor descriptor;
        int format = dc != 0 ? FirstAccelerated(dc, &descriptor) : 0;
        nint context = format > 0 && SetPixelFormat(dc, format, &descriptor) ? wglCreateContext(dc) : 0;
        if (context != 0)
        {
            wglMakeCurrent(dc, context);
            wglMakeCurrent(0, 0);
            wglDeleteContext(context);
        }
        if (dc != 0) ReleaseDC(window, dc);
        DestroyWindow(window);
    }

    private static int FirstAccelerated(nint dc, PixelFormatDescriptor* descriptor)
    {
        uint size = (uint)sizeof(PixelFormatDescriptor);
        int count = DescribePixelFormat(dc, 1, size, descriptor);
        for (int format = 1; format <= count; format++)
            if (DescribePixelFormat(dc, format, size, descriptor) != 0 && (descriptor->Flags & Wanted) == Wanted &&
                (descriptor->Flags & Generic) == 0 && descriptor->PixelType == Rgba && descriptor->ColorBits >= 24)
                return format;
        return 0;
    }

    // Uses a window class of its own. A window that gets a pixel format must not have CS_PARENTDC, which some system classes set.
    // The class is registered once per process. A second registration fails and the first one is used.
    private static nint HiddenWindow()
    {
        nint instance = GetModuleHandleW(null);
        fixed (char* name = "Ayumu Yumeji pixel format")
        {
            var windowClass = new WindowClass
            {
                Size = (uint)sizeof(WindowClass),
                Style = OwnDC,
                Procedure = NativeLibrary.GetExport(NativeLibrary.Load("user32.dll"), "DefWindowProcW"),
                Instance = instance,
                Name = name,
            };
            RegisterClassExW(&windowClass);
            return CreateWindowExW(0, name, null, Popup, 0, 0, 1, 1, 0, 0, instance, 0);
        }
    }

    private static delegate* unmanaged<nint, int, int, uint, int*, int*, int> Attributes() =>
        (delegate* unmanaged<nint, int, int, uint, int*, int*, int>)SDL.GLGetProcAddress("wglGetPixelFormatAttribivARB");

    private static string[] Extensions(nint dc)
    {
        var extensions = (delegate* unmanaged<nint, byte*>)SDL.GLGetProcAddress("wglGetExtensionsStringARB");
        return extensions == null ? [] : (Marshal.PtrToStringAnsi((nint)extensions(dc)) ?? "").Split(' ');
    }

    private static nint Handle(SDLWindowPtr window, string property) =>
        (nint)SDL.GetPointerProperty(SDL.GetWindowProperties(window), property, null);
}
