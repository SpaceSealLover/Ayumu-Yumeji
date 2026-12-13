using System.Collections.Concurrent;
using System.Text.RegularExpressions;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.Yume2kki;

public sealed partial class Completion
{
    private sealed class Vars
    {
        public int WallGot, WallTotal, TrackTotal, VariantTotal, TrackGot, VariantGot, PuzzleGot, PuzzleTotal, MapGot, MapTotal, EffectTotal,
                   Cursor, WallNo, WallOwned, VariantNo, VariantLocked, Increment;
    }

    private sealed record Block(EventCommand[] Commands, string Title, string Author, IReadOnlyList<Art> Pictures);

    private sealed record Variant(int Number, int Start, int End, string Music, Tune? Tune);

    private sealed record Track(EventCommand[] Commands, List<Variant> Variants);

    private sealed record Design(int Number, int Variable, int Start, int End);

    private sealed record MapEntry(int Map, string Name, string Key, EventCommand? Branch);

    private readonly record struct ListBlock(int Start, int End, string Picture);

    private sealed class CursorList
    {
        public GroupKind Kind;
        public string Key = "", Where = "";
        public EventCommand[] Commands = [];
        public int Variable, Lock, Setting;
        public int[] Numbers = [];
        public Dictionary<int, ListBlock> Blocks = [];
        public Dictionary<int, IReadOnlyList<Art>> Pictures = [];
        public Dictionary<int, Tune> Tunes = [];
    }

    private sealed partial class Scheme(GameCode code)
    {
        private const int ThisEvent = 10005;

        public readonly HashSet<GroupKind> Broken = [];
        public readonly Vars V = new();
        public int CollectEvent, WallMap, SoundMap, MapEvent, PuzzleEvent, EffectEvent, EffectTotal, EffectActor = 1, NewActor, NamingEvent;
        public readonly List<(int Switch, int Amount)> EffectSwitches = [];
        public readonly HashSet<int> EffectFlags = [];
        public readonly Dictionary<int, Block> Walls = [];
        public readonly Dictionary<int, Track> Tracks = [];
        public readonly List<Design> Designs = [];
        public readonly Dictionary<EventCommand, Design> DesignAt = new(ReferenceEqualityComparer.Instance);
        public readonly Dictionary<int, IReadOnlyList<Art>> PuzzlePictures = [];
        public readonly Dictionary<Stat, int[]> Stats = [];
        public readonly HashSet<int> Options = [];
        public readonly Dictionary<int, HashSet<int>> Constants = [];
        public readonly Dictionary<int, (EffectFinding Effect, EventCommand[] Pickup)> Pickups = [];
        public readonly Dictionary<EventCommand, MapEntry> MapEntries = new(ReferenceEqualityComparer.Instance);
        public readonly List<CursorList> Lists = [];
        public readonly HashSet<int> RoutineSwitches = [];
        private readonly ConcurrentBag<(int Map, MapEvent Event)> _pc = [];

        public void Try(Action find, params GroupKind[] kinds)
        {
            try
            {
                find();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Broken.UnionWith(kinds);
            }
        }

        private int Variable(string name)
        {
            int found = 0;
            var names = code.Db.VariableNames;
            for (int id = 1; id < names.Length; id++)
                if (names[id] == name)
                {
                    if (found != 0) return 0;
                    found = id;
                }
            return found;
        }

        private static bool Sets(EventCommand c, int variable, int? value = null) =>
            c.Code == Cmd.Variable && c.Arg(3) == 0 && c.Arg(4) == 0 && (value == null || c.Arg(5) == value) &&
            ((c.Arg(0) == 0 && c.Arg(1) == variable) || (c.Arg(0) == 1 && c.Arg(1) <= variable && variable <= c.Arg(2)));

        private static bool Writes(EventCommand[] commands, int variable, int value) => variable > 0 && commands.Any(c => Sets(c, variable, value));

