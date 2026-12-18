using System.Runtime.InteropServices;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public readonly record struct ResourceUse(string Folder, string Name, CommandPlace? At, string Where = "");

public readonly record struct FileUses(ResourceUse First, int Count);

public static class ResourceUses
{
    private static readonly Dictionary<int, string> CommandFolders = new()
    {
        [Cmd.ChangeFace] = "FaceSet", [Cmd.HeroSprite] = "CharSet", [Cmd.HeroFace] = "FaceSet", [Cmd.VehicleGraphic] = "CharSet",
        [Cmd.SystemBgm] = "Music", [Cmd.SystemSe] = "Sound", [Cmd.SystemGraphic] = "System", [Cmd.ShowPicture] = "Picture",
        [Cmd.PlayBgm] = "Music", [Cmd.PlaySound] = "Sound", [Cmd.PlayMovie] = "Movie", [Cmd.ChangeParallax] = "Panorama",
        [Cmd.ChangeBattleBackground] = "Backdrop",
    };

    public const string FontFolder = "Font";

    public static bool IsNone(string name) => name.Length == 0 || name == "(OFF)";

    public static bool ReplacesName(EventCommand command) => command.Code == Cmd.ShowPicture && command.Arg(18) > 0 && command.Arg(19) != 0;

    public static string? FolderOf(EventCommand command) =>
        ReplacesName(command) ? null
        : CommandFolders.TryGetValue(command.Code, out string? folder) ? folder
        : command.Code == Cmd.EnemyEncounter && command.Arg(2) == 1 ? "Backdrop"
        : command.Code == Cmd.AddMoveRoute ? CommandForms.RouteFolder(command.Args)
        : null;

    public static void InCommands(EventCommand[] commands, Encoding encoding, Action<string, string, int> found, Func<byte[], string>? decode = null)
    {
        for (int line = 0; line < commands.Length; line++)
        {
            var command = commands[line];
            if (FolderOf(command) is { } folder && command.RawText.Length > 0 && (decode?.Invoke(command.RawText) ?? command.Text(encoding)) is var name &&
                !IsNone(name))
                found(folder, name, line);
            if (command.Code == Cmd.ShowStringPicture) InStringPicture(decode?.Invoke(command.RawText) ?? command.Text(encoding), name => found(name.Folder, name.Name, line));
            if (command.Code == Cmd.MoveEvent && MayNameFiles(command.Args))
                foreach (var step in MoveRoute.StepsFromArgs(command.Args, 4, encoding)) InStep(step, name => found(StepFolder(step), name, line));
        }
    }

    private static void InStringPicture(string text, Action<(string Folder, string Name)> found)
    {
        var (modes, texts) = TextPieces.Split(text);
        foreach (var (folder, segment) in (ReadOnlySpan<(string, int)>)[("System", 1), (FontFolder, 2)])
            if (modes[segment] == 0 && !IsNone(texts[segment])) found((folder, texts[segment]));
    }

    private static bool MayNameFiles(int[] args)
    {
        for (int i = 4; i < args.Length; i++)
            if (args[i] is MoveStep.ChangeGraphic or MoveStep.PlaySound) return true;
        return false;
    }

    private static string StepFolder(MoveStep step) => step.Code == MoveStep.ChangeGraphic ? "CharSet" : "Sound";

    private static void InStep(MoveStep step, Action<string> found)
    {
        if (step.Code is MoveStep.ChangeGraphic or MoveStep.PlaySound && !IsNone(step.Text)) found(step.Text);
    }

    public static List<ResourceUse> InMap(Map map, Encoding encoding)
    {
        var uses = new List<ResourceUse>();
        InMap(map, encoding, uses.Add);
        return uses;
    }

    public static void InMap(Map map, Encoding encoding, Action<ResourceUse> found, Func<byte[], string>? decode = null)
    {
        if (map.HasParallax && !IsNone(map.ParallaxName)) found(new ResourceUse("Panorama", map.ParallaxName, null, $"Map {map.Id:0000}: background"));
        foreach (var ev in map.Events.Values) InEvent(ev, map.Id, encoding, found, decode);
    }

    public static void InEvent(MapEvent ev, int mapId, Encoding encoding, Action<ResourceUse> found, Func<byte[], string>? decode = null)
    {
        foreach (var page in ev.Pages)
        {
            var at = new CommandPlace(mapId, ev.Id, page.Number, -1);
            if (page.CharSet.Length > 0) found(new ResourceUse("CharSet", page.CharSet, at));
            if (page.MoveType == EventPage.CustomRoute)
                foreach (var step in page.Route(encoding).Steps) InStep(step, name => found(new ResourceUse(StepFolder(step), name, at)));
            InCommands(page.Commands, encoding, (folder, name, line) => found(new ResourceUse(folder, name, at with { Line = line })), decode);
        }
    }

