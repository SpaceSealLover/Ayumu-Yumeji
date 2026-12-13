using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal static class DreamStart
{
    public static void Add(Workspace work, Game game)
    {
        if (work.ReadOnly) return;
        List<int> made;
        try { made = game.ChangeMaps(files => Make(game, files), work.Settings.SaveBackups); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            work.Log.LogError($"Could not add a dream start: {ex.Message}");
            return;
        }
        work.SetStart(0, made[0], 9, 7);
        work.GameChanged();
        work.Reindex(made);
        work.Log.Log($"Added a dream start (maps {string.Join(", ", made.Select(id => id.ToString("0000")))}). New games start in the bedroom.");
    }

    private static List<int> Make(Game game, Game.MapFileChange files)
    {
        int chipset = game.Database.Chipsets.Count > 0 ? game.Database.Chipsets.Keys.First() : 1;
        var maps = new List<Map>();
        Map Make(string name, int width, int height)
        {
            var info = game.Tree.Add(0, name);
            var map = Map.FromBytes(Map.NewFile(chipset, width, height), "", info.Id, game.Encoding, game.Database.Is2003);
            maps.Add(map);
            return map;
        }
        var bedroom = Make("Bedroom", 20, 15);
        var dream = Make("Dream room", 20, 15);
        var nexus = Make("Nexus", 20, 15);
        var world = Make("First world", 40, 30);
        bool is2003 = game.Database.Is2003;

        void Door(Map map, int x, int y, Map to, int toX, int toY, bool action)
        {
            var ev = map.AddEvent(x, y);
            ev.Pages[0].Trigger = action ? 0 : 1;
            ev.Pages[0].Layer = action ? 1 : 0;
            ev.Pages[0].Commands =
            [
                .. CommandEdit.NewCommand(Cmd.EraseScreen, is2003),
                new EventCommand(Cmd.Teleport, 0, [], [to.Id, toX, toY]),
                .. CommandEdit.NewCommand(Cmd.ShowScreen, is2003),
                new EventCommand(Cmd.EmptyLine, 0, [], []),
            ];
            map.Touch(ev);
        }

        Door(bedroom, 9, 6, dream, 9, 7, action: true);
        Door(dream, 9, 6, bedroom, 9, 7, action: true);
        var diary = bedroom.AddEvent(12, 6);
        diary.Pages[0].Trigger = 0;
        diary.Pages[0].Layer = 1;
        diary.Pages[0].Commands = [new EventCommand(Cmd.OpenSaveMenu, 0, [], []), new EventCommand(Cmd.EmptyLine, 0, [], [])];
        bedroom.Touch(diary);
        Door(dream, 9, 1, nexus, 9, 12, action: false);
        Door(nexus, 9, 13, dream, 9, 2, action: false);
        Door(nexus, 9, 1, world, 20, 27, action: false);
        Door(world, 20, 28, nexus, 9, 2, action: false);

        foreach (var map in maps) files.Create(map.Id, map.ToBytes());
        return [.. maps.Select(map => map.Id)];
    }
}
