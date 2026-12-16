using System.Globalization;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed class ExplorerMarks
{
    public const string NotesFile = "notes.txt", CenterFile = "center.txt", ArrangementFile = "arrangement.txt";
    private const string NotesHead = "Ayumu Yumeji Explorer notes 1", ArrangementHead = "Ayumu Yumeji Explorer arrangement 1";
    public const int NoteLimit = 4000;

    private readonly Dictionary<int, string> _notes = [];
    private readonly HashSet<int> _bookmarks = [], _debugRooms = [];

    public IReadOnlyDictionary<int, string> Notes => _notes;
    public IReadOnlyCollection<int> Bookmarks => _bookmarks;
    public IReadOnlyCollection<int> DebugRooms => _debugRooms;
    public int NotesVersion { get; private set; }
    public int DebugRoomsVersion { get; private set; }

    public string Note(int map) => _notes.GetValueOrDefault(map, "");

    public bool IsBookmarked(int map) => _bookmarks.Contains(map);

    public bool IsDebugRoom(int map) => _debugRooms.Contains(map);

    public void SetNote(int map, string text)
    {
        text = text.Length > NoteLimit ? text[..NoteLimit] : text;
        if (text.Length == 0 ? !_notes.Remove(map) : _notes.TryGetValue(map, out string? was) && was == text) return;
        if (text.Length > 0) _notes[map] = text;
        NotesVersion++;
    }

    public void SetBookmark(int map, bool on)
    {
        if (on ? !_bookmarks.Add(map) : !_bookmarks.Remove(map)) return;
        NotesVersion++;
    }

    public void SetDebugRoom(int map, bool on)
    {
        if (on ? !_debugRooms.Add(map) : !_debugRooms.Remove(map)) return;
        (NotesVersion, DebugRoomsVersion) = (NotesVersion + 1, DebugRoomsVersion + 1);
    }

    public void ClearDebugRooms()
    {
        if (_debugRooms.Count == 0) return;
        _debugRooms.Clear();
        (NotesVersion, DebugRoomsVersion) = (NotesVersion + 1, DebugRoomsVersion + 1);
    }

    public void Replace(IReadOnlyDictionary<int, string> notes, IEnumerable<int> debugRooms)
    {
        _notes.Clear();
        foreach (var (map, note) in notes)
            if (map > 0 && note.Length > 0) _notes[map] = note.Length > NoteLimit ? note[..NoteLimit] : note;
        _debugRooms.Clear();
        _debugRooms.UnionWith(debugRooms.Where(map => map > 0));
        (NotesVersion, DebugRoomsVersion) = (NotesVersion + 1, DebugRoomsVersion + 1);
    }

    public string NotesText()
    {
        var text = new StringBuilder(NotesHead).Append('\n');
        foreach (int map in _bookmarks.Order()) text.Append(CultureInfo.InvariantCulture, $"B {map}\n");
        foreach (int map in _debugRooms.Order()) text.Append(CultureInfo.InvariantCulture, $"D {map}\n");
        foreach (var (map, note) in _notes.OrderBy(entry => entry.Key))
            text.Append(CultureInfo.InvariantCulture, $"N {map} ").Append(note.Replace("\\", "\\\\").Replace("\r", "").Replace("\n", "\\n")).Append('\n');
        return text.ToString();
    }

    private static string Unescape(string text)
    {
        if (!text.Contains('\\')) return text;
        var plain = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
            if (text[i] == '\\' && i + 1 < text.Length) plain.Append(text[++i] == 'n' ? '\n' : text[i]);
            else plain.Append(text[i]);
        return plain.ToString();
    }

    public static ExplorerMarks Read(string folder)
    {
        var marks = new ExplorerMarks();
        marks.ReadNotes(Lines(Path.Combine(folder, NotesFile), NotesHead));
        return marks;
    }

    public static string CenterText(int map) => map.ToString(CultureInfo.InvariantCulture) + "\n";

    public static int ReadCenter(string folder)
    {
        string path = Path.Combine(folder, CenterFile);
        try { return File.Exists(path) && int.TryParse(File.ReadAllText(path).Trim(), out int map) && map > 0 ? map : 0; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return 0; }
    }

    public static string ArrangementText(MapGraph graph, float[] x, float[] y)
    {
        var text = new StringBuilder(ArrangementHead).Append('\n');
        for (int node = 0; node < graph.Count; node++)
            text.Append(CultureInfo.InvariantCulture, $"{graph.Ids[node]} {x[node]:0.##} {y[node]:0.##} {(graph.Groups[node] >= 0 ? 1 : 0)}\n");
        return text.ToString();
    }

    public static Dictionary<int, (float X, float Y, bool Linked)>? ReadArrangement(string folder)
    {
        var places = new Dictionary<int, (float, float, bool)>();
        foreach (string line in Lines(Path.Combine(folder, ArrangementFile), ArrangementHead))
        {
            string[] parts = line.Split(' ');
            if (parts.Length == 4 && int.TryParse(parts[0], out int map) &&
                float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) &&
                float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float y) && float.IsFinite(x) && float.IsFinite(y))
                places[map] = (x, y, parts[3] == "1");
        }
        return places.Count > 0 ? places : null;
    }

    private static string[] Lines(string path, string head)
    {
        try
        {
            if (!File.Exists(path)) return [];
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            return lines.Length > 0 && lines[0] == head ? lines[1..] : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    private void ReadNotes(string[] lines)
    {
        foreach (string line in lines)
        {
            string[] part = line.Split(' ', 3);
            if (part.Length >= 2 && part[0] == "B" && int.TryParse(part[1], out int bookmarked) && bookmarked > 0) _bookmarks.Add(bookmarked);
            else if (part.Length >= 2 && part[0] == "D" && int.TryParse(part[1], out int debugRoom) && debugRoom > 0) _debugRooms.Add(debugRoom);
            else if (part.Length == 3 && part[0] == "N" && int.TryParse(part[1], out int map) && map > 0 && Unescape(part[2]) is { Length: > 0 } note)
                _notes[map] = note.Length > NoteLimit ? note[..NoteLimit] : note;
        }
    }
}