        public void FindRoutines()
        {
            V.WallGot = Variable("壁紙総取得数");
            V.WallTotal = Variable("壁紙総枚数");
            V.TrackTotal = Variable("総曲目数");
            V.VariantTotal = Variable("総演出数");
            V.TrackGot = Variable("解放済み曲目総数");
            V.VariantGot = Variable("解放済み演出総数");
            V.PuzzleGot = Variable("絵柄総取得数");
            V.PuzzleTotal = Variable("パ_絵柄総数");
            V.MapGot = Variable("到達マップ数");
            V.MapTotal = Variable("通常到達可能マップ数");
            V.EffectTotal = Variable("総エフェクト数");
            V.Cursor = Variable("汎用:選択中の項目");
            V.WallNo = Variable("曲目番号/壁紙番号");
            V.WallOwned = Variable("壁紙取済は1、未なら0");
            V.VariantNo = Variable("演出番号");
            V.VariantLocked = Variable("未解放演出数");
            V.Increment = Variable("increment");

            foreach (var ce in code.Db.CommonEvents.Values)
            {
                int wall = 0, sound = 0;
                foreach (var c in ce.Commands)
                {
                    if (c.Code != Cmd.SetVehicleLocation || c.Arg(0) != -1 || c.Arg(1) != 0 || code.Map(c.Arg(2)) is not { } map) continue;
                    foreach (var page in map.Events.Values.SelectMany(e => e.Pages))
                    {
                        if (Writes(page.Commands, V.WallTotal, 0)) wall = map.Id;
                        if (Writes(page.Commands, V.TrackTotal, 0)) sound = map.Id;
                    }
                }
                if (wall == 0 || sound == 0) continue;
                (CollectEvent, WallMap, SoundMap) = (ce.Id, wall, sound);
                break;
            }
            foreach (var ce in code.Db.CommonEvents.Values)
            {
                if (MapEvent == 0 && Writes(ce.Commands, V.MapTotal, 0)) MapEvent = ce.Id;
                if (PuzzleEvent == 0 && Writes(ce.Commands, V.PuzzleTotal, 0)) PuzzleEvent = ce.Id;
                var commands = ce.Commands;
                foreach (var c in commands)
                    if (V.EffectTotal > 0 && c.Code == Cmd.Variable && c.Arg(0) == 0 && c.Arg(1) == V.EffectTotal && c.Arg(3) == 0 && c.Arg(4) == 0)
                        EffectTotal = c.Arg(5);
                for (int i = 0; i < commands.Length; i++)
                {
                    var c = commands[i];
                    if (V.EffectTotal == 0 || c.Code != Cmd.Branch || c.Arg(0) != 1 || c.Arg(2) != 1 || c.Arg(3) != V.EffectTotal || c.Arg(4) != 1) continue;
                    int tally = c.Arg(1);
                    EffectSwitches.Clear();
                    for (int j = 0; j + 1 < i; j++)
                    {
                        var (branch, add) = (commands[j], commands[j + 1]);
                        if (branch.Code == Cmd.Branch && branch.Arg(0) == 0 && branch.Arg(2) == 0 && add.Code == Cmd.Variable && add.Arg(0) == 0 &&
                            add.Arg(1) == tally && add.Arg(3) == 1 && add.Arg(4) == 0)
                            EffectSwitches.Add((branch.Arg(1), add.Arg(5)));
                    }
                    EffectEvent = ce.Id;
                    EffectActor = commands.FirstOrDefault(x => x.Code == Cmd.Level && x.Arg(0) == 1)?.Arg(1) ?? 1;
                    EffectFlags.Clear();
                    for (int j = i + 1; j < commands.Length && commands[j].Indent > c.Indent; j++)
                        if (commands[j].Code == Cmd.Variable && commands[j].Arg(0) == 0 && commands[j].Arg(3) == 0 && commands[j].Arg(4) == 0)
                            EffectFlags.Add(commands[j].Arg(1));
                    break;
                }
            }
            if (V.WallGot == 0 || V.WallTotal == 0 || V.WallNo == 0 || V.WallOwned == 0 || CollectEvent == 0) Broken.Add(GroupKind.Wallpapers);
            if (V.TrackTotal == 0 || V.VariantTotal == 0 || V.TrackGot == 0 || V.VariantGot == 0 || V.WallNo == 0 || V.VariantNo == 0 ||
                V.VariantLocked == 0 || V.Increment == 0 || CollectEvent == 0)
                Broken.Add(GroupKind.SoundRoom);
            if (V.PuzzleGot == 0 || V.PuzzleTotal == 0 || PuzzleEvent == 0) Broken.Add(GroupKind.Puzzles);
            if (V.MapGot == 0 || V.MapTotal == 0 || MapEvent == 0) Broken.Add(GroupKind.Worlds);
            if (EffectEvent == 0 || EffectTotal <= 0) Broken.Add(GroupKind.Effects);
        }

