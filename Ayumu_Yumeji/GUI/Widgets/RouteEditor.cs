using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed record RouteSources(Func<int> SwitchCount, Func<int, string> SwitchName, IReadOnlyList<string> CharSets,
                                    Func<string, Texture?>? CharSetPicture, IReadOnlyList<string> Sounds, Workspace Work);

internal sealed class RouteEditor
{
    private int _picked = -1;
    private int _cursor = -1;
    private bool _reveal;
    private readonly GraphicPicker _graphics = new();

    private static readonly int[][] Columns =
    [
        [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 28, 29],
        [12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 30, 31],
        [24, 25, 26, 27, 36, 37, 38, 39, 40, 41, 32, 33, 34, 35],
    ];

    public void Reset() => (_picked, _cursor) = (-1, -1);

    private static string StepText(MoveStep step, RouteSources sources) => step.Code switch
    {
        MoveStep.SwitchOn or MoveStep.SwitchOff => $"{MoveRoute.StepName(step.Code)}: [{step.A:0000}:{sources.SwitchName(step.A)}]",
        MoveStep.ChangeGraphic => $"{MoveRoute.StepName(step.Code)}: {(step.Text.Length == 0 ? "(none)" : step.Text)}",
        MoveStep.PlaySound => $"{MoveRoute.StepName(step.Code)}: {step.Text}",
        _ => MoveRoute.StepName(step.Code),
    };

    private static float ListWidth => Em(19f);

    public static float Width =>
        ListWidth + ImGui.GetStyle().ItemSpacing.X + (ButtonColumn() + ImGui.GetStyle().ItemInnerSpacing.X) * Columns.Length - ImGui.GetStyle().ItemInnerSpacing.X;

    private static float ButtonColumn()
    {
        float width = 0f;
        foreach (int[] column in Columns)
            foreach (int code in column) width = MathF.Max(width, ButtonWidth(MoveRoute.StepName(code)));
        return MathF.Ceiling(width + Em(0.6f));
    }

    public bool Draw(string id, List<MoveStep> steps, RouteSources sources, ref bool repeats, ref bool skips, Vector2 grown = default)
    {
        bool changed = false, locked = sources.Work.ReadOnly;
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X, listWidth = ListWidth + grown.X;
        float row = ImGui.GetFrameHeight() + style.ItemSpacing.Y;
        ImGui.PushID(id);
        if (_picked >= steps.Count) _picked = steps.Count - 1;

        ImGui.BeginGroup();
        float lineHeight = ImGui.GetTextLineHeightWithSpacing();
        ImGui.BeginChild("##steps", new Vector2(listWidth, row * 11f - style.ItemSpacing.Y + grown.Y), ImGuiChildFlags.Borders | ImGuiChildFlags.NavFlattened);
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(steps.Count, lineHeight);
        if (_reveal && _picked >= 0) clipper.IncludeItemByIndex(_picked);
        while (clipper.Step())
            for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                ImGui.PushID(i);
                if (ImGui.Selectable("##step", i == _picked, ImGuiSelectableFlags.AllowOverlap) || (ImGui.IsItemFocused() && _cursor != i))
                    (_picked, _cursor) = (i, i);
                if (_reveal && i == _picked) ImGui.SetScrollHereY(1f);
                ImGui.SameLine(0, 0);
                TextFitted(StepText(steps[i], sources));
                ImGui.PopID();
            }
        clipper.End();
        clipper.Destroy();
        _reveal = false;
        bool delete = !locked && ImGui.IsWindowFocused() && !ImGui.GetIO().WantTextInput && ImGui.IsKeyPressed(ImGuiKey.Delete, false);
        ImGui.EndChild();

