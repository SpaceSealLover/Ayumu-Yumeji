using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private static readonly string[] SkillTypes = ["Normal", "Teleport", "Escape", "Switch"];
    private static readonly string[] SkillCosts = ["MP", "%"];
    private string[] _skillTypes = SkillTypes;
    private (Database? Of, int Version) _skillTypesFor;
    private static readonly string[] SkillStateEffects = ["Inflict", "Remove"];
    private static readonly string[] SkillScopes = ["Single enemy", "All enemies", "The user", "One ally", "All allies"];
    private static readonly float[] SkillColumns = [97f, 97f, 97f, 97f, 165f, 165f];
    private static readonly float[] SkillColumns2003 = [90f, 90f, 97f, 111f, 165f, 165f];
    private const string SkillUsageNote = "%S = caster, %O = target (only if single target), %U = skill name";
    private static readonly string[] SkillUsages = ["%S casts %U!", "%S does %U!", "%S uses %U!"];
    private static readonly string[] SkillUsageButtons = ["\"casts *!\"", "\"does *!\"", "\"uses *!\""];

    private static readonly string[] SkillFailureTerms = ["skill_failure_a", "skill_failure_b", "skill_failure_c", "dodge"];
    private static readonly string[] SkillFailureNames =
        ["Special skill A failed", "Special skill B failed", "Special skill C failed", "Physical attack missed"];
    private readonly string[] _skillFailures = new string[SkillFailureTerms.Length];
    private (Database? Of, int Version) _skillFailuresFor;

    private void DrawSkill(Game game, Database db, ChunkList record)
    {
        var def = LcfSchema.Struct("Skill");
        var skill = _form.On(def, record);
        int type = skill.Int("type");
        BeginPage(56f, 753f);

        if (type is 1 or 2) DrawSkillTeleport(game, db, skill);
        else if (type == 3) DrawSkillSwitch(game, db, skill);
        else DrawSkillNormal(game, db, skill);
        EndPage();
    }

    private string[] SkillTypeNames(Database db)
    {
        if (!db.Is2003) return SkillTypes;
        if (_skillTypesFor == (db, ShownVersion(db))) return _skillTypes;
        _skillTypesFor = (db, ShownVersion(db));
        var names = new List<string>(SkillTypes);
        foreach (var command in _form.Records(LcfSchema.Struct("BattleCommands"), db.Single(DbSections.Battle), "commands").Values)
            if (command.Int(2) == 2) names.Add(work.Term(command.Str(1, db.Encoding)).Replace("##", "# #") + "##" + names.Count);
        return _skillTypes = [.. names];
    }

    private void DrawSkillTop(Database db, Bound skill)
    {
        Box("Name", 0, 0, 2);
        bool easy = skill.Int("type") is not (1 or 2 or 3);
        skill.TextBox("name", easy ? EasyRest : Fill);
        if (easy) DrawEasyButton(skill, EasySkill);
        EndBox();
        Box("Skill type", 2, 0);
        skill.Choice("type", SkillTypeNames(db));
        EndBox();
        Box("MP cost", 3, 0);
        DrawSkillCost(skill, "sp_type", "sp_percent", "sp_cost", SkillCosts);
        EndBox();
    }

    private void DrawSkillCost(Bound skill, string type, string percent, string cost, string[] units)
    {
        if (!_form.Is2003)
        {
            skill.Number(cost, 0, PlayerLimits.MostInt, Fill);
            return;
        }
        float inner = ImGui.GetStyle().ItemInnerSpacing.X, unit = Em(3.5f);
        bool share = skill.Int(type) != 0;
        skill.Number(share ? percent : cost, share ? 1 : 0, share ? 100 : PlayerLimits.MostInt, -(unit + inner));
        ImGui.SameLine(0, inner);
        skill.Choice(type, units, unit);
    }

    private void DrawSkillUsage(Bound skill, int line, int columns)
    {
        Box("Usage message", 0, line, columns);
        ImGui.PushTextWrapPos(0f);
        ColoredText(Gray, SkillUsageNote);
        ImGui.PopTextWrapPos();
        skill.TextBox("using_message1");
        skill.TextBox("using_message2");
        float inner = ImGui.GetStyle().ItemInnerSpacing.X, third = MathF.Floor((Inner - inner * 2f) / 3f);
        for (int i = 0; i < SkillUsages.Length; i++)
        {
            if (i > 0) ImGui.SameLine(0, inner);
            ImGui.BeginDisabled(skill.Locked);
            bool used = ImGui.Button(SkillUsageButtons[i], new Vector2(i == SkillUsages.Length - 1 ? Fill : third, 0f));
            ImGui.EndDisabled();
            if (!used) continue;
            if (skill.Str("using_message1") != SkillUsages[i]) skill.Set("using_message1", SkillUsages[i]);
            if (skill.Str("using_message2").Length > 0) skill.Set("using_message2", "");
        }
        EndBox();
    }

    private bool SkillSaysUsage(Bound skill) =>
        !_form.Is2003 || skill.Str("using_message1").Length > 0 || skill.Str("using_message2").Length > 0;

    private void DrawSkillNormal(Game game, Database db, Bound skill)
    {
        bool later = _form.Is2003, usage = SkillSaysUsage(skill), failure = !later || skill.Int("failure_message") != 0;
        int gone = usage ? 0 : 1;
        if (usage) Panel(later ? SkillColumns2003 : SkillColumns, [0f, 0f, 0f, 0f, 0f, 0f, 1f], 9f);
        else Panel(SkillColumns2003, [0f, 0f, 0f, 0f, 0f, 1f], 9f);
        DrawSkillTop(db, skill);
        Box("Description", 0, 1, 4);
        skill.TextBox("description");
        EndBox();
        if (usage) DrawSkillUsage(skill, 2, 4);
        Box("Base value", 0, 3 - gone);
        skill.Number("power", 0, PlayerLimits.MostInt, Fill);
        EndBox();
        Box("Success rate", 1, 3 - gone);
        SkillPercent(skill, "hit");
        EndBox();
        Box("Scope", 2, 3 - gone, 2);
        skill.Choice("scope", SkillScopes);
        EndBox();
        Box("Physical rate", 0, 4 - gone, 2);
        skill.Slider("physical_rate", 0, 10, past: true);
        EndBox();
        Box("Magical rate", 2, 4 - gone, 2);
        skill.Slider("magical_rate", 0, 10, past: true);
        EndBox();
        Box("Variance", 0, 5 - gone, failure ? 2 : 4);
        skill.Slider("variance", 0, 10, past: true);
        EndBox();
        if (failure)
        {
            Box("Skill fail message", 2, 5 - gone, 2);
            skill.Choice("failure_message", SkillFailures(db));
            EndBox();
        }

        Box("Animation", 4, 0, 1, 3);
        AnimationBox(game, db, "##skill_animation", skill.Int("animation_id"), new Vector2(Inner, Rest(Em(4f), later ? 2 : 1)));
        skill.Pick("animation_id");
        if (later) DrawBattlerData(game, db, skill, "battler_animation_data", weapon: false, Fill);
        EndBox();
        Box("Reduce parameter", 5, 0, 1, 3 + gone);
        skill.Check("affect_hp", "HP");
        skill.Check("affect_sp", "MP");
        skill.Check("affect_attack", "Attack");
        skill.Check("affect_defense", "Defense");
        skill.Check("affect_spirit", "Mind");
        skill.Check("affect_agility", "Agility");
        skill.Check("absorb_damage", "Absorb");
        skill.Check("ignore_defense", "Ignore defense");
        EndBox();

        Box("Attack element", 4, 3, 1, 4 - gone);
        skill.Checks("attribute_effects", Rest(Em(3f), 1));
        skill.Check("affect_attr_defence", "Reduce resistance");
        EndBox();
        Box(later ? "States" : "Inflict state", 5, 3 + gone, 1, 4 - gone * 2);
        if (later) skill.Radios("reverse_state_effect", SkillStateEffects, down: true);
        skill.Checks("state_effects", Rest(Em(3f)));
        EndBox();
        UsesBox(game, 0, 6 - gone, 4);
    }

    private void DrawSkillTeleport(Game game, Database db, Bound skill)
    {
        bool usage = SkillSaysUsage(skill);
        Panel(_form.Is2003 ? SkillColumns2003 : SkillColumns, usage ? [0f, 0f, 0f, 1f] : [0f, 0f, 1f], 9f);
        DrawSkillTop(db, skill);
        Box("Sound effect", 4, 0, 2);
        skill.Sound("sound_effect");
        EndBox();
        Box("Description", 0, 1, 6);
        skill.TextBox("description");
        EndBox();
        if (usage) DrawSkillUsage(skill, 2, 6);
        UsesBox(game, 0, usage ? 3 : 2, 6);
    }

    private void DrawSkillSwitch(Game game, Database db, Bound skill)
    {
        bool usage = SkillSaysUsage(skill);
        Panel(_form.Is2003 ? SkillColumns2003 : SkillColumns, usage ? [0f, 0f, 0f, 0f, 1f] : [0f, 0f, 0f, 1f], 9f);
        DrawSkillTop(db, skill);
        Box("Occasion", 4, 0, 2);
        skill.Check("occasion_field", "Field");
        ImGui.SameLine(0, OptionGap);
        skill.Check("occasion_battle", "Battle");
        if (_form.Is2003)
        {
            ImGui.SameLine(0, OptionGap);
            DrawBattlerData(game, db, skill, "battler_animation_data", weapon: false);
        }
        EndBox();
        Box("Description", 0, 1, 4);
        skill.TextBox("description");
        EndBox();
        Box("Sound effect", 4, 1, 2);
        skill.Sound("sound_effect");
        EndBox();
        Box(_form.Is2003 ? "Toggle ON/OFF" : "Switch toggle ON/OFF", 0, 2, 6);
        skill.Pick("switch_id");
        EndBox();
        if (usage) DrawSkillUsage(skill, 3, 6);
        UsesBox(game, 0, usage ? 4 : 3, 6);
    }

    private static void SkillPercent(Bound skill, string key)
    {
        float gap = ImGui.GetStyle().ItemInnerSpacing.X;
        skill.Number(key, 0, 100, -(TextWidth("%") + gap));
        ImGui.SameLine(0, gap);
        ColoredText(Gray, "%");
    }

    private string[] SkillFailures(Database db)
    {
        if (_skillFailuresFor == (db, ShownVersion(db))) return _skillFailures;
        _skillFailuresFor = (db, ShownVersion(db));
        var terms = LcfSchema.Struct("Terms");
        var set = db.Single(DbSections.Terms);
        for (int i = 0; i < _skillFailures.Length; i++)
        {
            string text = work.Term(_form.Str(terms, set, SkillFailureTerms[i])).Trim();
            _skillFailures[i] = (text.Length > 0 ? text.Replace("##", "# #") : SkillFailureNames[i]) + "##" + i;
        }
        return _skillFailures;
    }
}
