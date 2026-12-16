using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ContributionsTab
{
    internal sealed record Mode(bool On, string Delta);

    private Mode _mode = new(false, "");
    private string _modeText = "", _modeProblem = "";
    private Game? _modeFor;
    private readonly Background<DeltaMetadata> _describing = new();
    private DeltaMetadata? _described, _ownFor;
    private (DeltaMetadata? Of, string? Text) _outside;
    private readonly List<int> _own = [], _mergeRows = [];
    private DeltaMerge? _mergeRowsFor;
    private bool _actionsChanged;
    private Game? _describedFor;
    private (int Count, long Size, DateTime Newest) _stamp;
    private long _polled;

    private string _incoming = "", _base = "", _planProblem = "";
    private DeltaMerge? _merge;
    private Game? _mergeFor;
    private GameIndex? _plannedWith;

    internal static string? DeltaOf(GameData data) =>
        Load(data.ContributionMode, SettingsJson.Default.Mode) is { On: true, Delta.Length: > 0 } mode ? mode.Delta : null;

    private static T? Load<T>(string path, JsonTypeInfo<T> type) where T : class
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize(File.ReadAllText(path), type) : null; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    private bool Store<T>(string path, T value, JsonTypeInfo<T> type, string what)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(value, type));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogError($"Could not save {what}: {ex.Message}");
            return false;
        }
    }

    private static int CodePage(Game game) => game.IsEasyRpg ? 0 : game.Encoding.CodePage;

    private static string? Parent(Game game) => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(game.Folder));

    private void Switch(Game game, Mode next)
    {
        _modeProblem = next.Delta.Length > 0 && DeltaFolder.Overlaps(next.Delta, game.Folder) ? "The delta folder has to be outside the game folder."
            : next.Delta.Length > 0 && Directory.Exists(next.Delta) && !DeltaFolder.Fits(next.Delta) ? "That folder has other files in it. Pick an empty folder or a delta folder."
            : "";
        if (_modeProblem.Length > 0) return;
        if (next.On && !Directory.Exists(next.Delta))
            try { Directory.CreateDirectory(next.Delta); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                _modeProblem = $"Could not make the folder: {ex.Message}";
                return;
            }
        string? delta = next.On ? next.Delta : null;
        if (delta == null ? game.Delta == null : game.Delta != null && DeltaFolder.SameFolder(delta, game.Delta))
        {
            if (Store(work.Data.ContributionMode, next, SettingsJson.Default.Mode, "the contribution mode")) _mode = next;
            return;
        }
        work.Guard(() =>
        {
            if (Store(work.Data.ContributionMode, next, SettingsJson.Default.Mode, "the contribution mode")) work.OpenGame(game.Folder, work.ReadOnly);
        });
    }

    private void DrawMode(Game game, float width)
    {
        if (!ReferenceEquals(_modeFor, game))
        {
            _mode = Load(work.Data.ContributionMode, SettingsJson.Default.Mode) ?? new(false, "");
            (_modeFor, _modeText, _modeProblem) = (game, _mode.Delta, "");
        }
        BeginCard("##contribution_mode", width, "Contribution mode");
        var style = ImGui.GetStyle();
        FormLabel("Delta folder", LabelColumn);
        ImGui.SetNextItemWidth(-(Glyphs.Width("Browse...", Glyph.Browse) + OptionRow.ControlWidth("On", null) + style.ItemSpacing.X * 2f));
        InputHint("##delta", "Folder for your changes", ref _modeText, 1024);
        bool entered = EnterPressed();
        ImGui.SameLine();
        if (Glyphs.Button("Browse...##delta", Glyph.Browse) && NativeDialogs.PickFolder(_modeText.Length > 0 ? _modeText : Parent(game), out string picked))
            (_modeText, entered) = (picked, true);
        string folder = _modeText.Trim();
        if (entered && folder.Length > 0) Switch(game, _mode with { Delta = folder });
        ImGui.SameLine();
        bool on = game.Delta != null;
        ImGui.BeginDisabled(folder.Length == 0 && !on);
        if (ImGui.Checkbox("On", ref on)) Switch(game, new Mode(on, folder));
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("Saves your changes to the delta folder and leaves the game folder as it is.");
        if (_modeProblem.Length > 0) ColoredText(Yellow, _modeProblem);
        if (game.Delta != null) DrawOwn();
        EndCard();
    }

    private void DrawOwn()
    {
        if (_described is not { Changes.Count: > 0 } meta) return;
        ImGui.Spacing();
        if (!ReferenceEquals(_outside.Of, meta)) _outside = (meta, work.Data.OwnRange()?.Outside(meta.Changes));
        if (_outside.Text is { } outside)
        {
            ImGui.PushTextWrapPos(0f);
            ColoredText(Yellow, $"You write outside your range: {outside}.");
            ImGui.PopTextWrapPos();
        }
        if (!ImGui.BeginTable("##own", 3, Grid | ImGuiTableFlags.ScrollY, new Vector2(0f, Rows(meta.Changes.Count, ImGui.GetTextLineHeight())))) return;
        bool fresh = !ReferenceEquals(_ownFor, meta);
        if (fresh)
        {
            _ownFor = meta;
            _own.Clear();
            for (int i = 0; i < meta.Changes.Count; i++) _own.Add(i);
        }
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Type", ImGuiTableColumnFlags.WidthFixed, Em(10f));
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthFixed, Em(22f));
        ImGui.TableSetupColumn("Change", ImGuiTableColumnFlags.WidthStretch);
        HeadersRow("delta_changes", _own, fresh, column => DeltaOrder(column, meta.Changes.Count, i => meta.Changes[i]));
        foreach (int i in _own)
        {
            var change = meta.Changes[i];
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            TextFitted(change.Type);
            ImGui.TableNextColumn();
            TextFitted(Shown(change));
            ImGui.TableNextColumn();
            TextFitted(Described(change));
        }
        EndGrid();
    }

    private string Shown(DeltaChange change) =>
        change.Part is DeltaChange.MapPart or DeltaChange.TreePart && change.Name.Length > 0 ? change.Label.Replace(change.Name, work.MapName(change.Name)) : change.Label;

    private Comparison<int>? DeltaOrder(string column, int count, Func<int, DeltaChange> change) => column switch
    {
        "Type" => ByText(count, i => change(i).Type),
        "Name" => ByText(count, i => Shown(change(i))),
        "Change" => ByText(count, i => Described(change(i))),
        _ => null,
    };

    private static string Described(DeltaChange change) => change switch
    {
        { Detail: DeltaFolder.UsedWithoutName } => "Used without a name",
        { Detail: DeltaFolder.Named } => "Named",
        { Kind: DeltaKind.Added } => "Added",
        { Kind: DeltaKind.Removed } => "Removed",
        { Part: DeltaChange.MapPart, Detail.Length: > 0 } => char.ToUpperInvariant(change.Detail[0]) + change.Detail[1..],
        _ => change.Detail.Length > 0 ? "Changed: " + change.Detail : "Changed",
    };

    public void Frame()
    {
        if (work.Game is not { Delta: { } delta } game) return;
        if (_describing.TryTake(out var described, out var failed))
        {
            if (failed != null) work.Log.LogError("Could not read the delta folder: " + failed.Message);
            else if (described != null && ReferenceEquals(_describedFor, game))
            {
                _described = described;
                if (!game.ReadOnly)
                    try { DeltaFolder.Write(delta, described); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { work.Log.LogWarning($"Could not save {DeltaFolder.MetadataFile}: {ex.Message}"); }
            }
        }
        long now = Environment.TickCount64;
        if (now - _polled < 2000) return;
        _polled = now;
        (int, long, DateTime) stamp;
        try
        {
            var files = DeltaFolder.Files(delta).Select(f => new FileInfo(Path.Combine(delta, f))).ToList();
            stamp = (files.Count, files.Sum(f => f.Length), files.Count == 0 ? default : files.Max(f => f.LastWriteTimeUtc));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
        bool fresh = !ReferenceEquals(_describedFor, game);
        if (stamp == _stamp && !fresh) return;
        (_stamp, _describedFor) = (stamp, game);
        if (fresh) _described = null;
        (string folder, int page) = (game.Folder, CodePage(game));
        string? contributor = work.Data.Contributor is { Length: > 0 } name ? name : null;
        _describing.Start((cancel, _) => DeltaFolder.Describe(Game.Open(folder, page, readOnly: true), Game.Open(folder, page, readOnly: true, [delta]), contributor, cancel));
    }

    private Dictionary<string, Dictionary<string, Placed>> History() =>
        Load(work.Data.BroughtIn, SettingsJson.Default.DictionaryStringDictionaryStringPlaced) ?? [];

    private void Plan(Game game)
    {
        (_merge, _planProblem, _plannedWith) = (null, "", work.Index);
        string incoming = _incoming.Trim(), from = _base.Trim();
        if (incoming.Length == 0) return;
        try { _merge = DeltaMerge.Plan(game, incoming, from.Length > 0 ? from : null, index: work.Index, history: History(), ranges: work.Data.ReadRanges()); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            _planProblem = ex.Message;
        }
    }

    private void DrawMerge(Game game, float width)
    {
        if (!ReferenceEquals(_mergeFor, game) || (_plannedWith == null && work.Index != null))
        {
            _mergeFor = game;
            Plan(game);
        }
        BeginCard("##merge", width, "Merge");
        var style = ImGui.GetStyle();
        float browse = Glyphs.Width("Browse...", Glyph.Browse);
        FormLabel("Delta folder", LabelColumn);
        ImGui.SetNextItemWidth(-browse - style.ItemSpacing.X);
        InputHint("##incoming", "Delta folder to merge into this game", ref _incoming, 1024);
        bool plan = EnterPressed();
        ImGui.SameLine();
        if (Glyphs.Button("Browse...##incoming", Glyph.Browse) && NativeDialogs.PickFolder(_incoming.Length > 0 ? _incoming : Parent(game), out string folder))
            (_incoming, plan) = (folder, true);
        FormLabel("Base game", LabelColumn);
        ImGui.SetNextItemWidth(-browse - ClearButtonSize - style.ItemSpacing.X * 2f);
        InputHint("##base", "This game", ref _base, 1024);
        plan |= EnterPressed();
        if (HelpHovered()) WrappedTooltip("The copy of the game the delta was made from, if it isn't this game.");
        ImGui.SameLine();
        plan |= ClearButton("×##clear_base", "Use this game", ref _base);
        ImGui.SameLine();
        if (Glyphs.Button("Browse...##base", Glyph.Browse) && NativeDialogs.PickFolder(_base.Length > 0 ? _base : Parent(game), out string from))
            (_base, plan) = (from, true);
        if (plan) Plan(game);
        if (_planProblem.Length > 0) ColoredText(Yellow, _planProblem);
        if (_merge is { } merge) DrawPlanned(game, merge);
        EndCard();
    }

    private static string Label(DeltaItem item, DeltaAction action) => action switch
    {
        DeltaAction.Take => item.Change.Kind == DeltaKind.Added && !item.Choice ? "Add" : "Use the delta's",
        DeltaAction.Renumber => item.Action == DeltaAction.Renumber ? $"Add as {item.To:0000}" : "Add as new",
        DeltaAction.Update => $"Update {item.Match:0000}",
        DeltaAction.Remove => "Remove",
        _ => "Keep this game's",
    };

    private void DrawPlanned(Game game, DeltaMerge merge)
    {
        var items = merge.Items;
        var style = ImGui.GetStyle();
        ImGui.Spacing();
        ImGui.PushTextWrapPos(0f);
        if (merge.MadeFrom.Length > 0 && _base.Trim().Length == 0 && merge.MadeFrom != game.Title) ColoredText(Yellow, $"The delta was made from {merge.MadeFrom}.");
        foreach (string note in merge.Notes) ColoredText(Yellow, note);
        ImGui.PopTextWrapPos();
        if (items.Count == 0)
        {
            ColoredText(Gray, "Nothing to merge.");
            return;
        }
        int choices = items.Count(i => i.Choice);
        string summary = Words.Counted(items.Count, "change") + (choices > 0 ? $", {choices} to choose" : "") +
                         (merge.Same > 0 ? $". {Words.Counted(merge.Same, "file")} {(merge.Same == 1 ? "is" : "are")} already the same here." : ".");
        float right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(summary);
        if (choices > 1)
        {
            const string keep = "Keep this game's for all", take = "Use the delta's for all";
            float buttons = ButtonWidth(keep) + ButtonWidth(take) + style.ItemSpacing.X;
            if (ImGui.GetItemRectMax().X - ImGui.GetWindowPos().X + style.ItemSpacing.X + buttons <= right) ImGui.SameLine();
            if (ImGui.Button(keep)) Every(merge, DeltaAction.Keep);
            ImGui.SameLine();
            if (ImGui.Button(take)) Every(merge, DeltaAction.Take);
        }
        float pad = style.CellPadding.Y * 2f;
        float height = ImGui.GetTextLineHeight() + pad + 2f + items.Take(16).Sum(i => (i.Choice ? ImGui.GetFrameHeight() : ImGui.GetTextLineHeight()) + pad), combo = Em(12f);
        if (ImGui.BeginTable("##incoming", 4, Grid | ImGuiTableFlags.ScrollY, new Vector2(0f, height)))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Type", ImGuiTableColumnFlags.WidthFixed, Em(10f));
            ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthFixed, Em(22f));
            ImGui.TableSetupColumn("Change", ImGuiTableColumnFlags.WidthFixed, Em(22f));
            ControlColumn("Merge as", combo, stretch: true);
            bool fresh = !ReferenceEquals(_mergeRowsFor, merge) || _actionsChanged;
            if (!ReferenceEquals(_mergeRowsFor, merge))
            {
                _mergeRowsFor = merge;
                _mergeRows.Clear();
                for (int i = 0; i < items.Count; i++) _mergeRows.Add(i);
            }
            _actionsChanged = false;
            HeadersRow("delta_merge", _mergeRows, fresh,
                column => column == "Merge as" ? ByText(items.Count, i => Label(items[i], items[i].Action)) : DeltaOrder(column, items.Count, i => items[i].Change));
            foreach (int i in _mergeRows)
            {
                var item = items[i];
                ImGui.PushID(i);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                if (item.Choice) ImGui.AlignTextToFramePadding();
                TextFitted(item.Change.Type);
                ImGui.TableNextColumn();
                if (item.Choice) ImGui.AlignTextToFramePadding();
                TextFitted(Shown(item.Change));
                ImGui.TableNextColumn();
                if (item.Choice) ImGui.AlignTextToFramePadding();
                TextFitted(Described(item.Change));
                ImGui.TableNextColumn();
                if (!item.Choice) TextFitted(Label(item, item.Action));
                else
                {
                    ImGui.SetNextItemWidth(combo);
                    if (ImGui.BeginCombo("##do", Label(item, item.Action)))
                    {
                        foreach (var option in item.Options)
                            if (ImGui.Selectable(Label(item, option), option == item.Action))
                            {
                                item.Action = option;
                                merge.Number();
                                _actionsChanged = true;
                            }
                        ImGui.EndCombo();
                    }
                    if (ImGui.IsItemHovered()) WrappedTooltip(item.Why);
                }
                ImGui.PopID();
            }
            EndGrid();
        }
        ImGui.BeginDisabled(work.ReadOnly || items.All(i => i.Action == DeltaAction.Keep));
        if (Theme.PrimaryButton("Merge")) work.Guard(() => Apply(game, merge));
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip(work.ReadOnly ? "The game is open read-only." : game.Delta != null ? "Saves the merged changes to your delta folder."
                           : "Merges the changes into the game. The files it replaces are kept as backups.");
    }

    private static float Rows(int rows, float tall)
    {
        float pad = ImGui.GetStyle().CellPadding.Y * 2f;
        return ImGui.GetTextLineHeight() + pad + Math.Min(rows, 16) * (tall + pad) + 2f;
    }

    private void Every(DeltaMerge merge, DeltaAction action)
    {
        foreach (var item in merge.Items.Where(i => i.Choice))
            item.Action = item.Options.Contains(action) ? action : item.Options[0];
        merge.Number();
        _actionsChanged = true;
    }

    private void Apply(Game game, DeltaMerge shown)
    {
        if (work.ReadOnly || !ReferenceEquals(work.Game, game)) return;
        try
        {
            string from = _base.Trim();
            var merge = DeltaMerge.Plan(game, _incoming.Trim(), from.Length > 0 ? from : null, index: work.Index, history: History(), ranges: work.Data.ReadRanges());
            if (merge.Items.Count != shown.Items.Count ||
                merge.Items.Zip(shown.Items).Any(pair => pair.First.Change != pair.Second.Change || !pair.First.Options.SequenceEqual(pair.Second.Options)))
            {
                (_merge, _planProblem) = (merge, "The game changed since this list was made. Check it and merge again.");
                return;
            }
            foreach (var (fresh, chosen) in merge.Items.Zip(shown.Items)) fresh.Action = chosen.Action;
            merge.Apply(work.Settings.SaveBackups);
            var history = History();
            if (!history.TryGetValue(merge.Identity, out var placed)) history[merge.Identity] = placed = [];
            foreach (var (key, at) in merge.Placements) placed[key] = at;
            Store(work.Data.BroughtIn, history, SettingsJson.Default.DictionaryStringDictionaryStringPlaced, "where the delta was merged");
            int merged = merge.Items.Count(i => i.Action != DeltaAction.Keep), renumbered = merge.Items.Count(i => i.Action == DeltaAction.Renumber);
            work.Log.Log($"Merged {Words.Counted(merged, "change")} from {_incoming.Trim()}" + (renumbered > 0 ? $", {renumbered} of them under new numbers." : "."));
            work.OpenGame(game.Folder, work.ReadOnly);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            work.Log.LogError($"Could not merge the delta: {ex.Message}");
            work.OpenGame(game.Folder, work.ReadOnly);
        }
    }
}
