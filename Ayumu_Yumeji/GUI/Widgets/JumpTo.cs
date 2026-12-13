using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

namespace Ayumu_Yumeji.GUI;

using Ayumu_Yumeji.Lcf;

internal sealed class JumpTo
{
    private const string Popup = "##jump_to";
    private const int Lines = 14;

    private readonly record struct Place(string Label, string Original, string Kind, int Map, int Id, string? Section);

    private static readonly (DbSection Section, string Kind)[] Records =
    [
        (DbSections.Actors, "Actor"), (DbSections.Classes, "Class"), (DbSections.Skills, "Skill"), (DbSections.Items, "Item"),
        (DbSections.Enemies, "Enemy"), (DbSections.Troops, "Troop"), (DbSections.Elements, "Element"), (DbSections.States, "State"),
        (DbSections.Animations, "Animation"), (DbSections.BattlerAnimations, "Battler animation"), (DbSections.Terrain, "Terrain"),
        (DbSections.Tilesets, "Tileset"),
    ];

    private readonly List<Place> _places = [], _events = [];
    private readonly List<Place> _found = [];
    private (Game? Game, int Version, GameIndex? Index, int Translation) _madeFor;
    private string _query = "", _applied = "\0";
    private int _picked;
    private bool _scroll;

    public void Draw(Workspace work)
    {
        if (work.Game is not { } game) return;
        if (ImGui.GetIO().KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.P, false) && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel))
        {
            (_query, _applied, _picked) = ("", "\0", 0);
            ImGui.OpenPopup(Popup);
        }
        var viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(viewport.WorkPos + new Vector2(viewport.WorkSize.X * 0.5f, Em(3f)), ImGuiCond.Appearing, new Vector2(0.5f, 0f));
        ImGui.SetNextWindowSize(new Vector2(MathF.Min(Em(48f), viewport.WorkSize.X - Em(2f)), 0f));
        if (!ImGui.BeginPopup(Popup, ImGuiWindowFlags.NoNav)) return;

        Make(game, work);
        if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
        ImGui.SetNextItemWidth(-1f);
        InputHint("##jump_query", "Go to a map, event, common event, switch, variable, or record", ref _query, 256);
        if (_query != _applied) Find();

        int count = _found.Count;
        if (ImGui.IsKeyPressed(ImGuiKey.DownArrow)) (_picked, _scroll) = (Math.Min(count - 1, _picked + 1), true);
        if (ImGui.IsKeyPressed(ImGuiKey.UpArrow)) (_picked, _scroll) = (Math.Max(0, _picked - 1), true);
        int page = Math.Min(count, Lines);
        if (ImGui.IsKeyPressed(ImGuiKey.PageDown)) (_picked, _scroll) = (Math.Max(0, Math.Min(count - 1, _picked + page)), true);
        if (ImGui.IsKeyPressed(ImGuiKey.PageUp)) (_picked, _scroll) = (Math.Max(0, _picked - page), true);
        if (ImGui.IsKeyPressed(ImGuiKey.Home, false)) (_picked, _scroll) = (0, true);
        if (ImGui.IsKeyPressed(ImGuiKey.End, false)) (_picked, _scroll) = (Math.Max(0, count - 1), true);
        bool go = count > 0 && (ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false));

        var style = ImGui.GetStyle();
        float line = ImGui.GetTextLineHeightWithSpacing();
        ImGui.BeginChild("##jump_found", new Vector2(0f, line * Math.Clamp(count, 1, Lines) + style.WindowPadding.Y * 2f - style.ItemSpacing.Y), ImGuiChildFlags.Borders);
        if (count == 0) ColoredText(Gray, "Nothing matches.");
        float right = ImGui.GetContentRegionAvail().X;
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(count, line);
        while (clipper.Step())
            for (int row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
            {
                var place = _found[row];
                ImGui.PushID(row);
                if (ImGui.Selectable("##place", row == _picked)) (_picked, go) = (row, true);
                if (_scroll && row == _picked) ImGui.SetScrollHereY();
                ImGui.SameLine(0, 0);
                float kind = TextWidth(place.Kind);
                ImGui.TextUnformatted(Fit(place.Label, right - kind - style.ItemSpacing.X * 2f));
                ImGui.SameLine(right - kind);
                ColoredText(Gray, place.Kind);
                ImGui.PopID();
            }
        clipper.End();
        clipper.Destroy();
        _scroll = false;
        ImGui.EndChild();

        if (go && _picked < count)
        {
            Go(work, _found[_picked]);
            ImGui.CloseCurrentPopup();
        }
        else if (EscapePressed()) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    private void Make(Game game, Workspace work)
    {
        var made = (game, work.GameVersion, work.Index, work.TranslationVersion);
        if (_madeFor == made) return;
        (_madeFor, _applied) = (made, "\0");
        _places.Clear();
        _events.Clear();
        foreach (var info in game.Tree.Maps.Values)
            if (info.Type == 1) _places.Add(new Place(MapsTab.NodeLabel(work, info), info.Name, "Map", info.Id, 0, null));
        var db = game.Database;
        foreach (var (id, common) in db.CommonEvents) _places.Add(new Place(work.Label(id, common.Name), common.Name, "Common event", 0, id, DbSections.CommonEvents.Key));
        for (int id = 1; id < db.SwitchNames.Length; id++) _places.Add(new Place(work.Label(id, db.SwitchNames[id]), db.SwitchNames[id], "Switch", 0, id, DbSections.Switches.Key));
        for (int id = 1; id < db.VariableNames.Length; id++) _places.Add(new Place(work.Label(id, db.VariableNames[id]), db.VariableNames[id], "Variable", 0, id, DbSections.Variables.Key));
        foreach (var (section, kind) in Records)
            foreach (int id in db.Table(section).Keys) _places.Add(new Place(work.Label(id, db.Name(section, id)), db.Name(section, id), kind, 0, id, section.Key));
        if (work.Index is not { } index) return;
        var maps = new Dictionary<int, string>();
        foreach (var part in index.TextParts)
            foreach (var entry in part.Entries)
            {
                if (entry.Code != GameIndex.EventName || entry.At.InCommonEvent || entry.Length == 0) continue;
                var name = part.Of(entry);
                if (name.Length == 6 && name[0] == (byte)'E' && name[1] == (byte)'V' && Digits(name[2..])) continue;
                if (!maps.TryGetValue(entry.At.Map, out string? map))
                    maps[entry.At.Map] = map = game.Tree.Maps.TryGetValue(entry.At.Map, out var info) ? MapsTab.NodeLabel(work, info) : entry.At.Map.ToString("0000");
                _events.Add(new Place($"{map}  EV{entry.At.Event:0000} {game.Encoding.GetString(name)}", game.Tree.Name(entry.At.Map), "Event", entry.At.Map, entry.At.Event, null));
            }
    }

    private static bool Digits(ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes)
            if (b is < (byte)'0' or > (byte)'9') return false;
        return true;
    }

    private void Find()
    {
        _applied = _query;
        (_picked, _scroll) = (0, true);
        _found.Clear();
        string[] words = _query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool Holds(Place place)
        {
            foreach (string word in words)
                if (!place.Label.Contains(word, StringComparison.OrdinalIgnoreCase) && !place.Original.Contains(word, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }
        foreach (var place in _places)
            if (Holds(place)) _found.Add(place);
        if (words.Length > 0)
            foreach (var place in _events)
                if (Holds(place)) _found.Add(place);
        if (words.Length == 1 && int.TryParse(words[0], out int number))
        {
            var first = _found.Where(p => (p.Kind == "Map" ? p.Map : p.Id) == number).ToList();
            _found.RemoveAll(p => (p.Kind == "Map" ? p.Map : p.Id) == number);
            _found.InsertRange(0, first);
        }
    }

    private static void Go(Workspace work, Place place)
    {
        switch (place.Kind)
        {
            case "Map":
                work.OpenMap(new MapTarget(place.Map, -1, -1));
                break;
            case "Event":
                work.OpenMap(new MapTarget(place.Map, -1, -1, place.Id));
                break;
            default:
                if (DbSections.All.FirstOrDefault(section => section.Key == place.Section) is { } section) work.OpenRecord(section, place.Id);
                break;
        }
    }
}
