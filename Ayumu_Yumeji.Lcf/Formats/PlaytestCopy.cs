using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Ayumu_Yumeji.Lcf;

public readonly record struct Starter(int Actor, int Level, int[] Worn);

public static class PlaytestCopy
{
    private const string DatabaseName = "RPG_RT.ldb";
    private const uint WriteAccess = 0x40000000, ShareAll = 7, OpenExisting = 3, BackupSemantics = 0x02000000, OpenReparsePoint = 0x00200000;
    private const uint SetReparsePoint = 0x000900A4, MountPointTag = 0xA0000003;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint creation, uint flags, nint template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, int inputSize, nint output, int outputSize, out int returned, nint overlapped);

    public static void Make(string source, string copy, Encoding encoding, bool noEncounters, IReadOnlyList<Starter> party)
    {
        string? Find(string name) => Directory.EnumerateFiles(source).FirstOrDefault(file => string.Equals(Path.GetFileName(file), name, StringComparison.OrdinalIgnoreCase));
        string? original = Find(EasyProject.TreeFile) != null && Find(EasyProject.DatabaseFile) is { } project ? project : Find(DatabaseName);
        if (original == null) throw new FileNotFoundException($"The game has no {DatabaseName} to change for the playtest.");
        Directory.CreateDirectory(copy);
        string database = Path.Combine(copy, Path.GetFileName(original));
        Mirror(source, copy, database);
        if (File.Exists(database)) File.Delete(database);
        File.WriteAllBytes(database, Changed(original, encoding, noEncounters, party));
    }

    private static byte[] Changed(string path, Encoding encoding, bool noEncounters, IReadOnlyList<Starter> party)
    {
        var db = Database.Load(path, encoding);
        if (noEncounters)
        {
            var rate = LcfSchema.Struct("Terrain").Field("encounter_rate")!;
            foreach (var terrain in db.Table(DbSections.Terrain).Values) LcfValue.SetInt(terrain, rate, 0);
            db.Touch(DbSections.Terrain);
        }
        if (party.Count > 0)
        {
            var def = LcfSchema.Struct("Actor");
            foreach (var (actor, level, worn) in party)
            {
                if (!db.Table(DbSections.Actors).TryGetValue(actor, out var record)) continue;
                LcfValue.SetInt(record, def.Field("initial_level")!, level);
                record.Set(def.Field("initial_equipment")!.Id, LcfIO.NumberBytes<short>([.. worn.Select(item => (short)item)]));
            }
            db.Touch(DbSections.Actors);
        }
        return ProjectFiles.ForFile(path, db.ToBytes(), LcfPart.Database, encoding, db.Is2003);
    }

    private static void Mirror(string source, string copy, string database)
    {
        bool linking = PlayFolder.SameDrive(source, copy);
        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { database };
        foreach (var entry in new DirectoryInfo(source).EnumerateFileSystemInfos())
        {
            string target = Path.Combine(copy, entry.Name);
            if (entry is DirectoryInfo)
            {
                wanted.Add(target);
                Junction(target, entry.FullName);
            }
            else if (!Game.IsSave(entry.Name) && !SafeWrite.IsKept(entry.FullName) && !string.Equals(entry.Name, Path.GetFileName(database), StringComparison.OrdinalIgnoreCase))
            {
                wanted.Add(target);
                PlayFolder.Bring(entry.FullName, target, linking);
            }
        }
        foreach (var stale in new DirectoryInfo(copy).EnumerateFileSystemInfos().Where(entry => !wanted.Contains(entry.FullName)))
            Remove(stale);
    }

    private static void Remove(FileSystemInfo entry)
    {
        if (!entry.Exists && entry.LinkTarget == null) return;
        if (entry is FileInfo file && entry.Exists) file.IsReadOnly = false;
        if (entry is DirectoryInfo dir) dir.Delete(dir.LinkTarget == null && !entry.Attributes.HasFlag(FileAttributes.ReparsePoint));
        else entry.Delete();
    }

    private static void Junction(string path, string target)
    {
        var have = new DirectoryInfo(path);
        if ((have.Exists || have.LinkTarget != null) && have.LinkTarget is { } current && string.Equals(Path.TrimEndingDirectorySeparator(current), Path.TrimEndingDirectorySeparator(target), StringComparison.OrdinalIgnoreCase)) return;
        Remove(have);
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(path, target);
            return;
        }
        Directory.CreateDirectory(path);
        byte[] substitute = Encoding.Unicode.GetBytes(@"\??\" + target), print = Encoding.Unicode.GetBytes(target);
        int data = 8 + substitute.Length + 2 + print.Length + 2;
        var buffer = new byte[8 + data];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, MountPointTag);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(4), (ushort)data);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(10), (ushort)substitute.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(12), (ushort)(substitute.Length + 2));
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(14), (ushort)print.Length);
        substitute.CopyTo(buffer, 16);
        print.CopyTo(buffer, 16 + substitute.Length + 2);
        using var handle = CreateFile(path, WriteAccess, ShareAll, 0, OpenExisting, BackupSemantics | OpenReparsePoint, 0);
        if (handle.IsInvalid || !DeviceIoControl(handle, SetReparsePoint, buffer, buffer.Length, 0, 0, out _, 0))
        {
            int error = Marshal.GetLastWin32Error();
            Directory.Delete(path);
            throw new IOException($"Could not link the folder {Path.GetFileName(path)} for the playtest (error {error}).");
        }
    }
}
