using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private static readonly string[] BattlerSpeeds = ["Slow", "Medium", "Fast"];
    private static readonly int[] BattlerSpeedValues = [20, 14, 8];
    private static readonly string[] BattlerPoseTypes = ["Character", "Battle animation"];
    private static readonly string[] BattlerNumbers = [.. Enumerable.Range(0, 100).Select(n => n.ToString("00"))];

    private (long Path, int Number) _battlerPose, _battlerWeapon;
    private readonly Dictionary<string, List<int>> _battlerRows = [];

    private void DrawBattler(Game game, Database db, ChunkList record, long path)
    {
        var def = LcfSchema.Struct("BattlerAnimation");
        var battler = _form.On(def, record);
        BeginPage(54f, 1f);

        Panel([1f, 1f, 1.3f], [0f, 1.25f, 1f], 13f);
        Box("Name", 0, 0);
        battler.TextBox("name");
        EndBox();
        Box("Animation display speed", 1, 0);
        int speed = battler.Int("speed");
        var speeds = new OptionRow();
        ImGui.BeginDisabled(work.ReadOnly);
        for (int i = 0; i < BattlerSpeeds.Length; i++)
            if (speeds.Radio(BattlerSpeeds[i], speed == BattlerSpeedValues[i]) && speed != BattlerSpeedValues[i])
                battler.Set("speed", speed = BattlerSpeedValues[i]);
        ImGui.EndDisabled();
        EndBox();

        var poses = battler.Records("poses");
        var weapons = battler.Records("weapons");
        Box("Poses", 0, 1, 1, 2);
        int pose = DrawBattlerList("poses", poses, Game.BattlerPoses, ref _battlerPose, path);
        EndBox();
        Box("Weapons", 1, 1, 1, 2);
        int weapon = DrawBattlerList("weapons", weapons, Game.BattlerWeapons, ref _battlerWeapon, path);
        EndBox();

        bool was = _form.Touched;
        _form.Touched = false;
        Box("Pose", 2, 0, 1, 2);
        ImGui.PushID(pose);
        var shown = _form.On(LcfSchema.Struct("BattlerAnimationPose"), BattlerEntry(poses, pose, Game.BattlerPoses));
        float names = MathF.Max(TextWidth("Pose label"), TextWidth("Animation type"));
        if (RecordForm.OpenRows("##pose", names))
        {
            RecordForm.Row("Pose label");
            shown.TextBox("name");
            RecordForm.Row("Animation type");
            shown.Radios("animation_type", BattlerPoseTypes);
            RecordForm.CloseRows();
        }
        if (shown.Int("animation_type") == 0)
            DrawBattlerPicture(game, shown, "Pose", "battler_name", "battler_index", "BattleCharSet", Rest(Em(4f), 1), speed);
        else
        {
            AnimationBox(game, db, "##pose_animation", shown.Int("battle_animation_id"), new Vector2(Inner, Rest(Em(4f), 1)));
            shown.Pick("battle_animation_id");
        }
        ImGui.PopID();
        EndBox();
        if (_form.Touched) battler.Store("poses", poses);
        was |= _form.Touched;

        _form.Touched = false;
        Box("Weapon", 2, 2);
        ImGui.PushID(weapon);
        var held = _form.On(LcfSchema.Struct("BattlerAnimationWeapon"), BattlerEntry(weapons, weapon, Game.BattlerWeapons));
        if (RecordForm.OpenRows("##weapon", names))
        {
            RecordForm.Row("Name");
            held.TextBox("name");
            RecordForm.CloseRows();
        }
        DrawBattlerPicture(game, held, "Weapon", "weapon_name", "weapon_index", "BattleWeapon", Rest(Em(4f), 1), speed);
        ImGui.PopID();
        EndBox();
        if (_form.Touched) battler.Store("weapons", weapons);
        _form.Touched |= was;
        EndPage();
    }

    private static ChunkList BattlerEntry(SortedDictionary<int, ChunkList> entries, int number, int count)
    {
        if (!entries.ContainsKey(number))
            for (int id = 1; id <= count; id++) entries.TryAdd(id, []);
        return entries[number];
    }

    private string PoseName(SortedDictionary<int, ChunkList> entries, int entry) =>
        entries.TryGetValue(entry, out var record) ? work.Term(_form.Str(LcfSchema.Struct("BattlerAnimationPose"), record, "name")) : "";

    private int DrawBattlerList(string name, SortedDictionary<int, ChunkList> entries, int count, ref (long Path, int Number) picked, long path)
    {
        int number = picked.Path == path ? Math.Clamp(picked.Number, 1, count) : 1;
        if (ImGui.BeginTable(Id("##", name), 2, Grid | ImGuiTableFlags.ScrollY, new Vector2(0f, Rest(Em(4f)))))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("No.");
            ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch);
            if (!_battlerRows.TryGetValue(name, out var rows)) _battlerRows[name] = rows = [];
            rows.Clear();
            for (int entry = 1; entry <= count; entry++) rows.Add(entry);
            HeadersRow(Id("battler_", name), rows, true, column => column switch
            {
                "No." => (a, b) => a.CompareTo(b),
                "Name" => (a, b) => Natural.Compare(PoseName(entries, a), PoseName(entries, b)),
                _ => null,
            });
            foreach (int entry in rows)
            {
                ImGui.PushID(entry);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                if (RowSelectable(BattlerNumbers[entry], entry == number)) number = entry;
                ImGui.TableNextColumn();
                TextFitted(PoseName(entries, entry));
                ImGui.PopID();
            }
            EndGrid();
        }
        picked = (path, number);
        return number;
    }

    private bool DrawBattlerPicture(Game game, Bound of, string title, string key, string indexKey, string folder, float height, int speed)
    {
        uint field = ImGui.GetID(key);
        string name = of.Str(key);
        int index = of.Int(indexKey);
        Vector2 size = new(ImGui.GetContentRegionAvail().X, height);
        Vector2 at = GameArt.Box(Id("##", key), size);
        bool ask = !work.ReadOnly && ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
        if (work.Previews.Get(game, folder, name) is { } sheet) GameArt.Pose(ImGui.GetWindowDrawList(), sheet, index, at, size, ImGui.GetTime(), speed);
        ImGui.BeginDisabled(work.ReadOnly);
        ask |= ImGui.Button(Id("Set...##", key));
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        TextFitted(Gray, name.Length == 0 ? "(none)" : name);
        if (ask) _graphics.Ask(field, title, folder, name, index, GraphicKind.Pose);
        if (!_graphics.Took(field, out string picked, out int line) || (picked == name && line == index)) return false;
        of.Set(key, picked);
        of.Set(indexKey, line);
        return true;
    }

    private readonly string[] _poseLines = new string[Game.BattlerPoses], _weaponLines = new string[Game.BattlerWeapons];
    private (ChunkList? Battler, int Version, bool Made) _poseLinesFor, _weaponLinesFor;

    private string[] BattlerLines(Database db, int battlerId, bool weapons)
    {
        db.Table(DbSections.BattlerAnimations).TryGetValue(battlerId, out var battler);
        ref var made = ref weapons ? ref _weaponLinesFor : ref _poseLinesFor;
        string[] lines = weapons ? _weaponLines : _poseLines;
        if (made == (battler, ShownVersion(db), true)) return lines;
        made = (battler, ShownVersion(db), true);
        var def = LcfSchema.Struct("BattlerAnimation");
        var entries = battler == null ? null : _form.Records(def, battler, weapons ? "weapons" : "poses");
        for (int i = 0; i < lines.Length; i++)
            lines[i] = $"{i + 1:00}: {(entries != null && entries.TryGetValue(i + 1, out var entry) ? work.Term(entry.Str(1, db.Encoding)) : "")}";
        return lines;
    }

    private int BattlerOf(Database db, int actor) =>
        db.Table(DbSections.Actors).TryGetValue(actor, out var record) ? _form.Int(LcfSchema.Struct("Actor"), record, "battler_animation") : 0;

    private static readonly string[] BattlerUses = ["Weapon", "Battle animation"];
    private static readonly string[] BattlerMoves = ["None", "Step forward", "Jump forward", "Move to target"];
    private static readonly string[] BattlerAfterimages = ["None", "Add"];
    private static readonly string[] BattlerRangedSpeeds = ["Fast", "Medium", "Slow"];
    private static readonly string[] BattlerTrajectories = ["Straight", "Return"];
    private static readonly string[] BattlerTargets = ["Single", "Center", "Simultaneous", "Sequential"];

    private SortedDictionary<int, ChunkList> _battlerData = [];
    private ChunkList _battlerDataNew = [];
    private ChunkList? _battlerDataOf;
    private int _battlerDataActor = 1, _battlerTrajectory, _battlerTarget;

    private void DrawBattlerData(Game game, Database db, Bound of, string key, bool weapon, float width = 0f)
    {
        if (ImGui.Button("Battler animation...", new Vector2(width, 0f)))
        {
            _battlerData = [];
            foreach (var (actor, settings) in of.Records(key)) _battlerData[actor] = Copy(settings);
            (_battlerDataOf, _battlerDataNew) = (of.Record, []);
            if (weapon) (_battlerTrajectory, _battlerTarget) = (of.Int("ranged_trajectory"), of.Int("ranged_target"));
            ImGui.OpenPopup("Battler animation");
        }
        if (!BeginDialog("Battler animation")) return;
        if (!ReferenceEquals(_battlerDataOf, of.Record))
        {
            ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
            return;
        }
        bool was = _form.Touched;
        _form.Touched = false;
        var style = ImGui.GetStyle();
        int actors = db.Count(DbSections.Actors), picked = Math.Clamp(_battlerDataActor, 1, Math.Max(1, actors));
        float tall = Em(8f) + (ImGui.GetFrameHeight() + style.CellPadding.Y * 2f) * (weapon ? 10f : 3f);
        ImGui.BeginChild("##actors", new Vector2(Em(14f), tall), ImGuiChildFlags.Borders | ImGuiChildFlags.NavFlattened);
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(actors, ImGui.GetTextLineHeightWithSpacing());
        while (clipper.Step())
            for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                ImGui.PushID(i);
                if (ImGui.Selectable("##actor", i + 1 == picked)) picked = i + 1;
                ImGui.SameLine(0, 0);
                TextFitted(_form.LineOf("Actor", i + 1));
                ImGui.PopID();
            }
        clipper.End();
        clipper.Destroy();
        ImGui.EndChild();
        if (picked != _battlerDataActor) (_battlerDataActor, _battlerDataNew) = (picked, []);

        ImGui.SameLine();
        ImGui.BeginChild("##settings", new Vector2(Em(24f), tall), ImGuiChildFlags.NavFlattened);
        ImGui.BeginDisabled(work.ReadOnly);
        ImGui.PushID(picked);
        var entry = _battlerData.GetValueOrDefault(picked) ?? _battlerDataNew;
        var data = _form.On(LcfSchema.Struct("BattlerAnimationItemSkill"), entry);
        int battler = BattlerOf(db, picked);
        Vector2 preview = new(Em(24f), Em(8f) - style.ItemSpacing.Y);
        if (weapon) DrawBattlerWeapon(game, db, data, battler, preview);
        else DrawBattlerSkill(game, db, data, battler, preview);
        ImGui.PopID();
        ImGui.EndDisabled();
        ImGui.EndChild();
        if (_form.Touched && !_battlerData.ContainsKey(picked)) (_battlerData[picked], _battlerDataNew) = (entry, []);
        _form.Touched = was;

        ImGui.Spacing();
        ImGui.BeginDisabled(work.ReadOnly);
        bool accepted = Theme.PrimaryButton("OK", DialogButton);
        ImGui.EndDisabled();
        if (accepted || !work.ReadOnly && EnterInBox())
        {
            var held = of.Record.Get(of.Def.Field(key)!.Id);
            if (held is not { } bytes ? _battlerData.Count > 0 : !LcfIO.ArrayBytes(_battlerData).AsSpan().SequenceEqual(bytes.Span)) of.Store(key, _battlerData);
            if (weapon && of.Int("ranged_trajectory") != _battlerTrajectory) of.Set("ranged_trajectory", _battlerTrajectory);
            if (weapon && of.Int("ranged_target") != _battlerTarget) of.Set("ranged_target", _battlerTarget);
            _battlerDataOf = null;
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        if (CancelButton()) _battlerDataOf = null;
        ImGui.EndPopup();
    }

    private static void PickBattlerLine(Bound data, string key, string[] lines)
    {
        int value = data.Int(key);
        ImGui.SetNextItemWidth(Fill);
        int picked = NamePicker.Pick(Id("##", key), value >= 0 && value < lines.Length ? lines[value] : value.ToString(), lines.Length, i => lines[i], value);
        if (picked >= 0 && picked != value) data.Set(key, picked);
    }

    private void BattlerPreview(Game game, Database db, int battlerId, bool weapons, int place, Vector2 size)
    {
        var def = LcfSchema.Struct("BattlerAnimation");
        ChunkList? entry = null;
        if (db.Table(DbSections.BattlerAnimations).TryGetValue(battlerId, out var battler))
            _form.Records(def, battler, weapons ? "weapons" : "poses").TryGetValue(place + 1, out entry);
        string id = weapons ? "##weapon_preview" : "##pose_preview";
        if (entry == null || battler == null)
        {
            GameArt.Box(id, size);
            return;
        }
        var shown = _form.On(LcfSchema.Struct(weapons ? "BattlerAnimationWeapon" : "BattlerAnimationPose"), entry);
        if (!weapons && shown.Int("animation_type") != 0)
        {
            AnimationBox(game, db, id, shown.Int("battle_animation_id"), size);
            return;
        }
        Vector2 at = GameArt.Box(id, size);
        string name = shown.Str(weapons ? "weapon_name" : "battler_name");
        if (work.Previews.Get(game, weapons ? "BattleWeapon" : "BattleCharSet", name) is { } sheet)
            GameArt.Pose(ImGui.GetWindowDrawList(), sheet, shown.Int(weapons ? "weapon_index" : "battler_index"), at, size, ImGui.GetTime(),
                         _form.Int(def, battler, "speed"));
    }

    private void DrawBattlerSkill(Game game, Database db, Bound data, int battler, Vector2 preview)
    {
        BattlerPreview(game, db, battler, weapons: false, data.Int("pose"), preview);
        if (!RecordForm.OpenRows("##skill")) return;
        RecordForm.Row("Pose");
        PickBattlerLine(data, "pose", BattlerLines(db, battler, weapons: false));
        RecordForm.Row("Movement");
        data.Choice("movement", BattlerMoves);
        RecordForm.Row("Afterimage");
        data.Choice("after_image", BattlerAfterimages);
        RecordForm.CloseRows();
    }

    private void DrawBattlerWeapon(Game game, Database db, Bound data, int battler, Vector2 preview)
    {
        bool animated = data.Int("type") != 0, ranged = data.Int("ranged") != 0;
        if (animated) AnimationBox(game, db, "##weapon_animation", data.Int("battle_animation_id"), preview);
        else BattlerPreview(game, db, battler, weapons: true, data.Int("weapon_animation_id"), preview);
        if (!RecordForm.OpenRows("##weapon")) return;
        string[] weapons = BattlerLines(db, battler, weapons: true);
        RecordForm.Row("Animation type");
        data.Radios("type", BattlerUses);
        if (animated)
        {
            RecordForm.Row("Battle animation");
            data.Pick("battle_animation_id");
        }
        else
        {
            RecordForm.Row("Weapon");
            PickBattlerLine(data, "weapon_animation_id", weapons);
        }
        RecordForm.Row("Movement");
        data.Choice("movement", BattlerMoves);
        RecordForm.Row("Afterimage");
        data.Choice("after_image", BattlerAfterimages);
        RecordForm.Row("Attacks");
        int attacks = data.Int("attacks") + 1;
        ImGui.SetNextItemWidth(NumberWidth);
        if (ImGui.InputInt("##attacks", ref attacks, 0, 0)) data.Set("attacks", Math.Clamp(attacks, 1, PlayerLimits.MostInt) - 1);
        RecordForm.Row("Ranged weapon");
        data.Check("ranged", "Use");
        ImGui.BeginDisabled(!ranged);
        RecordForm.Row("Ranged graphic");
        PickBattlerLine(data, "ranged_animation_id", weapons);
        RecordForm.Row("Ranged speed");
        data.Choice("ranged_speed", BattlerRangedSpeeds);
        RecordForm.Row("Trajectory");
        BattlerChoice("##trajectory", ref _battlerTrajectory, BattlerTrajectories);
        RecordForm.Row("Target");
        BattlerChoice("##target", ref _battlerTarget, BattlerTargets);
        ImGui.EndDisabled();
        RecordForm.CloseRows();
    }

    private static void BattlerChoice(string id, ref int value, string[] labels)
    {
        ImGui.SetNextItemWidth(Fill);
        if (!ImGui.BeginCombo(id, value >= 0 && value < labels.Length ? labels[value] : value.ToString())) return;
        for (int i = 0; i < labels.Length; i++)
            if (ImGui.Selectable(labels[i], i == value)) value = i;
        ImGui.EndCombo();
    }
}
