using System.Globalization;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public static class PlayerLimits
{
    public const int MostInt = int.MaxValue, MostShort = short.MaxValue, MostByte = byte.MaxValue;
    public const int Tenths = MostInt / 60, TimerSeconds = (MostInt - 59) / 60, PanSquares = MostInt / 256;
    public const int ParallaxSpeed = 30, BackgroundSpeed = 29, Digits = 10, LeastTempo = 10, MostTempo = 400;

    public static int Seconds(int minutes, int seconds) => (int)Math.Clamp(minutes * 60L + Math.Clamp(seconds, 0, 59), 0, TimerSeconds);
}

public enum Measure { None, Variable, Money, Items, Level, Hp, Mp, Parameter, Picture }

public sealed class RuntimeLimits
{
    private static readonly Dictionary<Measure, (int Rpg2000, int Rpg2003)> OfficialLimits = new()
    {
        [Measure.Variable] = (999_999, 9_999_999), [Measure.Money] = (999_999, 999_999), [Measure.Items] = (99, 99),
        [Measure.Level] = (50, 99), [Measure.Hp] = (999, 9_999), [Measure.Mp] = (999, 999), [Measure.Parameter] = (999, 999),
    };

    private static readonly (Measure Measure, int Most)[] StatDelimiter =
        [(Measure.Hp, 9_999_999), (Measure.Mp, 9_999_999), (Measure.Parameter, 999_999)];

    private static readonly (Measure Measure, int Most)[] ItalianPatch =
        [(Measure.Variable, 999_999_999), (Measure.Money, 9_999_999), (Measure.Hp, 99_999), (Measure.Mp, 9_999), (Measure.Parameter, 9_999)];

    private static readonly (Measure Measure, string Field)[] EasyRpgFields =
    [
        (Measure.Hp, "easyrpg_max_actor_hp"), (Measure.Level, "easyrpg_max_level"), (Measure.Items, "easyrpg_max_item_count"),
        (Measure.Variable, "easyrpg_variable_max_value"), (Measure.Mp, "easyrpg_max_actor_sp"), (Measure.Parameter, "easyrpg_max_stat_base_value"),
    ];

    private static readonly Dictionary<(string Struct, string Field), Measure> Fields = new()
    {
        [("Actor", "initial_level")] = Measure.Level, [("Actor", "final_level")] = Measure.Level, [("Learning", "level")] = Measure.Level,
        [("Item", "price")] = Measure.Money, [("Item", "sp_cost")] = Measure.Mp, [("Skill", "sp_cost")] = Measure.Mp,
        [("TroopPageCondition", "variable_value")] = Measure.Variable,
    };

    public static readonly Measure[] Curves = [Measure.Hp, Measure.Mp, Measure.Parameter, Measure.Parameter, Measure.Parameter, Measure.Parameter];

    public static Measure Of(string structName, string field) => Fields.GetValueOrDefault((structName, field));

    public static int Official(Measure measure, bool is2003) => is2003 ? OfficialLimits[measure].Rpg2003 : OfficialLimits[measure].Rpg2000;

    private enum Build { Unknown, Legacy, Updated, English }

    private readonly Dictionary<Measure, int> _own = [], _easy = [];
    private int _easyLeast;
    private bool _runsNewer;
    private readonly Dictionary<(Measure, bool, bool), (string Line, string Text)> _notes = [];

    private string Engine { get; init; } = "";

    public bool Maniac { get; private init; }

    public bool EasyRpg { get; private init; }

    public bool Commands2003 { get; private init; }

    public static RuntimeLimits Detect(Game game)
    {
        var ini = Game.ReadIni(game.FileOf("EasyRPG.ini"), out _);
        var exe = game.FileOf("RPG_RT.exe") is { } path ? Exe.Read(path) : null;
        bool is2003 = game.Database.Is2003, unknown = false;
        var build = Build.Unknown;
        foreach (var named in (ReadOnlySpan<(bool, Build)?>)[Named(ini.GetValueOrDefault("engine")), exe?.Engine])
            if (named is (var engine, var made) && made > build) (is2003, build) = (engine, made);
        if (build == Build.Unknown) (build, unknown) = (Build.English, true);
        bool On(string key) => ini.GetValueOrDefault(key) is { Length: > 0 } value && value != "0" && !value.Equals("false", StringComparison.OrdinalIgnoreCase);
        bool maniacs = exe?.Maniacs > 0 || On("maniac") || game.FileOf("accord.dll") != null, dynRpg = game.FileOf("dynloader.dll") != null || On("dynrpg");

        var limits = new RuntimeLimits
        {
            Engine = is2003 ? "RPG Maker 2003" : "RPG Maker 2000", Maniac = maniacs, EasyRpg = On("easyrpg"),
            Commands2003 = game.Database.Is2003 || On("rpg2k3commands"),
        };
        foreach (var (measure, (of2000, of2003)) in OfficialLimits) limits._own[measure] = limits._easy[measure] = is2003 ? of2003 : of2000;
        limits._own[Measure.Picture] = build switch
        {
            Build.Legacy => is2003 ? 40 : 20,
            Build.Updated => is2003 && dynRpg ? 2000 : 50,
            _ => 1000,
        };
        limits._easy[Measure.Picture] = PlayerLimits.MostInt;
        var system = game.Database.Single(DbSections.System);
        var fields = LcfSchema.Struct("System");
        int Easy(string key) => LcfValue.Int(system, fields.Field(key)!, game.Database.Is2003);
        limits._easyLeast = Easy("easyrpg_variable_min_value") is var least && least != 0 ? least : -limits._easy[Measure.Variable];
        foreach (var (measure, field) in EasyRpgFields)
            if (Easy(field) is var raised && raised != -1 && (measure != Measure.Variable || raised != 0)) limits._easy[measure] = raised;
        limits.Raise(StatDelimiter, exe?.StatDelimiter == true, unknown);
        limits.Raise(ItalianPatch, exe?.Italian == true, unknown && is2003);
        if (maniacs || unknown && is2003) limits._own[Measure.Variable] = limits._own[Measure.Picture] = PlayerLimits.MostInt;
        if (maniacs) (limits._easy[Measure.Variable], limits._easyLeast) = (PlayerLimits.MostInt, -PlayerLimits.MostInt);
        limits._runsNewer = is2003 && build >= Build.English || maniacs || On("rpg2k3commands");
        return limits;
    }

