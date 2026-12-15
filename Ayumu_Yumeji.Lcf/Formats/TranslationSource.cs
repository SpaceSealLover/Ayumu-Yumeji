using System.Text;

namespace Ayumu_Yumeji.Lcf;

internal sealed record SourceEntry(string Context, IReadOnlyList<string> Info, IReadOnlyList<string> Lines);

public sealed class TranslationSource
{
    private const int LinesPerMessage = 4;
    private const string DefaultTerm = "default_term";
    private static readonly (DbSection Section, string[] Keys)[] BeforeTerms =
    [
        (DbSections.Actors, ["name", "title", "skill_name"]),
        (DbSections.Skills, ["name", "description", "using_message1", "using_message2"]),
        (DbSections.Items, ["name", "description"]),
        (DbSections.Enemies, ["name"]),
        (DbSections.States, ["name", "message_actor", "message_enemy", "message_already", "message_affected", "message_recovery"]),
    ];

    private readonly GameSnapshot _game;
    private readonly List<SourceEntry> _database = [], _common, _battle, _tree;

    private TranslationSource(Game game)
    {
        _game = GameSnapshot.Take(game);
        var db = game.Database;
        foreach (var (section, keys) in BeforeTerms) AddRecords(db, section, keys);
        AddTerms(db);
        AddRecords(db, DbSections.Classes, ["name"]);
        var common = new EventScan(db.Encoding);
        foreach (var ce in db.CommonEvents.Values) common.Add(ce.Id, ce.Commands, line => $"ID {ce.Id}, Line {line}");
        var battle = new EventScan(db.Encoding);
        foreach (var (troop, record) in db.Table(DbSections.Troops))
            foreach (var (page, chunks) in LcfIO.ReadItems(record.Get(0x0B)))
                battle.Add(troop, EventCommand.ReadList(chunks.Get(0x0C)), line => $"ID {troop}, Page {page}, Line {line}");
        (_common, _battle) = (common.Finish(), battle.Finish());
        _tree = [.. _game.Tree.Maps.Keys.Order().Select((id, at) => (Node: _game.Tree.Maps[id], At: at)).Where(map => map.Node.Type == 1)
                    .Select(map => new SourceEntry("", [$"ID {map.At + 1}"], [map.Node.Name]))];
    }

    public static TranslationSource Take(Game game) => new(game);

    private void AddRecords(Database db, DbSection section, string[] keys)
    {
        var fields = LcfSchema.Struct(section.Struct);
        foreach (var (id, record) in db.Table(section))
            foreach (string key in keys)
                if (record.Str(fields.Field(key)!.Id, db.Encoding) is { Length: > 0 } value)
                    _database.Add(new SourceEntry($"{section.Key}.{key}", [$"ID {id}"], [value]));
    }

    private void AddTerms(Database db)
    {
        var terms = db.Single(DbSections.Terms);
        foreach (var field in LcfSchema.Struct(DbSections.Terms.Struct).Fields.Where(f => f.Kind == FieldKind.Text).OrderBy(f => f.Id))
        {
            string value = terms.Get(field.Id) == null && DefaultsToTerm(field) ? DefaultTerm : terms.Str(field.Id, db.Encoding);
            if (value.Length > 0) _database.Add(new SourceEntry($"{DbSections.Terms.Key}.{field.Key}", [], [value]));
        }
    }

    private static bool DefaultsToTerm(FieldDef field) =>
        field.Key.StartsWith("easyrpg_", StringComparison.Ordinal) && field.Key != "easyrpg_battle2k3_special_combat_back";

