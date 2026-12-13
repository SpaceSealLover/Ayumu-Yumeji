using System.Runtime.InteropServices;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal static unsafe class Sampling
{
    private static readonly ImDrawCallback PixelCallback = Pixels, SmoothCallback = Smoothed;

    public static readonly nint PixelPointer = Marshal.GetFunctionPointerForDelegate(PixelCallback),
                                SmoothPointer = Marshal.GetFunctionPointerForDelegate(SmoothCallback);

    public static void Pixel(ImDrawListPtr dl) => dl.AddCallback(PixelCallback, null, 0);

    public static void Smooth(ImDrawListPtr dl) => dl.AddCallback(SmoothCallback, null, 0);

    private static void Pixels(ImDrawList* list, ImDrawCmd* cmd) { }

    private static void Smoothed(ImDrawList* list, ImDrawCmd* cmd) { }
}
