using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal static unsafe class ColorLayer
{
    public enum MaskKind { None, All, Circle, Below }

    [StructLayout(LayoutKind.Sequential)]
    public struct Command
    {
        public int End;
        public int Mode;
        public float Strength;
        public MaskKind Mask;
        public Vector4 Area;
        public Vector4 Screen;
        public Vector4 Shape;
    }

    private static readonly ImDrawCallback Callback = (_, _) => { };

    public static readonly nint Pointer = Marshal.GetFunctionPointerForDelegate(Callback);
}