    private void Raise((Measure Measure, int Most)[] patch, bool found, bool could)
    {
        if (!found && !could) return;
        foreach (var (measure, most) in patch)
        {
            _own[measure] = Math.Max(_own[measure], most);
            if (!found) continue;
            _easy[measure] = Math.Max(_easy[measure], most);
            if (measure == Measure.Variable) _easyLeast = Math.Min(_easyLeast, -most);
        }
    }

    public int Most(Measure measure) => _easy[measure];

    public string? Note(Measure measure, long value) => Find(measure, value)?.Text;

    public string? Line(Measure measure, long value) => Find(measure, value)?.Line;

    public string? Newer(bool used) => used && !_runsNewer
        ? "Neither this game's RPG_RT nor EasyRPG Player runs this. It needs RPG_RT 1.10 or later, or RPG Maker 2003 commands ticked in Player settings on the Game tab."
        : null;

    private const string ManiacNote = "Only the Maniac Patch runs this. EasyRPG Player runs it with Maniac Patch ticked in Player settings on the Game tab.";

    private const string ManiacOnlyNote = "Only the Maniac Patch runs this. EasyRPG Player doesn't.";

    private const string UnreleasedNote = "Only EasyRPG Player runs this, and no released version does yet.";

    public string? Missing(int code) =>
        CommandEdit.Unreleased(code) ? UnreleasedNote
        : CommandEdit.IsManiac(code) && !Maniac ? (CommandEdit.OnlyManiacRuns(code) ? ManiacOnlyNote : ManiacNote)
        : CommandEdit.IsEasyRpg(code) && !EasyRpg ? "Only EasyRPG Player runs this, with EasyRPG extensions ticked in Player settings on the Game tab."
        : null;

    public string? ManiacOnly(bool used) => used && !Maniac ? ManiacNote : null;

    private (string Line, string Text)? Find(Measure measure, long value)
    {
        if (measure == Measure.None) return null;
        bool below = value < 0;
        int own = _own[measure];
        if (below ? value >= -own : value <= own) return null;
        bool easy = below ? value >= _easyLeast : value <= _easy[measure];
        if (_notes.TryGetValue((measure, below, easy), out var note)) return note;
        string limit = (below ? -own : own).ToString("N0", CultureInfo.InvariantCulture), way = below ? "lower" : "higher";
        string line = $"{Engine}'s own player stops at {limit}.";
        return _notes[(measure, below, easy)] = (line, line + " " +
            (easy ? $"Only EasyRPG Player goes {way}." : $"EasyRPG Player goes {way} when the game raises its limit."));
    }

    private static (bool, Build)? Named(string? engine) => engine?.ToLowerInvariant() switch
    {
        "rpg2k" or "2000" => (false, Build.Legacy),
        "rpg2kv150" or "2000v150" => (false, Build.Updated),
        "rpg2ke" or "2000e" => (false, Build.English),
        "rpg2k3" or "2003" => (true, Build.Legacy),
        "rpg2k3v105" or "2003v105" => (true, Build.Updated),
        "rpg2k3e" or "2003e" => (true, Build.English),
        _ => null,
    };

