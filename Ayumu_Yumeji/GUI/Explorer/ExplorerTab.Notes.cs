using System.Numerics;
using System.Text;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private static readonly uint BookmarkColour = Hex(0xF2C94C);

    private ExplorerMarks _marks = new();
    private GameData? _data;
    private bool _notesChanged;
    private double _changedAt;

    private void NotesChanged()
    {
        _notesChanged = true;
        _changedAt = ImGui.GetTime();
    }

    private void WriteMarks(bool force)
    {
        if (!_notesChanged || (!force && ImGui.GetTime() - _changedAt < 0.6)) return;
        WriteMark(ExplorerMarks.NotesFile, _marks.NotesText());
        try { _data?.WriteShared(_marks); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { work.Log.LogWarning($"Could not save the shared notes: {ex.Message}"); }
        _notesChanged = false;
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
        (_noteMap, _bookmarksOf) = (0, default);
    }

    private string _note = "";
    private int _noteMap;

    private bool[] _bookmarked = [];
    private (MapGraph? Graph, int Version) _bookmarksOf;
    private bool _anyBookmark;

    private void MakeBookmarked(MapGraph graph)
    {
        if (_bookmarksOf == (graph, _marks.NotesVersion)) return;
        _bookmarksOf = (graph, _marks.NotesVersion);
        if (_bookmarked.Length != graph.Count) _bookmarked = new bool[graph.Count];
        else Array.Clear(_bookmarked);
        _anyBookmark = false;
        foreach (int map in _marks.Bookmarks)
            if (graph.NodeOf(map) is >= 0 and int node) (_bookmarked[node], _anyBookmark) = (true, true);
    }

    private string NoteShown(MapGraph graph, int node) =>
        work.Settings.ExplorerShowMarks && !IsHidden(node) ? _marks.Note(graph.Ids[node]) : "";

    private void DrawNote(MapGraph graph, int node)
    {
        int map = graph.Ids[node];
        if (_noteMap != map) (_noteMap, _note) = (map, _marks.Note(map));
        bool bookmarked = _marks.IsBookmarked(map);
        if (ImGui.Checkbox("Bookmark", ref bookmarked)) SetBookmark(map, bookmarked);
        if (HelpHovered()) WrappedTooltip(BookmarkHelp);
        ImGui.SeparatorText("Note");
        float tall = ImGui.GetTextLineHeight() * 5f + ImGui.GetStyle().FramePadding.Y * 2f;
        if (!ImGui.InputTextMultiline("##map_note", ref _note, (nuint)(ExplorerMarks.NoteLimit * 4 + 16), new Vector2(Fill, tall))) return;
        _marks.SetNote(map, _note);
        NotesChanged();
    }

    private void SetBookmark(int map, bool on)
    {
        _marks.SetBookmark(map, on);
        NotesChanged();
    }

    private readonly List<(int Node, string Label)> _bookmarkLines = [];
    private readonly List<int> _bookmarkShown = [];
    private string _bookmarkFilter = "";
    private (MapGraph? Graph, int Version, int Hidden) _bookmarkLinesOf;

    private void DrawBookmarks(MapGraph graph)
    {
        if (_bookmarkLinesOf != (graph, _marks.NotesVersion, _namesVersion))
        {
            _bookmarkLinesOf = (graph, _marks.NotesVersion, _namesVersion);
            _bookmarkLines.Clear();
            for (int node = 0; node < graph.Count; node++)
                if (_marks.IsBookmarked(graph.Ids[node])) _bookmarkLines.Add((node, Name(graph, node)));
        }
        if (_bookmarkLines.Count > 0 && Folded($"Bookmarks ({Words.Counted(_bookmarkLines.Count, "map")})", "bookmarks", _bookmarkLines.Count, i => _bookmarkLines[i].Label,
                                               ref _bookmarkFilter, _bookmarkShown))
            Others(graph, _bookmarkLines, "##bookmarks", _bookmarkShown);
    }

    private readonly List<(int Node, string Label)> _debugRoomLines = [];
    private readonly List<int> _debugRoomShown = [];
    private string _debugRoomFilter = "";
    private (MapGraph? Graph, int Version, int Hidden) _debugRoomLinesOf;

    private void DrawDebugRooms(MapGraph graph)
    {
        if (_debugRoomLinesOf != (graph, _marks.NotesVersion, _namesVersion))
        {
            _debugRoomLinesOf = (graph, _marks.NotesVersion, _namesVersion);
            _debugRoomLines.Clear();
            for (int node = 0; node < graph.Count; node++)
                if (_marks.IsDebugRoom(graph.Ids[node])) _debugRoomLines.Add((node, Name(graph, node)));
        }
        if (_debugRoomLines.Count == 0 || !Folded($"Debug rooms ({Words.Counted(_debugRoomLines.Count, "map")})", "debug_rooms", _debugRoomLines.Count,
                                                  i => _debugRoomLines[i].Label, ref _debugRoomFilter, _debugRoomShown))
            return;
        float cross = ImGui.GetFrameHeight(), inner = ImGui.GetStyle().ItemInnerSpacing.X;
        bool clear = ImGui.Button("Remove all");
        int removed = 0;
        foreach (int i in _debugRoomShown)
        {
            var (node, label) = _debugRoomLines[i];
            float wide = ImGui.GetContentRegionAvail().X - cross - inner;
            ImGui.PushID(i);
            ImGui.AlignTextToFramePadding();
            Vector2 at = ImGui.GetCursorScreenPos() + new Vector2(0f, ImGui.GetStyle().FramePadding.Y);
            if (ImGui.Selectable("##debug_room", false, ImGuiSelectableFlags.None, new Vector2(wide, 0f))) Select(graph, node);
            ImGui.GetWindowDrawList().AddText(at, ImGui.GetColorU32(ImGuiCol.Text), Fit(label, wide));
            ImGui.SameLine(0, inner);
            if (GlyphButton("×##remove", cross)) removed = graph.Ids[node];
            if (HelpHovered()) WrappedTooltip("Remove from the list");
            ImGui.PopID();
        }
        if (clear) ClearDebugRooms();
        else if (removed != 0) SetDebugRoom(removed, false);
    }

    private void DrawBookmark(ImDrawListPtr dl, float right, float top, float nodeWide)
    {
        float tall = Math.Clamp(MathF.Round(nodeWide * 0.16f), 6f, 14f), wide = MathF.Ceiling(tall * 0.7f);
        float x = MathF.Round(right) - wide, y = MathF.Round(top) - tall - 2f;
        dl.AddRectFilled(new Vector2(x, y), new Vector2(x + wide, y + tall), BookmarkColour);
        dl.AddTriangleFilled(new Vector2(x, y + tall), new Vector2(x + wide, y + tall), new Vector2(x + wide * 0.5f, y + tall - wide * 0.5f), Ground);
    }
}
