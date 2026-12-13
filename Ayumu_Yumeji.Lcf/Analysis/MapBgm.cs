using System.Collections.Concurrent;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed class MapBgm(Game game, GameIndex index)
{
    public static readonly (string Name, int Volume, int Tempo, int Balance) Silence = ("(OFF)", 100, 100, 50);

    private readonly ILookup<int, MapLink> _from = index.Links.ToLookup(link => link.FromMap);
    private readonly ILookup<int, int> _into = index.Links.Where(link => link.FromMap != link.ToMap).ToLookup(link => link.ToMap, link => link.FromMap);
    private readonly HashSet<int> _commons = [.. game.Database.CommonEvents.Values.Where(common => common.Commands.Any(Touches)).Select(common => common.Id)];
    private readonly ConcurrentDictionary<int, Dictionary<CommandPlace, (bool Echo, (string Name, int Volume, int Tempo, int Balance)? Music)>> _beside = new();

    public static (bool Known, (string Name, int Volume, int Tempo, int Balance)? Music) Own(Game game, Map map, IPageState pages)
    {
        (string Name, int Volume, int Tempo, int Balance)? start = null;
        var songs = new List<(string Name, int Volume, int Tempo, int Balance)>();
        var openers = new List<int>();
        bool stops = false, clash = false;
        foreach (var ev in map.Events.Values.OrderBy(ev => ev.Id))
        {
            if (PageRules.Active(ev, pages, game.Database.Is2003) is not { Trigger: 3 or 4 } page) continue;
            bool sure = true;
            int away = int.MaxValue;
            openers.Clear();
            foreach (var command in page.Commands)
            {
                int depth = command.Indent;
                while (openers.Count <= depth) openers.Add(0);
                bool always = sure;
                for (int level = 0; level < depth && always; level++) always = openers[level] == Cmd.Loop;
                openers[depth] = command.Code;
                if (depth >= away) continue;
                away = int.MaxValue;
                if (Moves(command))
                {
                    if (always) break;
                    (sure, away) = (false, depth);
                }
                else if (command.Code == Cmd.PlayMemorizedBgm) return (true, null);
                else if (command.Code is Cmd.JumpToLabel or Cmd.EndEvent) sure = false;
                else if (command.Code is Cmd.PlayBgm or Cmd.FadeOutBgm)
                {
                    var music = command.Code == Cmd.PlayBgm ? Music(command, game.Encoding) : Silence;
                    if (music == Silence) stops |= always;
                    else
                    {
                        if (!songs.Exists(song => Same(song, music))) songs.Add(music);
                        if (always && start is { } first) clash |= !Same(first, music);
                        else if (always) start = music;
                    }
                }
            }
        }
        if (clash) return (true, null);
        if (start != null) return (true, start);
        if (stops) return (true, songs.Count switch { 0 => Silence, 1 => songs[0], _ => null });
        if (Tree(game, map.Id) is { } tree) return (true, tree);
        return songs.Count switch { 0 => (false, null), 1 => (true, songs[0]), _ => (true, null) };
    }

    public (string Name, int Volume, int Tempo, int Balance)? ArrivalMusic(int target)
    {
        var heard = new List<(string Name, int Volume, int Tempo, int Balance)>();
        int ways = 0;
        foreach (var link in index.Links)
        {
            if (link.ToMap != target || link.FromMap == target) continue;
            var (echo, music) = _beside.GetOrAdd(link.FromMap, Leaving).GetValueOrDefault(Place(link));
            if (echo && _into[link.FromMap].Any() && _into[link.FromMap].All(from => from == target)) continue;
            ways++;
            if (music is { } song) heard.Add(song);
        }
        return heard.GroupBy(music => music.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(same => same.Count() * 2 > ways) is { } most
            ? most.GroupBy(music => music).MaxBy(same => same.Count())!.Key
            : null;
    }

    private Dictionary<CommandPlace, (bool Echo, (string Name, int Volume, int Tempo, int Balance)? Music)> Leaving(int source)
    {
        var found = new Dictionary<CommandPlace, (bool Echo, (string Name, int Volume, int Tempo, int Balance)? Music)>();
        if (source == 0)
        {
            foreach (var link in _from[0])
                if (game.Database.CommonEvents.TryGetValue(link.Event, out var common))
                    found[Place(link)] = (false, Around(common.Commands, link.Line, null, link.Event).Music);
            return found;
        }
        Map map;
        try { map = game.LoadMap(source); }
        catch (Exception) { return found; }
        var (known, before) = Own(game, map, game.Database.NewGame);
        foreach (var link in _from[source])
        {
            if (!map.Events.TryGetValue(link.Event, out var ev) || ev.Pages.Find(p => p.Number == link.Page) is not { } page) continue;
            var (near, music) = Around(page.Commands, link.Line, map, link.Event);
            found[Place(link)] = near ? (false, music) : (!known, before);
        }
        return found;
    }

    private (bool Near, (string Name, int Volume, int Tempo, int Balance)? Music) Around(EventCommand[] commands, int line, Map? map, int self)
    {
        if (line < 0 || line >= commands.Length) return (true, null);
        foreach (int step in (int[])[1, -1])
        {
            int level = commands[line].Indent;
            for (int i = line + step; i >= 0 && i < commands.Length; i += step)
            {
                var command = commands[i];
                level = Math.Min(level, command.Indent);
                if (command.Indent > level) continue;
                if (Moves(command))
                {
                    if (step < 0) return (true, null);
                    break;
                }
                if (Touches(command) || command.Code == Cmd.CallEvent && Calls(command, map, self))
                    return (true, command.Code == Cmd.PlayBgm ? Music(command, game.Encoding) : command.Code == Cmd.FadeOutBgm ? Silence : null);
            }
        }
        return (false, null);
    }

    private bool Calls(EventCommand command, Map? map, int self) => command.Arg(0) switch
    {
        0 => _commons.Contains(command.Arg(1)),
        1 => map != null && map.Events.TryGetValue(command.Arg(1) == CommandWrites.ThisEvent ? self : command.Arg(1), out var ev) &&
             ev.Pages.Find(page => page.Number == command.Arg(2))?.Commands.Any(Touches) == true,
        _ => false
    };

    private static (string Name, int Volume, int Tempo, int Balance)? Tree(Game game, int id)
    {
        for (int depth = 0; depth < 64 && game.Tree.Maps.TryGetValue(id, out var info) && info.IsMap; depth++)
        {
            if (info.MusicType == 2) return info.Music.Length == 0 ? null : Heard(info.Music, info.MusicVolume, info.MusicTempo, info.MusicBalance);
            if (info.MusicType != 0) return null;
            id = info.Parent;
        }
        return null;
    }

    private static CommandPlace Place(MapLink link) => new(link.FromMap, link.Event, link.Page, link.Line);

    private static bool Moves(EventCommand command) =>
        command.PartyTarget != null || command.PartyMapVariable != 0 || command.Code is Cmd.GameOver or Cmd.ReturnToTitle;

    private static bool Touches(EventCommand command) => command.Code is Cmd.PlayBgm or Cmd.FadeOutBgm or Cmd.PlayMemorizedBgm;

    private static bool Same((string Name, int Volume, int Tempo, int Balance) a, (string Name, int Volume, int Tempo, int Balance) b) =>
        string.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);

    private static (string Name, int Volume, int Tempo, int Balance) Music(EventCommand command, Encoding encoding) =>
        Heard(command.Text(encoding), command.Args.Length > 1 ? command.Arg(1) : 100,
              command.Args.Length > 2 ? command.Arg(2) : 100, command.Args.Length > 3 ? command.Arg(3) : 50);

    private static (string Name, int Volume, int Tempo, int Balance) Heard(string name, int volume, int tempo, int balance) =>
        ResourceUses.IsNone(name) || volume <= 0 ? Silence : (name, volume, tempo, balance);
}
