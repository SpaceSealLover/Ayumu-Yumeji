using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private enum TileMode { Passage, Directions, Terrain, Counter }

    private static readonly string[] TilesetSequences = ["1-2-3-2", "1-2-3"], TilesetSpeeds = ["Slow", "Fast"];

    private TileMode _tileMode;
    private int _tileTerrain = 1, _globalTerrain = 1;
    private string _tilesFile = "\0";
    private Texture? _lowerTiles, _upperTiles, _waterTiles;
    private ReadOnlyMemory<byte>? _terrainFrom, _lowerFrom, _upperFrom;
    private short[] _terrain = [];
    private byte[] _lower = [], _upper = [];
    private int _dragValue, _dragLast = -1;
    private bool _dragging, _dragUpper;
    private readonly GridCursor _lowerCursor = new(), _upperCursor = new();

    private const int Columns = 6;
    private const int TilesetMostScale = 5;

    private Task<(Picture Lower, Picture Upper, Picture Water)?>? _palettesReading;
    private (Picture Lower, Picture Upper, Picture Water)? _palettes;

    private Texture? TilePalette(Game game, string file, bool upper) =>
        Palettes(game, file) is not { } made ? null : upper ? _upperTiles ??= new Texture(made.Upper) : _lowerTiles ??= new Texture(made.Lower);

    private Texture? WaterTiles(Game game, string file) => Palettes(game, file) is { } made ? _waterTiles ??= new Texture(made.Water) : null;

    private (Picture Lower, Picture Upper, Picture Water)? Palettes(Game game, string file)
    {
        if (_tilesFile != file)
        {
            _tilesFile = file;
            Release();
            string? path = game.Asset("ChipSet", file);
            _palettesReading = path == null ? null : Task.Run(() =>
            {
                if (PictureFile.Load(path, keyed: true) is not { } picture) return ((Picture, Picture, Picture)?)null;
                var set = new TileSet(picture, new Chipset());
                return (set.Palette(false, Columns), set.Palette(true, Columns), set.WaterFrames());
            });
        }
        if (_palettesReading is { IsCompleted: true } done)
        {
            _palettes = done.Result;
            _palettesReading = null;
        }
        return _palettes;
    }

    private static void WaterPreview(Texture water, int type, int speed, Vector2 top, float right, float tall)
    {
        float block = MathF.Max(TextWidth("Sequence"), OptionRow.ControlWidth(TilesetSequences[0], null)) + ImGui.GetStyle().ItemSpacing.X * 2f;
        float side = MathF.Floor(MathF.Min(tall, right - top.X - block) / TileSet.Size) * TileSet.Size;
        if (side < TileSet.Size) return;
        Vector2 min = Snap(new Vector2(right - side, top.Y + (tall - side) * 0.5f)), max = min + new Vector2(side);
        int frame = TileSet.WaterFrame(type, speed, (long)(ImGui.GetTime() * 60.0));
        var dl = ImGui.GetWindowDrawList();
        Sampling.Pixel(dl);
        dl.AddImage(water.Ref, min, max, new Vector2(frame / 3f, 0f), new Vector2((frame + 1) / 3f, 1f));
        Sampling.Smooth(dl);
        dl.AddOutline(min - Vector2.One, max + Vector2.One, GameArt.Edge);
    }

    private void Release()
    {
        _lowerTiles?.Release();
        _upperTiles?.Release();
        _waterTiles?.Release();
        _lowerTiles = _upperTiles = _waterTiles = null;
        _palettes = null;
    }

    public void Dispose()
    {
        Release();
        _tilesFile = "\0";
        _palettesReading = null;
    }

    private static string Mark(int pass, bool upper) =>
        (pass & Pass.Above) != 0 ? "★" : !upper && (pass & Pass.Wall) != 0 ? "□" : (pass & Pass.Any) != 0 ? "○" : "×";

    private static int NextPassage(int pass, bool upper)
    {
        if ((pass & Pass.Above) != 0) return upper ? Pass.Any : Pass.Wall | Pass.Any;
        if (!upper && (pass & Pass.Wall) != 0) return Pass.Any;
        return (pass & Pass.Any) != 0 ? 0 : Pass.Above | Pass.Any;
    }

    private void ReadTiles(ChunkList record)
    {
        ReadOnlyMemory<byte>? terrain = record.Get(3), lower = record.Get(4), upper = record.Get(5);
        if (!Nullable.Equals(terrain, _terrainFrom) || _terrain.Length == 0)
        {
            _terrainFrom = terrain;
            _terrain = new short[TileId.LowerKinds];
            Array.Fill(_terrain, (short)1);
            LcfIO.Numbers<short>(terrain).AsSpan(0, Math.Min(_terrain.Length, (terrain?.Length ?? 0) / 2)).CopyTo(_terrain);
        }
        if (!Nullable.Equals(lower, _lowerFrom) || _lower.Length == 0)
        {
            _lowerFrom = lower;
            _lower = new byte[TileId.LowerKinds];
            Array.Fill(_lower, (byte)Pass.Any);
            if (lower is { } lowerBytes) lowerBytes.Span[..Math.Min(_lower.Length, lowerBytes.Length)].CopyTo(_lower);
        }
        if (!Nullable.Equals(upper, _upperFrom) || _upper.Length == 0)
        {
            _upperFrom = upper;
            _upper = new byte[TileId.UpperCount];
            Array.Fill(_upper, (byte)Pass.Any);
            if (upper == null) _upper[0] = Pass.Above | Pass.Any;
            if (upper is { } upperBytes) upperBytes.Span[..Math.Min(_upper.Length, upperBytes.Length)].CopyTo(_upper);
        }
    }

    private void ModeButton(string label, TileMode mode, string? help = null)
    {
        Vector2 size = new(Fill, 0f);
        if (_tileMode == mode ? Theme.PrimaryButton(label, size) : ImGui.Button(label, size)) _tileMode = mode;
        if (help != null && HelpHovered()) WrappedTooltip(help);
    }

    private void DrawTileset(Game game, ChunkList record)
    {
        var def = LcfSchema.Struct("Chipset");
        var tileset = _form.On(def, record);
        BeginPage(50f, 746f);

        Panel([169f, 212f, 212f], [0f, 0f, 0f, 1f], 8f);
        Box("Name", 0, 0);
        tileset.TextBox("name");
        EndBox();
        Box("Tileset graphic", 1, 0, 2);
        tileset.File("chipset_name");
        EndBox();
        Box("Edit mode", 0, 1);
        ModeButton("Terrain", TileMode.Terrain);
        ModeButton("Passability", TileMode.Passage,
            "Click a tile, or press Space on it, to cycle: walkable (○), blocked (×), drawn above characters (★), and for lower tiles, wall top (□).");
        ModeButton("Passage (4 dir)", TileMode.Directions,
            "Click a side of a tile to open or close it. With the keyboard, Shift+arrow keys open or close that side, and Space opens or closes all four.");
        ModeButton("Counter", TileMode.Counter);
        EndBox();
        Box("Autotile animation", 0, 2);
        Vector2 top = ImGui.GetCursorScreenPos();
        float right = top.X + ImGui.GetContentRegionAvail().X;
        ColoredText(Gray, "Sequence");
        tileset.Radios("animation_type", TilesetSequences, down: true);
        ColoredText(Gray, "Speed");
        tileset.Radios("animation_speed", TilesetSpeeds, down: true);
        if (WaterTiles(game, tileset.Str("chipset_name")) is { } water)
            WaterPreview(water, tileset.Int("animation_type"), tileset.Int("animation_speed"), top, right, ImGui.GetItemRectMax().Y - top.Y);
        EndBox();
        Box("Terrain", 0, 3);
        DrawTilesetTerrains();
        if (DrawGlobalTerrain(record)) _form.Touched = true;
        EndBox();

        ReadTiles(record);
        string file = tileset.Str("chipset_name");
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left)) (_dragging, _dragLast) = (false, -1);
        Box("Lower layer", 1, 1, 1, 3);
        if (DrawTilesetLayer(game, record, file, upper: false)) _form.Touched = true;
        EndBox();
        Box("Upper layer", 2, 1, 1, 3);
        if (DrawTilesetLayer(game, record, file, upper: true)) _form.Touched = true;
        EndBox();
        EndPage();
    }

    private bool DrawTilesetLayer(Game game, ChunkList record, string file, bool upper)
    {
        var style = ImGui.GetStyle();
        int scale = Math.Clamp((int)((Inner - style.ScrollbarSize - 2f) / (Columns * TileSet.Size)), 1, (int)PixelZoom(TilesetMostScale));
        bool changed = false;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.One);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, GameArt.Back);
        bool open = ImGui.BeginChild(upper ? "##upper" : "##lower", new Vector2(0f, Rest(Em(6f))), ImGuiChildFlags.Borders, ImGuiWindowFlags.AlwaysVerticalScrollbar);
        ImGui.PopStyleColor();
        ImGui.PopStyleVar();
        if (open && TilePalette(game, file, upper) is { } palette) changed = DrawLayer(record, palette, upper, scale);
        ImGui.EndChild();
        return changed;
    }

    private bool DrawLayer(ChunkList record, Texture palette, bool upper, int scale)
    {
        bool live = _tileMode switch { TileMode.Terrain => !upper, TileMode.Counter => upper, _ => true };
        int count = upper ? TileId.UpperCount : TileId.LowerKinds, rows = palette.Height / TileSet.Size;
        float cell = TileSet.Size * scale;
        Vector2 size = new Vector2(palette.Width, palette.Height) * scale;
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, MathF.Floor((ImGui.GetContentRegionAvail().X - size.X) * 0.5f)));
        Vector2 origin = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton(upper ? "##upper_tiles" : "##lower_tiles", size, live ? ImGuiButtonFlags.EnableNav : ImGuiButtonFlags.None);
        bool active = MouseActive(), pressed = MouseActivated(), hovered = MouseOver();
        var cursor = upper ? _upperCursor : _lowerCursor;
        bool sides = _tileMode == TileMode.Directions;
        bool keys = live && cursor.Update(Columns, rows, sides ? GridCursor.Shift.Leaves : GridCursor.Shift.Moves);
        var dl = ImGui.GetWindowDrawList();
        Sampling.Pixel(dl);
        dl.AddImage(palette.Ref, origin, origin + size, Vector2.Zero, Vector2.One, live ? 0xFFFFFFFFu : 0x50FFFFFFu);
        Sampling.Smooth(dl);
        if (!live) return false;

        var mouse = ImGui.GetIO().MousePos - origin;
        int column = Math.Clamp((int)(mouse.X / cell), 0, Columns - 1), row = Math.Clamp((int)(mouse.Y / cell), 0, rows - 1);
        int under = Math.Min(count - 1, column + row * Columns);
        bool changed = false;
        if (!work.ReadOnly && active && (pressed || _dragUpper == upper) && under != _dragLast)
        {
            Vector2 within = mouse - new Vector2(column, row) * cell - new Vector2(cell * 0.5f);
            changed = Paint(record, under, upper, pressed, within);
            (_dragLast, _dragUpper) = (under, upper);
        }
        if (keys && !work.ReadOnly)
        {
            int at = Math.Min(count - 1, cursor.X + cursor.Y * Columns);
            var io = ImGui.GetIO();
            if (cursor.Space || cursor.Enter) changed |= sides ? FlipSides(record, at, upper) : Paint(record, at, upper, true, Vector2.Zero);
            else if (sides && cursor.Acts && io.KeyShift && !io.KeyCtrl && !io.KeyAlt && cursor.Step != (0, 0))
                changed |= Paint(record, at, upper, true, new Vector2(cursor.Step.X, cursor.Step.Y));
        }

        uint light = Rgba(255, 255, 255), dark = Rgba(0, 0, 0, 210), faint = Rgba(255, 255, 255, 70);
        byte[] passes = upper ? _upper : _lower;
        int first = Math.Max(0, (int)(ImGui.GetScrollY() / cell)), last = Math.Min(rows - 1, (int)((ImGui.GetScrollY() + ImGui.GetWindowHeight()) / cell));
        for (int n = first * Columns; n < Math.Min(count, (last + 1) * Columns); n++)
        {
            Vector2 at = origin + new Vector2(n % Columns, n / Columns) * cell;
            int pass = passes[n];
            if (_tileMode == TileMode.Directions)
            {
                float half = cell * 0.5f, head = cell * 0.17f, edge = cell * 0.08f;
                Vector2 middle = at + new Vector2(half);
                Arrow(dl, middle + new Vector2(0f, edge - half), new Vector2(0f, -1f), head, (pass & Pass.Up) != 0 ? light : faint, dark);
                Arrow(dl, middle + new Vector2(0f, half - edge), new Vector2(0f, 1f), head, (pass & Pass.Down) != 0 ? light : faint, dark);
                Arrow(dl, middle + new Vector2(edge - half, 0f), new Vector2(-1f, 0f), head, (pass & Pass.Left) != 0 ? light : faint, dark);
                Arrow(dl, middle + new Vector2(half - edge, 0f), new Vector2(1f, 0f), head, (pass & Pass.Right) != 0 ? light : faint, dark);
                continue;
            }
            string mark = _tileMode switch
            {
                TileMode.Terrain => Id(_terrain[n].ToString(), ""),
                TileMode.Counter => (pass & Pass.Counter) != 0 ? "◇" : "",
                _ => Mark(pass, upper),
            };
            if (mark.Length == 0) continue;
            Vector2 where = at + (new Vector2(cell) - ImGui.CalcTextSize(mark)) * 0.5f;
            where = new Vector2(MathF.Round(where.X), MathF.Round(where.Y));
            dl.AddText(where + new Vector2(1f, 1f), dark, mark);
            dl.AddText(where + new Vector2(-1f, -1f), dark, mark);
            dl.AddText(where + new Vector2(1f, -1f), dark, mark);
            dl.AddText(where + new Vector2(-1f, 1f), dark, mark);
            dl.AddText(where, light, mark);
        }
        if (keys) cursor.Mark(dl, origin + new Vector2(cursor.X, cursor.Y) * cell, origin + new Vector2(cursor.X + 1, cursor.Y + 1) * cell);
        else if (hovered)
        {
            Vector2 min = origin + new Vector2(column, row) * cell;
            dl.AddOutline(min, min + new Vector2(cell), Rgba(255, 255, 255, 150));
            cursor.Place(column, row);
        }
        return changed;
    }

    private bool FlipSides(ChunkList record, int tile, bool upper)
    {
        byte[] from = upper ? _upper : _lower;
        int pass = from[tile], to = (pass & Pass.Any) == Pass.Any ? pass & ~Pass.Any : pass | Pass.Any;
        var all = (byte[])from.Clone();
        all[tile] = (byte)to;
        record.Set(upper ? 5 : 4, all);
        return true;
    }

    private void DrawTilesetTerrains()
    {
        int terrains = Math.Max(1, _form.Count("Terrain"));
        _tileTerrain = Math.Clamp(_tileTerrain, 1, terrains);
        ImGui.BeginDisabled(_tileMode != TileMode.Terrain);
        ImGui.BeginChild("##terrains", new Vector2(0f, Rest(Em(3f), 1)), ImGuiChildFlags.Borders);
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(terrains, ImGui.GetTextLineHeightWithSpacing());
        while (clipper.Step())
            for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                ImGui.PushID(i);
                if (ImGui.Selectable("##terrain", i + 1 == _tileTerrain, ImGuiSelectableFlags.AllowOverlap)) _tileTerrain = i + 1;
                ImGui.SameLine(0, 0);
                TextFitted(_form.LineOf("Terrain", i + 1));
                ImGui.PopID();
            }
        clipper.End();
        clipper.Destroy();
        ImGui.EndChild();
        ImGui.EndDisabled();
    }

    private bool DrawGlobalTerrain(ChunkList record)
    {
        ImGui.BeginDisabled(work.ReadOnly);
        bool opening = ImGui.Button("Global terrain setting...", new Vector2(Fill, 0f));
        ImGui.EndDisabled();
        if (opening)
        {
            _globalTerrain = _tileTerrain;
            ImGui.OpenPopup("Global terrain setting");
        }
        if (!BeginDialog("Global terrain setting")) return false;
        bool changed = false;
        _globalTerrain = Math.Clamp(_globalTerrain, 1, Math.Max(1, _form.Count("Terrain")));
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Terrain");
        ImGui.SameLine();
        _form.Pick("##global_terrain", "Terrain", ref _globalTerrain, Em(16f));
        ImGui.Spacing();
        if (Theme.PrimaryButton("OK", DialogButton) || EnterInBox())
        {
            var terrain = new short[TileId.LowerKinds];
            Array.Fill(terrain, (short)_globalTerrain);
            byte[] all = LcfIO.NumberBytes<short>(terrain);
            if (record.Get(3) is not { } held || !held.Span.SequenceEqual(all))
            {
                record.Set(3, all);
                changed = true;
            }
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        CancelButton();
        ImGui.EndPopup();
        return changed;
    }

    private static void Arrow(ImDrawListPtr dl, Vector2 tip, Vector2 direction, float size, uint color, uint edge)
    {
        bool across = direction.X != 0f;
        int way = (across ? direction.X : direction.Y) > 0f ? 1 : -1, rows = Math.Max(1, (int)MathF.Round(size));
        float middle = across ? tip.Y : tip.X, point = Whole(across ? tip.X : tip.Y);
        float half = Whole(middle) == middle ? 1f : 0.5f;
        void Row(int i, float from, float to, uint colour)
        {
            float at = way > 0 ? point - 1 - i : point + i;
            if (across) dl.AddRectFilled(new Vector2(at, from), new Vector2(at + 1, to), colour);
            else dl.AddRectFilled(new Vector2(from, at), new Vector2(to, at + 1), colour);
        }
        for (int i = 0; i < rows; i++)
        {
            float from = Whole(middle - i - half), to = Whole(middle + i + half);
            Row(i, from - 1f, from, edge);
            Row(i, to, to + 1f, edge);
            Row(i, from, to, color);
        }
        Row(-1, Whole(middle - half), Whole(middle + half), edge);
        Row(rows, Whole(middle - rows + 1 - half) - 1f, Whole(middle + rows - 1 + half) + 1f, edge);
    }

    private bool Paint(ChunkList record, int tile, bool upper, bool first, Vector2 within)
    {
        if (_tileMode == TileMode.Terrain)
        {
            if (_terrain[tile] == _tileTerrain) return false;
            var terrain = (short[])_terrain.Clone();
            terrain[tile] = (short)_tileTerrain;
            record.Set(3, LcfIO.NumberBytes<short>(terrain));
            return true;
        }
        byte[] from = upper ? _upper : _lower;
        int pass = from[tile], to;
        if (_tileMode == TileMode.Passage)
        {
            if (first) (_dragValue, _dragging) = (NextPassage(pass, upper), true);
            if (!_dragging) return false;
            to = pass & Pass.Counter | _dragValue;
        }
        else if (_tileMode == TileMode.Counter)
        {
            if (first) (_dragValue, _dragging) = ((pass & Pass.Counter) != 0 ? 0 : Pass.Counter, true);
            if (!_dragging) return false;
            to = pass & ~Pass.Counter | _dragValue;
        }
        else
        {
            if (first)
            {
                int bit = MathF.Abs(within.X) > MathF.Abs(within.Y) ? (within.X < 0f ? Pass.Left : Pass.Right) : within.Y < 0f ? Pass.Up : Pass.Down;
                (_dragValue, _dragging) = (bit | ((pass & bit) != 0 ? 0 : 256), true);
            }
            if (!_dragging) return false;
            int side = _dragValue & Pass.Any;
            to = (_dragValue & 256) != 0 ? pass | side : pass & ~side;
        }
        if (to == pass) return false;
        var all = (byte[])from.Clone();
        all[tile] = (byte)to;
        record.Set(upper ? 5 : 4, all);
        return true;
    }
}
