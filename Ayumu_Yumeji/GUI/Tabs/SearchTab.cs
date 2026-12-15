using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class SearchTab(Workspace work) : ITab
{
    public string Title => "Search";

    private string _query = "";
    private bool _messages = true, _comments = true, _names = true, _events = true;
    private (string Query, bool Messages, bool Comments, bool Names, bool Events, int Game, int Translation) _searched = ("\0", false, false, false, false, -1, -1);
    private List<(TextEntry Entry, string Text)> _results = [];
    private List<(TextEntry Entry, string Text)>? _orderOf;
    private readonly List<int> _order = [];
    private int _found;
    private volatile bool _searching;
    private int _generation;
    private bool _focus = true;
    private int _drawn = -2;

    public void Draw()
    {
        int frame = ImGui.GetFrameCount();
        if (frame != _drawn + 1) _focus = true;
        _drawn = frame;
        var game = work.Game;
        if (game == null)
        {
            ColoredText(Gray, "Open a game on the Game tab first.");
            return;
        }
        if (work.Asks.Take(out SearchAsk asked)) _query = asked.Text;
        var index = work.Index;

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Find");
        ImGui.SameLine();
        const string namesHelp = "Names used in other commands: pictures, sounds, character sets, and names given to actors.";
        float options = OptionRow.ControlWidth("Messages", null) + OptionRow.ControlWidth("Comments", null) +
                        OptionRow.ControlWidth("Names", namesHelp) + OptionRow.ControlWidth("Event names", null) + OptionGap * 4f;
        float room = ImGui.GetContentRegionAvail().X;
        bool oneLine = room - options >= ImGui.GetFontSize() * 16f;
        ImGui.SetNextItemWidth(oneLine ? room - options : Fill);
        if (_focus)
        {
            ImGui.SetKeyboardFocusHere();
            _focus = false;
        }
        InputHint("##query", FittingHint("Text to look for in every map and common event", "Text to look for"), ref _query, 256);
        if (oneLine) ImGui.SameLine(0, OptionGap);
        var row = new OptionRow();
        row.Checkbox("Messages", ref _messages);
        row.Checkbox("Comments", ref _comments);
        row.Checkbox("Names", ref _names, namesHelp);
        row.Checkbox("Event names", ref _events);

        if (index == null)
        {
            ColoredText(Gray, work.IndexBuilding ? "The game's maps are still being read." : "The game's maps could not be read.");
            return;
        }
        var wanted = (_query.Trim(), _messages, _comments, _names, _events, work.GameVersion, work.TranslationVersion);
        if (wanted != _searched && !_searching)
        {
            _searched = wanted;
            Start(game, index, wanted.Item1);
        }

        string query = _searched.Query;
        ColoredText(Gray, query.Length == 0 ? $"{index.CommandTexts} commands carry text."
            : _searching ? "Searching..."
            : _found > _results.Count ? $"{_found} found; {_found - _results.Count} left out. Double-click or press Enter to open one."
            : $"{_found} found. Double-click or press Enter to open one.");
        var results = _results;
        if (!ImGui.BeginTable("##search_results", 3, Grid | ImGuiTableFlags.ScrollY)) return;
        bool fresh = !ReferenceEquals(_orderOf, results);
        if (fresh)
        {
            _orderOf = results;
            _order.Clear();
            for (int i = 0; i < results.Count; i++) _order.Add(i);
        }
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Where", ImGuiTableColumnFlags.WidthFixed, Em(24f));
        ImGui.TableSetupColumn("Kind", ImGuiTableColumnFlags.WidthFixed, Em(5f));
        ImGui.TableSetupColumn("Text", ImGuiTableColumnFlags.WidthStretch);
        HeadersRow("search", _order, fresh, column => ResultOrder(column, results));
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(results.Count);
        while (clipper.Step())
            for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                int at = _order[i];
                var (entry, line) = results[at];
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.PushID(at);
                RowSelectable("##result");
                if ((ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) || EnterOnItem()) work.Open(entry.At);
                ImGui.SameLine(0, 0);
                TextFitted(Where(entry));
                ImGui.PopID();
                ImGui.TableNextColumn();
                var kind = entry.Code == GameIndex.EventName ? CommandKind.Other : CommandText.Kind(entry.Code);
                TextFitted(CommandListView.Color(kind), KindName(entry.Code));
                ImGui.TableNextColumn();
                TextFitted(line);
            }
        clipper.End();
        clipper.Destroy();
        EndGrid();
    }

    private string Where(TextEntry entry) => entry.Code == GameIndex.EventName && !entry.At.InCommonEvent
        ? $"{work.Text!.MapName(entry.At.Map)}  EV{entry.At.Event:0000}"
        : work.Place(entry.At);

    private Comparison<int>? ResultOrder(string column, List<(TextEntry Entry, string Text)> results) => column switch
    {
        "Where" => ByText(results.Count, i => Where(results[i].Entry)),
        "Kind" => ByText(results.Count, i => KindName(results[i].Entry.Code)),
        "Text" => (a, b) => Natural.Compare(results[a].Text, results[b].Text),
        _ => null,
    };

    private static string KindName(int code) => code switch
    {
        GameIndex.EventName => "Event",
        Cmd.ShowMessage or Cmd.MessageLine => "Message",
        Cmd.ShowChoice or Cmd.ChoiceCase => "Choice",
        Cmd.Comment or Cmd.CommentLine => "Comment",
        _ => "Name",
    };

    private void Start(Game game, GameIndex index, string query)
    {
        int generation = ++_generation;
        if (query.Length == 0)
        {
            _results = [];
            _found = 0;
            return;
        }
        _searching = true;
        bool messages = _messages, comments = _comments, names = _names, events = _events;
        int most = work.Settings.SearchResults;
        var text = work.Translation != null ? work.Text : null;
        var snapshot = text != null ? GameSnapshot.Take(game) : null;
        _ = Task.Run(() =>
        {
            var results = new List<(TextEntry, string)>();
            int found = 0;
            try
            {
                byte[] needle = Fold(game.Encoding.GetBytes(query));
                foreach (var part in index.TextParts)
                    foreach (var entry in part.Entries)
                    {
                        bool wanted = entry.Code switch
                        {
                            GameIndex.EventName => events,
                            Cmd.ShowMessage or Cmd.MessageLine or Cmd.ShowChoice or Cmd.ChoiceCase => messages,
                            Cmd.Comment or Cmd.CommentLine => comments,
                            _ => names,
                        };
                        if (!wanted || entry.Length < needle.Length) continue;
                        if (!Contains(part.Of(entry), needle)) continue;
                        found++;
                        if (results.Count < most)
                            results.Add((entry, game.Encoding.GetString(part.Of(entry))));
                    }
                if (text != null && snapshot != null) Translate(results, snapshot, text, generation);
            }
            finally
            {
                if (generation == _generation)
                {
                    _results = results;
                    _found = found;
                }
                _searching = false;
            }
        });
    }

    private void Translate(List<(TextEntry Entry, string Text)> results, GameSnapshot game, CommandText text, int generation)
    {
        Map? map = null;
        (int Map, int Event, int Page) of = (-1, 0, 0);
        EventCommand[]? commands = null;
        string?[] shown = [];
        for (int i = 0; i < results.Count && generation == Volatile.Read(ref _generation); i++)
        {
            var (entry, original) = results[i];
            var at = entry.At;
            if (!CommandText.Translatable(entry.Code)) continue;
            if (of != (at.Map, at.Event, at.Page))
            {
                if (at.Map != of.Map) map = at.Map == 0 ? null : Load(game, at.Map);
                of = (at.Map, at.Event, at.Page);
                commands = at.Map == 0 ? game.Database.CommonEvents.GetValueOrDefault(at.Event)?.Commands
                    : map?.Events.GetValueOrDefault(at.Event)?.Pages.Find(page => page.Number == at.Page)?.Commands;
                shown = commands == null ? [] : text.Translated(commands, at.Map);
            }
            if (commands != null && at.Line >= 0 && at.Line < commands.Length && commands[at.Line].Text(game.Encoding) == original && shown[at.Line] is { } line)
                results[i] = (entry, line);
        }
    }

    private static Map? Load(GameSnapshot game, int id)
    {
        try { return game.LoadMap(id); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException) { return null; }
    }

    private static byte[] Fold(byte[] bytes)
    {
        for (int i = 0; i < bytes.Length; i++)
            if (bytes[i] is >= (byte)'A' and <= (byte)'Z') bytes[i] += 32;
        return bytes;
    }

    private static bool Contains(ReadOnlySpan<byte> text, byte[] needle)
    {
        int last = text.Length - needle.Length;
        for (int i = 0; i <= last; i++)
        {
            int k = 0;
            while (k < needle.Length)
            {
                byte b = text[i + k];
                if (b is >= (byte)'A' and <= (byte)'Z') b += 32;
                if (b != needle[k]) break;
                k++;
            }
            if (k == needle.Length) return true;
        }
        return false;
    }
}