    private sealed record Exe((bool, Build)? Engine, int Maniacs, bool StatDelimiter, bool Italian)
    {
        public static Exe? Read(string path)
        {
            try { return Parse(File.ReadAllBytes(path)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
        }

        private static Exe? Parse(byte[] b)
        {
            int U16(long at) => at >= 0 && at + 2 <= b.Length ? BitConverter.ToUInt16(b, (int)at) : 0;
            int U32(long at) => at >= 0 && at + 4 <= b.Length ? BitConverter.ToInt32(b, (int)at) : 0;
            int pe = U32(0x3C);
            if (U32(pe) != 0x4550 || U16(pe + 4) is not (0x14C or 0x8664)) return null;
            int code = 0, codeAt = 0, cherry = 0, geep = 0, resources = -1, resourcesAt = 0;
            for (int i = 0, table = pe + 24 + U16(pe + 20); i < U16(pe + 6) && table + i * 40 + 40 <= b.Length; i++)
            {
                int at = table + i * 40, size = Math.Max(U32(at + 8), U32(at + 16));
                string name = Encoding.ASCII.GetString(b, at, 8).TrimEnd('\0');
                if (name == "CODE") (code, codeAt) = (size, U32(at + 20));
                else if (name.StartsWith("CHER", StringComparison.Ordinal)) cherry = size;
                else if (name == "GEEP") geep = size;
                else if (name == ".rsrc") (resources, resourcesAt) = (U32(at + 20), U32(at + 12));
            }

            string Name(int at) => at >= 0 && at + 2 <= b.Length ? Encoding.Unicode.GetString(b, at + 2, Math.Min(U16(at) * 2, b.Length - at - 2) & ~1) : "";
            IEnumerable<(int Id, string Name, int Data)> Entries(int directory)
            {
                int at = resources + directory, count = U16(at + 12) + U16(at + 14);
                for (int i = 0; i < count && at + 24 + i * 8 <= b.Length; i++)
                {
                    int id = U32(at + 16 + i * 8);
                    yield return (id, id < 0 ? Name(resources + (id & 0x7FFFFFFF)) : "", U32(at + 20 + i * 8));
                }
            }
            static int Into(int data) => data < 0 ? data & 0x7FFFFFFF : -1;

            int logos = 0;
            ReadOnlySpan<byte> info = [];
            if (resources >= 0)
                foreach (var (id, name, data) in Entries(0))
                {
                    if (name == "XYZ" && Into(data) is >= 0 and var logo) logos = Entries(logo).Count();
                    if (id != 16 || Into(data) is not (>= 0 and var kind) || Entries(kind).FirstOrDefault() is not { Data: < 0 } language) continue;
                    if (Entries(Into(language.Data)).FirstOrDefault() is not { Data: >= 0 } leaf) continue;
                    int at = U32(resources + leaf.Data) - resourcesAt + resources, size = U32(resources + leaf.Data + 4);
                    if (at >= 0 && size > 0 && at + size <= b.Length) info = b.AsSpan(at, size);
                }
            if (info.IndexOf(Encoding.Unicode.GetBytes("EasyRPG Player")) >= 0) return new(null, 0, false, false);

            int[]? version = null;
            if (info.IndexOf((ReadOnlySpan<byte>)[0xBD, 0x04, 0xEF, 0xFE]) is >= 0 and var sign && sign + 24 <= info.Length)
            {
                int high = BitConverter.ToInt32(info[(sign + 16)..]), low = BitConverter.ToInt32(info[(sign + 20)..]);
                version = [high >> 16 & 0xFF, high & 0xFF, low >> 16 & 0xFF, low & 0xFF];
            }
            int maniacs = 0;
            if (info.IndexOf(Encoding.Unicode.GetBytes("Maniacs, v")) is >= 0 and var mark)
            {
                var after = info[(mark + 20)..];
                string digits = Encoding.Unicode.GetString(after[..Math.Min(12, after.Length & ~1)]);
                maniacs = int.TryParse(string.Concat(digits.Where(char.IsAsciiDigit)), out int number) ? number : 0;
            }

            (bool, Build)? engine;
            if (version == null)
                engine = logos switch
                {
                    3 => (false, Build.Legacy),
                    1 when code > 0xB0000 => (true, code >= 0xC7400 ? Build.Updated : Build.Legacy),
                    1 => (false, Build.Updated),
                    _ => null,
                };
            else if (logos == 0 && version is [1, 1, 2, 1] && code == 0 && cherry == 0)
            {
                engine = (true, Build.English);
                if (maniacs == 0 && geep > 0) maniacs = 1;
            }
            else
                engine = logos != 1 ? null : (version[0], version[1], version[2]) switch
                {
                    (1, 6, _) => (false, Build.English),
                    (1, 0, < 5) => (true, Build.Legacy),
                    (1, 0, _) => (true, Build.Updated),
                    (1, 1, _) => (true, Build.English),
                    _ => null,
                };

            bool At(int offset, string text) =>
                codeAt + offset + text.Length <= b.Length && b.AsSpan(codeAt + offset, text.Length).SequenceEqual(Encoding.ASCII.GetBytes(text));
            bool statDelimiter = code switch { 0x9CC00 => At(0x07DAA6, "XXX"), 0xC8E00 => At(0x09D279, "XXX"), 0xC9000 => At(0x09C5AD, "XXX"), _ => false };
            return new(engine, maniacs, statDelimiter, code == 0xC8E00 && At(0x08EBE0, "NoTitolo"));
        }
    }
}
