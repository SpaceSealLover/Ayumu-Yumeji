using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private static readonly string[] ItemUsers = ["Actors", "Class"];
    private static readonly string[] ItemTypes =
        ["Normal goods", "Weapon", "Shield", "Body", "Head", "Accessory", "Medicine", "Book", "Seed", "Special", "Switch"];
    private static readonly string[] ItemUses = ["No limit", "1 (default)", .. Enumerable.Range(2, PlayerLimits.MostByte - 1).Select(uses => uses.ToString())];
    private static readonly string[] ItemHands = ["One-handed", "Two-handed"];
    private static readonly string[] ItemScopes = ["One ally", "All allies"];
    private static readonly string[] ItemMessages = ["Default item message", "Activated skill message"];
    private static readonly string[] ItemMessages2003 = ["Same as normal items", "Based on activated skill settings"];
    private static readonly string[] ItemStateEffects = ["Inflict", "Remove"];
    private static readonly string[] ItemModifiers = ["Attack", "Defense", "Mind", "Agility"];
    private static readonly string[] ItemModifierKeys = ["atk_points1", "def_points1", "spi_points1", "agi_points1"];
    private static readonly string[] ItemSeedModifiers = ["Maximum HP", "Maximum MP", "Attack", "Defense", "Mind", "Agility"];
    private static readonly string[] ItemSeedKeys = ["max_hp_points", "max_sp_points", "atk_points2", "def_points2", "spi_points2", "agi_points2"];
    private static readonly float[] ItemColumns = [137f, 107f, 87f, 145f, 145f];

    private void DrawItem(Game game, Database db, ChunkList record)
    {
        var def = LcfSchema.Struct("Item");
        var item = _form.On(def, record);
        int type = item.Int("type");
        BeginPage(58f, 649f);

        switch (type)
        {
            case 1: DrawItemWeapon(game, db, item); break;
            case >= 2 and <= 5: DrawItemArmor(game, db, item); break;
            case 6: DrawItemMedicine(game, db, item); break;
            case 7: DrawItemBook(game, db, item); break;
            case 8: DrawItemSeed(game, db, item); break;
            case 9: DrawItemSpecial(game, db, item); break;
            case 10: DrawItemSwitch(game, item); break;
            default: DrawItemGoods(game, item); break;
        }
        EndPage();
    }

    private void DrawItemTop(Bound item, bool weapon = false, bool uses = false)
    {
        bool whole = !weapon && !uses;
        Box("Name", 0, 0, whole ? 2 : 1);
        item.TextBox("name", EasyRest);
        DrawEasyButton(item, item.Int("type") is 6 or 9 or 10 ? EasyItemUsed : EasyItemCount);
        EndBox();
        Box("Type", whole ? 2 : 1, 0, whole ? 2 : 1);
        item.Choice("type", ItemTypes);
        EndBox();
        Box("Cost", whole ? 4 : 2, 0);
        item.Number("price", 0, PlayerLimits.MostInt, Fill);
        EndBox();
        if (weapon)
        {
            Box("Wield type", 3, 0, 2);
            item.Radios("two_handed", ItemHands);
            EndBox();
        }
        else if (uses)
        {
            Box("Consumption limit", 3, 0, 2);
            item.Choice("uses", ItemUses);
            EndBox();
        }
    }

    private void DrawItemDescription(Bound item, int columns)
    {
        Box("Description", 0, 1, columns);
        item.TextBox("description");
        EndBox();
    }

    private void DrawItemGoods(Game game, Bound item)
    {
        Panel(ItemColumns, [0f, 0f, 1f], 9f);
        DrawItemTop(item);
        DrawItemDescription(item, 5);
        UsesBox(game, 0, 2, 5);
    }

    private void DrawItemWeapon(Game game, Database db, Bound item)
    {
        bool later = _form.Is2003;
        int lists = later ? 5 : 4;
        if (later) Panel(ItemColumns, [0f, 0f, 0f, 0f, 0f, 2f, 1f], 4.6f);
        else Panel(ItemColumns, [0f, 0f, 0f, 0f, 2f, 1f], 8f);
        DrawItemTop(item, weapon: true);
        DrawItemDescription(item, 3);
        Box("Animation", 3, 1, 2, lists - 1);
        AnimationBox(game, db, "##item_animation", item.Int("animation_id"), new Vector2(Inner, Rest(Em(4f), later ? 2 : 1)));
        item.Pick("animation_id");
        if (later) DrawBattlerData(game, db, item, "animation_data", weapon: true, Fill);
        EndBox();
        Box("MP cost", 0, 2);
        item.Number("sp_cost", 0, PlayerLimits.MostInt, Fill);
        EndBox();
        Box("Accuracy", 1, 2);
        ItemPercent(item, "hit");
        EndBox();
        Box("Critical rate", 2, 2);
        ItemPercent(item, "critical_hit");
        EndBox();
        Box("Parameter modifiers", 0, 3);
        DrawItemModifiers(item, ItemModifiers, ItemModifierKeys, 2);
        EndBox();
        Box("Effect(s)", 1, 3, 2);
        item.Check("preemptive", later ? "Pre-emptive advantage during battle" : "Start with initiative");
        item.Check("dual_attack", later ? "Attack twice at the same time" : "Double attack");
        item.Check("attack_all", later ? "Attack all enemies at the same time" : "Attack all enemies");
        item.Check("ignore_evasion", later ? "Ignore enemy dodge rate" : "Ignore evasion");
        if (later) item.Check("cursed", "Player can't unequip");
        EndBox();
        if (later) DrawItemSkill(item, 4, 3);
        DrawItemUsers(db, item, 0, lists);
        DrawItemSets(item, lists);
        UsesBox(game, 0, lists + 1, 5);
    }

    private void DrawItemSkill(Bound item, int line, int columns)
    {
        Box("Skill to activate", 0, line, columns);
        item.Check("use_skill", "Use");
        ImGui.SameLine();
        ImGui.BeginDisabled(item.Int("use_skill") == 0);
        item.Pick("skill_id");
        ImGui.EndDisabled();
        EndBox();
    }

    private void DrawItemArmor(Game game, Database db, Bound item)
    {
        bool later = _form.Is2003;
        int lists = later ? 4 : 3;
        if (later) Panel(ItemColumns, [0f, 0f, 0f, 0f, 2f, 1f], 8f);
        else Panel(ItemColumns, [0f, 0f, 0f, 2f, 1f], 8f);
        DrawItemTop(item);
        DrawItemDescription(item, 5);
        Box("Parameter modifiers", 0, 2, 2);
        DrawItemModifiers(item, ItemModifiers, ItemModifierKeys, 2);
        EndBox();
        Box(later ? "Effect(s)" : "Options", 2, 2, 3);
        item.Check("prevent_critical", "Prevent critical hits");
        item.Check("raise_evasion", later ? "Increase dodge rate for physical attacks" : "Physical evasion up");
        item.Check("half_sp_cost", "Half MP cost");
        item.Check("no_terrain_damage", "Negate terrain damage");
        if (later) item.Check("cursed", "Player can't unequip");
        EndBox();
        if (later) DrawItemSkill(item, 3, 5);
        DrawItemUsers(db, item, 0, lists);
        DrawItemSets(item, lists);
        UsesBox(game, 0, lists + 1, 5);
    }

    private void DrawItemMedicine(Game game, Database db, Bound item)
    {
        Panel(ItemColumns, [0f, 0f, 0f, 0f, 1f], 9f);
        DrawItemTop(item, uses: true);
        DrawItemDescription(item, 3);
        Box("Scope", 3, 1, 2);
        item.Radios("entire_party", ItemScopes);
        EndBox();
        Box("HP recovery", 0, 2, 3);
        DrawItemRecovery(item, "recover_hp_rate", "recover_hp", "% of HP +");
        EndBox();
        Box("MP recovery", 3, 2, 2);
        DrawItemRecovery(item, "recover_sp_rate", "recover_sp", "% of MP +");
        EndBox();
        Box("Options", 0, 3, 5);
        item.Check("occasion_field1", "Only usable in menu");
        ImGui.SameLine(0, OptionGap);
        item.Check("ko_only", "Only effective on dead actors");
        EndBox();
        DrawItemUsers(db, item, 0, 4);
        Box(_form.Is2003 ? "Heal states" : "Remove state", 1, 4, 2);
        item.Checks("state_set", Rest(Em(3f)));
        EndBox();
        UsesBox(game, 3, 4, 2);
    }

    private void DrawItemBook(Game game, Database db, Bound item)
    {
        Panel(ItemColumns, [0f, 0f, 1f], 9f);
        DrawItemTop(item, uses: true);
        DrawItemDescription(item, 3);
        Box("Learned skills", 3, 1, 2);
        item.Pick("skill_id");
        EndBox();
        DrawItemUsers(db, item, 0, 2);
        UsesBox(game, 1, 2, 4);
    }

    private void DrawItemSeed(Game game, Database db, Bound item)
    {
        Panel(ItemColumns, [0f, 0f, 0f, 1f], 9f);
        DrawItemTop(item, uses: true);
        DrawItemDescription(item, 5);
        Box("Parameter modifiers", 0, 2, 5);
        DrawItemModifiers(item, ItemSeedModifiers, ItemSeedKeys, 6);
        EndBox();
        DrawItemUsers(db, item, 0, 3);
        UsesBox(game, 1, 3, 4);
    }

    private void DrawItemSpecial(Game game, Database db, Bound item)
    {
        Panel(ItemColumns, [0f, 0f, 0f, 1f], 9f);
        DrawItemTop(item, uses: true);
        DrawItemDescription(item, 3);
        Box("Skill to activate", 3, 1, 2);
        item.Pick("skill_id");
        EndBox();
        Box(_form.Is2003 ? "Usage message" : "Battlelog message", 0, 2, 5);
        item.Radios("using_message", _form.Is2003 ? ItemMessages2003 : ItemMessages);
        EndBox();
        DrawItemUsers(db, item, 0, 3);
        UsesBox(game, 1, 3, 4);
    }

    private void DrawItemSwitch(Game game, Bound item)
    {
        Panel(ItemColumns, [0f, 0f, 0f, 1f], 9f);
        DrawItemTop(item, uses: true);
        DrawItemDescription(item, 3);
        Box("Occasion", 3, 1, 2);
        item.Check("occasion_field2", "Field");
        ImGui.SameLine(0, OptionGap);
        item.Check("occasion_battle", "Battle");
        EndBox();
        Box("Switch toggle ON/OFF", 0, 2, 5);
        item.Pick("switch_id");
        EndBox();
        UsesBox(game, 0, 3, 5);
    }

    // Actors past the end of the stored list can use the item, so an empty list means everyone can.
    private void DrawItemUsers(Database db, Bound item, int column, int line)
    {
        bool classes = false;
        if (_form.Is2003)
        {
            var system = _form.On(LcfSchema.Struct("System"), db.Single(DbSections.System));
            classes = system.Int("equipment_setting") == 1;
            Box(classes ? "Classes" : "Actors", column, line);
            ImGui.BeginDisabled(work.ReadOnly);
            for (int i = 0; i < ItemUsers.Length; i++)
            {
                if (i > 0) ImGui.SameLine(0, OptionGap);
                if (ImGui.RadioButton(ItemUsers[i], classes == (i == 1)) && classes != (i == 1))
                {
                    bool was = _form.Touched;
                    system.Set("equipment_setting", i);
                    db.Touch(DbSections.System);
                    _form.Touched = was;
                }
                if (HelpHovered()) WrappedTooltip("Whether items are restricted by actor or by class. This one setting applies to every item in the game.");
            }
            ImGui.EndDisabled();
        }
        else Box("Actors", column, line);
        string table = classes ? "Class" : "Actor";
        var field = item.Def.Field(classes ? "class_set" : "actor_set")!;
        var set = item.Record.Get(field.Id) is { } stored ? stored.Span : default;
        int count = _form.Count(table), change = -1;
        ImGui.BeginChild(classes ? "##class_set" : "##actor_set", new Vector2(0f, Rest(Em(3f))), ImGuiChildFlags.Borders);
        ImGui.BeginDisabled(work.ReadOnly);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(ImGui.GetStyle().FramePadding.X, 1f));
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(count, ImGui.GetFrameHeightWithSpacing());
        while (clipper.Step())
            for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                bool on = i >= set.Length || set[i] != 0;
                ImGui.PushID(i);
                if (ImGui.Checkbox(_form.NameOf(table, i + 1), ref on)) change = i;
                ImGui.PopID();
            }
        clipper.End();
        clipper.Destroy();
        ImGui.PopStyleVar();
        ImGui.EndDisabled();
        ImGui.EndChild();
        EndBox();
        if (change < 0) return;
        var all = new byte[Math.Max(count, set.Length)];
        Array.Fill(all, (byte)1);
        set.CopyTo(all);
        all[change] = (byte)(all[change] != 0 ? 0 : 1);
        if (field.CountId > 0) item.Record.SetInt(field.CountId, all.Length);
        item.Record.Set(field.Id, all);
        _form.Touched = true;
    }

    private void DrawItemSets(Bound item, int line)
    {
        Box("Attack element", 1, line, 2);
        item.Checks("attribute_set", Rest(Em(3f)));
        EndBox();
        Box(_form.Is2003 ? "States" : "Inflict state", 3, line, 2);
        if (_form.Is2003) item.Radios("reverse_state_effect", ItemStateEffects);
        item.Checks("state_set", Rest(Em(3f), 1));
        Labelled("State rate");
        ItemPercent(item, "state_chance");
        EndBox();
    }

    private static void DrawItemModifiers(Bound item, string[] names, string[] keys, int toLine)
    {
        float gap = ImGui.GetStyle().ItemSpacing.X, from = ImGui.GetCursorPosX();
        float each = MathF.Floor((Inner - gap * (toLine - 1)) / toLine);
        for (int i = 0; i < keys.Length; i += toLine)
        {
            if (i > 0) ImGui.Spacing();
            for (int k = 0; k < toLine && i + k < keys.Length; k++)
            {
                if (k > 0) ImGui.SameLine(from + (each + gap) * k);
                ColoredText(Gray, names[i + k]);
            }
            for (int k = 0; k < toLine && i + k < keys.Length; k++)
            {
                if (k > 0) ImGui.SameLine(from + (each + gap) * k);
                item.Number(keys[i + k], -PlayerLimits.MostInt, PlayerLimits.MostInt, k == toLine - 1 ? Fill : each);
            }
        }
    }

    private void DrawItemRecovery(Bound item, string rate, string points, string between)
    {
        float gap = ImGui.GetStyle().ItemInnerSpacing.X, text = MathF.Max(TextWidth("% of HP +"), TextWidth("% of MP +"));
        float box = MathF.Max(Em(2.5f), MathF.Floor((Inner - text - gap * 2f) * 0.5f)), from = ImGui.GetCursorPosX();
        item.Number(rate, 0, 100, box);
        ImGui.SameLine(0, gap);
        ColoredText(Gray, between);
        ImGui.SameLine(from + box + gap + text + gap);
        item.Number(points, 0, PlayerLimits.MostInt, Fill);
    }

    private static void ItemPercent(Bound item, string key)
    {
        float gap = ImGui.GetStyle().ItemInnerSpacing.X;
        item.Number(key, 0, 100, -(TextWidth("%") + gap));
        ImGui.SameLine(0, gap);
        ColoredText(Gray, "%");
    }
}
