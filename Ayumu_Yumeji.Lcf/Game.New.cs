using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed partial class Game
{
    public static IReadOnlyList<string> AssetFolders { get; } =
        ["Backdrop", "Battle", "CharSet", "ChipSet", "FaceSet", "GameOver", "Monster", "Movie", "Music", "Panorama", "Picture", "Sound",
         "System", "Title"];

    public static IReadOnlyList<string> AssetFolders2003 { get; } = ["Battle2", "BattleCharSet", "BattleWeapon", "Frame", "System2"];

    private static readonly (string Name, int Type)[] NewBattleCommands = [("Attack", 0), ("Skill", 1), ("Defend", 3), ("Item", 4)];

    private static readonly string[] NewPoses =
        ["Idle", "Attack right", "Attack left", "Skill", "Dead", "Damage", "Dazed", "Defend", "Walk left", "Walk right", "Victory", "Item"];

    public const int BattlerPoses = 32, BattlerWeapons = 32;

    public const int BattleCommandSlots = 6;

    public static int[] BattleCommandList(IEnumerable<int> commands)
    {
        var list = new List<int>();
        foreach (int command in commands)
            if (command > 0 && list.Count < BattleCommandSlots) list.Add(command);
        list.Add(0);
        while (list.Count < BattleCommandSlots + 1) list.Add(-1);
        return [.. list];
    }

    public static void Create(string folder, string title, int codePage, bool is2003 = false)
    {
        var encoding = Encoding.GetEncoding(codePage);
        if (!Transcode.Fits(title, encoding)) throw new IOException("The title cannot be written in this text encoding.");
        string? install = RpgMakerInstall.Folder(is2003);
        byte[] database = install == null ? NewDatabase(encoding, is2003) : TemplateDatabase(install, encoding);
        Directory.CreateDirectory(folder);
        if (Directory.EnumerateFileSystemEntries(folder).Any()) throw new IOException("The folder is not empty.");
        foreach (string assets in AssetFolders) Directory.CreateDirectory(Path.Combine(folder, assets));
        if (is2003)
            foreach (string assets in AssetFolders2003) Directory.CreateDirectory(Path.Combine(folder, assets));

        File.WriteAllBytes(Path.Combine(folder, "RPG_RT.ldb"), database);
        if (install != null) CopyRuntime(install, folder, is2003);
        File.WriteAllBytes(Path.Combine(folder, "Map0001.lmu"), Map.NewFile(1, 20, 15));
        var tree = MapTree.Empty(Path.Combine(folder, "RPG_RT.lmt"), encoding, title);
        var first = tree.Add(0, "MAP0001");
        tree.SetStart(first.Id, 10, 7);
        tree.Save(0);

        using var ini = new MemoryStream();
        ini.Write(Encoding.ASCII.GetBytes("[RPG_RT]\r\nGameTitle="));
        ini.Write(encoding.GetBytes(title));
        ini.Write(Encoding.ASCII.GetBytes("\r\nMapEditMode=2\r\nMapEditZoom=0\r\n"));
        if (install != null && RpgMakerInstall.KnownVersion(is2003) is { } version) ini.Write(Encoding.ASCII.GetBytes($"KnownVersion={version}\r\n"));
        ini.Write(Encoding.ASCII.GetBytes($"[EasyRPG]\r\nEncoding={codePage}\r\n"));
        File.WriteAllBytes(Path.Combine(folder, "RPG_RT.ini"), ini.ToArray());
        if (is2003 && install != null && RpgMakerInstall.ProjectHeader() is { } header)
            File.WriteAllText(Path.Combine(folder, Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)) + RpgMakerInstall.ProjectExtension), header, Encoding.ASCII);
    }

    private static void CopyRuntime(string install, string folder, bool is2003)
    {
        File.Copy(Path.Combine(install, RpgMakerInstall.Runtime), Path.Combine(folder, "RPG_RT.exe"));
        if (is2003) File.Copy(Path.Combine(install, RpgMakerInstall.RuntimeLibrary), Path.Combine(folder, "ultimate_rt_eb.dll"));
    }

    private static byte[] TemplateDatabase(string install, Encoding encoding)
    {
        var file = LcfFile.Read(File.ReadAllBytes(Path.Combine(install, RpgMakerInstall.Database)), "LcfDataBase", RpgMakerInstall.Database);
        var from = Encoding.GetEncoding(RpgMakerInstall.TextCodePage);
        if (!Transcode.Same(from, encoding))
            foreach (var section in DbSections.All)
                if (Transcode.DatabasePart(section, file.Top.Get(section.Chunk), from, encoding, null, dropUnfit: true) is { } part) file.Top.Set(section.Chunk, part);
        return file.ToBytes();
    }

    private static byte[] NewDatabase(Encoding encoding, bool is2003)
    {
        SortedDictionary<int, ChunkList> Table(int count, string firstName = "")
        {
            var records = new SortedDictionary<int, ChunkList>();
            for (int id = 1; id <= count; id++) records[id] = [];
            if (firstName.Length > 0) records[1].Set(1, encoding.GetBytes(firstName));
            return records;
        }
        byte[] Records(int count, string firstName = "") => LcfIO.ArrayBytes(Table(count, firstName));
        byte[] commands = LcfIO.NumberBytes<int>(BattleCommandList(Enumerable.Range(1, NewBattleCommands.Length)));

        var top = new ChunkList();
        var actors = Table(1, "Hero");
        if (is2003) actors[1].Set(LcfSchema.Struct("Actor").Field("battle_commands")!.Id, commands);
        top.Set(DbSections.Actors.Chunk, LcfIO.ArrayBytes(actors));
        top.Set(DbSections.Skills.Chunk, Records(1));
        top.Set(DbSections.Items.Chunk, Records(1));
        top.Set(DbSections.Enemies.Chunk, Records(1));
        top.Set(DbSections.Troops.Chunk, Records(1));
        top.Set(DbSections.Terrain.Chunk, Records(1, "Ground"));
        top.Set(DbSections.Elements.Chunk, Records(1));
        top.Set(DbSections.States.Chunk, Records(1, "Fallen"));
        top.Set(DbSections.Animations.Chunk, Records(1));
        top.Set(DbSections.Tilesets.Chunk, Records(1, "Tileset 1"));
        top.Set(DbSections.Terms.Chunk, LcfIO.StructBytes([]));
        var system = new ChunkList();
        system.SetInt(0x15, 1);
        system.Set(0x16, LcfIO.NumberBytes<short>([1]));
        if (is2003)
        {
            // RPG Maker 2003 marks its databases by writing 2003 here.
            system.SetInt(0x0A, 2003);
            var menu = LcfSchema.Struct("System").Field("menu_commands")!;
            LcfValue.SetNumbers(system, menu, [1, 2, 3, 4, 5, 6, 7, 8]);
        }
        top.Set(DbSections.System.Chunk, LcfIO.StructBytes(system));
        top.Set(DbSections.Switches.Chunk, Records(20));
        top.Set(DbSections.Variables.Chunk, Records(20));
        top.Set(DbSections.CommonEvents.Chunk, Records(1));
        if (is2003)
        {
            // Every RPG Maker 2003 database has these three fields, empty.
            foreach (int unused in (ReadOnlySpan<int>)[0x1B, 0x1C, 0x1F]) top.Set(unused, []);

            var battle = new ChunkList();
            var list = new SortedDictionary<int, ChunkList>();
            for (int i = 0; i < NewBattleCommands.Length; i++)
            {
                var command = new ChunkList();
                command.Set(1, encoding.GetBytes(NewBattleCommands[i].Name));
                if (NewBattleCommands[i].Type != 0) command.SetInt(2, NewBattleCommands[i].Type);
                list[i + 1] = command;
            }
            battle.Set(LcfSchema.Struct("BattleCommands").Field("commands")!.Id, LcfIO.ArrayBytes(list));
            top.Set(DbSections.Battle.Chunk, LcfIO.StructBytes(battle));

            var classes = Table(1);
            classes[1].Set(LcfSchema.Struct("Class").Field("battle_commands")!.Id, commands);
            top.Set(DbSections.Classes.Chunk, LcfIO.ArrayBytes(classes));

            var battlers = Table(1);
            var poses = Table(BattlerPoses);
            for (int i = 0; i < NewPoses.Length; i++) poses[i + 1].Set(1, encoding.GetBytes(NewPoses[i]));
            var battler = LcfSchema.Struct("BattlerAnimation");
            battlers[1].Set(battler.Field("poses")!.Id, LcfIO.ArrayBytes(poses));
            battlers[1].Set(battler.Field("weapons")!.Id, LcfIO.ArrayBytes(Table(BattlerWeapons)));
            top.Set(DbSections.BattlerAnimations.Chunk, LcfIO.ArrayBytes(battlers));
        }

        using var ms = new MemoryStream();
        LcfIO.WriteHeader(ms, "LcfDataBase");
        LcfIO.WriteStruct(ms, top);
        return ms.ToArray();
    }
}
