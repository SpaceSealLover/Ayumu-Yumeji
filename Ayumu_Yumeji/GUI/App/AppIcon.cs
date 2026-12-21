using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Hexa.NET.SDL3;

namespace Ayumu_Yumeji.GUI;

// SDL only loads an icon resource named SDL_icon, so the window gets the exe's icon here.
internal static unsafe class AppIcon
{
    private const uint WmSetIcon = 0x0080;
    private const nint SmallIcon = 0, BigIcon = 1;

    [SupportedOSPlatform("windows")]
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconExW(string file, int index, out nint large, out nint small, uint icons);

    [SupportedOSPlatform("windows")]
    [DllImport("user32.dll")]
    private static extern nint SendMessageW(nint window, uint message, nint wParam, nint lParam);

    public static void Apply(SDLWindowPtr window)
    {
        if (!OperatingSystem.IsWindows()) return;
        nint handle = (nint)SDL.GetPointerProperty(SDL.GetWindowProperties(window), SDL.SDL_PROP_WINDOW_WIN32_HWND_POINTER, null);
        if (handle == 0 || Environment.ProcessPath is not { } exe || ExtractIconExW(exe, 0, out nint large, out nint small, 1) == 0) return;
        if (large != 0) SendMessageW(handle, WmSetIcon, BigIcon, large);
        if (small != 0) SendMessageW(handle, WmSetIcon, SmallIcon, small);
    }
}
