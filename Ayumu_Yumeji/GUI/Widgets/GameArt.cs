using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal static class GameArt
{
    public static readonly uint Back = Rgba(12, 13, 17), Edge = Rgba(70, 78, 96);

    public static readonly Vector2 Screen = new(320f, 240f);

    public static Vector2 Box(string id, Vector2 size, bool keys = false)
    {
        Vector2 at = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton(id, size, keys ? ImGuiButtonFlags.EnableNav : ImGuiButtonFlags.None);
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(at, at + size, Back);
        dl.AddOutline(at, at + size, Edge);
        return at;
    }

    private static void Part(ImDrawListPtr dl, Texture sheet, Vector2 from, Vector2 part, Vector2 box, Vector2 size)
    {
        float scale = MathF.Min((size.X - 2f) / part.X, (size.Y - 2f) / part.Y);
        if (scale >= 1f) scale = MathF.Min(MathF.Floor(scale), PixelZoom(6f));
        Vector2 min = box + (size - part * scale) * 0.5f, whole = new(sheet.Width, sheet.Height);
        min = Snap(min);
        Sampling.Pixel(dl);
        dl.AddImage(sheet.Ref, min, min + part * scale, from / whole, (from + part) / whole);
        Sampling.Smooth(dl);
    }

    public static void Face(ImDrawListPtr dl, Texture sheet, int index, Vector2 box, Vector2 size)
    {
        index = Math.Clamp(index, 0, 15);
        Vector2 cell = new(sheet.Width / 4f, sheet.Height / 4f);
        Part(dl, sheet, new Vector2(index % 4, index / 4) * cell, cell, box, size);
    }

    private static readonly int[] Turns = [2, 3, 0, 1];

    public static void Walking(ImDrawListPtr dl, Texture sheet, int index, Vector2 box, Vector2 size, double time)
    {
        index = Math.Clamp(index, 0, 7);
        long tick = (long)(time * 6.0);
        int step = (tick % 4) switch { 1 => 2, 3 => 0, _ => 1 }, direction = Turns[tick / 8 % 4];
        Vector2 frame = new(sheet.Width / 12f, sheet.Height / 8f);
        Part(dl, sheet, new Vector2((index % 4 * 3 + step) * frame.X, (index / 4 * 4 + direction) * frame.Y), frame, box, size);
    }

    private static readonly int[] PoseSteps = [0, 1, 2, 1];

    public static void Pose(ImDrawListPtr dl, Texture sheet, int index, Vector2 box, Vector2 size, double time, int speed)
    {
        Vector2 frame = new(sheet.Width / 3f, sheet.Height / 8f);
        int step = PoseSteps[(long)(time * 60.0 / Math.Max(1, speed)) % PoseSteps.Length];
        Part(dl, sheet, new Vector2(step * frame.X, Math.Clamp(index, 0, 7) * frame.Y), frame, box, size);
    }

    public static void Whole(ImDrawListPtr dl, Texture picture, Vector2 box, Vector2 size)
    {
        dl.PushClipRect(box, box + size, true);
        Previews.DrawFitted(dl, picture, box, size);
        dl.PopClipRect();
    }

    public static void Cell(ImDrawListPtr dl, Texture sheet, int cell, bool large, Vector2 middle, float zoom, float alpha = 1f, uint tint = 0xFFFFFF)
    {
        float side = large ? 128f : 96f;
        Vector2 from = new(cell % 5 * side, cell / 5 * side), whole = new(sheet.Width, sheet.Height);
        if (from.Y + side > sheet.Height + 0.5f) return;
        Vector2 half = new(side * zoom * 0.5f);
        uint color = tint & 0xFFFFFF | (uint)Math.Clamp((int)(alpha * 255f), 0, 255) << 24;
        dl.AddImage(sheet.Ref, middle - half, middle + half, from / whole, (from + new Vector2(side)) / whole, color);
    }

    public static void AnimationFrame(ImDrawListPtr dl, Texture sheet, SortedDictionary<int, ChunkList> cells, bool large, Vector2 middle, float scale)
    {
        foreach (var cell in cells.Values)
        {
            if (cell.Int(1, 1) == 0) continue;
            int red = Math.Clamp(cell.Int(6, 100), 0, 100), green = Math.Clamp(cell.Int(7, 100), 0, 100), blue = Math.Clamp(cell.Int(8, 100), 0, 100);
            uint tint = (uint)(red * 255 / 100 | green * 255 / 100 << 8 | blue * 255 / 100 << 16);
            Cell(dl, sheet, cell.Int(2), large, middle + new Vector2(cell.Int(3), cell.Int(4)) * scale, cell.Int(5, 100) / 100f * scale,
                 1f - Math.Clamp(cell.Int(10), 0, 100) / 100f, tint);
        }
    }

    public static void PictureBox(string id, Texture? picture, Vector2 size)
    {
        Vector2 at = Box(id, size);
        if (picture != null) Whole(ImGui.GetWindowDrawList(), picture, at + Vector2.One, size - new Vector2(2f));
    }
}

