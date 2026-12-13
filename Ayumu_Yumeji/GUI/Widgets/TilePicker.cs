using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class TilePicker
{
    private const int Scale = 2, Columns = 6, Count = 144;

    private uint _for, _doneFor;
    private readonly GridCursor _cursor = new();
    private bool _open, _scroll, _upper;
    private string _file = "";
    private int _tile;

    public void Ask(uint field, string file, bool upper, int tile) =>
        (_for, _file, _upper, _tile, _open, _scroll) = (field, file, upper, Math.Clamp(tile, 0, Count - 1), true, true);

    public bool Took(uint field, out int tile)
    {
        tile = _tile;
        if (field == 0 || _doneFor != field) return false;
        _doneFor = 0;
        return true;
    }

    public static float Zoom => PixelZoom(Scale);

    public static void Tile(ImDrawListPtr dl, Texture chipset, bool upper, int tile, Vector2 at, float scale)
    {
        var (column, row) = TileSet.PlainCell(upper, Math.Clamp(tile, 0, Count - 1));
        Vector2 from = new Vector2(column, row) * TileSet.Size, whole = new(chipset.Width, chipset.Height);
        dl.AddImage(chipset.Ref, at, at + new Vector2(TileSet.Size * scale), from / whole, (from + new Vector2(TileSet.Size)) / whole);
    }

    public void Draw(Game game, Workspace work)
    {
        if (_open)
        {
            _open = false;
            ImGui.OpenPopup("Tile");
        }
        var viewport = ImGui.GetMainViewport();
        var style = ImGui.GetStyle();
        float fits = Zoom, least = TileSet.Size * fits;
        float bar = style.ScrollbarSize, below = style.ItemSpacing.Y * 2f + ImGui.GetFrameHeight();
        float rows = MathF.Min(Count / Columns * least, MathF.Max(least * 4f, MathF.Floor((viewport.WorkSize.Y - Em(12f)) / least) * least));
        if (!BeginResizable("Tile", "tile_picker", DialogAround(new Vector2(Columns * least + bar, rows + below)),
                            DialogAround(new Vector2(Columns * least + bar, least * 4f + below)), work.Settings.DialogSizes)) return;

        var space = ImGui.GetContentRegionAvail();
        float zoom = MathF.Max(fits, MathF.Floor((space.X - bar) / (Columns * TileSet.Size))), cell = TileSet.Size * zoom;
        Vector2 size = new(Columns * cell, Count / Columns * cell);
        float high = MathF.Min(size.Y, MathF.Max(cell, space.Y - below));
        bool scrolls = high < size.Y;
        float wide = size.X + (scrolls ? bar : 0f), left = ImGui.GetCursorPosX() + MathF.Floor(MathF.Max(0f, space.X - wide) * 0.5f);
        ImGui.SetCursorPosX(left);
        ImGui.BeginChild("##tiles", new Vector2(wide, high), ImGuiChildFlags.None,
                         scrolls ? ImGuiWindowFlags.AlwaysVerticalScrollbar : ImGuiWindowFlags.None);
        if (_scroll)
        {
            _scroll = false;
            ImGui.SetScrollY(MathF.Max(0f, _tile / Columns * cell - MathF.Floor((high - cell) * 0.5f / cell) * cell));
        }
        Vector2 origin = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##sheet", size, ImGuiButtonFlags.EnableNav);
        bool keys = _cursor.Update(Columns, Count / Columns);
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(origin, origin + size, GameArt.Back);
        if (work.Previews.Get(game, "ChipSet", _file, keyed: true) is { } chipset)
        {
            Sampling.Pixel(dl);
            for (int n = 0; n < Count; n++) Tile(dl, chipset, _upper, n, origin + new Vector2(n % Columns, n / Columns) * cell, zoom);
            Sampling.Smooth(dl);
        }
        bool accept = false;
        if (MouseOver())
        {
            Vector2 mouse = ImGui.GetIO().MousePos - origin;
            int under = Math.Clamp((int)(mouse.X / cell), 0, Columns - 1) + Math.Clamp((int)(mouse.Y / cell), 0, Count / Columns - 1) * Columns;
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left)) _tile = under;
            accept = ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left) && under == _tile && !ImGui.IsWindowAppearing();
        }
        if (_cursor.Space || _cursor.Enter) _tile = _cursor.X + _cursor.Y * Columns;
        Vector2 min = origin + new Vector2(_tile % Columns, _tile / Columns) * cell, max = min + new Vector2(cell);
        uint accent = ImGui.GetColorU32(Theme.AccentActive);
        dl.AddOutline(min - Vector2.One, max + Vector2.One, 0xC8000000);
        dl.AddOutline(min, max, accent);
        dl.AddOutline(min + Vector2.One, max - Vector2.One, accent);
        if (keys) _cursor.Mark(dl, origin + new Vector2(_cursor.X, _cursor.Y) * cell, origin + new Vector2(_cursor.X + 1, _cursor.Y + 1) * cell);
        else _cursor.Place(_tile % Columns, _tile / Columns);
        ImGui.EndChild();

        ImGui.Spacing();
        bool enter = EnterKey() && ImGui.IsWindowFocused(ImGuiFocusedFlags.ChildWindows);
        float across = wide - style.ItemSpacing.X, first = MathF.Min(DialogButton.X, MathF.Floor(across * 0.5f));
        ImGui.SetCursorPosX(left);
        bool ok = Theme.PrimaryButton("OK", new Vector2(first, 0f));
        ImGui.SameLine();
        bool cancel = ImGui.Button("Cancel", new Vector2(MathF.Min(DialogButton.X, across - first), 0f)) || EscapePressed();
        if (ok || accept || (enter && !cancel))
        {
            _doneFor = _for;
            ImGui.CloseCurrentPopup();
        }
        else if (cancel) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }
}
