namespace Ayumu_Yumeji.Lcf;

public enum ProblemKind { MissingMap, OffMap, Blocked, LandsOnTeleport, NoWayBack, MissingFile, UnusedSwitch, UnusedVariable }

public readonly record struct GameProblem(ProblemKind Kind, Func<Func<int, string>, string> What, CommandPlace? At = null, int Switch = 0, int Variable = 0, string Where = "");

public static class GameProblems
{
    public static readonly string[] KindNames =
    [
        "Teleport to a missing map", "Teleport off the map", "Teleport onto a blocked square", "Teleport onto an Event touch teleport",
        "No way back", "Missing file", "Unused switch", "Unused variable",
    ];

    public static string Name(ProblemKind kind) => KindNames[(int)kind];

    public static List<GameProblem> Find(GameSnapshot game, GameIndex index, CancellationToken cancel = default)
    {
        var problems = new List<GameProblem>();
        Teleports(game, index, problems, cancel);
        cancel.ThrowIfCancellationRequested();
        MissingFiles(game, problems, cancel);
        Unused(game, index, problems);
        return problems;
    }

    private static void Teleports(GameSnapshot game, GameIndex index, List<GameProblem> problems, CancellationToken cancel)
    {
        var maps = new Dictionary<int, Map?>();
        Map? Load(int id)
        {
            if (maps.TryGetValue(id, out var map)) return map;
            try { map = game.LoadMap(id); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException) { map = null; }
            return maps[id] = map;
        }
        var ways = new HashSet<(int From, int To)>(index.Links.Where(l => l.FromMap > 0).Select(l => (l.FromMap, l.ToMap)));
        var byVariables = new HashSet<int>(index.VariableLinks.Select(at => at.Map));
        var oneWay = new HashSet<(int, int)>();
        foreach (var link in index.Links)
        {
            cancel.ThrowIfCancellationRequested();
            var at = new CommandPlace(link.FromMap, link.Event, link.Page, link.Line);
            if (!game.MapFiles.ContainsKey(link.ToMap))
            {
                string gone = game.Tree.Maps.TryGetValue(link.ToMap, out var node) && node.Type == 1 ? "has no file" : "doesn't exist";
                problems.Add(new GameProblem(ProblemKind.MissingMap, _ => $"Leads to map {link.ToMap:0000}, which {gone}.", at));
                continue;
            }
            if (index.MapSizes.TryGetValue(link.ToMap, out var size) && (link.ToX < 0 || link.ToY < 0 || link.ToX >= size.Width || link.ToY >= size.Height))
            {
                problems.Add(new GameProblem(ProblemKind.OffMap, label => $"Leads to ({link.ToX}, {link.ToY}), outside {label(link.ToMap)} ({size.Width} x {size.Height}).", at));
                continue;
            }
            if (Load(link.ToMap) is { } target)
            {
                if (game.Database.Chipsets.TryGetValue(target.ChipsetId, out var chipset) && link.ToX < target.Width && link.ToY < target.Height &&
                    !TileSet.Passable(chipset, target.LowerAt(link.ToX, link.ToY), target.UpperAt(link.ToX, link.ToY)))
                    problems.Add(new GameProblem(ProblemKind.Blocked, label => $"Leads to ({link.ToX}, {link.ToY}) on {label(link.ToMap)}, a blocked square.", at));
                if (target.Events.Values.FirstOrDefault(e => (e.X, e.Y) == (link.ToX, link.ToY) &&
                        e.Pages.Any(p => p.Trigger == 2 && p.Commands.Any(c => c.PartyTarget != null || c.PartyMapVariable > 0))) is { } there)
                    problems.Add(new GameProblem(ProblemKind.LandsOnTeleport, label => $"Lands on EV{there.Id:0000} of {label(link.ToMap)}, which teleports the player again right away.", at));
            }
            if (link.FromMap > 0 && link.ToMap != link.FromMap && !ways.Contains((link.ToMap, link.FromMap)) && !byVariables.Contains(link.ToMap) &&
                oneWay.Add((link.FromMap, link.ToMap)))
                problems.Add(new GameProblem(ProblemKind.NoWayBack, label => $"Leads to {label(link.ToMap)}, which has no teleport back to {label(link.FromMap)}.", at));
        }
    }

    private static void MissingFiles(GameSnapshot game, List<GameProblem> problems, CancellationToken cancel)
    {
        var files = new Dictionary<(string Folder, bool Picture), HashSet<string>>();
        var missing = new Dictionary<(string Folder, string Name), FileUses>(FileKey.Comparer);
        var named = ResourceUses.InMaps(game, cancel).Values.Concat(ResourceUses.InDatabase(game.Database.Parts, game.Encoding, game.Is2003)
                                                          .Concat(ResourceUses.InTree(game.Tree)).Select(use => new FileUses(use, 1)));
        foreach (var uses in named)
        {
            var (folder, name) = (uses.First.Folder, uses.First.Name);
            if (folder == ResourceUses.FontFolder) continue;
            if (Resources.Place(folder, name) is { } place)
            {
                var kind = (Folder: place.Folder.ToUpperInvariant(), Picture: !Resources.IsSound(folder));
                if (!files.TryGetValue(kind, out var names)) files[kind] = names = game.FileNames(place.Folder, kind.Picture);
                if (names.Contains(place.Name)) continue;
            }
            missing[(folder, name)] = missing.TryGetValue((folder, name), out var seen) ? seen with { Count = seen.Count + uses.Count } : uses;
        }
        foreach (var ((folder, name), (first, count)) in missing)
            problems.Add(new GameProblem(ProblemKind.MissingFile, _ => $"{folder}\\{name} is missing" + (count > 1 ? $"; {count} places name it." : "."),
                                         first.At, Where: first.Where));
    }

    private static void Unused(GameSnapshot game, GameIndex index, List<GameProblem> problems)
    {
        static bool Ranged(List<RangeUse> ranges, int id) => ranges.Exists(r => Math.Min(r.First, r.Last) <= id && id <= Math.Max(r.First, r.Last));
        var db = game.Database;
        for (int id = 1; id < db.SwitchNames.Length; id++)
            if (db.SwitchNames[id].Length > 0 && !index.Switches.ContainsKey(id) && !Ranged(index.SwitchRanges, id))
                problems.Add(new GameProblem(ProblemKind.UnusedSwitch, _ => "Has a name, but no event or common event uses it.", Switch: id));
        for (int id = 1; id < db.VariableNames.Length; id++)
            if (db.VariableNames[id].Length > 0 && !index.Variables.ContainsKey(id) && !Ranged(index.VariableRanges, id))
                problems.Add(new GameProblem(ProblemKind.UnusedVariable, _ => "Has a name, but no event or common event uses it.", Variable: id));
    }
}