        public void Look(Map map)
        {
            var sets = new List<(int, int)>();
            foreach (var ev in map.Events.Values)
            {
                bool pc = false;
                foreach (var c in ev.Pages.SelectMany(p => p.Commands))
                {
                    pc |= CollectEvent > 0 && c.Code == Cmd.CallEvent && c.Arg(0) == 0 && c.Arg(1) == CollectEvent;
                    if (c.Code == Cmd.Variable && c.Arg(0) == 0 && c.Arg(3) == 0 && c.Arg(4) == 0) sets.Add((c.Arg(1), c.Arg(5)));
                }
                if (pc) _pc.Add((map.Id, ev));
            }
            lock (Constants)
                foreach (var (variable, value) in sets)
                {
                    if (!Constants.TryGetValue(variable, out var values)) Constants[variable] = values = [];
                    values.Add(value);
                }
        }

        private static int End(EventCommand[] commands, int start)
        {
            int indent = commands[start].Indent, j = start + 1;
            while (j < commands.Length && !(commands[j].Indent == indent && commands[j].Code == Cmd.EndBranch)) j++;
            return Math.Min(commands.Length, j + 1);
        }

        private static Dictionary<int, (int Start, int End)> Keyed(EventCommand[] commands, int variable)
        {
            var found = new Dictionary<int, (int, int)>();
            for (int i = 0; i < commands.Length; i++)
            {
                var c = commands[i];
                if (c.Code == Cmd.Branch && c.Arg(0) == 1 && c.Arg(1) == variable && c.Arg(2) == 0 && c.Arg(4) == 0 && !found.ContainsKey(c.Arg(3)))
                    found[c.Arg(3)] = (i, End(commands, i));
            }
            return found;
        }

