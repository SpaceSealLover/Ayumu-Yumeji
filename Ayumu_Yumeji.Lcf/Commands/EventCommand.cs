using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed class EventCommand(int code, int indent, byte[] text, int[] args)
{
    public int Code { get; } = code;
    public int Indent { get; } = indent;
    public byte[] RawText { get; } = text;
    public int[] Args { get; } = args;

    public string Text(Encoding encoding) => RawText.Length == 0 ? "" : encoding.GetString(RawText);

    public bool Same(EventCommand other) =>
        ReferenceEquals(this, other) ||
        (Code == other.Code && Indent == other.Indent && RawText.AsSpan().SequenceEqual(other.RawText) && Args.AsSpan().SequenceEqual(other.Args));

    public int Arg(int index) => index < Args.Length ? Args[index] : 0;

    public bool MovesPartyAsVehicle => Code == Cmd.SetVehicleLocation && Arg(0) == -1;

    public (int Map, int X, int Y)? PartyTarget =>
        Code == Cmd.Teleport ? (Arg(0), Arg(1), Arg(2))
        : MovesPartyAsVehicle && Arg(1) == 0 ? (Arg(2), Arg(3), Arg(4))
        : null;

    public int PartyMapVariable =>
        Code == Cmd.RecallLocation ? Arg(0) : MovesPartyAsVehicle && Arg(1) != 0 ? Arg(2) : 0;

    [ThreadStatic] private static List<EventCommand>? _reading;

    public static EventCommand[] ReadList(ReadOnlyMemory<byte>? data)
    {
        if (data is not { Length: > 0 } bytes) return [];
        var list = _reading ??= [];
        list.Clear();
        var span = bytes.Span;
        int pos = 0;
        while (pos < span.Length)
        {
            if (!Ber.TryRead(span, ref pos, out int code) || pos >= span.Length || !Ber.TryRead(span, ref pos, out int indent) ||
                !Ber.TryRead(span, ref pos, out int length) || (uint)length > (uint)(span.Length - pos)) break;
            byte[] text = span.Slice(pos, length).ToArray();
            pos += length;
            if (!Ber.TryRead(span, ref pos, out int count) || (uint)count > (uint)(span.Length - pos)) break;
            var args = count == 0 ? Array.Empty<int>() : new int[count];
            bool whole = true;
            for (int i = 0; whole && i < count; i++) whole = Ber.TryRead(span, ref pos, out args[i]);
            if (!whole) break;
            list.Add(new EventCommand(code, indent, text, args));
        }
        var commands = list.ToArray();
        list.Clear();
        return commands;
    }

    public static byte[] WriteList(IEnumerable<EventCommand> commands)
    {
        using var ms = new MemoryStream();
        foreach (var c in commands)
        {
            Ber.Write(ms, c.Code);
            Ber.Write(ms, c.Indent);
            Ber.Write(ms, c.RawText.Length);
            ms.Write(c.RawText);
            Ber.Write(ms, c.Args.Length);
            foreach (int a in c.Args) Ber.Write(ms, a);
        }
        return ms.ToArray();
    }
}

