using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class SaveTab(Workspace work) : ITab
{
    public const string Name = "Save";

    public string Title => Name;

    public int Unsaved => work.Save is { Dirty: true } ? 1 : 0;

    public IEnumerable<string> UnsavedFiles => work.Save is { Dirty: true } save ? [Path.GetFileName(save.Path)] : [];

    public void SaveAll()
    {
        if (work.Save is { Dirty: true }) work.WriteSave();
    }

    public void Discard()
    {
        if (work.Save is { Dirty: true } save) work.OpenSave(save.Path);
    }

    private string _itemFilter = "", _actorFilter = "";
    private bool _onlyHeld = true;

    public void Draw()
    {
        var game = work.Game;
        var save = work.Save;
        if (game == null || save == null)
        {
            ColoredText(Gray, game == null ? "Open a game on the Game tab first." : "Open a save from the Saves list on the Game tab.");
            return;
        }
        ImGui.BeginChild("##save_scroll");
        float width = ImGui.GetContentRegionAvail().X, half = MathF.Floor((width - ImGui.GetStyle().ItemSpacing.X) * 0.5f);
        bool sideBySide = half >= Em(25f);
        float side = sideBySide ? half : width;
        float top = sideBySide ? MathF.Max(1f, MathF.Max(CardHeight("##save_file"), CardHeight("##save_party"))) : 0f;
        DrawFile(game, save, side, top);
        if (sideBySide) ImGui.SameLine();
        DrawParty(game, save, side, top);
        float bottom = sideBySide ? MathF.Max(ImGui.GetContentRegionAvail().Y, ImGui.GetFrameHeightWithSpacing() * 8f) : 0f;
        DrawActors(game, save, side, bottom);
        if (sideBySide) ImGui.SameLine();
        DrawItems(game, save, side, bottom);
        ImGui.EndChild();
    }

    private void DrawFile(Game game, SaveFile save, float width, float height)
    {
        BeginCard("##save_file", width, Path.GetFileName(save.Path), height);
        TextFitted(Gray, save.Path);
        ImGui.TextUnformatted($"{work.Term(save.HeroName)}, level {save.HeroLevel}");
        ImGui.SameLine();
        TextFitted(Gray, $"saved {save.SaveCount} times" + (save.Written is { } at ? $", last on {at:yyyy-MM-dd HH:mm}" : "") +
                          $"; {save.Switches.Count(on => on)} of {save.SwitchCount} switches on");
        ImGui.Spacing();

        var row = new OptionRow(ImGui.GetStyle().ItemSpacing.X);
        row.Place(Glyphs.Width("Save", Glyph.Save));
        ImGui.BeginDisabled(!save.Dirty || work.ReadOnly);
        var io = ImGui.GetIO();
        bool keySave = io.KeyCtrl && !io.WantTextInput && ImGui.IsKeyPressed(ImGuiKey.S, false) && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup);
        if (Glyphs.Button("Save", Glyph.Save, filled: true) || keySave && save.Dirty && !work.ReadOnly) work.WriteSave();
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip(work.ReadOnly ? "The game is open read-only." : "Saves the changes to the file and keeps a backup of the old one.");
        row.Place(Glyphs.Width("Save as...", Glyph.SaveAs));
        ImGui.BeginDisabled(work.ReadOnly);
        if (Glyphs.Button("Save as...", Glyph.SaveAs) && NativeDialogs.PickFile(work.SaveFolder(game), "RPG Maker save", "*.lsd", out string other))
            work.WriteSave(other);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip(work.ReadOnly ? "The game is open read-only." : "Saves over another save file you pick.");
        row.Place(Glyphs.Width("Discard changes", Glyph.Revert));
        ImGui.BeginDisabled(!save.Dirty);
        if (Glyphs.Button("Discard changes", Glyph.Revert)) work.OpenSave(save.Path);
        ImGui.EndDisabled();
        if (save.Dirty)
        {
            const string state = "Unsaved changes";
            row.Place(TextWidth(state));
            ImGui.AlignTextToFramePadding();
            ColoredText(Yellow, state);
        }
        if (work.ReadOnly)
        {
            ImGui.PushTextWrapPos(0f);
            ColoredText(Gray, "The game is open read-only.");
            ImGui.PopTextWrapPos();
        }
        HelpLine("Edit switches and variables in the In save column on the Database tab. Close the game before saving, " +
                 "or it may overwrite this save.");
        EndCard();
    }

    private void DrawParty(Game game, SaveFile save, float width, float height)
    {
        BeginCard("##save_party", width, "Party", height);
        if (_partyFor != (work.SaveVersion, work.TranslationVersion))
        {
            _partyFor = (work.SaveVersion, work.TranslationVersion);
            _place = $"{work.Text!.MapName(save.MapId)} at ({save.X}, {save.Y})";
            _party = string.Join(", ", save.Party.Select(id => $"{id} {ActorName(game, save, id)}".TrimEnd()));
            _steps = save.Steps.ToString();
        }
        if (BeginFacts("##party_facts"))
        {
            FactName("Money", framed: true);
            ImGui.SetNextItemWidth(NumberWidth);
            int gold = save.Gold;
            ImGui.BeginDisabled(work.ReadOnly);
            bool goldTyped = NumberInput("##gold", ref gold, game.Runtime.Note(Measure.Money, gold));
            ImGui.EndDisabled();
            if (goldTyped)
            {
                save.SetGold(gold);
                work.SaveChanged();
            }
            HelpMarker(MostMoney);

            FactName("Stands on");
            float spacing = ImGui.GetStyle().ItemSpacing.X, buttons = ButtonWidth("Show on map") + spacing + ButtonWidth("Route from here");
            bool oneLine = TextWidth(_place) + spacing + buttons <= ImGui.GetContentRegionAvail().X;
            ImGui.PushTextWrapPos(0f);
            ImGui.TextUnformatted(_place);
            ImGui.PopTextWrapPos();
            if (oneLine) ImGui.SameLine();
            if (ImGui.SmallButton("Show on map"))
            {
                work.OpenMap(new MapTarget(save.MapId, save.X, save.Y));
            }
            ImGui.SameLine();
            if (ImGui.SmallButton("Route from here"))
                work.AskExplorer(select: save.MapId, from: save.MapId, show: true);
            if (HelpHovered()) WrappedTooltip("Opens the Explorer with routes starting from the party's map.");
            Fact("Party", _party);
            Fact("Steps walked", _steps);
            EndFacts();
        }
        HelpLine("To move the party, right-click a square in the Editor and pick Move the party here.");
        EndCard();
    }

    private string _place = "", _party = "", _steps = "";
    private static readonly string MostMoney = $"Up to {PlayerLimits.MostInt}.", MostHeld = $"A save holds at most {PlayerLimits.MostByte} of each item.";
    private (int Save, int Translation) _partyFor = (-1, -1);
    private readonly List<int> _actorRows = [], _itemRows = [];
    private (SaveFile?, int, int, int, string) _actorsFor;
    private (SaveFile?, int, int, int, string, bool) _itemsFor;

    private string ActorName(Game game, SaveFile save, int id) =>
        work.Term(save.Actors.TryGetValue(id, out var actor) && actor.Name != null ? actor.Name : game.Database.ActorName(id));

    private Comparison<int>? ActorOrder(Game game, SaveFile save, string column) => column switch
    {
        "No." => (a, b) => a.CompareTo(b),
        "Name" => (a, b) => Natural.Compare(ActorName(game, save, a), ActorName(game, save, b)),
        "Level" => (a, b) => save.Actors[a].Level.CompareTo(save.Actors[b].Level),
        "Skills" => (a, b) => save.Actors[a].Skills.Count.CompareTo(save.Actors[b].Skills.Count),
        _ => null,
    };

    private Comparison<int>? ItemOrder(Game game, SaveFile save, string column) => column switch
    {
        "No." => (a, b) => a.CompareTo(b),
        "Name" => (a, b) => Natural.Compare(work.Term(game.Database.Items[a].Name), work.Term(game.Database.Items[b].Name)),
        "Held" => (a, b) => save.ItemCount(a).CompareTo(save.ItemCount(b)),
        "Description" => (a, b) => Natural.Compare(work.Term(game.Database.Items[a].Description), work.Term(game.Database.Items[b].Description)),
        _ => null,
    };

    private void DrawActors(Game game, SaveFile save, float width, float height)
    {
        BeginCard("##save_actors", width, "Actors", height, set: height > 0f);
        Filter("##actor_filter", ref _actorFilter);
        string filter = _actorFilter.Trim();
        var listed = (save, work.SaveVersion, work.GameVersion, work.TranslationVersion, filter);
        bool fresh = listed != _actorsFor;
        if (fresh)
        {
            _actorsFor = listed;
            _actorRows.Clear();
            foreach (int id in save.Actors.Keys)
                if (filter.Length == 0 || ActorName(game, save, id).Contains(filter, StringComparison.OrdinalIgnoreCase) || id.ToString("0000").Contains(filter, StringComparison.Ordinal))
                    _actorRows.Add(id);
        }
        int widest = save.Actors.Count == 0 ? 0 : save.Actors.Keys.Max();
        if (ImGui.BeginTable(NumberedTable("##actors", widest), 4, Grid | ImGuiTableFlags.ScrollY,
                             new Vector2(0, height > 0f ? ImGui.GetContentRegionAvail().Y : ImGui.GetFrameHeightWithSpacing() * 6f)))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            NumberColumn("No.", widest);
            ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthFixed, Em(16f));
            ControlColumn("Level", NumberWidth);
            ImGui.TableSetupColumn("Skills", ImGuiTableColumnFlags.WidthStretch);
            HeadersRow("save_actors", _actorRows, fresh, column => ActorOrder(game, save, column));
            foreach (int id in _actorRows)
            {
                if (!save.Actors.TryGetValue(id, out var actor)) continue;
                string name = ActorName(game, save, id);
                ImGui.PushID(id);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                TextFitted(id.ToString("0000"));
                ImGui.TableNextColumn();
                TextFitted(name);
                ImGui.TableNextColumn();
                int level = actor.Level;
                ImGui.SetNextItemWidth(-1f);
                ImGui.BeginDisabled(work.ReadOnly);
                bool levelTyped = NumberInput("##level", ref level, game.Runtime.Note(Measure.Level, level));
                ImGui.EndDisabled();
                if (levelTyped)
                {
                    save.SetActorLevel(id, Math.Max(0, level));
                    work.SaveChanged();
                }
                ImGui.TableNextColumn();
                TextFitted(actor.Skills.Count.ToString());
                ImGui.PopID();
            }
            EndGrid();
        }
        EndCard();
    }

    private void DrawItems(Game game, SaveFile save, float width, float height)
    {
        BeginCard("##save_items", width, $"Items ({save.Items.Count} kinds held)", height, set: height > 0f);
        Filter("##item_filter", ref _itemFilter, ImGui.GetStyle().ItemSpacing.X + OptionRow.ControlWidth("Only held", MostHeld));
        ImGui.SameLine();
        ImGui.Checkbox("Only held", ref _onlyHeld);
        HelpMarker(MostHeld);

        string filter = _itemFilter.Trim();
        var listed = (save, work.SaveVersion, work.GameVersion, work.TranslationVersion, filter, _onlyHeld);
        bool fresh = listed != _itemsFor;
        if (fresh)
        {
            _itemsFor = listed;
            _itemRows.Clear();
            foreach (var item in game.Database.Items.Values)
            {
                if (_onlyHeld && save.ItemCount(item.Id) == 0) continue;
                if (filter.Length > 0 && !work.Term(item.Name).Contains(filter, StringComparison.OrdinalIgnoreCase) && !item.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) &&
                    !item.Id.ToString("0000").Contains(filter, StringComparison.Ordinal)) continue;
                _itemRows.Add(item.Id);
            }
        }
        int widest = game.Database.Count(DbSections.Items);
        if (ImGui.BeginTable(NumberedTable("##items", widest), 4, Grid | ImGuiTableFlags.ScrollY,
                             new Vector2(0, height > 0f ? ImGui.GetContentRegionAvail().Y : MathF.Max(160f, ImGui.GetContentRegionAvail().Y - ImGui.GetFrameHeightWithSpacing()))))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            NumberColumn("No.", widest);
            ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthFixed, Em(16f));
            ControlColumn("Held", NumberWidth);
            ImGui.TableSetupColumn("Description", ImGuiTableColumnFlags.WidthStretch);
            HeadersRow("save_items", _itemRows, fresh, column => ItemOrder(game, save, column));
            foreach (int id in _itemRows)
            {
                if (!game.Database.Items.TryGetValue(id, out var item)) continue;
                int count = save.ItemCount(id);
                string name = work.Term(item.Name);
                ImGui.PushID(id);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                TextFitted(item.Id.ToString("0000"));
                ImGui.TableNextColumn();
                TextFitted(name);
                ImGui.TableNextColumn();
                ImGui.SetNextItemWidth(-1f);
                ImGui.BeginDisabled(work.ReadOnly);
                bool heldTyped = NumberInput("##held", ref count, game.Runtime.Note(Measure.Items, count));
                ImGui.EndDisabled();
                if (heldTyped)
                {
                    save.SetItem(item.Id, count);
                    work.SaveChanged();
                }
                ImGui.TableNextColumn();
                TextFitted(Gray, work.Term(item.Description));
                ImGui.PopID();
            }
            EndGrid();
        }
        EndCard();
    }

    private static void Filter(string id, ref string filter, float after = 0f)
    {
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - ClearButtonSize - inner - after);
        InputHint(id, "Filter by name or number", ref filter, 128);
        ImGui.SameLine(0, inner);
        ClearButton("×##clear" + id, "Clear the filter", ref filter);
    }
}