        public void FindLists()
        {
            if (V.Cursor == 0) return;
            var sources = code.Db.CommonEvents.Values.Select(ce => (Commands: ce.Commands, Where: $"Common Event {ce.Id:0000}", Name: ce.Name))
                .Concat(_pc.OrderBy(p => (p.Map, p.Event.Id)).SelectMany(p => p.Event.Pages.Select(page =>
                    (page.Commands, $"Map {p.Map:0000}, Event {p.Event.Id:0000}, Page {page.Number}", ""))))
                .ToList();
            foreach (var (commands, where, name) in sources)
            {
                var blocks = Keyed(commands, V.Cursor);
                if (blocks.Count < 3) continue;
                int first = blocks.Values.Min(b => b.Start);
                var settings = commands.Take(first).Where(c => c.Code == Cmd.Variable && c.Arg(0) == 0 && c.Arg(3) == 0 && c.Arg(4) == 0).ToList();
                var locks = blocks.Values.SelectMany(b => commands[b.Start..b.End])
                    .Where(c => c.Code == Cmd.Switch && c.Arg(0) == 0 && c.Arg(3) == 0).GroupBy(c => c.Arg(1)).OrderByDescending(g => g.Count()).ToList();
                if (settings.Count == 0 || locks.Count == 0) continue;
                int most = settings[^1].Arg(5), lockId = locks[0].Key;
                bool Lockable(int k) => commands[blocks[k].Start..blocks[k].End].Any(c => c.Code == Cmd.Switch && c.Arg(0) == 0 && c.Arg(1) == lockId && c.Arg(3) == 0);
                int from = commands.Take(first).FirstOrDefault(c => c.Code == Cmd.Variable && c.Arg(0) == 0 && c.Arg(1) == V.Cursor && c.Arg(4) == 1)?.Arg(5) ?? 0;
                string named = from > 0 ? code.Db.VariableName(from) : "";
                var kind = named.Contains("シスグラ", StringComparison.Ordinal) ? GroupKind.MenuTypes
                    : named.Contains("ﾐｭｰｼﾞｯｸ", StringComparison.Ordinal) || named.Contains("BGM", StringComparison.Ordinal) ? GroupKind.ScreenBgm
                    : named.Contains("ｴﾝﾄﾞ", StringComparison.Ordinal) ? GroupKind.Endings
                    : name.Contains("お面", StringComparison.Ordinal) ? GroupKind.Masks
                    : GroupKind.List;
                var list = new CursorList
                {
                    Kind = kind, Key = where, Where = where, Commands = commands, Variable = V.Cursor, Lock = lockId, Setting = from,
                    Numbers = [.. blocks.Keys.Where(k => k > 0 && k <= most || k == 0 && Lockable(0)).Order()],
                };
                foreach (int k in list.Numbers) list.Blocks[k] = Picked(commands, blocks[k]);
                Lists.Add(list);
            }
            foreach (var c in _pc.SelectMany(p => p.Event.Pages).SelectMany(page => page.Commands))
                if (c.Code == Cmd.Variable && c.Arg(0) == 0 && c.Arg(3) == 0 && c.Arg(4) == 0) Options.Add(c.Arg(1));
            if (Lists.Count == 0) return;
            int lockSwitch = Lists[0].Lock;
            CursorList? sounds = null;
            foreach (var (map, ev) in _pc.OrderBy(p => (p.Map, p.Event.Id)))
                foreach (var page in ev.Pages)
                {
                    var commands = page.Commands;
                    for (int i = 0; i < commands.Length; i++)
                    {
                        var c = commands[i];
                        if (c.Code != Cmd.Switch || c.Arg(0) != 0 || c.Arg(1) != lockSwitch || c.Arg(3) != 1) continue;
                        var after = commands.Skip(i + 1).Take(39).Where(x => x.Code == Cmd.Branch && x.Arg(0) == 1 && x.Arg(2) == 0 && x.Arg(4) == 0).ToList();
                        if (after.Count == 0 || after.Take(3).Any(x => x.Arg(1) != after[0].Arg(1)) || after[0].Arg(1) == V.Cursor) continue;
                        var totals = commands.Skip(Math.Max(0, i - 40)).Take(Math.Min(i, 40))
                            .Where(x => x.Code == Cmd.Variable && x.Arg(0) == 0 && x.Arg(3) == 0 && x.Arg(4) == 0).ToList();
                        var rest = commands[i..];
                        var blocks = Keyed(rest, after[0].Arg(1));
                        sounds = new CursorList
                        {
                            Kind = GroupKind.SoundEffects, Key = $"Map {map:0000}, Event {ev.Id:0000}, Page {page.Number}, Sounds", Commands = rest,
                            Variable = after[0].Arg(1), Lock = lockSwitch, Setting = after[0].Arg(1),
                            Numbers = [.. Enumerable.Range(0, totals.Count > 0 ? Math.Max(0, totals[^1].Arg(5)) : 0)],
                        };
                        foreach (var (k, block) in blocks) sounds.Blocks[k] = Picked(rest, block);
                        break;
                    }
                }
            if (sounds != null) Lists.Add(sounds);
        }

        private ListBlock Picked(EventCommand[] commands, (int Start, int End) block) =>
            new(block.Start, block.End, commands[block.Start..block.End].FirstOrDefault(c => c.Code == Cmd.ShowPicture && c.RawText.Length > 0) is { } picture
                ? code.Text(picture) : "");

        private Dictionary<int, (EventCommand[] Commands, int Start, int End)> FirstBlocks(int mapId, int variable)
        {
            var found = new Dictionary<int, (EventCommand[], int, int)>();
            if (code.Map(mapId) is not { } map || map.Events.Count == 0) return found;
            var list = map.Events.Values.MaxBy(e => e.Pages.Sum(p => Keyed(p.Commands, variable).Count))!;
            foreach (var page in list.Pages)
                foreach (var (n, (start, end)) in Keyed(page.Commands, variable))
                    found.TryAdd(n, (page.Commands, start, end));
            return found;
        }

        public void FindEntries(ProgressScan scan)
        {
            if (!Broken.Contains(GroupKind.Wallpapers)) Try(FindWalls, GroupKind.Wallpapers);
            if (!Broken.Contains(GroupKind.SoundRoom)) Try(FindTracks, GroupKind.SoundRoom);
            if (!Broken.Contains(GroupKind.Puzzles)) Try(FindDesigns, GroupKind.Puzzles);
            if (!Broken.Contains(GroupKind.Worlds)) Try(() => FindMapEntries(scan), GroupKind.Worlds);
            Try(FindRoutineSwitches, GroupKind.Other);
            Try(() => FindPickups(scan), GroupKind.Effects);
            Try(() => FindLooks(scan));
            Try(FindStats);
        }

