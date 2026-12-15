using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private static readonly string[] ClassOptions =
        ["two_weapon", "lock_equipment", "auto_battle", "super_guard", "exp_base", "exp_inflation", "exp_correction", "battler_animation"];
    private static readonly string[] ClassLists = ["parameters", "skills", "state_ranks", "attribute_ranks", "battle_commands"];

    private static readonly string[] Worn = ["Weapon", "Shield", "Body", "Head", "Accessory"];

    private readonly ExperienceEditor _experience = new();
    private readonly List<int> _learnedRows = [];
    private string _experienceText = "";
    private (int Start, int Extra, int Correction)? _experienceTextFor;

    private void DrawActor(Game game, Database db, ChunkList record)
    {
        var def = LcfSchema.Struct("Actor");
        var actor = _form.On(def, record);
        var style = ImGui.GetStyle();
        short[] curves = _form.Shorts(def, record, "parameters");
        short[] worn = _form.Shorts(def, record, "initial_equipment");
        int levels = curves.Length / CurveEditor.Names.Length, top = Levels(levels);
        bool later = _form.Is2003;
        BeginPage(later ? 56f : 54f, 354f, 268f, 150f);

        if (later) Panel([117f, 118f, 110f], [0f, 0f, 1f, 1f, 0f, 0f], 10.6f);
        else Panel([137f, 100f, 108f], [0f, 0f, 1.28f, 1f, 0f, 0f], 10.8f);
        Box("Name", 0, 0);
        actor.TextBox("name");
        EndBox();
        Box("Initial level", 1, 0);
        actor.Number("initial_level", 0, top, Fill);
        EndBox();
        Box("Max level", 2, 0);
        actor.Number("final_level", 1, top, Fill);
        EndBox();
        Box("Nickname", 0, 1);
        actor.TextBox("title");
        EndBox();
        Box("Critical rate", 1, 1, 2);
        actor.Check("critical_hit", "One in");
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        ImGui.BeginDisabled(actor.Int("critical_hit") == 0);
        actor.Number("critical_hit_chance", 1, PlayerLimits.MostInt, Fill);
        ImGui.EndDisabled();
        EndBox();
        if (later)
        {
            Box("Graphic", 0, 2, 3);
            if (SystemLine("##graphic", 3))
            {
                ImGui.TableNextColumn();
                SystemName("Face");
                PartField(game, actor, "Face", "face_name", "face_index", GraphicKind.Face, Rest(Em(4f), 1));
                ImGui.TableNextColumn();
                SystemName("Charset");
                PartField(game, actor, "Charset", "character_name", "character_index", GraphicKind.Character, Rest(Em(4f), 2));
                actor.Check("transparent", "Transparent");
                ImGui.TableNextColumn();
                SystemName("Animations");
                DrawBattleset(game, db, actor, "battler_animation", Rest(Em(4f), 1));
                EndSystemLine();
            }
            EndBox();
            Box("Parameter curves", 0, 3, 3);
        }
        else
        {
            Box("Faceset", 0, 2);
            PartField(game, actor, "Faceset", "face_name", "face_index", GraphicKind.Face, Rest(Em(4f), 1));
            EndBox();
            Box("Graphic", 0, 3);
            PartField(game, actor, "Graphic", "character_name", "character_index", GraphicKind.Character, Rest(Em(4f), 2));
            actor.Check("transparent", "Transparent");
            EndBox();
            Box("Parameter curves", 1, 2, 2, 2);
        }
        if (levels == 0)
        {
            ImGui.BeginDisabled(work.ReadOnly);
            if (ImGui.Button("Create curves")) _form.SetShorts(def, record, "parameters", new short[top * CurveEditor.Names.Length]);
            ImGui.EndDisabled();
        }
        else if (_curves.Draw(ImGui.GetID("parameters"), curves, levels, game.Runtime, _form.Is2003, Inner, Rest(Em(later ? 5.5f : 9f)),
                              later ? 3 : 2, work.ReadOnly, StartingStats(game, curves, actor.Int("initial_level"), worn)) is { } drawn)
            _form.SetShorts(def, record, "parameters", drawn);
        EndBox();
        Box("Options", 0, 4, 3);
        DrawActorOptions(actor, later ? "Autobattle" : "Auto battle");
        EndBox();
        Box("Experience curve", 0, 5, 3);
        DrawExperience(actor);
        EndBox();

        int line = 0;
        if (later)
        {
            Panel([1f], [0f, 0f, 0f, 1f, 1f]);
            Box("Class", 0, line++);
            DrawActorClass(db, actor);
            EndBox();
        }
        else Panel([1f], [0f, 0f, 1f, 1f]);
        Box("Starting equipment", 0, line++);
        if (RecordForm.OpenRows("##worn"))
        {
            for (int slot = 0; slot < Worn.Length; slot++)
            {
                bool second = slot == 1 && actor.Int("two_weapon") != 0;
                RecordForm.Row(second ? "Weapon" : Worn[slot]);
                int item = slot < worn.Length ? worn[slot] : 0;
                if (!PickItem(Id("##worn", Worn[slot]), db, ref item, second ? 1 : slot + 1)) continue;
                short[] all = new short[Worn.Length];
                worn.AsSpan(0, Math.Min(worn.Length, all.Length)).CopyTo(all);
                all[slot] = (short)item;
                _form.SetShorts(def, record, "initial_equipment", all);
                worn = all;
            }
            RecordForm.CloseRows();
        }
        EndBox();
        Box("Barehand animation", 0, line++);
        actor.Pick("unarmed_animation", EasyRest);
        DrawEasyButton(actor, EasyActor, EasyActorLists);
        EndBox();
        Box("Skills", 0, line++);
        DrawLearned(actor, Rest(Em(5f), 2), top);
        if (!later || actor.Int("rename_skill") != 0 || actor.Str("skill_name").Length > 0)
        {
            actor.Check("rename_skill", "Command name");
            ImGui.SameLine();
            ImGui.BeginDisabled(actor.Int("rename_skill") == 0);
            actor.TextBox("skill_name");
            ImGui.EndDisabled();
        }
        EndBox();
        UsesBox(game, 0, line);

        line = 0;
        Panel([1f], [193f, 217f]);
        Box("State rate", 0, line++);
        actor.RankList("state_ranks", Rest(Em(3f)));
        EndBox();
        Box(later ? "Element guard" : "Element rate", 0, line);
        actor.RankList("attribute_ranks", Rest(Em(3f)));
        EndBox();
        EndPage();
    }

    private static int[] StartingStats(Game game, short[] curves, int level, short[] worn)
    {
        Span<int> wearing = stackalloc int[ActorStats.Slots];
        for (int slot = 0; slot < Math.Min(worn.Length, wearing.Length); slot++) wearing[slot] = worn[slot] & 0xFFFF;
        return ActorStats.Of(game, curves, level, wearing);
    }

    private int Levels(int curves) => Math.Max(Experience.Levels(_form.Is2003), curves);

    private static void DrawActorOptions(Bound of, string autoBattle)
    {
        if (!ImGui.BeginTable("##options", 2, ImGuiTableFlags.SizingStretchSame)) return;
        ImGui.TableNextColumn();
        of.Check("two_weapon", "Dual wield");
        ImGui.TableNextColumn();
        of.Check("auto_battle", autoBattle);
        ImGui.TableNextColumn();
        of.Check("lock_equipment", "Fixed equipment");
        ImGui.TableNextColumn();
        of.Check("super_guard", "Mighty guard");
        ImGui.EndTable();
    }

    private void DrawExperience(Bound of)
    {
        uint curve = ImGui.GetID("experience");
        var numbers = (Start: of.Int("exp_base"), Extra: of.Int("exp_inflation"), Correction: of.Int("exp_correction"));
        if (ImGui.Button("Set...##experience")) _experience.Ask(curve, numbers.Start, numbers.Extra, numbers.Correction, _form.Is2003);
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        if (_experienceTextFor != numbers)
            (_experienceTextFor, _experienceText) = (numbers, $"Base value {numbers.Start}, extra value {numbers.Extra}, acceleration {numbers.Correction}");
        TextFitted(Gray, _experienceText);
        if (_experience.Draw(curve, work.ReadOnly) is not { } set) return;
        if (set.Start != numbers.Start) of.Set("exp_base", set.Start);
        if (set.Extra != numbers.Extra) of.Set("exp_inflation", set.Extra);
        if (set.Correction != numbers.Correction) of.Set("exp_correction", set.Correction);
    }

    private void DrawActorClass(Database db, Bound actor)
    {
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        actor.Pick("class_id", -(ButtonWidth("Apply") + inner), none: true);
        ImGui.SameLine(0, inner);
        bool has = db.Table(DbSections.Classes).TryGetValue(actor.Int("class_id"), out var record);
        ImGui.BeginDisabled(!has || work.ReadOnly);
        bool apply = ImGui.Button("Apply");
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip("Gives the actor the class's options, experience curve, battleset, parameter curves, skills, rates, and battle commands.");
        ImGui.EndDisabled();
        if (!apply || record == null) return;
        var cls = _form.On(LcfSchema.Struct("Class"), record);
        foreach (string key in ClassOptions)
            if (actor.Int(key) != cls.Int(key)) actor.Set(key, cls.Int(key));
        foreach (string key in ClassLists)
        {
            FieldDef from = cls.Def.Field(key)!, to = actor.Def.Field(key)!;
            foreach (var (source, target) in ((int, int)[])[(from.CountId, to.CountId), (from.Id, to.Id)])
            {
                if (source == 0) continue;
                if (record.Get(source) is { } data) actor.Record.Set(target, data.ToArray());
                else actor.Record.Drop(target);
            }
        }
        _form.Touched = true;
    }

    private static void Labelled(string label)
    {
        ImGui.AlignTextToFramePadding();
        ColoredText(Gray, label);
        ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
    }

    private void DrawLearned(Bound actor, float height, int top)
    {
        var learned = actor.Records("skills");
        var skill = LcfSchema.Struct("Learning");
        bool was = _form.Touched;
        _form.Touched = false;
        int remove = 0;
        float cross = ImGui.GetFrameHeight();
        if (ImGui.BeginTable("##learned", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.ScrollY,
                             new Vector2(0f, height)))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ControlColumn("Level", ShortNumberWidth);
            ControlColumn("Skill", NumberWidth, stretch: true);
            ControlColumn("##remove", cross);
            _learnedRows.Clear();
            _learnedRows.AddRange(learned.Keys);
            HeadersRow("learned_skills", _learnedRows, true, column => column switch
            {
                "Level" => (a, b) => _form.Int(skill, learned[a], "level").CompareTo(_form.Int(skill, learned[b], "level")),
                "Skill" => (a, b) => _form.Int(skill, learned[a], "skill_id").CompareTo(_form.Int(skill, learned[b], "skill_id")),
                _ => null,
            });
            foreach (int number in _learnedRows)
            {
                var entry = learned[number];
                ImGui.PushID(number);
                var line = _form.On(skill, entry);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                line.Number("level", 1, top, Fill);
                bool removeRow = !work.ReadOnly && DeleteOnItem();
                ImGui.TableNextColumn();
                line.Pick("skill_id");
                ImGui.TableNextColumn();
                ImGui.BeginDisabled(work.ReadOnly);
                if (GlyphButton("×##remove", cross) || removeRow) remove = number;
                ImGui.EndDisabled();
                ImGui.PopID();
            }
            EndGrid();
        }
        ImGui.BeginDisabled(work.ReadOnly);
        bool addSkill = ImGui.Button("Add skill");
        ImGui.EndDisabled();
        if (addSkill)
        {
            RecordForm.AddRecord(learned);
            _form.Touched = true;
        }
        if (remove > 0 && RecordForm.RemoveRecord(learned, remove)) _form.Touched = true;
        if (_form.Touched) actor.Store("skills", learned);
        _form.Touched |= was;
    }
}
