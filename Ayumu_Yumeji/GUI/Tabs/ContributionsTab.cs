using System.Numerics;
using System.Text.Json.Serialization;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ContributionsTab(Workspace work) : ITab
{
    public string Title => "Collaboration";
    public bool Available => work.Settings.Experiment("contributions");

    private Game? _other;
    private string _otherFolder = "", _problem = "";
    private readonly Background<List<(int Map, string What)>> _comparing = new();
    private Game? _comparingFor, _comparedIn;
    private List<(int Map, string What)> _changes = [];
    private bool _compared;
    private int _import;
    private readonly List<string> _imported = [];
    private MapImport? _plan;
    private bool _openPlan;
    private readonly MapCompare _compare = new(work);
    private const string PlanPopup = "Import maps###import_maps";

    [JsonSerializable(typeof(Mode))]
    [JsonSerializable(typeof(Dictionary<string, Dictionary<string, Placed>>))]
    private sealed partial class SettingsJson : JsonSerializerContext { }
    private List<NumberRange> _ranges = [];
    private string _mine = "";
    private Game? _rangesFor;

    private static float LabelColumn => MathF.Max(LabelCol, LabelWidth(FolderLabel, "Base game", "Other copy"));

    private static string FolderLabel => Words.SaysPatch ? "Patch folder" : "Delta folder";

    private bool _saysPatch = Words.SaysPatch;

    private void Reword(Game game)
    {
        if (_saysPatch == Words.SaysPatch) return;
        _saysPatch = Words.SaysPatch;
        _compare.Close();
        Plan(game);
    }

    public void Draw()
    {
        if (work.Game is not { } game)
        {
            _compare.Close();
            ColoredText(Gray, "Open a game on the Game tab first.");
            return;
        }
        Reword(game);
        if (_compare.IsOpen && !ReferenceEquals(_comparedIn, game)) _compare.Close();
        if (_compare.IsOpen)
        {
            _compare.Draw();
            return;
        }
        ImGui.BeginChild("##contributions_scroll");
        float width = ImGui.GetContentRegionAvail().X;
        DrawMode(game, width);
        DrawMerge(game, width);
        DrawOther(game, width);
        DrawRanges(game, width);
        DrawShared(game, width);
        ImGui.EndChild();
        DrawPlan(game);
        DrawMerging();
    }

    public void Dispose()
    {
        _merging.Wait();
        _compare.Close();
    }

    private void Open(Game game, IReadOnlyList<Comparison> all, int at)
    {
        _comparedIn = game;
        _compare.Open(all, at);
    }

    private const string CompareLabel = "Compare...";

    private static float CompareWidth => ButtonWidth(CompareLabel);

    private static bool CompareButton(bool filled = false)
    {
        bool pressed = filled ? Theme.PrimaryButton(CompareLabel) : ImGui.Button(CompareLabel);
        if (HelpHovered()) WrappedTooltip("Shows both versions of the map, with every change marked.");
        return pressed;
    }

    private void DrawOther(Game game, float width)
    {
        BeginCard("##other_copy", width, "Another copy of the game");
        FormLabel("Other copy", LabelColumn);
        ImGui.SetNextItemWidth(-Glyphs.Width("Browse...", Glyph.Browse) - ImGui.GetStyle().ItemSpacing.X);
        InputHint("##other", FittingHint("A second full copy of this game, to see what differs, merge its changes or import its maps", "A second full copy of this game"),
                  ref _otherFolder, 1024);
        bool entered = EnterPressed();
        ImGui.SameLine();
        if (Glyphs.Button("Browse...##other", Glyph.Browse) && NativeDialogs.PickFolder(_otherFolder.Length > 0 ? _otherFolder : Parent(game), out string folder))
            (_otherFolder, entered) = (folder, true);
        if (entered && _otherFolder.Trim().Length > 0) Pick(game, _otherFolder.Trim());
        if (_problem.Length > 0) ColoredText(Yellow, _problem);
        if (_other is { } other)
        {
            ImGui.Spacing();
            DrawCompare(game, other);
            ImGui.Spacing();
            DrawImport(game, other);
        }
        EndCard();
    }

    private void DrawCompare(Game game, Game other)
    {
        if (!ReferenceEquals(_comparingFor, game)) _comparing.Cancel();
        if (_comparing.TryTake(out var changes, out var failed))
        {
            if (failed != null) work.Log.LogError("Could not compare the two copies: " + failed.Message);
            (_changes, _compared) = (changes ?? [], true);
        }
        ImGui.BeginDisabled(_comparing.Running);
        if (ImGui.Button(_compared ? "Compare again" : "Compare")) Compare(game, other);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("Compares the saved files of both copies, map by map.");
        ImGui.SameLine();
        if (ImGui.Button("Merge..."))
        {
            (_incoming, _showMerge) = (_otherFolder.Trim(), true);
            Plan(game);
        }
        if (HelpHovered()) WrappedTooltip("Lists the other copy's changes under Merge, where you choose which ones to take.");
        if (_comparing.Running || _compared)
        {
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ColoredText(Gray, _comparing.Running ? "Comparing..." : Words.Counted(_changes.Count, "difference"));
        }
        if (!_compared || _changes.Count == 0 || !ImGui.BeginTable("##changes", 3, Grid | ImGuiTableFlags.ScrollY, new Vector2(0f, Rows(_changes.Count, ImGui.GetFrameHeight()))))
            return;
        ImGui.TableSetupScrollFreeze(0, 1);
        TextColumn("Map", Em(22f), least: Em(9f));
        ImGui.TableSetupColumn("Differences", ImGuiTableColumnFlags.WidthStretch);
        ControlColumn("##compare", CompareWidth);
        HeadersRow("differences", _changes, false, ChangeOrder);
        int compared = 0;
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(_changes.Count);
        while (clipper.Step())
            for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                var (map, what) = _changes[i];
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.PushID(i);
                RowSelectable("##change", framed: true, overlap: true);
                if (map > 0 && ((ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) || EnterOnItem()) && game.MapFiles.ContainsKey(map))
                    work.OpenMap(new MapTarget(map, -1, -1));
                ImGui.SameLine(0, 0);
                ImGui.AlignTextToFramePadding();
                TextFitted(map > 0 ? $"{map:0000} {work.MapName(game.Tree.Name(map) is { Length: > 0 } name ? name : other.Tree.Name(map))}" : "Database");
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                TextFitted(what);
                ImGui.TableNextColumn();
                if (InBoth(map) && CompareButton()) compared = map;
                ImGui.PopID();
            }
        clipper.End();
        clipper.Destroy();
        EndGrid();
        if (compared == 0) return;
        var maps = _changes.Select(change => change.Map).Where(InBoth).ToList();
        Open(game, [.. maps.Select(map => new Comparison($"{map:0000} {work.MapName(game.Tree.Name(map))}", () => Between(game, other, map), game, other, null))], maps.IndexOf(compared));

        bool InBoth(int map) => map > 0 && game.MapFiles.ContainsKey(map) && other.MapFiles.ContainsKey(map);
    }

    private static MapMerge? Between(Game game, Game other, int map)
    {
        try { return MapMerge.Between(game, other, map); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or IndexOutOfRangeException or ArgumentException) { return null; }
    }

    private static Comparison<(int Map, string What)>? ChangeOrder(string column) => column switch
    {
        "Map" => (a, b) => a.Map.CompareTo(b.Map),
        "Differences" => (a, b) => Natural.Compare(a.What, b.What),
        _ => null,
    };

    private void DrawImport(Game game, Game other)
    {
        FormLabel("Map", LabelColumn);
        float import = ButtonWidth("Import...");
        ImGui.SetNextItemWidth(MathF.Min(Em(28f), ImGui.GetContentRegionAvail().X - import - ImGui.GetStyle().ItemSpacing.X));
        string picked = other.Tree.Maps.TryGetValue(_import, out var shown) && shown.IsMap ? MapsTab.NodeLabel(work, shown) : "";
        if (ImGui.BeginCombo("##import", picked))
        {
            foreach (int id in other.Tree.Order)
                if (other.Tree.Maps.TryGetValue(id, out var info) && info.IsMap && ComboRow(MapsTab.NodeLabel(work, info) + "##" + id, id == _import)) _import = id;
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        ImGui.BeginDisabled(!other.MapFiles.ContainsKey(_import) || work.ReadOnly);
        if (ImGui.Button("Import...")) (_plan, _openPlan) = (MapImport.Plan(game, other, _import), true);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip("Copies the map and the maps under it into this game under new map numbers, with the files they need. " +
                           "Switches, variables and common events keep their numbers.");
        foreach (string line in _imported) TextFitted(line);
    }

    private void DrawPlan(Game game)
    {
        if (_openPlan)
        {
            _openPlan = false;
            ImGui.OpenPopup(PlanPopup);
        }
        if (!BeginDialog(PlanPopup)) return;
        if (_plan is not { } plan)
        {
            ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
            return;
        }
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + Em(36f));
        if (plan.Blocked is { } blocked) ColoredText(Red, blocked);
        else
        {
            int maps = plan.Nodes.Count(n => !n.IsArea), areas = plan.Nodes.Count - maps;
            ImGui.TextUnformatted($"Imports {Words.Counted(maps, "map")}" + (areas > 0 ? $" and {Words.Counted(areas, "area")}" : "") +
                                  $" as {string.Join(", ", plan.Nodes.Select(n => n.To.ToString("0000")))}" +
                                  (plan.Files.Count > 0 ? $", and copies {Words.Counted(plan.Files.Count, "file")} they need." : "."));
            foreach (string warning in plan.Warnings) ColoredText(Yellow, warning);
        }
        ImGui.PopTextWrapPos();
        ImGui.Spacing();
        bool go = false;
        if (plan.Blocked == null && Theme.PrimaryButton("Import", DialogButton)) go = true;
        if (plan.Blocked == null) ImGui.SameLine();
        if (CancelButton()) _plan = null;
        ImGui.EndPopup();
        if (!go) return;
        _plan = null;
        work.Guard(() => Import(game, plan));
    }

    private void Compare(Game game, Game other)
    {
        var (mine, theirs) = (GameSnapshot.Take(game), GameSnapshot.Take(other));
        _comparingFor = game;
        _comparing.Start((cancel, _) => GameCompare.Changes(mine, theirs, cancel));
    }

    private void Pick(Game game, string folder)
    {
        try
        {
            _comparing.Cancel();
            (_other, _otherFolder, _problem, _compared, _changes, _import) = (Game.OpenCopy(folder, game, work.Settings.CodePage), folder, "", false, [], 0);
            _imported.Clear();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            (_other, _otherFolder, _problem) = (null, folder, "Not a game folder: " + ex.Message);
        }
    }

    private void Import(Game game, MapImport plan, bool force = false)
    {
        if (work.ReadOnly) return;
        if (!ReferenceEquals(work.Game, game)) return;
        try
        {
            var made = plan.Apply(work.Settings.SaveBackups, force);
            _imported.Clear();
            _imported.Add($"Imported {Words.Counted(made.Count(n => !n.IsArea), "map")} as {string.Join(", ", made.Select(n => n.To.ToString("0000")))}" +
                          (plan.Files.Count > 0 ? $", and copied {Words.Counted(plan.Files.Count, "file")}." : "."));
            _imported.AddRange(plan.Warnings);
            work.GameChanged();
            work.Reindex(made.Where(n => !n.IsArea).Select(n => n.To));
            work.Log.Log(_imported[0]);
            if (_compared && _other is { } other) Compare(game, other);
        }
        catch (FileChangedException ex) when (!force)
        {
            work.AskOverwrite(ex, () => Import(game, plan, force: true));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            work.Log.LogError($"Could not import the maps: {ex.Message}");
        }
    }

    private void DrawRanges(Game game, float width)
    {
        if (!ReferenceEquals(_rangesFor, game))
        {
            _rangesFor = game;
            (_ranges, _mine, _outside) = (work.Data.ReadRanges(), work.Data.Contributor, default);
        }
        BeginCard("##number_ranges", width, "Number ranges");
        bool changed = false;
        string? mine = null;
        if (_ranges.Count > 0 && ImGui.BeginTable("##ranges", 5, Grid))
        {
            ControlColumn("Name", NumberWidth, stretch: true);
            ControlColumn("Switches", Em(11f));
            ControlColumn("Variables", Em(11f));
            ControlColumn("Yours", MathF.Max(ImGui.GetFrameHeight(), ImGui.CalcTextSize("Yours").X));
            ControlColumn("##remove", ImGui.GetFrameHeight());
            HeadersRow();
            for (int i = 0; i < _ranges.Count; i++)
            {
                var range = _ranges[i];
                ImGui.PushID(i);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                string name = range.Name;
                ImGui.SetNextItemWidth(-1f);
                if (InputHint("##name", "Name", ref name, 64))
                {
                    if (_mine.Length > 0 && range.Name == _mine) mine = name;
                    (range, changed) = (range with { Name = name }, true);
                }
                bool removeRow = DeleteOnItem();
                ImGui.TableNextColumn();
                int[] switches = [range.SwitchFrom, range.SwitchTo];
                ImGui.SetNextItemWidth(-1f);
                if (ImGui.InputInt2("##switches", ref switches[0])) (range, changed) = (range with { SwitchFrom = switches[0], SwitchTo = switches[1] }, true);
                ImGui.TableNextColumn();
                int[] variables = [range.VariableFrom, range.VariableTo];
                ImGui.SetNextItemWidth(-1f);
                if (ImGui.InputInt2("##variables", ref variables[0])) (range, changed) = (range with { VariableFrom = variables[0], VariableTo = variables[1] }, true);
                _ranges[i] = range;
                ImGui.TableNextColumn();
                bool yours = _mine.Length > 0 && range.Name == _mine;
                ImGui.BeginDisabled(range.Name.Length == 0);
                if (ImGui.RadioButton("##yours", yours)) mine = yours ? "" : range.Name;
                ImGui.EndDisabled();
                if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                    WrappedTooltip($"New switches and variables you make come from this range, and your {Words.Delta} carries its name, so a merge keeps your numbers in it.");
                ImGui.TableNextColumn();
                bool remove = Glyphs.Square("x##remove", Glyph.Delete, "Remove range", ImGui.GetFrameHeight()) || removeRow;
                ImGui.PopID();
                if (remove)
                {
                    _ranges.RemoveAt(i);
                    changed = true;
                    break;
                }
            }
            EndGrid();
        }
        if (Glyphs.Button("Add a range", Glyph.Add))
        {
            _ranges.Add(new NumberRange("", 0, 0, 0, 0));
            changed = true;
        }
        if (HelpHovered()) WrappedTooltip("Sets aside switches and variables for each contributor, so their worlds don't use the same numbers.");
        for (int a = 0; a < _ranges.Count; a++)
            for (int b = a + 1; b < _ranges.Count; b++)
            {
                var (x, y) = (_ranges[a], _ranges[b]);
                if (x.SwitchFrom <= y.SwitchTo && y.SwitchFrom <= x.SwitchTo && x.SwitchTo > 0 && y.SwitchTo > 0)
                    ColoredText(Yellow, $"{x.Name} and {y.Name} both use switches {Math.Max(x.SwitchFrom, y.SwitchFrom)} to {Math.Min(x.SwitchTo, y.SwitchTo)}.");
                if (x.VariableFrom <= y.VariableTo && y.VariableFrom <= x.VariableTo && x.VariableTo > 0 && y.VariableTo > 0)
                    ColoredText(Yellow, $"{x.Name} and {y.Name} both use variables {Math.Max(x.VariableFrom, y.VariableFrom)} to {Math.Min(x.VariableTo, y.VariableTo)}.");
            }
        EndCard();
        if (!changed && mine == null) return;
        try
        {
            if (mine != null) work.Data.Contributor = _mine = mine;
            if (changed) work.Data.WriteRanges(_ranges);
            _outside = default;
            if (mine != null) _describedFor = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogWarning("Could not save the number ranges: " + ex.Message);
        }
    }

    private void DrawShared(Game game, float width)
    {
        BeginCard("##shared_project", width, "Share with others");
        var data = work.Data;
        bool shared = data.SharedAt != null;
        bool fromBase = shared && game.Delta is { } delta && !DeltaFolder.SameFolder(Path.GetDirectoryName(data.SharedAt)!, delta);
        ImGui.BeginDisabled(work.ReadOnly || fromBase);
        bool toggled = ImGui.Checkbox(game.Delta != null ? "Save number ranges, debug rooms, map notes and Runs on in contribution.json"
                                                         : "Save number ranges, debug rooms, map notes and Runs on in the game folder", ref shared);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip($"Whoever gets {(game.Delta != null ? $"your {Words.Delta} folder" : "the game folder")} gets them too. Otherwise only this computer has them.");
        if (data.SharedAt != null)
        {
            ImGui.PushTextWrapPos(0f);
            ColoredText(data.Shared == null ? Yellow : Gray,
                data.Shared == null ? $"Can't read {data.SharedAt}, so the ones on this computer are used." : $"Saved in {data.SharedAt}.");
            ImGui.PopTextWrapPos();
        }
        EndCard();
        if (!toggled) return;
        try
        {
            if (shared) data.Share(work.Marks());
            else work.KeepingMarks(() => data.Unshare(work.Settings.KeepDeleted));
            _rangesFor = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogWarning($"Could not change where the shared settings are saved: {ex.Message}");
        }
    }
}
