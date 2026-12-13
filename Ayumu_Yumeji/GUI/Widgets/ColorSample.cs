using System.Numerics;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal static class ColorSample
{
    public static void Tint(float width, int red, int green, int blue, int saturation)
    {
        const int hues = 48;
        Vector2 size = new(width, ImGui.GetFrameHeight()), at = ImGui.GetCursorScreenPos();
        ImGui.Dummy(size);
        var dl = ImGui.GetWindowDrawList();
        static float Toned(float value, float grey, int saturation, int percent)
        {
            value = Math.Clamp(grey + (value - grey) * saturation / 100f, 0f, 1f);
            return percent <= 100 ? value * percent / 100f : value + (1f - value) * (percent - 100) / 100f;
        }
        for (int i = 0; i < hues; i++)
        {
            float sixth = i * 6f / hues;
            static float Part(float turn) => Math.Clamp(MathF.Abs((turn % 6f + 6f) % 6f - 3f) - 1f, 0f, 1f);
            float r = Part(sixth), g = Part(sixth - 2f), b = Part(sixth - 4f), grey = r * 0.299f + g * 0.587f + b * 0.114f;
            uint color = ImGui.GetColorU32(new Vector4(Toned(r, grey, saturation, red), Toned(g, grey, saturation, green), Toned(b, grey, saturation, blue), 1f));
            float x0 = MathF.Floor(at.X + size.X * i / hues), x1 = MathF.Floor(at.X + size.X * (i + 1) / hues);
            dl.AddRectFilled(new Vector2(x0, at.Y), new Vector2(x1, at.Y + size.Y), color);
        }
    }

    public static void Flash(float width, int red, int green, int blue, int value)
    {
        Vector2 size = new(width, ImGui.GetFrameHeight()), at = ImGui.GetCursorScreenPos();
        ImGui.Dummy(size);
        float strength = Math.Clamp(value, 0, 31) / 31f;
        static float Part(int part) => Math.Clamp(part, 0, 31) / 31f;
        var color = new Vector4(Part(red) * strength, Part(green) * strength, Part(blue) * strength, 1f);
        ImGui.GetWindowDrawList().AddRectFilled(at, at + size, ImGui.GetColorU32(color));
    }
}
