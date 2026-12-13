using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private bool _openDungeon;
    private DungeonSettings _dungeon = DungeonSettings.Default;
    private readonly TilePicker _dungeonTiles = new();
    private float[] _dungeonRows = new float[4], _dungeonNeed = new float[4];
    private int _dungeonSettle;

    private static readonly string[] DungeonTypes =
        ["Single winding passage", "Rooms linked with passages", "Maze-like passage structures", "Open room with obstacles"];
    private static readonly string[] SlotNames =
        ["Ceiling", "Lower wall", "Upper wall", "Floor A", "Floor B", "Floor C", "Obstacle A", "Obstacle B", "Obstacle C"];

    private void AskDungeon(Game game, int id)
    {
        if (Locked || !ShowMap(game, id)) return;
        if (Map is { } map) _dungeon = map.Dungeon;
        _openDungeon = true;
        _dungeonSettle = 4;
    }

    private static bool Optional(int slot) => slot is DungeonSettings.UpperWallTile or DungeonSettings.FloorBTile or
        DungeonSettings.FloorCTile or DungeonSettings.ObstacleBTile or DungeonSettings.ObstacleCTile;

    private bool Used(int slot) => slot switch
    {
        DungeonSettings.UpperWallTile => _dungeon.UpperWall,
        DungeonSettings.FloorBTile => _dungeon.FloorB,
        DungeonSettings.FloorCTile => _dungeon.FloorC,
        DungeonSettings.ObstacleBTile => _dungeon.ObstacleB,
        DungeonSettings.ObstacleCTile => _dungeon.ObstacleC,
        _ => true,
    };

    private void Use(int slot, bool on) => _dungeon = slot switch
    {
        DungeonSettings.UpperWallTile => _dungeon with { UpperWall = on },
        DungeonSettings.FloorBTile => _dungeon with { FloorB = on },
        DungeonSettings.FloorCTile => _dungeon with { FloorC = on },
        DungeonSettings.ObstacleBTile => _dungeon with { ObstacleB = on },
        DungeonSettings.ObstacleCTile => _dungeon with { ObstacleC = on },
        _ => _dungeon,
    };

    private void DrawDungeon(Game game)
    {
        if (_openDungeon) ImGui.OpenPopup("Generate dungeon");
        _openDungeon = false;
        if (_dungeonSettle > 0)
        {
            _dungeonSettle--;
            var view = ImGui.GetMainViewport();
            ImGui.SetNextWindowPos(view.WorkPos + view.WorkSize * 0.5f, ImGuiCond.Always, new Vector2(0.5f, 0.5f));
        }
        if (!ImGui.BeginPopupModal("Generate dungeon", ImGuiWindowFlags.AlwaysAutoResize)) return;
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X, pad = style.WindowPadding.X * 2f + 2f, spacing = style.ItemSpacing.X;

        float radio = ImGui.GetFrameHeight() + inner;
        float typeW = MathF.Ceiling(TextWidth(DungeonTypes[2]) + radio + pad), label = LabelWidth("Passage width", "Room width", "Room height");
        float passages = label + radio * 2f + TextWidth("1 tile") + TextWidth("2 tiles") + inner * 2f + pad + spacing;
        float block = TileSet.Size * TilePicker.Zoom * 2f + 2f;
        float slotW = MathF.Ceiling(MathF.Max(block + inner + ButtonWidth("Set...") + pad, (typeW + passages + spacing - spacing * 2f) / 3f));
        float whole = slotW * 3f + spacing * 2f;

        Card("##dungeon_type", typeW, 0);
        ImGui.TextUnformatted("Dungeon type");
        for (int mode = 0; mode < DungeonTypes.Length; mode++)
            if (ImGui.RadioButton(DungeonTypes[mode], _dungeon.Mode == mode)) _dungeon = _dungeon with { Mode = mode };
        EndCard(0);
        ImGui.SameLine();
        Card("##dungeon_layout", whole - typeW - spacing, 0);
        ImGui.TextUnformatted("Passages and rooms");
        FormLabel("Passage width", label);
        if (ImGui.RadioButton("1 tile", _dungeon.Passage == 0)) _dungeon = _dungeon with { Passage = 0 };
        ImGui.SameLine();
        if (ImGui.RadioButton("2 tiles", _dungeon.Passage == 1)) _dungeon = _dungeon with { Passage = 1 };
        ImGui.BeginDisabled(_dungeon.Mode != DungeonSettings.Linked);
        int width = _dungeon.RoomWidth, height = _dungeon.RoomHeight;
        FormLabel("Room width", label);
        ImGui.SetNextItemWidth(ShortNumberWidth);
        ImGui.InputInt("##room_width", ref width, 0, 0);
        FormLabel("Room height", label);
        ImGui.SetNextItemWidth(ShortNumberWidth);
        ImGui.InputInt("##room_height", ref height, 0, 0);
        ImGui.EndDisabled();
        _dungeon = _dungeon with { RoomWidth = Math.Clamp(width, 1, DungeonSettings.MostRoom), RoomHeight = Math.Clamp(height, 1, DungeonSettings.MostRoom) };
        bool surround = _dungeon.Surround;
        if (ImGui.Checkbox("Surround map with walls", ref surround)) _dungeon = _dungeon with { Surround = surround };
        EndCard(0);

        string file = "";
        if (Map is { } open && game.Database.Chipsets.TryGetValue(open.ChipsetId, out var chipset)) file = chipset.File;
        var picture = work.Previews.Get(game, "ChipSet", file, keyed: true);
        for (int slot = 0; slot < DungeonSettings.ObstacleA + 3; slot++)
        {
            if (slot % 3 != 0) ImGui.SameLine();
            DrawSlot(slot, slotW, picture, file, inner);
        }
        (_dungeonRows, _dungeonNeed) = (_dungeonNeed, new float[4]);
        _dungeonTiles.Draw(game, work);

        ImGui.Spacing();
        if (Theme.PrimaryButton("OK", DialogButton) || EnterInBox())
        {
            if (Map is { } map) GenerateDungeon(map, _dungeon);
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        CancelButton();
        ImGui.EndPopup();
    }

    private void Card(string id, float width, int row) =>
        ImGui.BeginChild(id, new Vector2(width, _dungeonRows[row]), ImGuiChildFlags.Borders | ImGuiChildFlags.AlwaysUseWindowPadding | ImGuiChildFlags.NavFlattened |
                         (_dungeonRows[row] > 0f ? ImGuiChildFlags.None : ImGuiChildFlags.AutoResizeY));

    private void EndCard(int row)
    {
        _dungeonNeed[row] = MathF.Max(_dungeonNeed[row], ImGui.GetCursorPosY() + ImGui.GetStyle().WindowPadding.Y);
        ImGui.EndChild();
    }

    private void DrawSlot(int slot, float width, Texture? picture, string file, float inner)
    {
        ImGui.PushID(slot);
        Card("##slot", width, 1 + slot / 3);
        bool on = Used(slot);
        if (Optional(slot))
        {
            if (ImGui.Checkbox(SlotNames[slot], ref on)) Use(slot, on);
        }
        else
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(SlotNames[slot]);
        }

        bool upper = slot >= DungeonSettings.ObstacleA, blocks = upper;
        float zoom = TilePicker.Zoom, side = TileSet.Size * zoom * (blocks ? 2 : 1) + 2f;
        ImGui.BeginDisabled(!on);
        uint field = ImGui.GetID("##tile");
        Vector2 at = GameArt.Box("##tile", new Vector2(side));
        bool ask = ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
        int n = _dungeon.Tiles[slot];
        if (picture != null)
        {
            var dl = ImGui.GetWindowDrawList();
            Sampling.Pixel(dl);
            if (blocks)
            {
                int[] parts = Dungeon.Block(n);
                for (int i = 0; i < 4; i++)
                    TilePicker.Tile(dl, picture, true, parts[i], at + Vector2.One + new Vector2(i % 2, i / 2) * (TileSet.Size * zoom), zoom);
            }
            else TilePicker.Tile(dl, picture, false, n, at + Vector2.One, zoom);
            Sampling.Smooth(dl);
        }
        ImGui.SameLine(0, inner);
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + MathF.Floor((side - ImGui.GetFrameHeight()) * 0.5f));
        ask |= ImGui.Button("Set...");
        ImGui.EndDisabled();
        if (ask && on) _dungeonTiles.Ask(field, file, upper, n);
        if (_dungeonTiles.Took(field, out int picked))
        {
            int[] tiles = [.. _dungeon.Tiles];
            tiles[slot] = picked;
            _dungeon = _dungeon with { Tiles = tiles };
        }
        EndCard(1 + slot / 3);
        ImGui.PopID();
    }
}