    public List<PoFile> Build(CancellationToken cancel, Action<int, int>? progress = null)
    {
        var files = new List<PoFile>
        {
            PoFile.Fresh(Translation.DatabaseFile, Group(_database)),
            PoFile.Fresh(Translation.CommonFile, Group(_common)),
            PoFile.Fresh(Translation.BattleFile, Group(_battle)),
        };
        var tree = PoFile.Fresh(Translation.TreeFile, Group(_tree));
        if (tree.Entries.Count > 0) files.Add(tree);
        var ids = _game.MapFiles.Keys.Order().ToList();
        var maps = new PoFile?[ids.Count];
        int done = 0;
        Parallel.For(0, ids.Count, new ParallelOptions { CancellationToken = cancel, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, i =>
        {
            maps[i] = Map(ids[i]);
            progress?.Invoke(Interlocked.Increment(ref done), ids.Count);
        });
        files.AddRange(maps.OfType<PoFile>());
        return files;
    }

    private PoFile? Map(int id)
    {
        Map map;
        try { map = _game.LoadMap(id); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { return null; }
        var scan = new EventScan(_game.Encoding);
        foreach (var ev in map.Events.Values)
            foreach (var page in ev.Pages)
                scan.Add(ev.Id, page.Commands, line => $"ID {ev.Id}, Page {page.Number}, Line {line}, Pos ({ev.X},{ev.Y})");
        var entries = Group(scan.Finish());
        return entries.Count == 0 ? null : PoFile.Fresh(Translation.MapFile(id), entries);
    }

    private static List<PoEntry> Group(IEnumerable<SourceEntry> entries)
    {
        var order = new List<PoEntry>();
        var seen = new Dictionary<(string Context, string Text), PoEntry>();
        foreach (var source in entries)
        {
            if (source.Lines.All(line => line.Length == 0)) continue;
            var key = (source.Context, string.Join('\n', source.Lines));
            if (!seen.TryGetValue(key, out var entry))
            {
                seen[key] = entry = PoEntry.Fresh(source.Context.Length == 0 ? null : source.Context, key.Item2, []);
                order.Add(entry);
            }
            entry.Notes.AddRange(source.Info);
        }
        return order;
    }

    private sealed class EventScan(Encoding encoding)
    {
        private readonly List<SourceEntry> _entries = [];
        private readonly List<string> _lines = [], _info = [];
        private string _context = "";
        private int _owner, _line, _indent;

        public void Add(int owner, EventCommand[] commands, Func<int, string> place)
        {
            for (int index = 0; index < commands.Length; index++)
            {
                var command = commands[index];
                int line = index + 1;
                if (_owner != owner || _line != line - 1 || _indent != command.Indent) Flush();
                Visit(command, commands, line, place);
                (_owner, _line, _indent) = (owner, line, command.Indent);
            }
        }

        public List<SourceEntry> Finish()
        {
            Flush();
            return _entries;
        }

        private void Visit(EventCommand command, EventCommand[] commands, int line, Func<int, string> place)
        {
            string text = command.Text(encoding);
            switch (command.Code)
            {
                case Cmd.ShowMessage:
                    Flush();
                    _info.Add(place(line));
                    _lines.Add(Plain(text));
                    break;
                case Cmd.MessageLine:
                    _lines.Add(Plain(text));
                    break;
                case Cmd.ShowChoice:
                    Choice(commands, line, place(line));
                    break;
                case Cmd.HeroName:
                    Single(place(line), $"ChangeHeroName (Actor {command.Arg(0)})", [Plain(text)], "actors.name");
                    break;
                case Cmd.HeroTitle:
                    Single(place(line), $"ChangeHeroTitle (Actor {command.Arg(0)})", [Plain(text)], "actors.title");
                    break;
                case Cmd.Branch when command.Arg(0) == 5 && command.Arg(2) == 1:
                    Single(place(line), $"Condition (Actor Name = {text})", [Plain(text)], "actors.name");
                    break;
                case Cmd.ShowStringPicture when text.Count(c => c is >= '\u0001' and <= '\u0003') >= 3:
                    Single(place(line), "Show String Picture", [.. TextPieces.Split(text).Texts[0].Split('\n').Select(Plain)], "strpic");
                    break;
            }
        }

        private void Single(string place, string note, IEnumerable<string> lines, string context)
        {
            Flush();
            _info.AddRange([place, note]);
            _lines.AddRange(lines);
            _context = context;
            Flush();
        }

        private void Choice(EventCommand[] commands, int line, string place)
        {
            var choices = Choices(commands, line);
            bool inMessage = _lines.Count > 0 && choices.Count + _lines.Count <= LinesPerMessage;
            if (inMessage) _info.Add($"Contains choice at line {_lines.Count + 1} ({choices.Count} options)");
            Flush();
            _info.Add(place);
            _info.Add($"Choice ({choices.Count} options{(inMessage ? ", embedded in a message)" : ")")}");
            _lines.AddRange(choices);
            Flush();
        }

        private List<string> Choices(EventCommand[] commands, int start)
        {
            var choices = new List<string>();
            if (start >= commands.Length) return choices;
            int indent = commands[start].Indent;
            for (int i = start; i < commands.Length; i++)
            {
                var command = commands[i];
                if (command.Indent != indent) continue;
                if (command.Code == Cmd.ChoiceCase && command.Args.Length > 0 && command.Args[0] < 4) choices.Add(Plain(command.Text(encoding)));
                if (command.Code == Cmd.ChoiceEnd) break;
            }
            return choices;
        }

        private static string Plain(string text) => string.Concat(text.Where(c => c > 0x1F && c != 0x7F));

        private void Flush()
        {
            if (_lines.Count > 0)
            {
                _entries.Add(new SourceEntry(_context, [.. _info], [.. _lines]));
                _lines.Clear();
                _context = "";
            }
            _info.Clear();
        }
    }
}