        bool any = _picked >= 0 && _picked < steps.Count;
        ImGui.BeginDisabled(!any || locked);
        delete |= ImGui.Button("Delete");
        ImGui.EndDisabled();
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(steps.Count == 0 || locked);
        if (ImGui.Button("Delete all"))
        {
            steps.Clear();
            (_picked, changed) = (-1, true);
        }
        ImGui.EndDisabled();
        ImGui.SameLine(0, 0);
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(inner, listWidth - ButtonWidth("Delete") - ButtonWidth("Delete all") - ButtonWidth("Up") - ButtonWidth("Down") - inner * 2f));
        ImGui.BeginDisabled(!any || _picked <= 0 || locked);
        bool up = ImGui.Button("Up");
        ImGui.EndDisabled();
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(!any || _picked >= steps.Count - 1 || locked);
        bool down = ImGui.Button("Down");
        ImGui.EndDisabled();

        any = _picked >= 0 && _picked < steps.Count;
        if (any && delete)
        {
            steps.RemoveAt(_picked);
            if (_picked >= steps.Count) _picked = steps.Count - 1;
            changed = true;
        }
        else if (any && (up || down))
        {
            int to = _picked + (up ? -1 : 1);
            if (to >= 0 && to < steps.Count)
            {
                (steps[_picked], steps[to]) = (steps[to], steps[_picked]);
                (_picked, _reveal, changed) = (to, true, true);
            }
        }
        Vector2 carried = ImGui.GetCursorPos();
        if (_picked >= 0 && _picked < steps.Count) changed |= DrawCarried(steps, sources, listWidth, row, locked);
        ImGui.SetCursorPos(carried);
        ImGui.Dummy(new Vector2(listWidth, row * 4f - style.ItemSpacing.Y));
        ImGui.EndGroup();

        ImGui.SameLine();
        ImGui.BeginGroup();
        float button = ButtonColumn();
        ImGui.BeginDisabled(locked);
        for (int line = 0; line < Columns[0].Length; line++)
            for (int column = 0; column < Columns.Length; column++)
            {
                if (column > 0) ImGui.SameLine(0, inner);
                int code = Columns[column][line];
                if (!ImGui.Button(MoveRoute.StepName(code), new Vector2(button, 0f))) continue;
                int at = _picked >= 0 && _picked < steps.Count ? _picked + 1 : steps.Count;
                steps.Insert(at, MoveStep.New(code));
                (_picked, _reveal, changed) = (at, true, true);
            }
        changed |= ImGui.Checkbox("Repeat action", ref repeats);
        changed |= ImGui.Checkbox("Skip if cannot move", ref skips);
        ImGui.EndDisabled();
        ImGui.EndGroup();

        if (sources.Work.Game is { } game) _graphics.Draw(game, sources.Work);
        ImGui.PopID();
        return changed;
    }

    private bool DrawCarried(List<MoveStep> steps, RouteSources sources, float width, float row, bool locked)
    {
        var step = steps[_picked];
        var to = step;
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X;

        if (step.HasSwitch)
        {
            int number = step.A;
            ImGui.BeginDisabled(locked);
            if (NamePicker.Number("##switch", ref number, sources.SwitchCount(), sources.SwitchName, width - NumberWidth - inner, grows: true)) to = to with { A = number };
            ImGui.EndDisabled();
        }
        else if (step.Code == MoveStep.ChangeGraphic)
        {
            uint field = ImGui.GetID("##graphic");
            Vector2 size = new(row * 4f - style.ItemSpacing.Y);
            Vector2 at = GameArt.Box("##graphic", size);
            bool ask = !locked && ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
            if (step.Text.Length > 0 && sources.CharSetPicture?.Invoke(step.Text) is { } sheet)
                GameArt.Walking(ImGui.GetWindowDrawList(), sheet, step.A, at + Vector2.One, size - new Vector2(2f), ImGui.GetTime());
            ImGui.SameLine(0, inner);
            ImGui.BeginGroup();
            ImGui.AlignTextToFramePadding();
            TextFitted(step.Text.Length == 0 ? "(none)" : step.Text);
            ImGui.BeginDisabled(locked);
            ask |= ImGui.Button("Set...");
            ImGui.EndDisabled();
            ImGui.EndGroup();
            if (ask) _graphics.Ask(field, "Change graphic", "CharSet", step.Text, step.A, GraphicKind.Character);
            if (_graphics.Took(field, out string name, out int index)) to = to with { Text = name, A = index };
        }
        else if (step.Code == MoveStep.PlaySound)
        {
            string name = step.Text == "(OFF)" ? "" : step.Text;
            ImGui.SetNextItemWidth(width - ImGui.GetFrameHeight() - inner);
            ImGui.BeginDisabled(locked);
            if (NamePicker.Name("##sound", ref name, sources.Sounds, "(OFF)")) to = to with { Text = name.Length == 0 ? "(OFF)" : name };
            ImGui.EndDisabled();
            ImGui.SameLine(0, inner);
            bool playing = sources.Work.IsPlaying("Sound", step.Text);
            if (PlayButton("##play", playing))
            {
                if (playing) sources.Work.Effects.Stop();
                else sources.Work.PlaySound("Sound", step.Text, step.A, step.B, step.C);
            }
            float label = LabelWidth("Volume", "Tempo", "Balance");
            ImGui.BeginDisabled(locked);
            int Number(string text, string id, int value, int least, int most)
            {
                FormLabel(text, label);
                ImGui.SetNextItemWidth(width - label - NumberWidth - inner);
                ImGui.SliderInt(Id("##slide", id), ref value, least, most, "");
                ImGui.SameLine(0, inner);
                ImGui.SetNextItemWidth(NumberWidth);
                ImGui.InputInt(id, ref value, 0, 0);
                return Math.Clamp(value, least, most);
            }
            int volume = Number("Volume", "##volume", step.A, 0, 100);
            int tempo = Number("Tempo", "##tempo", step.B, PlayerLimits.LeastTempo, PlayerLimits.MostTempo);
            int balance = Number("Balance", "##balance", step.C, 0, 100);
            ImGui.EndDisabled();
            if ((volume, tempo, balance) != (step.A, step.B, step.C)) to = to with { A = volume, B = tempo, C = balance };
        }
        if (locked || to == step) return false;
        steps[_picked] = to;
        return true;
    }
}