        private void FindWalls()
        {
            foreach (var (n, (commands, start, end)) in FirstBlocks(WallMap, V.WallNo))
            {
                var block = commands[start..end];
                string Named(int actor) => block.FirstOrDefault(c => c.Code == Cmd.HeroName && c.Arg(0) == actor) is { } c ? code.Text(c) : "";
                Walls[n] = new Block(block, Named(2), Named(3), Shown(block));
                if (NewActor == 0 && block.FirstOrDefault(c => c.Code == Cmd.Branch && c.Arg(0) == 5 && c.Arg(2) == 4 && c.Arg(3) == n) is { } marker)
                    NewActor = marker.Arg(1);
            }
        }

        private void FindTracks()
        {
            foreach (var (n, (commands, start, end)) in FirstBlocks(SoundMap, V.WallNo))
            {
                var block = commands[start..end];
                var variants = Keyed(block, V.VariantNo).OrderBy(v => v.Key)
                    .Select(v => (v.Key, v.Value, Bgm: block[v.Value.Start..v.Value.End].FirstOrDefault(c => c.Code == Cmd.PlayBgm)))
                    .Select(v => new Variant(v.Key, v.Value.Start, v.Value.End, v.Bgm != null ? code.Text(v.Bgm) : "", Heard(v.Bgm))).ToList();
                Tracks[n] = new Track(block, variants);
            }
        }

        private void FindDesigns()
        {
            if (!code.Db.CommonEvents.TryGetValue(PuzzleEvent, out var puzzles)) return;
            var commands = puzzles.Commands;
            var adds = Enumerable.Range(0, commands.Length)
                .Where(i => commands[i].Code == Cmd.Variable && commands[i].Arg(0) == 0 && commands[i].Arg(1) == V.PuzzleTotal && commands[i].Arg(3) == 1).ToList();
            for (int k = 0; k < adds.Count; k++)
            {
                int start = adds[k], end = k + 1 < adds.Count ? adds[k + 1] : commands.Length;
                var design = commands[start..end].FirstOrDefault(c => c.Code == Cmd.Branch && c.Arg(0) == 1 && c.Arg(2) == 0 && c.Arg(3) is -2 or -1);
                Designs.Add(new Design(k, design?.Arg(1) ?? 0, start, end));
                DesignAt[commands[start]] = Designs[^1];
            }
        }

        private IReadOnlyList<Art> Shown(EventCommand[] commands) =>
            commands.Where(c => c.Code == Cmd.ShowPicture && c.RawText.Length > 0).MaxBy(c => c.Arg(5)) is { } picture ? [new Art("Picture", code.Text(picture), picture.Arg(7) != 0)]
            : commands.FirstOrDefault(c => c.Code == Cmd.ChangeParallax && c.RawText.Length > 0) is { } panorama ? [new Art("Panorama", code.Text(panorama), false)]
            : [];

        private Tune? Heard(EventCommand? c) =>
            c == null || code.Text(c) is not { Length: > 0 } name || name == "(OFF)" ? null
            : c.Code == Cmd.PlayBgm ? new Tune("Music", name, c.Arg(1), c.Arg(2), c.Arg(3))
            : new Tune("Sound", name, c.Arg(0), c.Arg(1), c.Arg(2));

