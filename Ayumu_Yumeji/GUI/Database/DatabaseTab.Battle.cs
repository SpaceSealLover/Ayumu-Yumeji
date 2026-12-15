using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private static readonly string[] BattleTypes = ["Type A", "Type B", "Type C"];
    private static readonly string[] BattlePlaces = ["Manual", "Automatic"];
    private static readonly string[] BattleRows = ["Front", "Back"];
    private static readonly string[] BattleWindows = ["Large window", "Small window"];
    private static readonly string[] BattleCommandTypes = ["Attack", "Skill", "Skill subset", "Defend", "Item", "Escape", "Link to event"];
    private static readonly string[] BattleDeaths = ["Game over", "Call common event"];
    private static readonly string[] BattleFacings =
        Array.Find(CommandForms.Of(Cmd.Teleport)?.Params ?? [], static param => param.Kind == ParamKind.Options)?.Choices ?? [];
    private static readonly Vector2 BattleScreen = new(320f, 240f), BattlerSize = new(48f, 48f);

    private readonly PlacePicker _battlePlace = new();
    private int _battleActor = 1;
    private (int Actor, Vector2 Grip, int X, int Y) _battleDrag;
    private readonly List<int> _battleActors = [], _commandRows = [];
    private (Database? Of, int Version) _battleActorsFor;
    private int _battleCount;
    private string _battlePlaceLine = "";
    private (int Map, int X, int Y, int Face, int Version, int Translation) _battlePlaceLineOf = (-1, 0, 0, 0, 0, 0);

    private void DrawBattle(Game game, Database db, ChunkList record)
    {
        var def = LcfSchema.Struct("BattleCommands");
        var battle = _form.On(def, record);
        BeginPage(56f, 560f, 700f);

        Panel([1f], [1f, 1f, 0f], 9f);
        Box("Battle commands", 0, 0);
        DrawBattleCommandList(battle);
        EndBox();
        Box("Configuration", 0, 1);
        battle.Radios("placement", BattlePlaces);
        bool manual = battle.Int("placement") == 0;
        DrawBattlePlaces(db, manual, Rest(Em(4f)));
        EndBox();
        Box("Death handler", 0, 2);
        DrawBattleDeath(battle);
        EndBox();

        Panel([1.2f, 1.2f, 1f], [1f, 0f], 15f);
        Box("Individual setting", 0, 0, 2);
        DrawBattleScreen(game, db, manual, Rest(Em(5f)));
        EndBox();
        Box("Actor commands", 2, 0);
        DrawActorBattleCommands(db);
        EndBox();
        Box("Battle screen interface", 0, 1);
        battle.Radios("battle_type", BattleTypes, down: true);
        EndBox();
        Box("Window", 1, 1);
        battle.Radios("window_size", BattleWindows, down: true);
        if (battle.Int("transparency") != 0) battle.Check("transparency", "Transparent");
        EndBox();
        Box("Actor row", 2, 1);
        battle.Radios("row", BattleRows, down: true);
        EndBox();
        EndPage();
        _battlePlace.Draw(game, work);
    }

    private void DrawBattleCommandList(Bound battle)
    {
        var commands = battle.Records("commands");
        var def = LcfSchema.Struct("BattleCommand");
        bool was = _form.Touched;
        _form.Touched = false;
        int count = commands.Count == 0 ? 0 : commands.Keys.Max();
        if (ImGui.BeginTable(NumberedTable("##commands", count), 3, Grid | ImGuiTableFlags.ScrollY, new Vector2(0f, Rest(Em(4f), 1))))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            NumberColumn("No.", count);
            ControlColumn("Name", NumberWidth, stretch: true);
            ControlColumn("Type", Em(9f));
            _commandRows.Clear();
            foreach (int number in commands.Keys)
                if (number >= 1) _commandRows.Add(number);
            HeadersRow("battle_commands", _commandRows, true, column => column switch
            {
                "No." => (a, b) => a.CompareTo(b),
                "Name" => (a, b) => Natural.Compare(_form.Str(def, commands[a], "name"), _form.Str(def, commands[b], "name")),
                "Type" => (a, b) => _form.Int(def, commands[a], "type").CompareTo(_form.Int(def, commands[b], "type")),
                _ => null,
            });
            foreach (int number in _commandRows)
            {
                var command = _form.On(def, commands[number]);
                ImGui.PushID(number);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(Id(number.ToString("0000"), ""));
                ImGui.TableNextColumn();
                command.TextBox("name");
                ImGui.TableNextColumn();
                command.Choice("type", BattleCommandTypes);
                ImGui.PopID();
            }
            EndGrid();
        }
        ImGui.BeginDisabled(work.ReadOnly);
        bool resizing = ImGui.Button("Maximum number...", new Vector2(EasyRest, 0f));
        ImGui.EndDisabled();
        DrawEasyButton(battle, EasyBattle);
        if (resizing)
        {
            _battleCount = count;
            ImGui.OpenPopup("Maximum number###battle_commands_count");
        }
        if (BeginDialog("Maximum number###battle_commands_count"))
        {
            CountBox("Battle commands", "##count", ref _battleCount);
            _battleCount = Math.Clamp(_battleCount, 1, DbSections.Most(DbSections.Battle));
            if (_battleCount < count)
                ColoredText(Yellow, count == _battleCount + 1 ? $"Command {count} is deleted." : $"Commands {_battleCount + 1} to {count} are deleted.");
            ImGui.Spacing();
            ImGui.BeginDisabled(_battleCount == count);
            if (Theme.PrimaryButton("OK", DialogButton) || _battleCount != count && EnterInBox())
            {
                foreach (int number in commands.Keys.Where(number => number > _battleCount).ToList()) commands.Remove(number);
                for (int number = 1; number <= _battleCount; number++) commands.TryAdd(number, []);
                _form.Touched = true;
                ImGui.CloseCurrentPopup();
            }
            ImGui.EndDisabled();
            ImGui.SameLine();
            CancelButton();
            ImGui.EndPopup();
        }
        if (_form.Touched) battle.Store("commands", commands);
        _form.Touched |= was;
    }

    private void DrawBattlePlaces(Database db, bool manual, float height)
    {
        var table = db.Table(DbSections.Actors);
        bool fresh = _battleActorsFor != (db, db.Version);
        if (fresh)
        {
            _battleActorsFor = (db, db.Version);
            _battleActors.Clear();
            foreach (int id in table.Keys)
                if (id >= 1) _battleActors.Add(id);
        }
        if (!table.ContainsKey(_battleActor) && _battleActors.Count > 0) _battleActor = _battleActors[0];
        var def = LcfSchema.Struct("Actor");
        bool was = _form.Touched;
        _form.Touched = false;
        ImGui.BeginDisabled(!manual);
        if (ImGui.BeginTable("##places", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.ScrollY,
                             new Vector2(0f, height)))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Actor", ImGuiTableColumnFlags.WidthStretch);
            ControlColumn("X", NumberFits(ShortNumberWidth, -PlayerLimits.MostInt, PlayerLimits.MostInt));
            ControlColumn("Y", NumberFits(ShortNumberWidth, -PlayerLimits.MostInt, PlayerLimits.MostInt));
            HeadersRow("battle_places", _battleActors, fresh, column => column switch
            {
                "Actor" => (a, b) => a.CompareTo(b),
                "X" => (a, b) => _form.Int(def, table[a], "battle_x").CompareTo(_form.Int(def, table[b], "battle_x")),
                "Y" => (a, b) => _form.Int(def, table[a], "battle_y").CompareTo(_form.Int(def, table[b], "battle_y")),
                _ => null,
            });
            var clipper = ImGui.ImGuiListClipper();
            clipper.Begin(_battleActors.Count);
            while (clipper.Step())
                for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
                {
                    int id = _battleActors[i];
                    var actor = _form.On(def, table[id]);
                    bool dragged = id == _battleDrag.Actor;
                    ImGui.PushID(id);
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    if (RowSelectable("##actor", id == _battleActor, framed: true, overlap: true)) _battleActor = id;
                    ImGui.SameLine(0, 0);
                    TextFitted(_form.LineOf("Actor", id));
                    ImGui.TableNextColumn();
                    if (dragged) TroopShown("##x", _battleDrag.X);
                    else actor.Number("battle_x", -PlayerLimits.MostInt, PlayerLimits.MostInt, Fill);
                    ImGui.TableNextColumn();
                    if (dragged) TroopShown("##y", _battleDrag.Y);
                    else actor.Number("battle_y", -PlayerLimits.MostInt, PlayerLimits.MostInt, Fill);
                    ImGui.PopID();
                }
            clipper.End();
            clipper.Destroy();
            EndGrid();
        }
        ImGui.EndDisabled();
        if (_form.Touched) db.Touch(DbSections.Actors);
        _form.Touched = was;
    }

    private (Texture Sheet, int Index)? BattleIdle(Game game, Database db, ChunkList actor)
    {
        if (!db.Table(DbSections.BattlerAnimations).TryGetValue(_form.Int(LcfSchema.Struct("Actor"), actor, "battler_animation"), out var battler)) return null;
        if (!_form.Records(LcfSchema.Struct("BattlerAnimation"), battler, "poses").TryGetValue(1, out var idle)) return null;
        var pose = _form.On(LcfSchema.Struct("BattlerAnimationPose"), idle);
        if (pose.Int("animation_type") != 0 || work.Previews.Get(game, "BattleCharSet", pose.Str("battler_name"), keyed: true) is not { } sheet) return null;
        return (sheet, Math.Clamp(pose.Int("battler_index"), 0, 7));
    }

    private void DrawBattleScreen(Game game, Database db, bool manual, float height)
    {
        var def = LcfSchema.Struct("Actor");
        var table = db.Table(DbSections.Actors);
        Vector2 size = new(Inner, height), at = GameArt.Box("##screen", size);
        bool hovered = MouseOver(), pressed = MouseActivated(), held = MouseActive();
        float scale = MathF.Min((size.X - 2f) / BattleScreen.X, (size.Y - 2f) / BattleScreen.Y);
        if (scale >= 1f) scale = MathF.Floor(scale);
        if (scale <= 0f) return;
        Vector2 origin = at + (size - BattleScreen * scale) * 0.5f;
        origin = new Vector2(MathF.Round(origin.X), MathF.Round(origin.Y));
        Vector2 pointer = ImGui.GetIO().MousePos, mouse = (pointer - origin) / scale;

        if (_battleDrag.Actor > 0 && (!manual || !table.ContainsKey(_battleDrag.Actor))) _battleDrag = default;
        if (_battleDrag.Actor > 0 && held)
        {
            Vector2 to = mouse - _battleDrag.Grip;
            _battleDrag.X = Math.Clamp((int)MathF.Round(to.X), 0, (int)BattleScreen.X);
            _battleDrag.Y = Math.Clamp((int)MathF.Round(to.Y), 0, (int)BattleScreen.Y);
        }
        else if (_battleDrag.Actor > 0)
        {
            var moved = table[_battleDrag.Actor];
            bool changed = false;
            foreach (var (key, value) in (ReadOnlySpan<(string, int)>)[("battle_x", _battleDrag.X), ("battle_y", _battleDrag.Y)])
            {
                var field = def.Field(key)!;
                if (LcfValue.Int(moved, field, true) == value) continue;
                LcfValue.SetInt(moved, field, value);
                changed = true;
            }
            if (changed) db.Touch(DbSections.Actors);
            _battleDrag = default;
        }

        var dl = ImGui.GetWindowDrawList();
        DrawBackground(dl, game, db, origin, BattleScreen, scale);
        int under = 0;
        Vector2 pickedMin = default, pickedMax = default, underMin = default, underMax = default;
        if (manual)
            foreach (int id in _battleActors)
            {
                if (!table.TryGetValue(id, out var actor)) continue;
                Vector2 middle = id == _battleDrag.Actor ? new Vector2(_battleDrag.X, _battleDrag.Y)
                    : new Vector2(LcfValue.Int(actor, def.Field("battle_x")!, true), LcfValue.Int(actor, def.Field("battle_y")!, true));
                Vector2 min = origin + (middle - BattlerSize * 0.5f) * scale;
                min = new Vector2(MathF.Round(min.X), MathF.Round(min.Y));
                Vector2 max = min + BattlerSize * scale;
                if (BattleIdle(game, db, actor) is { } idle)
                {
                    Vector2 frame = new(idle.Sheet.Width / 3f, idle.Sheet.Height / 8f), from = new(frame.X, idle.Index * frame.Y);
                    Vector2 all = new(idle.Sheet.Width, idle.Sheet.Height);
                    dl.AddImage(idle.Sheet.Ref, min, max, from / all, (from + frame) / all);
                }
                else dl.AddOutline(min, max, TroopLight);
                if (id == _battleActor) (pickedMin, pickedMax) = (min, max);
                if (hovered && pointer.X >= min.X && pointer.Y >= min.Y && pointer.X < max.X && pointer.Y < max.Y) (under, underMin, underMax) = (id, min, max);
            }
        if (scale >= 1f) Sampling.Smooth(dl);
        if (pressed && under > 0)
        {
            int x = LcfValue.Int(table[under], def.Field("battle_x")!, true), y = LcfValue.Int(table[under], def.Field("battle_y")!, true);
            if (!work.ReadOnly) _battleDrag = (under, mouse - new Vector2(x, y), x, y);
            (_battleActor, pickedMin, pickedMax) = (under, underMin, underMax);
        }
        if (under > 0 && under != _battleActor) dl.AddOutline(underMin, underMax, TroopLight);
        if (manual && table.ContainsKey(_battleActor))
        {
            dl.AddOutline(pickedMin - Vector2.One, pickedMax + Vector2.One, TroopDark);
            dl.AddOutline(pickedMin, pickedMax, ImGui.GetColorU32(Theme.AccentActive));
        }
        dl.PopClipRect();
        if (!work.ReadOnly && (under > 0 || _battleDrag.Actor > 0)) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
    }

    private void DrawActorBattleCommands(Database db)
    {
        if (!db.Table(DbSections.Actors).TryGetValue(_battleActor, out var actor)) return;
        bool was = _form.Touched;
        _form.Touched = false;
        DrawBattleCommands(_form.On(LcfSchema.Struct("Actor"), actor));
        if (_form.Touched) db.Touch(DbSections.Actors);
        _form.Touched = was;
    }

    private void DrawBattleDeath(Bound battle)
    {
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        int handler = battle.Int("death_handler") != 0 ? 1 : 0, to = handler;
        ImGui.BeginDisabled(work.ReadOnly);
        for (int i = 0; i < BattleDeaths.Length; i++)
        {
            if (i > 0) ImGui.SameLine(0, OptionGap);
            if (ImGui.RadioButton(BattleDeaths[i], i == handler)) to = i;
        }
        ImGui.EndDisabled();
        if (to != handler)
        {
            battle.Set("death_handler", to);
            // RPG Maker 2003 writes this together with the other field, even though the game never reads it.
            battle.Set("death_handler_unused", to);
        }
        ImGui.BeginDisabled(to == 0);
        ImGui.SameLine(0, inner);
        battle.Pick("death_event");

        battle.Check("death_teleport", "Transfer player after death");
        int map = battle.Int("death_teleport_id"), x = battle.Int("death_teleport_x"), y = battle.Int("death_teleport_y"), face = battle.Int("death_teleport_face");
        uint field = ImGui.GetID("##death_teleport_place");
        ImGui.BeginDisabled(battle.Int("death_teleport") == 0 || work.ReadOnly);
        ImGui.SameLine(0, inner);
        if (ImGui.Button("Set...##death_teleport_place"))
            _battlePlace.Ask(field, "Transfer player after death", map, x, y, directions: BattleFacings, direction: face);
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        var of = (map, x, y, face, work.GameVersion, work.TranslationVersion);
        if (_battlePlaceLineOf != of)
            (_battlePlaceLineOf, _battlePlaceLine) =
                (of, work.Text!.Place(map, x, y) + (face >= 1 && face < BattleFacings.Length ? ", " + BattleFacings[face] : ""));
        TextFitted(Gray, _battlePlaceLine);
        ImGui.EndDisabled();
        ImGui.EndDisabled();
        if (!_battlePlace.Took(field, out int node, out int toX, out int toY)) return;
        if (node != map) battle.Set("death_teleport_id", node);
        if (toX != x) battle.Set("death_teleport_x", toX);
        if (toY != y) battle.Set("death_teleport_y", toY);
        if (_battlePlace.Direction >= 0 && _battlePlace.Direction != face) battle.Set("death_teleport_face", _battlePlace.Direction);
    }
}
