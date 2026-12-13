using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class ScriptReport
{
    private const int Shown = 4;

    private readonly List<CommandProblem> _problems = [];
    private readonly Dictionary<int, CommandProblem> _marks = [];

    public IReadOnlyDictionary<int, CommandProblem> Marks => _marks;

    public bool Any => _problems.Count > 0;

    public bool Blocks => _problems.Exists(p => p.Error);

    public void Clear()
    {
        _problems.Clear();
        _marks.Clear();
    }

    public void Show(ScriptRead read, IEnumerable<CommandProblem> rules)
    {
        var found = new List<CommandProblem>(read.Problems);
        foreach (var problem in rules)
        {
            var placed = problem with { Line = problem.Line >= 0 && problem.Line < read.Lines.Length ? read.Lines[problem.Line] : -1 };
            if (!found.Contains(placed)) found.Add(placed);
        }
        Show(found);
    }

    public void Show(IEnumerable<CommandProblem> problems)
    {
        Clear();
        _problems.AddRange(problems.OrderBy(p => p.Line));
        foreach (var problem in _problems)
        {
            if (problem.Line < 0) continue;
            _marks[problem.Line] = _marks.TryGetValue(problem.Line, out var held)
                ? new CommandProblem(problem.Line, held.Error || problem.Error, held.Text + "\n" + Label(problem))
                : problem with { Text = Label(problem) };
        }
    }

    public float Height(float width)
    {
        var style = ImGui.GetStyle();
        float wrap = width - style.WindowPadding.X * 2f, rows = -style.ItemSpacing.Y;
        foreach (var problem in _problems) rows += ImGui.CalcTextSize(Label(problem), false, wrap).Y + style.ItemSpacing.Y;
        return MathF.Min(rows, Shown * ImGui.GetTextLineHeightWithSpacing() - style.ItemSpacing.Y) + style.WindowPadding.Y * 2f;
    }

    public void Draw(float height, ScriptBox box)
    {
        ImGui.BeginChild("##problems", new Vector2(0f, height), ImGuiChildFlags.Borders);
        float wrap = ImGui.GetContentRegionAvail().X;
        ImGui.PushTextWrapPos(0f);
        for (int i = 0; i < _problems.Count; i++)
        {
            var problem = _problems[i];
            string label = Label(problem);
            var at = ImGui.GetCursorScreenPos();
            ImGui.PushID(i);
            if (ImGui.Selectable("##problem", false, ImGuiSelectableFlags.None, new Vector2(0f, ImGui.CalcTextSize(label, false, wrap).Y)) && problem.Line >= 0) box.GoTo(problem.Line);
            ImGui.PopID();
            ImGui.SetCursorScreenPos(at);
            ColoredText(problem.Error ? Red : Yellow, label);
        }
        ImGui.PopTextWrapPos();
        ImGui.EndChild();
    }

    private static string Label(CommandProblem problem) => problem.Line >= 0 ? $"Line {problem.Line + 1}: {problem.Text}" : problem.Text;
}
