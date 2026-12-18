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

[Flags]
public enum Players { None = 0, RpgRt = 1, EasyRpg = 2 }

public readonly record struct Feature(int Maniac = 0, bool EasyRpgSkips = false, bool EasyRpgOnly = false, bool Unreleased = false, bool Newer = false,
                                      bool NewerOrManiac = false, bool EasyRpgAnyway = false)
{
    public Feature With(Feature other) => new(Math.Max(Maniac, other.Maniac), EasyRpgSkips || other.EasyRpgSkips, EasyRpgOnly || other.EasyRpgOnly,
                                              Unreleased || other.Unreleased, Newer || other.Newer, NewerOrManiac || other.NewerOrManiac,
                                              EasyRpgAnyway && other.EasyRpgAnyway);
}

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

    public static readonly (string Key, string Name)[] Engines =
    [
        ("rpg2k", "RPG Maker 2000"), ("rpg2kv150", "RPG Maker 2000 1.50"), ("rpg2ke", "RPG Maker 2000 English"),
        ("rpg2k3", "RPG Maker 2003"), ("rpg2k3v105", "RPG Maker 2003 1.05"), ("rpg2k3e", "RPG Maker 2003 English"),
    ];

    public const string PlayerFile = "EasyRPG.ini", PatchSection = "Patch";

    public static readonly string[] PatchKeys =
    [
        "EasyRPG", "DynRPG", "Maniac", "CommonThisEvent", "PicUnlock", "KeyPatch", "RPG2k3Commands", "AntiLagSwitch", "DirectMenu", "BetterAEP",
        "PowerMode2003", "EncounterAlert.Switch", "EncounterAlert.Var", "MonSca.MaxHP", "MonSca.MaxSP", "MonSca.Attack", "MonSca.Defense",
        "MonSca.Spirit", "MonSca.Agility", "MonSca.Experience", "MonSca.Money", "MonSca.ItemId", "MonSca.ItemDropRate", "MonSca.LevelScaling",
        "MonSca.Plus", "EXPlus.VarExpBoost", "EXPlus.VarActorInParty", "GuardRevamp.NormalDefense", "GuardRevamp.StrongDefense",
    ];

    private const int OldManiac = 200128, RewrittenManiac = 211010;

    public static Measure Of(string structName, string field) => Fields.GetValueOrDefault((structName, field));

    public static int Official(Measure measure, bool is2003) => is2003 ? OfficialLimits[measure].Rpg2003 : OfficialLimits[measure].Rpg2000;

    private enum Build { Unknown, Legacy, Updated, English }

    private sealed class Runtime
    {
        public bool Is2003;
        public Build Build;
        public int Maniac;
        public bool Extensions, Commands2003E;
        public readonly Dictionary<Measure, int> Most = [];
        public int Least;
    }

    private readonly Runtime _own = new(), _easy = new();
    private readonly Dictionary<(Measure, bool, bool, bool), (string Line, string Text)> _notes = [];
    private readonly Dictionary<(Feature, bool), string?> _says = [];

    public Players Targets { get; private init; }

    public bool HasRpgRt { get; private init; }

    public string RpgRtName { get; private init; } = "";

    public IReadOnlyDictionary<string, int> Detected { get; private init; } = new Dictionary<string, int>();

    public bool Maniac { get; private init; }

    public bool ManiacLoops => (!Own || _own.Maniac > 0) && (!Easy || _easy.Maniac > 0);

    public bool Commands2003 { get; private init; }

    private bool Own => (Targets & Players.RpgRt) != 0;

    private bool Easy => (Targets & Players.EasyRpg) != 0;

    public static RuntimeLimits Detect(Game game)
    {
        var ini = game.Ini(PlayerFile);
        string? Get(string section, string key) => ini.Get(section, key, game.IniEncoding);
        string? enginePath = Get("Game", "EnginePath") is { Length: > 0 } named ? named : null;
        var exe = game.FileOf("RPG_RT.exe") is { } path ? Exe.Read(path) : null;
        var probe = enginePath != null ? game.FileOf(enginePath) is { } other ? Exe.Read(other) : null : exe;
        bool overridden = Array.Exists(PatchKeys, key => Get(PatchSection, key) != null);
        bool Tick(string key) => Get(PatchSection, key)?.Trim().ToLowerInvariant() is "1" or "true" or "yes" or "on";
        bool Has(string file) => game.FileOf(file) != null;

        var easyEngine = Named(Get("Game", "Engine"));
        bool engineFromExe = easyEngine == null && probe is { IsEasyRpg: false, Engine: not null };
        easyEngine ??= engineFromExe ? probe!.Engine : null;
        var detected = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (engineFromExe && probe!.Maniac > 0) detected["Maniac"] = probe.Stated > 0 ? probe.Stated : 1;
        else if (Has("accord.dll")) detected["Maniac"] = 1;
        if (Has("dynloader.dll")) detected["DynRPG"] = 1;
        if (Has("harmony.dll")) detected["KeyPatch"] = 1;
        if (Has("warp.dll")) detected["PowerMode2003"] = 1;
        int easyManiac = overridden ? Leading(Get(PatchSection, "Maniac")) : detected.GetValueOrDefault("Maniac");

        bool hasOwn = exe is { IsEasyRpg: false };
        bool is2003 = game.Database.Is2003, unknown = exe?.Engine == null;
        var build = Build.English;
        if (exe?.Engine is var (engine, made)) (is2003, build) = (engine, made);
        int ownManiac = exe?.Maniac > 0 ? exe.Maniac : hasOwn && is2003 && Has("accord.dll") ? int.MaxValue : 0;

        var found = Players.None;
        if (hasOwn) found |= Players.RpgRt;
        if (!hasOwn || game.IsEasyRpg || Has(PlayerFile) || Has("Player.exe") || Has("EasyRPG Player.exe") || Has("easyrpg-player.exe")) found |= Players.EasyRpg;
        var chosen = (game.Players ?? found) & (hasOwn ? Players.RpgRt | Players.EasyRpg : Players.EasyRpg);
        if (chosen == Players.None) chosen = Players.EasyRpg;

        var limits = new RuntimeLimits
        {
            Targets = chosen, HasRpgRt = hasOwn, Detected = detected,
            RpgRtName = hasOwn ? NameOf(unknown ? null : (is2003, build), ownManiac) : "",
            Maniac = (chosen & Players.RpgRt) != 0 && ownManiac > 0 || (chosen & Players.EasyRpg) != 0 && easyManiac > 0,
            Commands2003 = game.Database.Is2003 || Tick("RPG2k3Commands"),
        };
        var (own, easy) = (limits._own, limits._easy);
        (own.Is2003, own.Build, own.Maniac) = (is2003, build, ownManiac);
        var (easy2003, easyBuild) = easyEngine ?? (game.Database.Is2003 && !Has("ultimate_rt_eb.dll") ? (true, Build.Legacy) : (game.Database.Is2003, Build.English));
        (easy.Is2003, easy.Build, easy.Maniac, easy.Extensions) = (easy2003, easyBuild, easyManiac, Tick("EasyRPG"));
        easy.Commands2003E = easy2003 && easyBuild == Build.English || Tick("RPG2k3Commands");
        own.Commands2003E = is2003 && build == Build.English || ownManiac > 0;

        foreach (var (measure, (of2000, of2003)) in OfficialLimits)
            (own.Most[measure], easy.Most[measure]) = (is2003 ? of2003 : of2000, easy2003 ? of2003 : of2000);
        bool dynRpg = Has("dynloader.dll");
        own.Most[Measure.Picture] = unknown ? 1000 : build switch
        {
            Build.Legacy => is2003 ? 40 : 20,
            Build.Updated => is2003 && dynRpg ? 2000 : 50,
            _ => 1000,
        };
        easy.Most[Measure.Picture] = PlayerLimits.MostInt;
        own.Least = -own.Most[Measure.Variable];
        var system = game.Database.Single(DbSections.System);
        var fields = LcfSchema.Struct("System");
        int Easy(string key) => LcfValue.Int(system, fields.Field(key)!, game.Database.Is2003);
        easy.Least = Easy("easyrpg_variable_min_value") is var least && least != 0 ? least : -easy.Most[Measure.Variable];
        foreach (var (measure, field) in EasyRpgFields)
            if (Easy(field) is var raised && raised != -1 && (measure != Measure.Variable || raised != 0)) easy.Most[measure] = raised;
        limits.Raise(StatDelimiter, exe?.StatDelimiter == true, probe?.StatDelimiter == true, unknown);
        limits.Raise(ItalianPatch, exe?.Italian == true, probe?.Italian == true, unknown && is2003);
        if (ownManiac > 0 || unknown && is2003) (own.Most[Measure.Variable], own.Most[Measure.Picture], own.Least) = (PlayerLimits.MostInt, PlayerLimits.MostInt, -PlayerLimits.MostInt);
        if (easyManiac > 0) (easy.Most[Measure.Variable], easy.Least) = (PlayerLimits.MostInt, -PlayerLimits.MostInt);
        return limits;
    }

    private void Raise((Measure Measure, int Most)[] patch, bool own, bool easy, bool could)
    {
        foreach (var (measure, most) in patch)
        {
            if (own || could) _own.Most[measure] = Math.Max(_own.Most[measure], most);
            if (measure == Measure.Variable && (own || could)) _own.Least = Math.Min(_own.Least, -most);
            if (!easy) continue;
            _easy.Most[measure] = Math.Max(_easy.Most[measure], most);
            if (measure == Measure.Variable) _easy.Least = Math.Min(_easy.Least, -most);
        }
    }

    private static int Leading(string? text)
    {
        var digits = (text ?? "").Trim().TakeWhile(char.IsAsciiDigit).ToArray();
        return digits.Length > 0 && int.TryParse(digits, out int value) ? value : 0;
    }

    private static string NameOf((bool Is2003, Build Build)? engine, int maniac)
    {
        string name = engine is var (is2003, build) ? Array.Find(Engines, e => Named(e.Key) == (is2003, build)).Name : "RPG Maker";
        if (maniac == 0) return name;
        string era = maniac switch
        {
            int.MaxValue => "",
            OldManiac => " from 2020/01/28 or earlier",
            RewrittenManiac => " from 2021",
            _ => " from " + Date(maniac),
        };
        return $"RPG Maker 2003 with the Maniac Patch{era}";
    }

    private static string Date(int version) => $"20{version / 10000:00}/{version / 100 % 100:00}/{version % 100:00}";

    public int Most(Measure measure) => _easy.Most[measure];

    public string? Note(Measure measure, long value) => Find(measure, value)?.Text;

    public string? Line(Measure measure, long value) => Find(measure, value)?.Line;

    public string? Runs(Feature feature) => Says(feature, false);

    public string? Uses(Feature feature) => Says(feature, true);

    private enum Why { None, EasyRpgOnly, Maniac, LaterManiac, Newer, ManiacOff, ExtensionsOff, Commands2003Off, Unreleased, Unsupported }

    private Why OwnLacks(Feature feature) =>
        feature.EasyRpgOnly || feature.Unreleased ? Why.EasyRpgOnly
        : feature.Maniac > 0 && _own.Maniac == 0 ? Why.Maniac
        : feature.Maniac > _own.Maniac ? Why.LaterManiac
        : (feature.Newer || feature.NewerOrManiac) && !_own.Commands2003E ? Why.Newer
        : Why.None;

    private Why EasyLacks(Feature feature) =>
        feature.Unreleased ? Why.Unreleased
        : feature.EasyRpgSkips ? Why.Unsupported
        : feature.EasyRpgOnly && !_easy.Extensions ? Why.ExtensionsOff
        : feature.Maniac > 0 && _easy.Maniac == 0 && !feature.EasyRpgAnyway ? Why.ManiacOff
        : (feature.Newer || feature.NewerOrManiac && _easy.Maniac == 0) && !_easy.Commands2003E ? Why.Commands2003Off
        : Why.None;

    private string? Says(Feature feature, bool uses)
    {
        if (_says.TryGetValue((feature, uses), out string? said)) return said;
        var own = Own ? OwnLacks(feature) : Why.None;
        var easy = Easy ? EasyLacks(feature) : Why.None;
        if (own == Why.None && easy == Why.None) return _says[(feature, uses)] = null;
        string verb = uses ? "use" : "run";
        string text = (own != Why.None, easy != Why.None) switch
        {
            (true, true) => $"Neither this game's RPG_RT nor EasyRPG Player {verb}s this.",
            (true, false) => $"This game's RPG_RT doesn't {verb} this.",
            _ => $"EasyRPG Player doesn't {verb} this.",
        };
        string? ownHint = own switch
        {
            Why.EasyRpgOnly when !Easy => feature.Unreleased ? $"No released version of EasyRPG Player {verb}s it yet." : $"Only EasyRPG Player {verb}s it.",
            Why.Maniac or Why.LaterManiac when feature.Maniac > 1 => $"It needs the Maniac Patch from {Date(feature.Maniac)} or later.",
            Why.Maniac => "It needs the Maniac Patch.",
            Why.Newer => "It needs RPG_RT 1.10 or later.",
            _ => null,
        };
        string? easyHint = easy switch
        {
            Why.ManiacOff => $"EasyRPG Player {verb}s it with Maniac Patch ticked in Player settings on the Game tab.",
            Why.ExtensionsOff => $"EasyRPG Player {verb}s it with EasyRPG extensions ticked in Player settings on the Game tab.",
            Why.Commands2003Off => $"EasyRPG Player {verb}s it with RPG Maker 2003 commands ticked in Player settings on the Game tab.",
            Why.Unreleased => $"No released version of EasyRPG Player {verb}s it yet.",
            _ => null,
        };
        foreach (string? hint in (ReadOnlySpan<string?>)[ownHint, easyHint])
            if (hint != null) text += " " + hint;
        return _says[(feature, uses)] = text;
    }

    private (string Line, string Text)? Find(Measure measure, long value)
    {
        if (measure == Measure.None) return null;
        bool below = value < 0;
        long Bound(Runtime runtime) => below ? measure == Measure.Variable ? runtime.Least : -runtime.Most[measure] : runtime.Most[measure];
        bool Fails(Runtime runtime) => below ? value < Bound(runtime) : value > Bound(runtime);
        bool own = Own && Fails(_own), easy = Easy && Fails(_easy);
        if (!own && !easy) return null;
        if (_notes.TryGetValue((measure, below, own, easy), out var known)) return known;
        string Limit(Runtime runtime) => Bound(runtime).ToString("N0", CultureInfo.InvariantCulture);
        string way = below ? "lower" : "higher";
        string line = (own, easy) switch
        {
            (true, true) when Bound(_own) == Bound(_easy) => $"This game's RPG_RT and EasyRPG Player stop at {Limit(_own)}.",
            (true, true) => $"This game's RPG_RT stops at {Limit(_own)} and EasyRPG Player at {Limit(_easy)}.",
            (true, false) => $"This game's RPG_RT stops at {Limit(_own)}.",
            _ => $"EasyRPG Player stops at {Limit(_easy)}.",
        };
        string more = !easy && Easy ? $" EasyRPG Player goes {way}."
                    : easy && Array.Exists(EasyRpgFields, f => f.Measure == measure) ? $" EasyRPG Player goes {way} when the game raises its limit."
                    : "";
        return _notes[(measure, below, own, easy)] = (line, line + more);
    }

    private static (bool, Build)? Named(string? engine) => engine?.Trim().ToLowerInvariant() switch
    {
        "rpg2k" or "2000" => (false, Build.Legacy),
        "rpg2kv150" or "2000v150" => (false, Build.Updated),
        "rpg2ke" or "2000e" => (false, Build.English),
        "rpg2k3" or "2003" => (true, Build.Legacy),
        "rpg2k3v105" or "2003v105" => (true, Build.Updated),
        "rpg2k3e" or "2003e" => (true, Build.English),
        _ => null,
    };

    private sealed record Exe((bool, Build)? Engine, int Maniac, int Stated, bool StatDelimiter, bool Italian, bool IsEasyRpg = false)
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
            if (info.IndexOf(Encoding.Unicode.GetBytes("EasyRPG Player")) >= 0) return new(null, 0, 0, false, false, true);

            int[]? version = null;
            if (info.IndexOf((ReadOnlySpan<byte>)[0xBD, 0x04, 0xEF, 0xFE]) is >= 0 and var sign && sign + 24 <= info.Length)
            {
                int high = BitConverter.ToInt32(info[(sign + 16)..]), low = BitConverter.ToInt32(info[(sign + 20)..]);
                version = [high >> 16 & 0xFF, high & 0xFF, low >> 16 & 0xFF, low & 0xFF];
            }
            int stated = 0;
            if (info.IndexOf(Encoding.Unicode.GetBytes("Maniacs, v")) is >= 0 and var mark)
            {
                var after = info[(mark + 20)..];
                string digits = Encoding.Unicode.GetString(after[..Math.Min(12, after.Length & ~1)]);
                stated = int.TryParse(string.Concat(digits.Where(char.IsAsciiDigit)), out int number) ? number : 0;
            }
            int maniac = stated;

            (bool, Build)? engine;
            bool hacked = version is [1, 1, 2, 1];
            if (version == null)
                engine = logos switch
                {
                    3 => (false, Build.Legacy),
                    1 when code > 0xB0000 => (true, code >= 0xC7400 ? Build.Updated : Build.Legacy),
                    1 => (false, Build.Updated),
                    _ => null,
                };
            else if (logos == 0)
            {
                engine = hacked && code == 0 && cherry == 0 ? (true, Build.English) : null;
                if (engine != null && maniac == 0) maniac = RewrittenManiac;
            }
            else
            {
                engine = logos != 1 ? null : (version[0], version[1], version[2]) switch
                {
                    (1, 6, _) => (false, Build.English),
                    (1, 0, < 5) => (true, Build.Legacy),
                    (1, 0, _) => (true, Build.Updated),
                    (1, 1, _) => (true, Build.English),
                    _ => null,
                };
                if (engine != null && hacked && maniac == 0 && (geep > 0 || cherry > 0x10000)) maniac = OldManiac;
            }

            bool At(int offset, string text) =>
                codeAt + offset + text.Length <= b.Length && b.AsSpan(codeAt + offset, text.Length).SequenceEqual(Encoding.ASCII.GetBytes(text));
            bool statDelimiter = code switch { 0x9CC00 => At(0x07DAA6, "XXX"), 0xC8E00 => At(0x09D279, "XXX"), 0xC9000 => At(0x09C5AD, "XXX"), _ => false };
            return new(engine, maniac, stated, statDelimiter, code == 0xC8E00 && At(0x08EBE0, "NoTitolo"));
        }
    }
}
