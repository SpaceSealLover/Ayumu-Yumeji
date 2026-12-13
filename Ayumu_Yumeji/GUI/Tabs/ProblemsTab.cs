using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class ProblemsTab(Workspace work) : ITab
{
    public string Title => "Problems";
    public bool Available => work.Settings.Experiment("problems");

    private List<GameProblem> _problems = [];
    private readonly List<string> _where = [], _what = [];
    private int _namedFor = -1;
    private readonly List<int> _rows = [];
    private readonly HashSet<ProblemKind> _hidden = [];
    private readonly Background<List<GameProblem>> _looking = new();
    private Game? _lookingAt;
    private bool _looked, _refilter = true;
    private int _lookedAt = -1;

    public void Draw()
    {
        if (work.Game is not { } game)
        {
            ColoredText(Gray, "Open a game on the Game tab first.");
            return;
        }
        if (work.Index is not { } index)
        {
            ColoredText(Gray, work.IndexBuilding ? "The game's maps are still being read." : "The game's maps could not be read.");
            return;
        }
        if (!ReferenceEquals(_lookingAt, game)) _looking.Cancel();
        if (_looking.TryTake(out var found, out var error))
        {
            if (error != null) work.Log.LogWarning("Looking for problems failed: " + error.Message);
            _problems = found ?? [];
            (_looked, _refilter, _namedFor) = (true, true, -1);
        }
        if (_namedFor != work.TranslationVersion && work.Text is { } text)
        {
            _namedFor = work.TranslationVersion;
            _where.Clear();
            _what.Clear();
            foreach (var problem in _problems)
            {
                _where.Add(problem.At is { } at ? work.Place(at)
                    : problem.Switch > 0 ? $"Switch {work.Label(problem.Switch, game.Database.SwitchName(problem.Switch))}"
                    : problem.Variable > 0 ? $"Variable {work.Label(problem.Variable, game.Database.VariableName(problem.Variable))}"
                    : problem.Where);
                _what.Add(problem.What(text.MapName));
            }
        }

        ImGui.BeginDisabled(_looking.Running);
        if (Theme.PrimaryButton(_looked ? "Check again" : "Check the game"))
        {
            (_lookedAt, _lookingAt) = (work.GameVersion, game);
            var snapshot = GameSnapshot.Take(game);
            _looking.Start((cancel, _) => GameProblems.Find(snapshot, index, cancel));
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ColoredText(Gray, _looking.Running ? "Checking every map..."
            : !_looked ? "Unsaved changes are not checked."
            : _lookedAt != work.GameVersion ? $"{Words.Counted(_problems.Count, "problem")} found before your latest changes. Double-click or press Enter to open one."
            : $"{Words.Counted(_problems.Count, "problem")} found. Double-click or press Enter to open one.");
        if (!_looked) return;

        var row = new OptionRow();
        foreach (var kind in Enum.GetValues<ProblemKind>())
        {
            int count = _problems.Count(p => p.Kind == kind);
            if (count == 0) continue;
            bool shown = !_hidden.Contains(kind), was = shown;
            string name = GameProblems.Name(kind);
            row.Checkbox($"{name} ({count})##{name}", ref shown);
            if (shown != was)
            {
                if (shown) _hidden.Remove(kind);
                else _hidden.Add(kind);
                _refilter = true;
            }
        }
        if (_refilter)
        {
            _refilter = false;
            _rows.Clear();
            for (int i = 0; i < _problems.Count; i++)
                if (!_hidden.Contains(_problems[i].Kind)) _rows.Add(i);
        }

        if (!ImGui.BeginTable("##problems", 2, Grid | ImGuiTableFlags.ScrollY)) return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Where", ImGuiTableColumnFlags.WidthFixed, Em(26f));
        ImGui.TableSetupColumn("Problem", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableHeadersRow();
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(_rows.Count);
        while (clipper.Step())
            for (int r = clipper.DisplayStart; r < clipper.DisplayEnd; r++)
            {
                int i = _rows[r];
                var problem = _problems[i];
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.PushID(i);
                RowSelectable("##problem");
                if ((ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) || EnterOnItem()) Open(problem);
                ImGui.SameLine(0, 0);
                TextFitted(_where[i]);
                ImGui.PopID();
                ImGui.TableNextColumn();
                TextFitted(_what[i]);
            }
        clipper.End();
        clipper.Destroy();
        EndGrid();
    }

    private void Open(GameProblem problem)
    {
        if (problem.At is { } at) work.Open(at);
        else if (problem.Switch > 0) work.OpenRecord(DbSections.Switches, problem.Switch);
        else if (problem.Variable > 0) work.OpenRecord(DbSections.Variables, problem.Variable);
    }
}