internal enum GraphicKind { Whole, Character, Face, Pose }

internal sealed class GraphicPicker
{
    private uint _for, _doneFor;
    private readonly GridCursor _cursor = new();
    private bool _open, _scroll;
    private string _title = "", _folder = "", _name = "", _doneName = "";
    private readonly ListFilter _filter = new();
    private int _index, _doneIndex, _focused = -1;
    private GraphicKind _kind;
    private bool _keyed;
    private List<string> _files = [];

    public void Ask(uint field, string title, string folder, string name, int index, GraphicKind kind, bool keyed = false)
    {
        (_for, _open, _title, _folder, _name, _index, _kind, _keyed) = (field, true, title, folder, name, index, kind, keyed);
        _filter.Reset();
        (_scroll, _focused) = (true, -1);
    }

    public bool Took(uint field, out string name, out int index)
    {
        (name, index) = (_doneName, _doneIndex);
        if (field == 0 || _doneFor != field) return false;
        _doneFor = 0;
        return true;
    }

    public void Draw(Game game, Workspace work)
    {
        if (_open)
        {
            _open = false;
            _files = game.AssetNames(_folder);
            ImGui.OpenPopup("###graphic_picker");
        }
        var viewport = ImGui.GetMainViewport();
        var style = ImGui.GetStyle();
        float list = Em(16f), under = style.ItemSpacing.Y * 2f + ImGui.GetFrameHeight();
        Vector2 Around(Vector2 box) => DialogAround(new Vector2(list + style.ItemSpacing.X + box.X, box.Y + under));
        Vector2 sheet = new(320f, 256f), roomy = Vector2.Min(sheet * PixelZoom(2f), viewport.WorkSize - new Vector2(Em(24f), Em(12f)));
        if (!BeginResizable(Id(_title, "###graphic_picker"), "graphic_picker", Around(roomy), Around(sheet), work.Settings.DialogSizes)) return;

        bool accept = false;
        var space = ImGui.GetContentRegionAvail();
        Vector2 box = new(space.X - list - style.ItemSpacing.X, space.Y - under);

        ImGui.BeginGroup();
        ImGui.SetNextItemWidth(list);
        if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
        InputHint("##filter", "Filter by name", ref _filter.Text, 128);
        string filter = _filter.Apply(_files.Count, i => _files[i]);
        var rows = _filter.Rows;
        ImGui.BeginChild("##files", new Vector2(list, box.Y - ImGui.GetFrameHeightWithSpacing()), ImGuiChildFlags.Borders | ImGuiChildFlags.NavFlattened);
        float line = ImGui.GetTextLineHeightWithSpacing();
        if (_scroll && rows.FindIndex(i => string.Equals(_files[i], _name, StringComparison.OrdinalIgnoreCase)) is >= 0 and int centered)
            CenterRow(filter.Length == 0 ? centered + 1 : centered, line);
        _scroll = false;
        int jump = TypedRow(rows.Count, row => _files[rows[row]], _focused);
        if (filter.Length == 0)
        {
            if (ImGui.Selectable("(none)", _name.Length == 0)) _name = "";
            if ((ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) || EnterOnItem()) accept = true;
        }
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(rows.Count, line);
        if (jump >= 0) clipper.IncludeItemByIndex(jump);
        while (clipper.Step())
            for (int row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
            {
                string file = _files[rows[row]];
                ImGui.PushID(rows[row]);
                bool on = string.Equals(file, _name, StringComparison.OrdinalIgnoreCase);
                if (ImGui.Selectable("##file", on, ImGuiSelectableFlags.AllowOverlap) || (ImGui.IsItemFocused() && !on && ImGui.GetIO().NavVisible)) _name = file;
                if (row == jump) FocusRow();
                if (ImGui.IsItemFocused()) _focused = row;
                if ((ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) || EnterOnItem()) accept = true;
                ImGui.SameLine(0, 0);
                TextFitted(_files is NameList marked ? marked.Label(file) : file);
                ImGui.PopID();
            }
        clipper.End();
        clipper.Destroy();
        ImGui.EndChild();
        ImGui.EndGroup();

        ImGui.SameLine();
        bool parts = _kind != GraphicKind.Whole;
        Vector2 corner = GameArt.Box("##picture", box, keys: parts);
        int across = _kind == GraphicKind.Pose ? 1 : 4, down = _kind switch { GraphicKind.Character => 2, GraphicKind.Pose => 8, _ => 4 };
        bool keys = parts && _cursor.Update(across, down);
        var dl = ImGui.GetWindowDrawList();
        if (work.Previews.Get(game, _folder, _name, _keyed) is { } picture)
        {
            if (_kind == GraphicKind.Whole) GameArt.Whole(dl, picture, corner + Vector2.One, box - new Vector2(2f));
            else
            {
                float scale = MathF.Max(1f, MathF.Floor(MathF.Min(box.X / picture.Width, box.Y / picture.Height)));
                if (picture.Width * scale > box.X || picture.Height * scale > box.Y) scale = MathF.Min(box.X / picture.Width, box.Y / picture.Height);
                Vector2 size = new Vector2(picture.Width, picture.Height) * scale, min = corner + (box - size) * 0.5f;
                min = Snap(min);
                Sampling.Pixel(dl);
                dl.AddImage(picture.Ref, min, min + size);
                Sampling.Smooth(dl);
                Vector2 cell = new(size.X / across, size.Y / down);
                if (MouseActivated())
                {
                    Vector2 mouse = ImGui.GetIO().MousePos - min;
                    if (mouse.X >= 0f && mouse.Y >= 0f && mouse.X < size.X && mouse.Y < size.Y)
                        _index = (int)(mouse.X / cell.X) + (int)(mouse.Y / cell.Y) * across;
                }
                else if (_cursor.Space || _cursor.Enter)
                {
                    _index = _cursor.X + _cursor.Y * across;
                    accept |= _cursor.Enter;
                }
                _index = Math.Clamp(_index, 0, across * down - 1);
                Vector2 picked = min + new Vector2(_index % across, _index / across) * cell;
                uint accent = ImGui.GetColorU32(Theme.AccentActive);
                dl.AddOutline(picked - Vector2.One, picked + cell + Vector2.One, 0xC8000000);
                dl.AddOutline(picked, picked + cell, accent);
                dl.AddOutline(picked + Vector2.One, picked + cell - Vector2.One, accent);
                if (keys) _cursor.Mark(dl, min + new Vector2(_cursor.X, _cursor.Y) * cell, min + new Vector2(_cursor.X + 1, _cursor.Y + 1) * cell);
                else _cursor.Place(_index % across, _index / across);
            }
        }

        ImGui.Spacing();
        if (Theme.PrimaryButton("OK", DialogButton) || accept || EnterInBox())
        {
            (_doneFor, _doneName, _doneIndex) = (_for, _name, _kind == GraphicKind.Whole || _name.Length == 0 ? 0 : _index);
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        CancelButton();
        ImGui.EndPopup();
    }
}