    public static Dictionary<(string Folder, string Name), FileUses> InMaps(GameSnapshot game, CancellationToken cancel = default)
    {
        int[] ids = [.. game.MapFiles.Keys.Order()];
        var parts = new Dictionary<(string, string), FileUses>[ids.Length];
        Parallel.For(0, ids.Length, Workers.Options(cancel),
            () => new Dictionary<byte[], string>(BytesComparer.Instance),
            (i, _, names) =>
            {
                Workers.Enter(cancel);
                try
                {
                    var part = parts[i] = new Dictionary<(string, string), FileUses>(FileKey.Comparer);
                    Map map;
                    try { map = game.LoadMap(ids[i]); }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException) { return names; }
                    string Decode(byte[] raw)
                    {
                        ref string? name = ref CollectionsMarshal.GetValueRefOrAddDefault(names, raw, out bool known);
                        if (!known) name = game.Encoding.GetString(raw);
                        return name!;
                    }
                    InMap(map, game.Encoding, use => Count(part, use, 1), Decode);
                    return names;
                }
                finally { Workers.Leave(); }
            },
            _ => { });
        var all = new Dictionary<(string Folder, string Name), FileUses>(FileKey.Comparer);
        foreach (var part in parts)
            if (part != null)
                foreach (var uses in part.Values) Count(all, uses.First, uses.Count);
        return all;
    }

    private static void Count(Dictionary<(string, string), FileUses> files, ResourceUse use, int count)
    {
        ref var uses = ref CollectionsMarshal.GetValueRefOrAddDefault(files, (use.Folder, use.Name), out bool seen);
        uses = seen ? uses with { Count = uses.Count + count } : new FileUses(use, count);
    }

    public static IEnumerable<ResourceUse> InTree(TreeView tree)
    {
        foreach (var node in tree.Maps.Values.OrderBy(node => node.Id))
            foreach (var use in InMapSettings(node.Id, node.MusicType, node.Music, node.BackgroundType, node.Background)) yield return use;
    }

    public static IEnumerable<ResourceUse> InMapSettings(int id, int musicType, string music, int backgroundType, string background)
    {
        if (musicType == 2 && !IsNone(music)) yield return new ResourceUse("Music", music, null, $"Map {id:0000}: BGM");
        if (backgroundType == 2 && !IsNone(background)) yield return new ResourceUse("Backdrop", background, null, $"Map {id:0000}: battle background");
    }

    public static IEnumerable<ResourceUse> InDatabase(IReadOnlyDictionary<int, ReadOnlyMemory<byte>?> parts, Encoding encoding, bool is2003)
    {
        var uses = new List<ResourceUse>();
        foreach (var section in DbSections.All)
        {
            if ((section.Only2003 && !is2003) || !parts.TryGetValue(section.Chunk, out var bytes) || bytes == null) continue;
            var def = LcfSchema.Struct(section.Struct);
            if (section.IsTable)
                foreach (var (id, record) in LcfIO.ReadItems(bytes))
                    Walk(record, def, encoding, is2003, $"{section.Label} {id:0000}", uses, section == DbSections.CommonEvents ? id : 0);
            else Walk(LcfIO.ReadStruct(bytes), def, encoding, is2003, section.Label, uses, 0);
        }
        return uses;
    }

    public static Dictionary<int, ReadOnlyMemory<byte>?> Parts(Database database) =>
        DbSections.All.ToDictionary(section => section.Chunk, section => database.Raw.Get(section.Chunk));

    private static void Walk(ChunkList record, StructDef def, Encoding encoding, bool is2003, string where, List<ResourceUse> uses, int commonEvent)
    {
        foreach (var field in def.Fields)
        {
            if (field.Only2003 && !is2003) continue;
            switch (field.Kind)
            {
                case FieldKind.Text when field.Of.Length > 0:
                    if (record.Get(field.Id) is { Length: > 0 } text && encoding.GetString(text.Span) is var name && !IsNone(name))
                        uses.Add(new ResourceUse(field.Of, name, null, $"{where}: {field.Label}"));
                    break;
                case FieldKind.Struct when record.Get(field.Id) is { } inner:
                    Walk(LcfIO.ReadStruct(inner), LcfSchema.Struct(field.Of), encoding, is2003, $"{where}: {field.Label}", uses, 0);
                    break;
                case FieldKind.Records when record.Get(field.Id) is { } records:
                    foreach (var (id, sub) in LcfIO.ReadItems(records))
                        Walk(sub, LcfSchema.Struct(field.Of), encoding, is2003, $"{where}: {field.Label} {id}", uses, 0);
                    break;
                case FieldKind.Commands when record.Get(field.Id) is { } list:
                    InCommands(EventCommand.ReadList(list), encoding, (folder, name, line) =>
                        uses.Add(commonEvent > 0 ? new ResourceUse(folder, name, new CommandPlace(0, commonEvent, 0, line))
                                                 : new ResourceUse(folder, name, null, $"{where}, line {line + 1}")));
                    break;
            }
        }
    }
}

public sealed class BytesComparer : IEqualityComparer<byte[]>
{
    public static BytesComparer Instance { get; } = new();

    public bool Equals(byte[]? a, byte[]? b) => a.AsSpan().SequenceEqual(b);

    public int GetHashCode(byte[] bytes)
    {
        var hash = new HashCode();
        hash.AddBytes(bytes);
        return hash.ToHashCode();
    }
}

public static class FileKey
{
    public static IEqualityComparer<(string Folder, string Name)> Comparer { get; } = new IgnoringCase();

    private sealed class IgnoringCase : IEqualityComparer<(string Folder, string Name)>
    {
        public bool Equals((string Folder, string Name) a, (string Folder, string Name) b) =>
            string.Equals(a.Folder, b.Folder, StringComparison.OrdinalIgnoreCase) && string.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Folder, string Name) key) =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(key.Folder), StringComparer.OrdinalIgnoreCase.GetHashCode(key.Name));
    }
}
