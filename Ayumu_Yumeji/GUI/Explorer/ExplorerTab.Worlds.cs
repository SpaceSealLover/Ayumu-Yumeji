using System.Numerics;
using System.Text;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private ExplorerMarks _marks = new();
    private bool _worldsChanged, _notesChanged;
    private double _changedAt;

    private void Changed(bool worlds)
    {
        if (worlds) _worldsChanged = true;
        else _notesChanged = true;
        _changedAt = ImGui.GetTime();
        if (worlds && work.Settings.ExplorerArrangement == "worlds" && _graph is { } graph && _x.Length == graph.Count && _placed)
        {
            _glide = ((float[])_x.Clone(), (float[])_y.Clone(), ImGui.GetTime());
            _fit = true;
        }
    }

    private void WriteMarks(bool force)
    {
        if (!_worldsChanged && !_notesChanged) return;
        if (!force && ImGui.GetTime() - _changedAt < 0.6) return;
        if (_worldsChanged) WriteMark(ExplorerMarks.WorldsFile, _marks.WorldsText());
        if (_notesChanged) WriteMark(ExplorerMarks.NotesFile, _marks.NotesText());
        (_worldsChanged, _notesChanged) = (false, false);
    }

    private void WriteMark(string name, string text)
    {
        string path = Path.Combine(_folder, name);
        var log = work.Log;
        _ = Task.Run(() =>
        {
            try
            {
                if (text.Length == 0) File.Delete(path);
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    SafeWrite.Write(path, Encoding.UTF8.GetBytes(text), keep: 0);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log.LogWarning($"Could not save {path}: {ex.Message}");
            }
        });
    }

    private void ForgetMarks()
    {
        WriteMarks(force: true);
        _marks = new ExplorerMarks();
        (_noteMap, _worldDialog, _worldTintOf, _worldRowsOf, _bookmarksOf) = (0, default, default, default, default);
        _worldRows.Clear();
    }

    private uint[] _worldTint = [];
    private (MapGraph? Graph, int Version) _worldTintOf;

    private void MakeWorldTints(MapGraph graph)
    {
        if (_worldTintOf == (graph, _marks.WorldsVersion)) return;
        _worldTintOf = (graph, _marks.WorldsVersion);
        var colours = _marks.Worlds.ToDictionary(world => world.Id, world => Hex(world.Colour));
        if (_worldTint.Length != graph.Count) _worldTint = new uint[graph.Count];
        for (int node = 0; node < graph.Count; node++)
            _worldTint[node] = colours.GetValueOrDefault(_marks.WorldOf(graph.Ids[node]), Apart);
    }

    private int WorldBlock(MapGraph graph, int node)
    {
        int world = _marks.WorldOf(graph.Ids[node]);
        for (int i = 0; i < _marks.Worlds.Count; i++)
            if (_marks.Worlds[i].Id == world) return i;
        return int.MaxValue;
    }

    private (int Kind, int World, int Map) _worldDialog;
    private bool _openWorldDialog;
    private string _worldName = "";

    private void AskWorldName(int kind, int world, int map)
    {
        _worldDialog = (kind, world, map);
        _worldName = kind == 2 ? _marks.World(world)?.Name ?? "" : "";
        _openWorldDialog = true;
    }

    private const string WorldDialog = "New world##explorer_world_dialog";

    private void DrawWorldDialog()
    {
        if (_openWorldDialog)
        {
            _openWorldDialog = false;
            ImGui.OpenPopup(WorldDialog);
        }
        var (kind, world, map) = _worldDialog;
        if (!ImGui.BeginPopup(WorldDialog)) return;
        ImGui.TextUnformatted(kind == 2 ? "Rename world" : "New world");
        if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
        ImGui.SetNextItemWidth(Em(16f));
        InputHint("##world_name", "Name", ref _worldName, ExplorerMarks.NameLimit * 4);
        bool enter = EnterPressed();
        ImGui.BeginDisabled(_worldName.Trim().Length == 0);
        if (Theme.PrimaryButton("OK", DialogButton) || (enter && _worldName.Trim().Length > 0))
        {
            if (kind == 2) _marks.Rename(world, _worldName);
            else
            {
                var made = _marks.AddWorld(_worldName);
                if (map > 0) _marks.Put(map, made.Id);
            }
            Changed(worlds: true);
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        CancelButton();
        ImGui.EndPopup();
    }

    private void WorldMenuItems(int map)
    {
        int now = _marks.WorldOf(map);
        foreach (var world in _marks.Worlds)
        {
            ImGui.PushID(world.Id);
            bool put = ImGui.MenuItem(world.Name, "", world.Id == now);
            ImGui.PopID();
            if (put)
            {
                _marks.Put(map, world.Id);
                Changed(worlds: true);
            }
        }
        if (_marks.Worlds.Count > 0) ImGui.Separator();
        if (ImGui.MenuItem("New world...")) AskWorldName(1, 0, map);
        if (ImGui.MenuItem("Take out of its world", "", false, now != 0))
        {
            _marks.Put(map, 0);
            Changed(worlds: true);
        }
    }

    private void DrawWorldFact(int map)
    {
        FactName("World", framed: true);
        int now = _marks.WorldOf(map);
        ImGui.SetNextItemWidth(Fill);
        if (!ImGui.BeginCombo("##map_world", _marks.World(now)?.Name ?? "None")) return;
        if (ImGui.Selectable("None", now == 0) && now != 0)
        {
            _marks.Put(map, 0);
            Changed(worlds: true);
        }
        foreach (var world in _marks.Worlds)
        {
            ImGui.PushID(world.Id);
            bool picked = ImGui.Selectable(world.Name, world.Id == now);
            ImGui.PopID();
            if (!picked || world.Id == now) continue;
            _marks.Put(map, world.Id);
            Changed(worlds: true);
        }
        ImGui.Separator();
        if (ImGui.Selectable("New world...")) AskWorldName(1, 0, map);
        ImGui.EndCombo();
    }

    private readonly List<(MapWorld World, List<(int Node, string Label)> Maps)> _worldRows = [];
    private (MapGraph? Graph, int Worlds, int Hidden) _worldRowsOf;
    private int _inNoWorld;

    private void ListWorlds(MapGraph graph)
    {
        if (_worldRowsOf == (graph, _marks.WorldsVersion, _namesVersion)) return;
        _worldRowsOf = (graph, _marks.WorldsVersion, _namesVersion);
        _worldRows.Clear();
        foreach (var world in _marks.Worlds) _worldRows.Add((world, []));
        _inNoWorld = 0;
        for (int node = 0; node < graph.Count; node++)
        {
            int world = _marks.WorldOf(graph.Ids[node]);
            int row = world == 0 ? -1 : _worldRows.FindIndex(r => r.World.Id == world);
            if (row >= 0) _worldRows[row].Maps.Add((node, Name(graph, node)));
            else _inNoWorld++;
        }
    }

    private void DrawWorlds(MapGraph graph)
    {
        ListWorlds(graph);
        ImGui.SeparatorText(_worldRows.Count == 0 ? "Worlds" : $"Worlds ({_worldRows.Count})");
        if (_worldRows.Count == 0) Wrapped("Right-click a map and choose Put in world to make one.");
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        for (int i = 0; i < _worldRows.Count; i++)
        {
            var (world, maps) = _worldRows[i];
            ImGui.PushID(world.Id);
            string colour = $"#{world.Colour:X6}";
            if (ColourSquare("##world_colour", ref colour))
            {
                _marks.Recolour(world.Id, Convert.ToInt32(colour[1..], 16));
                Changed(worlds: true);
            }
            ImGui.SameLine(0, inner);
            bool open = ImGui.TreeNodeEx($"{world.Name}  ({Words.Counted(maps.Count, "map")})###world", ImGuiTreeNodeFlags.SpanAvailWidth | ImGuiTreeNodeFlags.NoTreePushOnOpen);
            if (open)
            {
                var row = new OptionRow(ImGui.GetStyle().ItemSpacing.X);
                row.Place(ButtonWidth("Rename..."));
                if (ImGui.Button("Rename...")) AskWorldName(2, world.Id, 0);
                row.Place(ButtonWidth("Delete"));
                if (ImGui.Button("Delete"))
                {
                    _marks.Delete(world.Id);
                    Changed(worlds: true);
                }
                if (HelpHovered()) WrappedTooltip("Deletes the world. Its maps stay in the game.");
                Others(graph, maps, "##world_map");
            }
            ImGui.PopID();
            if (_marks.Worlds.Count != _worldRows.Count) break;
        }
        if (ImGui.Button("New world...")) AskWorldName(1, 0, 0);
    }
}
