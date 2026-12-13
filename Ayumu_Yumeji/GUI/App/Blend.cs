using System.Runtime.InteropServices;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal static unsafe class Blend
{
    private static readonly ImDrawCallback AddCallback = Adding, BackCallback = Back;

    public static readonly nint AddPointer = Marshal.GetFunctionPointerForDelegate(AddCallback),
                                BackPointer = Marshal.GetFunctionPointerForDelegate(BackCallback);

    private static void Adding(ImDrawList* list, ImDrawCmd* cmd) { }

    private static void Back(ImDrawList* list, ImDrawCmd* cmd) { }
}
