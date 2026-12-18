using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MapsTab
{
    private (int X, int Y) _menuTile;

    private void OpenSquareMenu(Map map, (int X, int Y) square, (Vector2 At, Vector2 Pivot)? at)
    {
        var here = EventsAt(map, square).ToList();
        if (here.Find(e => _chosen.Contains(e.Id)) is { } chosen)
        {
            if (!here.Exists(e => e.Id == _selected)) SetSelected(chosen.Id);
        }
        else if (here.Count > 0) Select(here[0].Id);
        (_menuTile, _menuAt) = (square, at);
        ImGui.OpenPopup("##square_menu");
    }

    private void DrawSquareMenu(Game game, Map map)
    {
        if (_menuAt is { } at) ImGui.SetNextWindowPos(at.At, ImGuiCond.Appearing, at.Pivot);
        if (!ImGui.BeginPopup("##square_menu")) return;
        var (x, y) = _menuTile;
        ColoredText(Gray, $"Square ({x}, {y})");
        ImGui.Separator();
        var here = EventsAt(map, _menuTile).ToList();
        bool free = here.Count == 0;
        var onSquare = here.Find(e => e.Id == _selected) ?? here.Find(e => _chosen.Contains(e.Id)) ?? here.FirstOrDefault();
        foreach (var ev in here)
            if (ev != onSquare && ImGui.MenuItem($"Select {EventLabel(ev)}##select{ev.Id}")) Select(ev.Id);

        var clipped = CopiedEvents?.Events ?? [];
        string chosen = onSquare != null && _chosen.Count > 1 ? Words.Counted(_chosen.Count, "event") : "event", copied = clipped.Length > 1 ? Words.Counted(clipped.Length, "event") : "event";
        if (ImGui.MenuItem("New event", "", false, free && !Locked)) NewEvent(map, x, y);
        if (ImGui.MenuItem($"Cut {chosen}###cut_events", "Ctrl+X", false, onSquare != null && !Locked)) CutEvents(map);
        if (ImGui.MenuItem($"Copy {chosen}###copy_events", "Ctrl+C", false, onSquare != null)) CopyEvents(map);
        if (ImGui.MenuItem($"Paste {copied}###paste_events", "Ctrl+V", false, !Locked && MapEdits.Pastes(map, clipped, x, y))) PasteEvents(map, (x, y));
        if (ImGui.MenuItem(clipped.Length > 1 ? "Scatter copies of the copied events...###scatter" : "Scatter copies of the copied event...###scatter", "", false,
                clipped.Length > 0 && !Locked))
            (_scatterAt, _openScatter) = ((x, y), true);
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip(clipped.Length > 1 ? "Places copies of the copied events on random free squares around this one. Each copy is one of them, picked at random."
                : "Places copies of the copied event on random free squares around this one.");
        var templates = Templates();
        if (ImGui.BeginMenu("Place a template", free && templates.Length > 0 && !Locked))
        {
            foreach (string path in templates)
                if (ImGui.MenuItem(Path.GetFileNameWithoutExtension(path))) PlaceTemplate(map, path, x, y);
            ImGui.EndMenu();
        }
        if (onSquare != null)
        {
            if (ImGui.MenuItem("Save the event as a template...")) (_templateOf, _templateName, _openTemplate) = (onSquare.Id, onSquare.Name, true);
            if (work.Settings.Experiment("rare_and_chaser"))
            {
                if (ImGui.MenuItem("Make the event rare...", "", false, !Locked))
                    (_rareOf, _rareVariable, _rareCommons, _openRare) = (onSquare.Id, FreeVariable(game), null, true);
                if (HelpHovered()) WrappedTooltip("The event appears only 1 time in N when the player enters the map.");
                if (ImGui.MenuItem("Make the event a chaser...", "", false, !Locked))
                {
                    _chaserOf = onSquare.Id;
                    _transferTo.Ask(ChaserField, "Chaser sends the player to", map.Id, x, y);
                }
                if (HelpHovered()) WrappedTooltip("The event chases the player and, when it touches them, sends them to a place you pick.");
            }
        }
        if (ImGui.MenuItem($"Delete {chosen}###delete_events", "Del", false, onSquare != null && !Locked)) DeleteEvents(map, Chosen(map));
        if (ImGui.MenuItem("Select all", "Ctrl+A", false, map.Events.Count > 0)) SelectAll(map);
        if (free && Chosen(map) is { Count: > 0 } moving)
        {
            var (dx, dy) = MapEdits.Offset(moving, x, y);
            if (ImGui.MenuItem(moving.Count == 1 ? $"Move EV{moving[0].Id:0000} here###move_here" : $"Move {Words.Counted(moving.Count, "event")} here###move_here", "", false,
                    !Locked && MapEdits.Fits(map, moving, dx, dy)))
                MoveEvents(map, moving, dx, dy);
        }

        ImGui.Separator();
        if (ImGui.MenuItem("Create transfer event...", "", false, free && !Locked))
        {
            _transferFrom = (x, y);
            _transferTo.Ask(TransferField, CommandEdit.Name(Cmd.Teleport), map.Id, x, y, directions: game.Database.Is2003 ? Facings : null);
        }
        if (ImGui.MenuItem("Create transfer events both ways...", "", false, free && !Locked))
        {
            _transferFrom = (x, y);
            _transferTo.Ask(PairField, CommandEdit.Name(Cmd.Teleport), map.Id, x, y, directions: game.Database.Is2003 ? Facings : null);
        }
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip("Makes a transfer event here and a matching one at the destination that leads back.");
        bool edge = x == 0 || y == 0 || x == map.Width - 1 || y == map.Height - 1;
        if (ImGui.MenuItem("Create exits along this edge...", "", false, edge && !Locked))
        {
            _transferFrom = (x, y);
            _transferTo.Ask(EdgeField, "Exits along the edge", map.Id, x, y);
        }
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip("Fills this edge with transfer events to another map, and that map's facing edge with ones back. Pick where this square leads; the rest of the edge follows.");

        ImGui.Separator();
        foreach (var link in _links.Where(l => l.X == x && l.Y == y).DistinctBy(l => (l.ToMap, l.ToX, l.ToY)))
            if (ImGui.MenuItem($"Go to {work.Text!.MapName(link.ToMap)} ({link.ToX}, {link.ToY})"))
                work.Asks.Put(new MapTarget(link.ToMap, link.ToX, link.ToY));
        if (ImGui.MenuItem("Copy coordinates")) ImGui.SetClipboardText($"{map.Id}, {x}, {y}");
        if (ImGui.MenuItem("Set player starting position", "", false, game.Tree.StartOf(0) != (map.Id, x, y) && !Locked)) work.SetStart(0, map.Id, x, y);
        if (ImGui.MenuItem("Set vehicle starting position...", "", false, !Locked)) (_vehicleAt, _openVehicle) = ((x, y), true);
        if (ImGui.MenuItem("Play from here")) work.Play((map.Id, x, y), testMode: false);
        if (ImGui.MenuItem("Play from here in test mode")) work.Play((map.Id, x, y), testMode: true);

        if (work.Save is { } save)
        {
            ImGui.Separator();
            if (ImGui.MenuItem("Move the party here", "", false, !Locked))
            {
                save.MoveParty(map.Id, x, y, map.Width, map.Height);
                work.SaveChanged();
                work.Log.Log($"Moved the party to map {map.Id:0000} ({x}, {y}) in the open save. Save it on the Save tab to keep this.");
            }
            if (HelpHovered()) WrappedTooltip("Changes where the open save starts. If the save was made during an event, that event is lost.");
            if (IsYume2kki && ImGui.MenuItem("Set the phone shortcut here", "", false, !Locked))
            {
                var shortcut = work.Profile.ShortcutVariables;
                save.SetVariable(shortcut.Map, map.Id);
                save.SetVariable(shortcut.X, x);
                save.SetVariable(shortcut.Y, y);
                work.SaveChanged();
                work.Log.Log($"The phone in Urotsuki's Dream Apartments leads to map {map.Id:0000} at ({x}, {y}) in the open save.");
            }
        }

        ImGui.Separator();
        if (ImGui.MenuItem("Save the map as a picture..."))
            ExportPicture(game, map);
        ExplorerMenu(map.Id, game.MapFiles.ContainsKey(map.Id));
        ImGui.EndPopup();
    }

    private readonly PlacePicker _transferTo = new();
    private const uint TransferField = 1, PairField = 2, EdgeField = 3, ChaserField = 4;
    private int _templateOf, _rareOf, _chaserOf, _rareChance = 20, _rareVariable = 1;
    private (int Variable, int[] All, int[] Here)? _rareCommons;
    private bool _rareHereOnly = true;
    private string _templateName = "";
    private bool _openTemplate, _openRare;
    private (int X, int Y) _transferFrom, _vehicleAt;
    private bool _openVehicle;
    private int _vehicle;
    private static readonly string[]? Facings = Array.Find(CommandForms.Of(Cmd.Teleport)?.Params ?? [], static param => param.Kind == ParamKind.Options)?.Choices;

    private (int X, int Y) _scatterAt;
    private bool _openScatter;
    private int _scatterCopies = 10, _scatterWithin = 5;

    private int[] RareCommonEvents(Game game, Map map)
    {
        var db = game.Database;
        if (_rareCommons is not { } commons || commons.Variable != _rareVariable)
        {
            var run = MapEdits.CommonEventsRunOn(db, map, work.Index?.BattleCalls ?? []);
            var all = MapEdits.CommonEventsToClear(db, map.Id, _rareVariable);
            _rareCommons = commons = (_rareVariable, all, run == null ? all : MapEdits.CommonEventsToClear(db, map.Id, _rareVariable, run));
        }
        if (commons.All.Length == 0) return commons.All;
        ImGui.Spacing();
        if (commons.Here.Length < commons.All.Length) ImGui.Checkbox("Only common events that can run on this map", ref _rareHereOnly);
        int[] changing = _rareHereOnly ? commons.Here : commons.All;
        if (changing.Length == 0)
        {
            ImGui.TextDisabled("No common events will change.");
            return changing;
        }
        ImGui.TextDisabled("Common events that will change:");
        ImGui.BeginChild("##rare_commons", new Vector2(Em(24f), MathF.Min(changing.Length, 8) * ImGui.GetTextLineHeightWithSpacing()));
        foreach (int id in changing) TextSlot(Gray, $"{id:0000} {work.Term(db.CommonEvents[id].Name)}", Em(22f));
        ImGui.EndChild();
        return changing;
    }

    private void DrawSquareDialogs(Game game, Map map)
    {
        if (_openScatter)
        {
            _openScatter = false;
            ImGui.OpenPopup("Scatter copies");
        }
        if (BeginDialog("Scatter copies"))
        {
            float label = LabelWidth("Copies", "Max distance in squares");
            FormLabel("Copies", label);
            ImGui.SetNextItemWidth(NumberWidth);
            if (ImGui.InputInt("##scatter_copies", ref _scatterCopies, 0, 0)) _scatterCopies = Math.Clamp(_scatterCopies, 1, map.Width * map.Height);
            FormLabel("Max distance in squares", label);
            ImGui.SetNextItemWidth(NumberWidth);
            if (ImGui.InputInt("##scatter_within", ref _scatterWithin, 0, 0)) _scatterWithin = Math.Clamp(_scatterWithin, 1, Math.Max(map.Width, map.Height));
            ImGui.Spacing();
            if (Theme.PrimaryButton("OK", DialogButton) || EnterInBox())
            {
                Scatter(map, _scatterAt.X, _scatterAt.Y, _scatterCopies, _scatterWithin);
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            CancelButton();
            ImGui.EndPopup();
        }

        _transferTo.Draw(game, work);
        if (_transferTo.Took(TransferField, out int toMap, out int toX, out int toY))
            NewTransferEvent(game, map, _transferFrom.X, _transferFrom.Y, toMap, toX, toY, _transferTo.Direction);
        if (_transferTo.Took(PairField, out toMap, out toX, out toY))
            NewTransferPair(game, map, _transferFrom.X, _transferFrom.Y, toMap, toX, toY, _transferTo.Direction);
        if (_transferTo.Took(EdgeField, out toMap, out toX, out toY))
            NewEdgeExits(game, map, _transferFrom.X, _transferFrom.Y, toMap, toX, toY);
        if (_transferTo.Took(ChaserField, out toMap, out toX, out toY) && map.Events.TryGetValue(_chaserOf, out var chaser))
            MakeChaser(game, map, chaser, toMap, toX, toY);

        if (_openTemplate)
        {
            _openTemplate = false;
            ImGui.OpenPopup("Save as template");
        }
        if (BeginDialog("Save as template"))
        {
            FormLabel("Name", LabelWidth("Name"));
            ImGui.SetNextItemWidth(Em(16f));
            if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
            InputHint("##template_name", "", ref _templateName, 64);
            string name = string.Concat(_templateName.Trim().Split(Path.GetInvalidFileNameChars()));
            ImGui.Spacing();
            ImGui.BeginDisabled(name.Length == 0);
            if ((Theme.PrimaryButton("OK", DialogButton) || name.Length > 0 && EnterInBox()) && map.Events.TryGetValue(_templateOf, out var source))
            {
                SaveTemplate(map, source, name);
                ImGui.CloseCurrentPopup();
            }
            ImGui.EndDisabled();
            ImGui.SameLine();
            CancelButton();
            ImGui.EndPopup();
        }

        if (_openRare)
        {
            _openRare = false;
            ImGui.OpenPopup("Make the event rare");
        }
        if (BeginDialog("Make the event rare"))
        {
            float label = LabelWidth("Appears 1 time in", "Variable for the roll");
            FormLabel("Appears 1 time in", label);
            ImGui.SetNextItemWidth(NumberWidth);
            if (NumberInput("##rare_chance", ref _rareChance, game.Runtime.Note(Measure.Variable, _rareChance))) _rareChance = Math.Max(2, _rareChance);
            FormLabel("Variable for the roll", label);
            ImGui.SetNextItemWidth(NumberWidth);
            if (ImGui.InputInt("##rare_variable", ref _rareVariable, 0, 0)) _rareVariable = Math.Clamp(_rareVariable, 1, FileLimits.Names);
            ImGui.SameLine();
            TextSlot(Gray, work.Term(game.Database.VariableName(_rareVariable)) is { Length: > 0 } named ? named : "(no name)", Em(16f));
            var changing = RareCommonEvents(game, map);
            ImGui.Spacing();
            if ((Theme.PrimaryButton("OK", DialogButton) || EnterInBox()) && map.Events.TryGetValue(_rareOf, out var rare))
            {
                MakeRare(game, map, rare, _rareChance, _rareVariable, changing);
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            CancelButton();
            ImGui.EndPopup();
        }

        if (_openVehicle)
        {
            _openVehicle = false;
            ImGui.OpenPopup("Set vehicle starting position");
        }
        if (!BeginDialog("Set vehicle starting position")) return;
        FormLabel("Vehicle", LabelWidth("Vehicle"));
        bool taken = false;
        for (int i = 0; i < MapTree.VehicleNames.Length; i++)
        {
            if (i > 0) ImGui.SameLine(0, Em(1.2f));
            if (ImGui.RadioButton(MapTree.VehicleNames[i], _vehicle == i)) _vehicle = i;
            taken |= ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
        }
        ImGui.Spacing();
        bool enter = EnterKey() && ImGui.IsWindowFocused();
        bool ok = Theme.PrimaryButton("OK", DialogButton);
        ImGui.SameLine();
        bool cancel = ImGui.Button("Cancel", DialogButton) || EscapePressed();
        if (ok || taken || (enter && !cancel))
        {
            work.SetStart(_vehicle + 1, map.Id, _vehicleAt.X, _vehicleAt.Y);
            ImGui.CloseCurrentPopup();
        }
        else if (cancel) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    private void ExportPicture(Game game, Map map)
    {
        if (!NativeDialogs.SavePngFile(null, $"Map{map.Id:0000}.png", out string path)) return;
        var pages = work.Pages;
        var log = work.Log;
        _ = Task.Run(() =>
        {
            try
            {
                var picture = MapPicture.Render(game, map, pages);
                PngWriter.Save(path, picture.Pixels, picture.Width, picture.Height);
                log.Log($"Saved map {map.Id:0000} as {path} ({picture.Width} x {picture.Height}).");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or OutOfMemoryException)
            {
                log.LogError($"Could not save the picture: {ex.Message}");
            }
        });
    }
}
