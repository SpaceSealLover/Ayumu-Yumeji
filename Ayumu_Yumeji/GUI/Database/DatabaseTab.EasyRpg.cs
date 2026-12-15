using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private const string ManiacNote = "Only the Maniac Patch uses this.";
    private const string UsualHint = "Default";
    private const string EasyLabel = "EasyRPG Player...", EasyTitle = "EasyRPG Player";
    private const float EasyWidth = 46f, EasyLeastValue = 7f, EasyGap = 0.5f, EasyList = 5f;

    private enum EasyKind { Check, Number, Percent, Usual, Choice, Text, Pick, Cost }

    private readonly record struct EasyField(string Key, string Label, EasyKind Kind, int Least = 0, int Most = PlayerLimits.MostInt, int Usual = -1,
                                             Measure Measure = Measure.None, int Sign = 1, string[]? Choices = null, int First = 0,
                                             bool Later = false, bool Maniac = false, string[]? Share = null, string? Hint = null);

    private static readonly string[] EasyActorAuto = [UsualHint, "RPG_RT", "RPG_RT+", "Attack"], EasyEnemyBehavior = [UsualHint, "RPG_RT", "RPG_RT+"];
    private static readonly string[] EasyFacings = ["Normal", "Always flipped", "Never flipped"], EasyAtb = ["Active", "Wait"];
    private static readonly string[] EasyExperience = [UsualHint, "RPG Maker 2000", "RPG Maker 2003"], EasyHpCosts = ["HP", "%"];

    private static readonly EasyField[] EasyActor =
    [
        new("easyrpg_actorai", "Auto battle", EasyKind.Choice, Choices: EasyActorAuto, First: -1),
        new("easyrpg_unarmed_hit", "Barehand accuracy", EasyKind.Usual, 0, 100),
        new("easyrpg_unarmed_state_chance", "Barehand state chance", EasyKind.Percent, 0, 100),
        new("easyrpg_prevent_critical", "Prevent critical hits", EasyKind.Check),
        new("easyrpg_raise_evasion", "Physical evasion up", EasyKind.Check),
        new("easyrpg_immune_to_attribute_downshifts", "Immune to element down", EasyKind.Check),
        new("easyrpg_ignore_evasion", "Barehand ignores evasion", EasyKind.Check),
        new("easyrpg_dual_attack", "Barehand double attack", EasyKind.Check),
        new("easyrpg_attack_all", "Barehand hits all enemies", EasyKind.Check),
    ];

    private static readonly EasyField[] EasyEnemy =
    [
        new("easyrpg_enemyai", "Behavior", EasyKind.Choice, Choices: EasyEnemyBehavior, First: -1),
        new("easyrpg_hit", "Attack accuracy", EasyKind.Usual, 0, 100),
        new("easyrpg_state_chance", "Attack state chance", EasyKind.Percent, 0, 100),
        new("maniac_unarmed_animation", "Attack animation", EasyKind.Pick, Maniac: true),
        new("easyrpg_prevent_critical", "Prevent critical hits", EasyKind.Check),
        new("easyrpg_raise_evasion", "Physical evasion up", EasyKind.Check),
        new("easyrpg_immune_to_attribute_downshifts", "Immune to element down", EasyKind.Check),
        new("easyrpg_ignore_evasion", "Attacks ignore evasion", EasyKind.Check),
        new("easyrpg_super_guard", "Mighty guard", EasyKind.Check),
        new("easyrpg_attack_all", "Attacks the whole party", EasyKind.Check),
    ];

    private static readonly EasyField[] EasySkill =
    [
        new("easyrpg_battle2k3_message", "Message in battle", EasyKind.Text, Later: true),
        new("easyrpg_hp_cost", "HP cost", EasyKind.Cost, Choices: EasyHpCosts, Share: ["easyrpg_hp_type", "easyrpg_hp_percent"]),
        new("easyrpg_state_hit", "State accuracy", EasyKind.Usual, 0, 100),
        new("easyrpg_attribute_hit", "Element accuracy", EasyKind.Usual, 0, 100),
        new("easyrpg_critical_hit_chance", "Critical rate", EasyKind.Usual, 0, 100, Hint: "Battler's"),
        new("easyrpg_ignore_restrict_skill", "Ignores the physical restriction", EasyKind.Check),
        new("easyrpg_ignore_restrict_magic", "Ignores the magical restriction", EasyKind.Check),
        new("easyrpg_enable_stat_absorbing", "Absorbs statistics", EasyKind.Check),
        new("easyrpg_ignore_reflect", "Ignores reflect", EasyKind.Check, Later: true),
        new("easyrpg_affected_by_evade_all_physical_attacks", "Affected by evade all attacks", EasyKind.Check, Later: true),
        new("easyrpg_affected_by_row_modifiers", "Affected by row", EasyKind.Check, Later: true),
    ];

    private static readonly EasyField[] EasyItemCount = [new("easyrpg_max_count", "Most carried", EasyKind.Usual, 1, PlayerLimits.MostInt)];

    private static readonly EasyField[] EasyItemUsed =
        [.. EasyItemCount, new("easyrpg_using_message", "Message in battle", EasyKind.Text)];

    private static readonly EasyField[] EasyTerrain =
    [
        new("easyrpg_damage_in_percent", "Damage in percent", EasyKind.Check),
        new("easyrpg_damage_can_kill", "Damage can kill", EasyKind.Check),
    ];

    private static readonly EasyField[] EasyBattle =
    [
        new("easyrpg_default_atb_mode", "ATB mode", EasyKind.Choice, Choices: EasyAtb),
        new("easyrpg_fixed_actor_facing_direction", "Actor facing", EasyKind.Choice, Choices: EasyFacings),
        new("easyrpg_fixed_enemy_facing_direction", "Enemy facing", EasyKind.Choice, Choices: EasyFacings),
        new("easyrpg_enable_battle_row_command", "Row command", EasyKind.Check),
        new("easyrpg_sequential_order", "Take turns in order", EasyKind.Check),
        new("easyrpg_disable_row_feature", "Disable rows", EasyKind.Check),
    ];

    private static readonly EasyField[] EasySystem =
    [
        new("easyrpg_alternative_exp", "EXP formula", EasyKind.Choice, Choices: EasyExperience),
        new("easyrpg_default_actorai", "Actors' auto battle", EasyKind.Choice, Choices: EasyActorAuto, First: -1),
        new("easyrpg_default_enemyai", "Enemies' behavior", EasyKind.Choice, Choices: EasyEnemyBehavior, First: -1),
        new("easyrpg_max_actor_hp", "Actor maximum HP", EasyKind.Usual, 1, Measure: Measure.Hp),
        new("easyrpg_max_enemy_hp", "Enemy maximum HP", EasyKind.Usual, 1, Measure: Measure.Hp),
        new("easyrpg_max_actor_sp", "Actor maximum MP", EasyKind.Usual, 1, Measure: Measure.Mp),
        new("easyrpg_max_enemy_sp", "Enemy maximum MP", EasyKind.Usual, 1, Measure: Measure.Mp),
        new("easyrpg_max_damage", "Maximum damage", EasyKind.Usual, 1),
        new("easyrpg_max_exp", "Maximum EXP", EasyKind.Usual, 1),
        new("easyrpg_max_level", "Maximum level", EasyKind.Usual, 1, Measure: Measure.Level),
        new("easyrpg_max_stat_base_value", "Maximum base statistic", EasyKind.Usual, 1, Measure: Measure.Parameter),
        new("easyrpg_max_stat_battle_value", "Maximum battle statistic", EasyKind.Usual, 1),
        new("easyrpg_max_item_count", "Most items carried", EasyKind.Usual, 1, Measure: Measure.Items),
        new("easyrpg_variable_min_value", "Variable minimum", EasyKind.Usual, -PlayerLimits.MostInt, 0, 0, Measure.Variable, -1),
        new("easyrpg_variable_max_value", "Variable maximum", EasyKind.Usual, 1, PlayerLimits.MostInt, 0, Measure.Variable),
        new("easyrpg_max_savefiles", "Save slots", EasyKind.Number, 1, 99),
        new("easyrpg_use_rpg2k_battle_system", "RPG Maker 2000 battle system", EasyKind.Check, Later: true),
        new("easyrpg_battle_use_rpg2ke_strings", "RPG Maker 2000 battle messages", EasyKind.Check, Later: true),
        new("easyrpg_use_rpg2k_battle_commands", "RPG Maker 2000 battle commands", EasyKind.Check, Later: true),
    ];

    private static readonly (string Key, string Title)[] EasyActorLists =
        [("easyrpg_unarmed_state_set", "Barehand states"), ("easyrpg_unarmed_attribute_set", "Barehand elements")];

    private static readonly (string Key, string Title)[] EasyEnemyLists =
        [("easyrpg_state_set", "Attack states"), ("easyrpg_attribute_set", "Attack elements")];

    private float EasyRest => -(ButtonWidth(EasyLabel) + ImGui.GetStyle().ItemInnerSpacing.X);

    private ChunkList? _easyDraft;

    private static bool EasyOwn(FieldDef field) => field.Key.StartsWith("easyrpg_", StringComparison.Ordinal) || field.Key.StartsWith("maniac_", StringComparison.Ordinal);

    private bool EasyChanged(Bound of)
    {
        foreach (var field in of.Def.Fields)
        {
            if (!EasyOwn(field) || !of.Record.Has(field.Id)) continue;
            bool changed = field.Kind switch
            {
                FieldKind.Text => of.Str(field.Key).Length > 0,
                FieldKind.Bits => of.Record.Get(field.Id)!.Value.Span.IndexOfAnyExcept((byte)0) >= 0,
                FieldKind.Numbers => true,
                _ => of.Int(field.Key) != field.DefaultFor(_form.Is2003),
            };
            if (changed) return true;
        }
        return false;
    }

    private void EasyApply(Bound of)
    {
        foreach (var field in of.Def.Fields)
        {
            if (!EasyOwn(field)) continue;
            foreach (int id in (ReadOnlySpan<int>)[field.Id, field.CountId])
            {
                if (id == 0) continue;
                if (_easyDraft!.Get(id) is { } data) of.Record.Set(id, data.ToArray());
                else of.Record.Drop(id);
            }
        }
        _form.Touched = true;
    }

    private void DrawEasyButton(Bound of, EasyField[] fields, params (string Key, string Title)[] lists)
    {
        ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
        bool changed = EasyChanged(of);
        if (changed) ImGui.PushStyleColor(ImGuiCol.Text, Theme.Beyond);
        bool open = ImGui.Button(EasyLabel);
        if (changed) ImGui.PopStyleColor();
        if (open)
        {
            _easyDraft = new ChunkList(of.Record);
            _systemOptions = null;
            ImGui.OpenPopup(EasyTitle);
        }
        if (!BeginDialog(EasyTitle)) return;
        bool was = _form.Touched;
        _form.Touched = false;
        var draft = _form.On(of.Def, _easyDraft!);
        ImGui.Dummy(new Vector2(Em(EasyWidth), 0f));
        DrawEasyFields(draft, fields);
        DrawEasyLists(draft, lists);
        if (of.Def.Name == "System")
        {
            ImGui.AlignTextToFramePadding();
            ColoredText(Gray, "Battle options");
            DrawOrdered("##options", _easyDraft!, of.Def.Field("easyrpg_battle_options")!, SystemOptions, SystemOptionIds, 1,
                        ref _systemOptionsFrom, ref _systemOptions);
        }
        _form.Touched = was;
        ImGui.Spacing();
        ImGui.BeginDisabled(work.ReadOnly);
        bool apply = Theme.PrimaryButton("OK", DialogButton);
        ImGui.EndDisabled();
        ImGui.SameLine();
        if (apply) EasyApply(of);
        if (apply | CancelButton()) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    private void DrawEasyFields(Bound of, EasyField[] fields)
    {
        var runtime = work.Game!.Runtime;
        var style = ImGui.GetStyle();
        for (int pass = 0; pass < 2; pass++)
        {
            bool checks = pass == 1;
            float widest = 0f;
            int count = 0;
            foreach (var field in fields)
            {
                if (!EasyShown(field) || (field.Kind == EasyKind.Check) != checks) continue;
                widest = MathF.Max(widest, TextWidth(field.Label));
                count++;
            }
            if (count == 0) continue;
            float cell = (checks ? ImGui.GetFrameHeight() + style.ItemInnerSpacing.X + widest : MathF.Max(widest, Em(EasyLeastValue))) + Em(EasyGap);
            int across = Math.Clamp((int)(Em(EasyWidth) / cell), 1, count);
            if (!checks) ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(style.CellPadding.X, 0f));
            if (ImGui.BeginTable(checks ? "##easy_checks" : "##easy_values", across, ImGuiTableFlags.SizingFixedFit))
            {
                for (int column = 0; column < across; column++)
                    ImGui.TableSetupColumn("##easy_" + column, ImGuiTableColumnFlags.WidthFixed, Em(EasyWidth) / across - style.CellPadding.X * 2f);
                foreach (var field in fields)
                {
                    if (!EasyShown(field) || (field.Kind == EasyKind.Check) != checks) continue;
                    ImGui.TableNextColumn();
                    DrawEasyField(of, field, runtime);
                }
                ImGui.EndTable();
            }
            if (!checks) ImGui.PopStyleVar();
        }
    }

    private bool EasyShown(EasyField field) => _form.Is2003 || !field.Later;

    private void DrawEasyField(Bound of, EasyField field, RuntimeLimits runtime)
    {
        string? note = field.Maniac && !runtime.Maniac ? ManiacNote : null;
        if (field.Kind == EasyKind.Check)
        {
            BeginNote(note);
            of.Check(field.Key, field.Label);
            EndNote(note);
            return;
        }
        ColoredText(note == null ? Gray : Theme.Beyond, field.Label);
        if (note != null && HelpHovered()) WrappedTooltip(note);
        switch (field.Kind)
        {
            case EasyKind.Number: of.Number(field.Key, field.Least, field.Most, Fill); break;
            case EasyKind.Percent: ElementNumber(of, field.Key, field.Least, field.Most, "%"); break;
            case EasyKind.Usual: of.Optional(field.Key, field.Least, field.Most, field.Usual, EasyHint(field), Fill); break;
            case EasyKind.Choice: of.Choice(field.Key, field.Choices!, Fill, field.First); break;
            case EasyKind.Text: of.TextBox(field.Key, Fill, UsualHint); break;
            case EasyKind.Pick: of.Pick(field.Key); break;
            case EasyKind.Cost: DrawSkillCost(of, field.Share![0], field.Share[1], field.Key, field.Choices!); break;
        }
        ImGui.Spacing();
    }

    private string EasyHint(EasyField field) =>
        field.Hint ?? (field.Measure == Measure.None ? UsualHint : (field.Sign * RuntimeLimits.Official(field.Measure, _form.Is2003)).ToString());

    private static void DrawEasyLists(Bound of, (string Key, string Title)[] lists)
    {
        if (lists.Length == 0) return;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(ImGui.GetStyle().CellPadding.X, 0f));
        if (ImGui.BeginTable("##easy_lists", lists.Length, ImGuiTableFlags.SizingStretchSame))
        {
            foreach (var (key, title) in lists)
            {
                ImGui.TableNextColumn();
                ColoredText(Gray, title);
                of.Checks(key, Em(EasyList));
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
    }
}
