using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

namespace Ayumu_Yumeji.GUI;

internal static class Theme
{
    public static readonly Vector4 Accent = Rgb(56, 139, 217);
    public static readonly Vector4 AccentHover = Rgb(74, 158, 236);
    public static readonly Vector4 AccentActive = Rgb(96, 178, 255);
    public static readonly Vector4 Focus = Rgb(255, 170, 60);
    public static readonly Vector4 Beyond = Rgb(178, 164, 236);
    public static readonly Vector4 Added = Rgb(80, 220, 120);
    public static readonly Vector4 Removed = Rgb(255, 96, 96);
    public static readonly Vector4 Changed = Rgb(245, 210, 90);
    public static readonly Vector4 Moved = Rgb(90, 205, 235);
    public static readonly Vector4 Conflict = Rgb(238, 112, 232);
    public static readonly Vector4 ScriptText = Rgb(206, 157, 125);
    public static readonly Vector4 ScriptNumber = Rgb(181, 206, 168);
    public static readonly Vector4 ScriptSign = Rgb(139, 147, 160);
    public static readonly Vector4 ScriptGenerator = Rgb(86, 182, 194);
    public static readonly Vector4 ScriptCode = Rgb(160, 160, 160);

    private static readonly Vector4 Danger = Rgb(178, 60, 60);
    private static readonly Vector4 DangerHover = Rgb(206, 74, 74);
    private static readonly Vector4 DangerActive = Rgb(228, 92, 92);


    private static ImGuiStyle? _defaults;

