using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class RecordForm(Workspace work)
{
    private Game? _game;
    private Database _db = null!;
    private bool _is2003;

    private readonly ByBytes<SortedDictionary<int, ChunkList>> _arrays = new();
    private readonly ByBytes<ChunkList> _structs = new();
    private readonly ByBytes<string> _texts = new();

    private sealed class ByBytes<T> where T : class
    {
        private readonly ConditionalWeakTable<byte[], Dictionary<(int Offset, int Length), T>> _kept = [];

        public T? Find(ReadOnlyMemory<byte> data) =>
            MemoryMarshal.TryGetArray(data, out var part) && part.Array != null && _kept.TryGetValue(part.Array, out var at)
                && at.TryGetValue((part.Offset, part.Count), out var made) ? made : null;

        public void Put(ReadOnlyMemory<byte> data, T made)
        {
            if (MemoryMarshal.TryGetArray(data, out var part) && part.Array != null)
                _kept.GetOrCreateValue(part.Array)[(part.Offset, part.Count)] = made;
        }
    }
    private const int MostCommandLists = 64;
    private readonly FrameKept<long, CommandListView> _commandLists = new();
    private readonly Dictionary<string, Source> _sources = [];
    private readonly Dictionary<string, List<string>> _assets = [];
    private readonly Dictionary<string, Func<string, Texture?>> _pictures = [];

    private static readonly string[] Ranks = ["A", "B", "C", "D", "E"];

    private sealed class Source
    {
        private readonly Func<int> _count;
        private readonly Func<int, string> _name;
        private string[] _lines = [], _names = [];
        private (int Database, int Translation) _linesFor = (-1, -1);

        public readonly Func<int, string> Line, LineOrNone;

        public Source(Func<int> count, Func<int, string> name)
        {
            (_count, _name) = (count, name);
            Line = i => i >= 0 && i < _lines.Length ? _lines[i] : i >= 0 ? Row(i + 1, "") : "";
            LineOrNone = i => i == 0 ? "(none)" : i <= _lines.Length ? _lines[i - 1] : Row(i, "");
        }

        public int Count => _lines.Length;

        private static string Row(int id, string name) => $"{id:0000}: {name}";

        public string Named(int id) => id >= 1 && id <= _names.Length ? _names[id - 1] : "";

        public Source Made((int Database, int Translation) version)
        {
            if (_linesFor == version) return this;
            _linesFor = version;
            _lines = new string[Math.Max(0, _count())];
            _names = new string[_lines.Length];
            for (int i = 0; i < _lines.Length; i++)
            {
                _names[i] = _name(i + 1);
                _lines[i] = Row(i + 1, _names[i]);
            }
            return this;
        }
    }

    public void Bind(Game game)
    {
        if (!ReferenceEquals(_game, game))
        {
            _game = game;
            _db = game.Database;
            _sources.Clear();
            _assets.Clear();
            _pictures.Clear();
            _commandLists.Clear();
        }
        _is2003 = _db.Is2003;
    }

    private Source SourceOf(string table)
    {
        if (!_sources.TryGetValue(table, out var source))
        {
            var (db, game) = (_db, _game!);
            if (DbSections.Of(table) is { } section)
                source = new Source(() => db.Count(section), id => work.Term(db.Name(section, id)));
            else if (table == "Map")
                source = new Source(() => game.Tree.Maps.Count == 0 ? 0 : game.Tree.Maps.Keys.Max(), id => work.MapName(game.Tree.Name(id)));
            else if (table == "BattleCommand")
            {
                var commands = LcfSchema.Struct("BattleCommands").Field("commands")!;
                SortedDictionary<int, ChunkList> List() => Array(db.Single(DbSections.Battle).Get(commands.Id));
                source = new Source(() => List().Count == 0 ? 0 : List().Keys.Max(),
                                    id => work.Term(List().TryGetValue(id, out var command) ? command.Str(1, db.Encoding) : ""));
            }
            else source = new Source(() => 0, _ => "");
            _sources[table] = source;
        }
        return source.Made((_db.Version, work.TranslationVersion));
    }

    private List<string> Assets(string folder)
    {
        if (!_assets.TryGetValue(folder, out var names))
            _assets[folder] = names = Resources.IsSound(folder) ? _game!.FileNames(folder) : _game!.AssetNames(folder);
        return names;
    }

    private Func<string, Texture?>? Pictures(string folder)
    {
        if (Resources.IsSound(folder)) return null;
        if (!_pictures.TryGetValue(folder, out var picture))
        {
            var (previews, game) = (work.Previews, _game!);
            _pictures[folder] = picture = name => previews.Get(game, folder, name);
        }
        return picture;
    }

    private SortedDictionary<int, ChunkList> Array(ReadOnlyMemory<byte>? data)
    {
        if (data is not { } bytes) return [];
        if (_arrays.Find(bytes) is not { } parsed) _arrays.Put(bytes, parsed = LcfIO.ReadArray(bytes));
        return parsed;
    }

    private ChunkList Struct(ReadOnlyMemory<byte>? data)
    {
        if (data is not { } bytes) return [];
        if (_structs.Find(bytes) is not { } parsed) _structs.Put(bytes, parsed = LcfIO.ReadStruct(bytes));
        return parsed;
    }

    private void Store(ChunkList c, int id, SortedDictionary<int, ChunkList> records)
    {
        byte[] data = LcfIO.ArrayBytes(records);
        c.Set(id, data);
        _arrays.Put(data, records);
    }

    private void Store(ChunkList c, int id, ChunkList nested)
    {
        byte[] data = LcfIO.StructBytes(nested);
        c.Set(id, data);
        _structs.Put(data, nested);
    }

    private string Text(ChunkList c, FieldDef f)
    {
        if (c.Get(f.Id) is not { } data) return f.DefaultText;
        if (_texts.Find(data) is not { } text) _texts.Put(data, text = _db.Encoding.GetString(data.Span));
        return text;
    }

    private static int Add(SortedDictionary<int, ChunkList> records)
    {
        int id = records.Count == 0 ? 1 : records.Keys.Max() + 1;
        records[id] = [];
        return id;
    }

    private static bool Remove(SortedDictionary<int, ChunkList> records, int id)
    {
        if (!records.Remove(id)) return false;
        foreach (int later in records.Keys.Where(key => key > id).ToList())
        {
            records[later - 1] = records[later];
            records.Remove(later);
        }
        return true;
    }

    private (ChunkList Record, FieldDef Field)? _commandsOf;
    private bool _commandsChanged;

    private void ApplyCommands(EventCommand[] list)
    {
        if (_commandsOf is not { } target) return;
        LcfValue.SetCommands(target.Record, target.Field, list);
        _commandsChanged = true;
    }

    public bool DrawCommands(FieldDef f, ChunkList c, long path, float height, bool battle = false)
    {
        long frame = ImGui.GetFrameCount();
        if (!_commandLists.TryGet(path, frame, out var view))
            _commandLists.Add(path, view = new CommandListView { Changed = ApplyCommands }, frame, MostCommandLists);
        view.Battle = battle;
        var data = c.Get(f.Id);
        view.Set(CommandsOf(data), work.Text!, work, 0);
        (_commandsOf, _commandsChanged) = ((c, f), false);
        view.Draw("##commands", work, 0, height);
        _commandsOf = null;
        return _commandsChanged;
    }

    private readonly ByBytes<EventCommand[]> _commandsRead = new();
    private static readonly EventCommand[] NoCommands = [new EventCommand(Cmd.EmptyLine, 0, [], [])];

    private EventCommand[] CommandsOf(ReadOnlyMemory<byte>? data)
    {
        if (data is not { } bytes) return NoCommands;
        if (_commandsRead.Find(bytes) is not { } commands) _commandsRead.Put(bytes, commands = EventCommand.ReadList(bytes));
        return commands;
    }
}