public static class Cmd
{
    public const int End = 10, EmptyLine = 0;
    public const int ShowMessage = 10110, MessageOptions = 10120, ChangeFace = 10130, ShowChoice = 10140, InputNumber = 10150;
    public const int Switch = 10210, Variable = 10220, Timer = 10230;
    public const int Gold = 10310, Item = 10320, Party = 10330;
    public const int Exp = 10410, Level = 10420, Parameters = 10430, Skills = 10440, Equipment = 10450, Hp = 10460, Sp = 10470,
                     Condition = 10480, FullHeal = 10490, SimulatedAttack = 10500;
    public const int HeroName = 10610, HeroTitle = 10620, HeroSprite = 10630, HeroFace = 10640, VehicleGraphic = 10650,
                     SystemBgm = 10660, SystemSe = 10670, SystemGraphic = 10680, ScreenTransition = 10690;
    public const int EnemyEncounter = 10710, OpenShop = 10720, ShowInn = 10730, EnterHeroName = 10740;
    public const int Teleport = 10810, MemorizeLocation = 10820, RecallLocation = 10830, EnterExitVehicle = 10840,
                     SetVehicleLocation = 10850, SetEventLocation = 10860, SwapEventLocations = 10870;
    public const int StoreTerrainId = 10910, StoreEventId = 10920;
    public const int EraseScreen = 11010, ShowScreen = 11020, TintScreen = 11030, FlashScreen = 11040, ShakeScreen = 11050,
                     PanScreen = 11060, Weather = 11070;
    public const int ShowPicture = 11110, MovePicture = 11120, ErasePicture = 11130;
    public const int BattleAnimation = 11210;
    public const int HeroTransparency = 11310, FlashSprite = 11320, MoveEvent = 11330, ProceedWithMovement = 11340, HaltAllMovement = 11350;
    public const int Wait = 11410;
    public const int PlayBgm = 11510, FadeOutBgm = 11520, MemorizeBgm = 11530, PlayMemorizedBgm = 11540, PlaySound = 11550, PlayMovie = 11560;
    public const int KeyInput = 11610;
    public const int ChangeTileset = 11710, ChangeParallax = 11720, EncounterRate = 11740, TileSubstitution = 11750;
    public const int TeleportTargets = 11810, TeleportAccess = 11820, EscapeTarget = 11830, EscapeAccess = 11840;
    public const int OpenSaveMenu = 11910, SaveAccess = 11930, OpenMainMenu = 11950, MainMenuAccess = 11960;
    public const int Branch = 12010, Label = 12110, JumpToLabel = 12120, Loop = 12210, BreakLoop = 12220;
    public const int EndEvent = 12310, EraseEvent = 12320, CallEvent = 12330;
    public const int Comment = 12410, GameOver = 12420, ReturnToTitle = 12510;
    public const int MessageLine = 20110, ChoiceCase = 20140, ChoiceEnd = 20141, CommentLine = 22410;
    public const int Else = 22010, EndBranch = 22011, EndLoop = 22210;
    public const int ShopTransaction = 20720, ShopNoTransaction = 20721, ShopEnd = 20722,
                     InnStay = 20730, InnNoStay = 20731, InnEnd = 20732,
                     BattleVictory = 20710, BattleEscape = 20711, BattleDefeat = 20712, BattleEnd = 20713;
    public const int ChangeEnemyHp = 13110, ChangeEnemyMp = 13120, ChangeEnemyState = 13130, EnemyAppears = 13150,
                     ChangeBattleBackground = 13210, BattleShowAnimation = 13260, BattleBranch = 13310, AbortBattle = 13410,
                     BattleElse = 23310, BattleEndBranch = 23311;
    public const int BattleCallCommonEvent = 1005, ForceFlee = 1006, EnableCombo = 1007,
                     ChangeClass = 1008, ChangeBattleCommands = 1009, OpenLoadMenu = 5001, ExitGame = 5002,
                     ToggleAtbMode = 5003, ToggleFullscreen = 5004, OpenVideoOptions = 5005;
    public const int TriggerEventAt = 2002, Pathfinder = 2003, CallMovementAction = 2050, WaitForSingleMovement = 2051,
                     AnimateVariable = 2052, SetInterpreterFlag = 2053, ProcessJson = 2055, CloneMapEvent = 2056,
                     DestroyMapEvent = 2057, StringPictureMenu = 2058;
    public const int GetSaveInfo = 3001, SaveGame = 3002, LoadGame = 3003, EndLoadProcess = 3004, GetMousePosition = 3005,
                     SetMousePosition = 3006, ShowStringPicture = 3007, GetPictureInfo = 3008, ControlBattle = 3009,
                     ControlAtbGauge = 3010, ChangeBattleCommandEx = 3011, GetBattleInfo = 3012, ControlVariableArray = 3013,
                     KeyInputEx = 3014, RewriteMap = 3015, ControlGlobalSave = 3016, ChangePictureId = 3017,
                     SetGameOption = 3018, CallCommand = 3019, ControlStrings = 3020, GetGameInfo = 3021, EditPicture = 3025,
                     WritePicture = 3026, AddMoveRoute = 3027, EditTile = 3028, ControlMessage = 3029, Script = 3030, ScriptLine = 3031, Zoom = 3032,
                     Console = 3033;
}