    public static unsafe void Apply(ImGuiStylePtr style, float scale, bool rounded)
    {
        if (_defaults is { } defaults) *style.Handle = defaults;
        else _defaults = *style.Handle;

        ImGui.StyleColorsDark();

        style.WindowPadding = new Vector2(12f, 10f);
        style.FramePadding = new Vector2(8f, 4f);
        style.CellPadding = new Vector2(6f, 4f);
        style.ItemSpacing = new Vector2(9f, 6f);
        style.ItemInnerSpacing = new Vector2(6f, 4f);
        style.ScrollbarSize = 13f;
        style.GrabMinSize = 11f;

        style.WindowBorderSize = 1f;
        style.ChildBorderSize = 1f;
        style.FrameBorderSize = 0f;
        style.PopupBorderSize = 1f;
        style.TabBorderSize = 0f;
        style.TabBarOverlineSize = 2f;
        style.SeparatorTextBorderSize = 2f;

        style.WindowRounding = rounded ? 7f : 0f;
        style.ChildRounding = rounded ? 6f : 0f;
        style.FrameRounding = rounded ? 5f : 0f;
        style.PopupRounding = rounded ? 6f : 0f;
        style.ScrollbarRounding = rounded ? 9f : 0f;
        style.GrabRounding = rounded ? 5f : 0f;
        style.TabRounding = rounded ? 6f : 0f;


        style.DisabledAlpha = 0.45f;

        var c = style.Colors;

        c[(int)ImGuiCol.Text] = Rgb(223, 226, 232);
        c[(int)ImGuiCol.TextDisabled] = Rgb(108, 114, 126);
        c[(int)ImGuiCol.TextLink] = AccentActive;
        c[(int)ImGuiCol.TextSelectedBg] = Rgba(56, 139, 217, 0.35f);

        c[(int)ImGuiCol.WindowBg] = Rgb(21, 23, 29);
        c[(int)ImGuiCol.ChildBg] = Rgba(0, 0, 0, 0f);
        c[(int)ImGuiCol.PopupBg] = Rgb(26, 29, 36);
        c[(int)ImGuiCol.Border] = Rgb(46, 51, 62);
        c[(int)ImGuiCol.BorderShadow] = Rgba(0, 0, 0, 0f);


        c[(int)ImGuiCol.FrameBg] = Rgb(14, 16, 21);
        c[(int)ImGuiCol.FrameBgHovered] = Rgb(26, 40, 56);
        c[(int)ImGuiCol.FrameBgActive] = Rgb(32, 52, 74);

        c[(int)ImGuiCol.TitleBg] = Rgb(16, 18, 23);
        c[(int)ImGuiCol.TitleBgActive] = Rgb(22, 26, 33);
        c[(int)ImGuiCol.TitleBgCollapsed] = Rgba(16, 18, 23, 0.75f);
        c[(int)ImGuiCol.MenuBarBg] = Rgb(22, 25, 32);

        c[(int)ImGuiCol.ScrollbarBg] = Rgba(0, 0, 0, 0f);
        c[(int)ImGuiCol.ScrollbarGrab] = Rgb(52, 58, 71);
        c[(int)ImGuiCol.ScrollbarGrabHovered] = Rgb(66, 74, 89);
        c[(int)ImGuiCol.ScrollbarGrabActive] = Rgb(78, 120, 164);

        c[(int)ImGuiCol.CheckMark] = AccentActive;
        c[(int)ImGuiCol.SliderGrab] = Accent;
        c[(int)ImGuiCol.SliderGrabActive] = AccentActive;


        c[(int)ImGuiCol.Button] = Rgb(38, 43, 53);
        c[(int)ImGuiCol.ButtonHovered] = Rgb(52, 74, 100);
        c[(int)ImGuiCol.ButtonActive] = Rgb(62, 92, 126);


        c[(int)ImGuiCol.Header] = Rgb(30, 45, 62);
        c[(int)ImGuiCol.HeaderHovered] = Rgb(40, 64, 90);
        c[(int)ImGuiCol.HeaderActive] = Rgb(48, 78, 110);

        c[(int)ImGuiCol.Separator] = Rgb(46, 51, 62);
        c[(int)ImGuiCol.SeparatorHovered] = Accent;
        c[(int)ImGuiCol.SeparatorActive] = AccentActive;

        c[(int)ImGuiCol.ResizeGrip] = Rgba(56, 66, 82, 0.6f);
        c[(int)ImGuiCol.ResizeGripHovered] = Accent;
        c[(int)ImGuiCol.ResizeGripActive] = AccentActive;


        c[(int)ImGuiCol.Tab] = Rgb(23, 26, 33);
        c[(int)ImGuiCol.TabHovered] = Rgb(46, 72, 102);
        c[(int)ImGuiCol.TabSelected] = Rgb(32, 46, 64);
        c[(int)ImGuiCol.TabSelectedOverline] = AccentActive;
        c[(int)ImGuiCol.TabDimmed] = Rgb(20, 22, 28);
        c[(int)ImGuiCol.TabDimmedSelected] = Rgb(27, 34, 46);
        c[(int)ImGuiCol.TabDimmedSelectedOverline] = Rgb(44, 74, 110);

        c[(int)ImGuiCol.PlotLines] = Accent;
        c[(int)ImGuiCol.PlotLinesHovered] = AccentActive;
        c[(int)ImGuiCol.PlotHistogram] = Accent;
        c[(int)ImGuiCol.PlotHistogramHovered] = AccentActive;


        c[(int)ImGuiCol.TableHeaderBg] = Rgb(27, 31, 40);
        c[(int)ImGuiCol.TableBorderStrong] = Rgb(50, 56, 69);
        c[(int)ImGuiCol.TableBorderLight] = Rgb(34, 39, 49);
        c[(int)ImGuiCol.TableRowBg] = Rgba(0, 0, 0, 0f);
        c[(int)ImGuiCol.TableRowBgAlt] = Rgba(255, 255, 255, 0.022f);

        c[(int)ImGuiCol.DragDropTarget] = AccentActive;
        // Hides ImGui's own focus frame, which sits 4 px off the item and under anything drawn later. MainWindow draws one instead.
        c[(int)ImGuiCol.NavCursor] = Rgba(0, 0, 0, 0f);
        c[(int)ImGuiCol.NavWindowingHighlight] = Rgba(255, 255, 255, 0f);
        c[(int)ImGuiCol.NavWindowingDimBg] = Rgba(20, 22, 28, 0.6f);
        c[(int)ImGuiCol.ModalWindowDimBg] = Rgba(10, 11, 14, 0.55f);


        style.ScaleAllSizes(scale);
        style.FontScaleDpi = scale;
    }


    public static bool PrimaryButton(string label, Vector2 size = default) =>
        ColoredButton(label, Accent, AccentHover, AccentActive, size);


    public static bool DangerButton(string label, Vector2 size = default) => ColoredButton(label, Danger, DangerHover, DangerActive, size);

    private static bool ColoredButton(string label, Vector4 baseC, Vector4 hover, Vector4 active, Vector2 size = default)
    {
        ImGui.PushStyleColor(ImGuiCol.Button, baseC);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, hover);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, active);
        bool clicked = ImGui.Button(label, size);
        ImGui.PopStyleColor(3);
        return clicked;
    }

    private static Vector4 Rgba(int r, int g, int b, float a) => new(r / 255f, g / 255f, b / 255f, a);
}