        private void FindLooks(ProgressScan scan)
        {
            foreach (var list in Lists)
            {
                int wanted = list.Kind switch { GroupKind.MenuTypes => Cmd.SystemGraphic, GroupKind.ScreenBgm => Cmd.PlayBgm, GroupKind.SoundEffects => Cmd.PlaySound, _ => 0 };
                if (wanted == 0 || list.Setting == 0) continue;
                var (commands, blocks) = code.Db.CommonEvents.Values
                    .Select(ce => (ce.Commands, Blocks: Keyed(ce.Commands, list.Setting).Where(b => ce.Commands[b.Value.Start..b.Value.End].Any(c => c.Code == wanted)).ToList()))
                    .MaxBy(found => found.Blocks.Count);
                foreach (var (k, (start, end)) in blocks)
                {
                    var block = commands[start..end];
                    if (wanted != Cmd.SystemGraphic)
                    {
                        if (Heard(block.FirstOrDefault(c => c.Code == wanted)) is { } tune) list.Tunes[k] = tune;
                        continue;
                    }
                    list.Pictures[k] = [.. block.Where(c => c.Code is Cmd.SystemGraphic or Cmd.ShowPicture && c.RawText.Length > 0)
                        .Select(c => c.Code == Cmd.SystemGraphic ? new Art("System", code.Text(c), false) : new Art("Picture", code.Text(c), c.Arg(7) != 0)).Distinct()];
                }
            }
            var written = Designs.Where(d => scan.FirstWrite.ContainsKey(d.Variable)).GroupBy(d => scan.FirstWrite[d.Variable].Map).MaxBy(g => g.Count());
            if (written == null) return;
            foreach (var (k, (commands, start, end)) in FirstBlocks(written.Key, V.Cursor))
                if (Shown(commands[start..end]) is { Count: > 0 } pictures) PuzzlePictures[k] = pictures;
        }

        private void FindPickups(ProgressScan scan)
        {
            var effects = scan.Effects.Select(e => e.Item).ToHashSet();
            NamingEvent = code.Db.CommonEvents.Values
                .Select(ce => (ce.Id, Names: ce.Commands.Skip(1).Where((c, i) => c.Code == Cmd.HeroName && ce.Commands[i] is { Code: Cmd.Branch } b && b.Arg(0) == 4 && effects.Contains(b.Arg(1))).Count()))
                .Where(n => n.Names >= 3).OrderByDescending(n => n.Names).Select(n => n.Id).FirstOrDefault();
            foreach (var effect in scan.Effects)
            {
                var at = effect.First;
                EventCommand[] pickup = [];
                if (at.Map > 0 && code.Map(at.Map) is { } map && map.Events.TryGetValue(at.Event, out var ev) &&
                    ev.Pages.FirstOrDefault(p => p.Number == at.Page) is { } page && at.Line >= 0 && at.Line < page.Commands.Length)
                {
                    int indent = page.Commands[at.Line].Indent;
                    pickup = [.. page.Commands.Skip(Math.Max(0, at.Line - 3)).Take(at.Line < 3 ? at.Line + 6 : 9)
                        .Where(c => c.Indent == indent && c.Code == Cmd.Switch && c.Arg(0) == 0 && c.Arg(3) == 0)];
                }
                foreach (var (id, _) in EffectSwitches)
                    if (id == effect.Switch || pickup.Any(c => c.Code == Cmd.Switch && c.Arg(1) == id)) Pickups.TryAdd(id, (effect, pickup));
            }
        }

        [GeneratedRegex(@"([0-9]{4})\s*(.*)$")]
        private static partial Regex MapLine();

        [GeneratedRegex(@"\\[vV]\[([0-9]+)\]")]
        private static partial Regex ShownVariable();

        private static readonly (Stat Stat, string Label, int Count)[] DataLabels =
            [(Stat.PlayTime, "プレイ時間", 3), (Stat.FirstClear, "初クリア", 3), (Stat.Slept, "睡眠日数", 1), (Stat.Steps, "歩数", 2), (Stat.Kills, "殺傷数", 1)];

        private void FindStats()
        {
            foreach (var commands in _pc.OrderBy(p => (p.Map, p.Event.Id)).SelectMany(p => p.Event.Pages).Select(page => page.Commands))
                for (int i = 0; i < commands.Length; i++)
                {
                    if (commands[i].Code != Cmd.ShowMessage || !code.Text(commands[i]).Contains("【DATA】", StringComparison.Ordinal)) continue;
                    for (int j = i + 1; j < commands.Length && commands[j].Code == Cmd.MessageLine; j++)
                    {
                        string line = code.Text(commands[j]);
                        foreach (var (stat, label, count) in DataLabels)
                        {
                            int at = line.IndexOf(label, StringComparison.Ordinal);
                            if (at < 0 || Stats.ContainsKey(stat)) continue;
                            int[] ids = [.. ShownVariable().Matches(line, at).Select(m => int.TryParse(m.Groups[1].ValueSpan, out int id) ? id : 0)];
                            if (ids.Length == count && !ids.Contains(0)) Stats[stat] = ids;
                        }
                    }
                }
        }

