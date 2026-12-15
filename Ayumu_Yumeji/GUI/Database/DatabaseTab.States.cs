using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private static readonly string[] StateAlterations = ["Halved", "Double", "No change"];
    private static readonly (string Key, string Name)[] StateStats =
        [("affect_attack", "Attack"), ("affect_defense", "Defense"), ("affect_spirit", "Mind"), ("affect_agility", "Agility")];
    private static readonly (string Key, string Name)[] StateEffects =
        [("avoid_attacks", "100% dodge"), ("reflect_magic", "Reflect magic"), ("cursed", "Fixed equipment")];
    private static readonly (string, string) StateImmune = ("easyrpg_immune_states", "Removes states");
    private Func<int, string>? _statePose;
    private static readonly string[] StateRemovals = ["Ends after battle", "Persists after battle"];
    private static readonly string[] StateRestrictions = ["None", "Cannot move", "Attack an enemy", "Attack an ally"];
    private static readonly string[] StateChanges = ["Decrease", "Increase", "No change"];
    private static readonly (string Key, string Title)[] StateMessages =
    [
        ("message_actor", "Msg.: State afflicted on actor [%S = Actor name]"),
        ("message_enemy", "Msg.: State afflicted on enemy [%S = Enemy name]"),
        ("message_already", "Msg.: Already inflicted [%S = Actor/enemy name]"),
        ("message_affected", "Msg.: State still active [%S = Actor/enemy name]"),
        ("message_recovery", "Msg.: State removed [%S = Actor/enemy name]"),
    ];

    private const int StateColors = 20;
    private const uint StateDark = 0xC8000000, StateLight = 0xC8FFFFFF;

    private void DrawState(Game game, Database db, ChunkList record)
    {
        var def = LcfSchema.Struct("State");
        var state = _form.On(def, record);
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X, gap = style.CellPadding.X * 2f;
        bool later = _form.Is2003, says = !later || StateSaysMessages(state);
        BeginPage(58f, 761f);

        Panel([113f, 169f, 81f, 89f, 153f, 121f], says ? [0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 1f] : [0f, 0f, 0f, 0f, 0f, 0f, 1f], 0f);
        Box("Name", 0, 0);
        state.TextBox("name");
        EndBox();
        Box("Removal conditions", 1, 0);
        state.Choice("type", StateRemovals);
        EndBox();
        Box("Color", 2, 0);
        DrawStateColor(game, db, state);
        EndBox();
        Box("Rating", 3, 0);
        state.Number("priority", 0, PlayerLimits.MostInt, Fill);
        EndBox();
        Box("Restrictions", 4, 0);
        state.Choice("restriction", StateRestrictions);
        EndBox();
        Box("Accuracy modifier", 5, 0);
        ElementNumber(state, "reduce_hit_ratio", 0, PlayerLimits.MostInt, "%");
        EndBox();

        Box("State rate", 0, 1, 1, 2);
        if (RecordForm.OpenRows("##rates"))
        {
            for (int rank = 0; rank < ElementRanks.Length; rank++)
            {
                RecordForm.Row(ElementRanks[rank]);
                ElementNumber(state, ElementRates[rank], 0, 100, "%");
            }
            RecordForm.CloseRows();
        }
        EndBox();
        Box("Healing method", 1, 1, 3, 2);
        if (RecordForm.OpenRows("##healing"))
        {
            const string chance = "% chance of recovery";
            RecordForm.Row("Recover naturally");
            float lead = TextWidth("Remove from") + inner;
            float number = MathF.Max(Em(3f), ImGui.GetContentRegionAvail().X - lead - inner - TextWidth(chance));
            ImGui.AlignTextToFramePadding();
            ColoredText(Gray, "Remove from");
            ImGui.SameLine(0, inner);
            state.Number("hold_turn", 0, PlayerLimits.MostShort, number);
            ImGui.SameLine(0, inner);
            ColoredText(Gray, "turn(s) onwards");
            RecordForm.Row("");
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + lead);
            state.Number("auto_release_prob", 0, 100, number);
            ImGui.SameLine(0, inner);
            ColoredText(Gray, chance);
            RecordForm.Row("Recover when hit");
            ImGui.AlignTextToFramePadding();
            ColoredText(Gray, "If hit by a physical attack");
            RecordForm.Row("");
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + lead);
            state.Number("release_by_damage", 0, 100, number);
            ImGui.SameLine(0, inner);
            ColoredText(Gray, chance);
            RecordForm.CloseRows();
        }
        EndBox();
        float left, second;
        if (later)
        {
            Box("Actor status", 4, 1, 2);
            left = ImGui.GetCursorPosX();
            state.Radios("affect_type", StateAlterations);
            var stats = new OptionRow(Em(0.7f));
            foreach (var (key, name) in StateStats)
            {
                stats.Place(OptionRow.ControlWidth(name, null));
                state.Check(key, name);
            }
        }
        else
        {
            Box("Reduce stats by half", 4, 1, 2);
            (left, second) = (ImGui.GetCursorPosX(), ImGui.GetCursorPosX() + MathF.Floor((Inner - gap) / 2f) + gap);
            state.Check("affect_attack", "Attack");
            ElementSkipTo(second);
            state.Check("affect_spirit", "Mind");
            state.Check("affect_defense", "Defense");
            ElementSkipTo(second);
            state.Check("affect_agility", "Agility");
        }
        EndBox();
        Box("Unable to use skill", 4, 2, 2);
        string skillRate = later ? "Skills with ATK rate of" : "Physical rate", magicRate = later ? "Skills with MND rate of" : "Magical rate";
        float level = left + ImGui.GetFrameHeight() + inner + MathF.Max(TextWidth(skillRate), TextWidth(magicRate)) + gap;
        DrawStateLimit(state, "restrict_skill", skillRate, "restrict_skill_level", level);
        DrawStateLimit(state, "restrict_magic", magicRate, "restrict_magic_level", level);
        EndBox();

        if (says)
            for (int i = 0; i < StateMessages.Length; i++)
            {
                Box(StateMessages[i].Title, 0, 3 + i, i < 4 || later ? 3 : 6);
                state.TextBox(StateMessages[i].Key, i == 0 ? EasyRest : Fill);
                if (i == 0) DrawEasyButton(state, [], StateImmune);
                EndBox();
            }
        if (later)
        {
            int row = says ? 7 : 5;
            Box("Special", says ? 3 : 0, row, says ? 2 : 3);
            var effects = new OptionRow();
            foreach (var (key, name) in StateEffects)
            {
                effects.Place(OptionRow.ControlWidth(name, null));
                state.Check(key, name);
            }
            EndBox();
            Box("Animation", says ? 5 : 3, row, says ? 1 : 3);
            DrawStatePose(db, state, says ? Fill : EasyRest);
            if (!says) DrawEasyButton(state, [], StateImmune);
            EndBox();
        }
        Box("HP", says ? 3 : 0, 3, 3, 2);
        DrawStateChange(state, "HP", "hp_change_type", "hp_change_max", "hp_change_val", "hp_change_map_val", "hp_change_map_steps");
        EndBox();
        Box("MP", 3, says ? 5 : 3, 3, 2);
        DrawStateChange(state, "MP", "sp_change_type", "sp_change_max", "sp_change_val", "sp_change_map_val", "sp_change_map_steps");
        EndBox();
        UsesBox(game, 0, says ? 8 : 6, 6);
        EndPage();
    }

    private bool StateSaysMessages(Bound state) => StateMessages.Any(message => state.Str(message.Key).Length > 0);

    private void DrawStatePose(Database db, Bound state, float width)
    {
        const int own = 100;
        string[] poses = BattlerLines(db, 1, weapons: false);
        _statePose ??= i => i == 0 ? "(default)" : _poseLines[i - 1];
        int value = state.Int("battler_animation_id"), current = value == own ? 0 : value >= 0 && value < poses.Length ? value + 1 : -1;
        ImGui.SetNextItemWidth(width);
        ImGui.BeginDisabled(work.ReadOnly);
        int picked = NamePicker.Pick("##battler_animation_id", current < 0 ? value.ToString() : _statePose(current), poses.Length + 1, _statePose, current);
        ImGui.EndDisabled();
        if (picked >= 0 && picked != current) state.Set("battler_animation_id", picked == 0 ? own : picked - 1);
    }

    private void DrawStateColor(Game game, Database db, Bound state)
    {
        int color = Math.Clamp(state.Int("color"), 0, StateColors - 1);
        string system = _form.Str(LcfSchema.Struct("System"), db.Single(DbSections.System), "system_name");
        if (work.Previews.Get(game, "System", system) is not { Width: >= 160, Height: >= 80 } sheet)
        {
            state.Number("color", 0, StateColors - 1, Fill);
            return;
        }
        Vector2 size = new(Inner, ImGui.GetFrameHeight()), at = ImGui.GetCursorScreenPos();
        ImGui.BeginDisabled(work.ReadOnly);
        bool pickColor = ImGui.InvisibleButton("##color", size);
        ImGui.EndDisabled();
        if (pickColor) ImGui.OpenPopup("##colors");
        var dl = ImGui.GetWindowDrawList();
        StateSwatch(dl, sheet, color, at, at + size);
        dl.AddOutline(at, at + size, ImGui.IsItemHovered() ? StateLight : GameArt.Edge);
        if (!ImGui.BeginPopup("##colors")) return;
        dl = ImGui.GetWindowDrawList();
        uint accent = ImGui.GetColorU32(Theme.AccentActive);
        Vector2 square = new(MathF.Round(Em(2f)));
        for (int i = 0; i < StateColors; i++)
        {
            if (i % 10 != 0) ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
            Vector2 min = ImGui.GetCursorScreenPos(), max = min + square;
            ImGui.PushID(i);
            if (ImGui.InvisibleButton("##pick", square))
            {
                state.Set("color", i);
                ImGui.CloseCurrentPopup();
            }
            ImGui.PopID();
            StateSwatch(dl, sheet, i, min, max);
            if (i == color)
            {
                dl.AddOutline(min - Vector2.One, max + Vector2.One, StateDark);
                dl.AddOutline(min, max, accent);
                dl.AddOutline(min + Vector2.One, max - Vector2.One, accent);
            }
            else if (ImGui.IsItemHovered()) dl.AddOutline(min, max, StateLight);
        }
        ImGui.EndPopup();
    }

    private static void StateSwatch(ImDrawListPtr dl, Texture sheet, int color, Vector2 min, Vector2 max)
    {
        Vector2 from = new(color % 10 * 16f, 48f + color / 10 * 16f), whole = new(sheet.Width, sheet.Height);
        Sampling.Pixel(dl);
        dl.AddImage(sheet.Ref, min, max, from / whole, (from + new Vector2(16f)) / whole);
        Sampling.Smooth(dl);
    }

    private static void DrawStateLimit(Bound state, string use, string label, string level, float at)
    {
        state.Check(use, label);
        ElementSkipTo(at);
        ImGui.BeginDisabled(state.Int(use) == 0);
        ElementNumber(state, level, 0, PlayerLimits.MostInt, "or more");
        ImGui.EndDisabled();
    }

    private static void DrawStateChange(Bound state, string unit, string type, string percent, string points, string mapPoints, string mapSteps)
    {
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        state.Radios(type, StateChanges);
        ImGui.BeginDisabled(state.Int(type) == 2);
        if (RecordForm.OpenRows("##change"))
        {
            string share = Id("% of max ", unit, " +"), every = Id(unit, " every");
            RecordForm.Row("Every turn in battle");
            float from = ImGui.GetCursorPosX(), sign = MathF.Max(TextWidth(share), TextWidth(every));
            float number = MathF.Max(Em(3f), MathF.Floor((ImGui.GetContentRegionAvail().X - sign - TextWidth("step(s)") - inner * 3f) / 2f));
            float second = from + number + inner + sign + inner;
            state.Number(percent, 0, 100, number);
            ImGui.SameLine(0, inner);
            ColoredText(Gray, share);
            ElementSkipTo(second);
            state.Number(points, 0, PlayerLimits.MostInt, number);
            RecordForm.Row("On field map");
            state.Number(mapPoints, 0, PlayerLimits.MostInt, number);
            ImGui.SameLine(0, inner);
            ColoredText(Gray, every);
            ElementSkipTo(second);
            state.Number(mapSteps, 0, PlayerLimits.MostInt, number);
            ImGui.SameLine(0, inner);
            ColoredText(Gray, "step(s)");
            RecordForm.CloseRows();
        }
        ImGui.EndDisabled();
    }
}