        private void FindMapEntries(ProgressScan scan)
        {
            var counters = scan.Visits.Where(v => v.Kind == VisitKind.Counter && v.Map > 0).GroupBy(v => v.Id).ToDictionary(g => g.Key, g => g.First().Map);
            var visited = new HashSet<int>();
            var queue = new Queue<int>([MapEvent]);
            while (queue.Count > 0)
            {
                int id = queue.Dequeue();
                if (!visited.Add(id) || !code.Db.CommonEvents.TryGetValue(id, out var ce)) continue;
                var commands = ce.Commands;
                for (int i = 0; i < commands.Length; i++)
                {
                    var c = commands[i];
                    if (c.Code == Cmd.CallEvent && c.Arg(0) == 0) queue.Enqueue(c.Arg(1));
                    if (c.Code != Cmd.Variable || c.Arg(0) != 0 || c.Arg(1) != V.MapTotal || c.Arg(3) != 1 || c.Arg(4) != 0 || c.Arg(5) <= 0) continue;
                    EventCommand? branch = null;
                    for (int j = i + 1; j < commands.Length && commands[j].Indent >= c.Indent; j++)
                    {
                        if (commands[j].Indent != c.Indent) continue;
                        if (Sets(commands[j], V.MapTotal) || (commands[j].Code == Cmd.Variable && commands[j].Arg(1) == V.MapTotal)) break;
                        if (commands[j].Code != Cmd.Branch) continue;
                        branch = commands[j];
                        int end = End(commands, j);
                        string text = commands[j..end].Where(x => x.Code == Cmd.ShowMessage).Select(code.Text).FirstOrDefault() ?? "";
                        int map = 0;
                        string name = "";
                        if (MapLine().Match(text) is { Success: true } line && int.TryParse(line.Groups[1].ValueSpan, out int number))
                            (map, name) = (number, line.Groups[2].Value.Trim());
                        if (map == 0 && branch.Arg(0) == 5 && branch.Arg(2) == 4) map = branch.Arg(3);
                        if (map == 0 && branch.Arg(0) == 1) map = counters.GetValueOrDefault(branch.Arg(1));
                        MapEntries[c] = new MapEntry(map, name, $"{GroupKind.Worlds}:{id}:{i}", branch);
                        break;
                    }
                    if (branch == null) MapEntries[c] = new MapEntry(0, "", $"{GroupKind.Worlds}:{id}:{i}", null);
                }
            }
        }

        private void FindRoutineSwitches()
        {
            var visited = new HashSet<(int, int, int)>();
            void Walk(EventCommand[] commands, int map, int ev)
            {
                foreach (var c in commands)
                {
                    if (c.Code == Cmd.Switch && c.Arg(0) == 0) RoutineSwitches.Add(c.Arg(1));
                    else if (c.Code == Cmd.SetVehicleLocation && c.Arg(0) == -1 && c.Arg(1) == 0) map = c.Arg(2);
                    else if (c.Code == Cmd.CallEvent && c.Arg(0) == 0 && visited.Add((0, c.Arg(1), 0)) && code.Db.CommonEvents.TryGetValue(c.Arg(1), out var ce))
                        Walk(ce.Commands, map, 0);
                    else if (c.Code == Cmd.CallEvent && c.Arg(0) == 1 && code.Map(map) is { } here &&
                             here.Events.TryGetValue(c.Arg(1) == ThisEvent ? ev : c.Arg(1), out var called) && visited.Add((map, called.Id, c.Arg(2))) &&
                             called.Pages.FirstOrDefault(p => p.Number == c.Arg(2)) is { } page)
                        Walk(page.Commands, map, called.Id);
                }
            }
            foreach (int ce in (int[])[CollectEvent, PuzzleEvent, MapEvent])
                if (ce > 0 && visited.Add((0, ce, 0)) && code.Db.CommonEvents.TryGetValue(ce, out var routine)) Walk(routine.Commands, 0, 0);
            foreach (int map in (int[])[WallMap, SoundMap])
                if (code.Map(map) is { } list)
                    foreach (var ev in list.Events.Values)
                        foreach (var page in ev.Pages)
                            if (visited.Add((map, ev.Id, page.Number))) Walk(page.Commands, map, ev.Id);
        }
    }
}
