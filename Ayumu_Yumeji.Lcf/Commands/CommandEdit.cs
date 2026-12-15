using System.Text;

namespace Ayumu_Yumeji.Lcf;

public static class CommandEdit
{
    public static bool Continues(int code) => code >= 20000 || code == Cmd.ScriptLine;

    public static int Head(EventCommand[] list, int line)
    {
        if (line < 0 || line >= list.Length || !Continues(list[line].Code)) return line;
        int depth = list[line].Indent;
        for (int i = line - 1; i >= 0; i--)
        {
            if (list[i].Indent < depth) break;
            if (list[i].Indent == depth && !Continues(list[i].Code)) return i;
        }
        return line;
    }

    public static int End(EventCommand[] list, int head)
    {
        int depth = list[head].Indent, end = head + 1;
        while (end < list.Length && (list[end].Indent > depth || (list[end].Indent == depth && Continues(list[end].Code)))) end++;
        return end;
    }

    public static bool Movable(EventCommand[] list, int line)
    {
        if (line < 0 || line >= list.Length) return false;
        int code = list[Head(list, line)].Code;
        return code != Cmd.EmptyLine && code != Cmd.End;
    }

    public static EventCommand[] Whole(EventCommand[] list, int line)
    {
        int head = Head(list, line), end = End(list, head), depth = list[head].Indent;
        var block = new EventCommand[end - head];
        for (int i = head; i < end; i++) block[i - head] = new EventCommand(list[i].Code, list[i].Indent - depth, list[i].RawText, list[i].Args);
        return block;
    }

    public static EventCommand[] Remove(EventCommand[] list, int line)
    {
        if (!Movable(list, line)) return list;
        int head = Head(list, line), end = End(list, head);
        return [.. list[..head], .. list[end..]];
    }

    public static int InsertPoint(EventCommand[] list, int line) =>
        list.Length == 0 ? 0 : Head(list, Math.Clamp(line, 0, list.Length - 1));

    public static EventCommand[] Insert(EventCommand[] list, int line, IReadOnlyList<EventCommand> block)
    {
        if (block.Count == 0) return list;
        int at = InsertPoint(list, line), depth = list.Length == 0 ? 0 : list[at].Indent;
        var moved = block.Select(c => new EventCommand(c.Code, c.Indent + depth, c.RawText, c.Args));
        return [.. list[..at], .. moved, .. list[at..]];
    }

    internal static int FurtherLine(int code) => code switch { Cmd.ShowMessage => Cmd.MessageLine, Cmd.Comment => Cmd.CommentLine, Cmd.Script => Cmd.ScriptLine, _ => 0 };

    public static string Text(EventCommand[] list, int head, Encoding encoding)
    {
        int further = FurtherLine(list[head].Code);
        if (further == 0) return list[head].Text(encoding);
        var lines = new List<string> { list[head].Text(encoding) };
        for (int i = head + 1; i < list.Length && list[i].Code == further && list[i].Indent == list[head].Indent; i++) lines.Add(list[i].Text(encoding));
        return string.Join('\n', lines);
    }

    private readonly record struct Part(int Code, string Text, int[] Args);

    private static (bool Body, List<Part> Parts, int Closer) Shape(int code, string text, int[] args, IReadOnlyList<string>? options)
    {
        int A(int i) => i < args.Length ? args[i] : 0;
        var parts = new List<Part>();
        switch (code)
        {
            case Cmd.Branch:
                if (A(5) != 0) parts.Add(new Part(Cmd.Else, "", []));
                return (true, parts, Cmd.EndBranch);
            case Cmd.BattleBranch:
                if (A(5) != 0) parts.Add(new Part(Cmd.BattleElse, "", []));
                return (true, parts, Cmd.BattleEndBranch);
            case Cmd.Loop:
                return (true, parts, Cmd.EndLoop);
            case Cmd.ShowChoice:
                options ??= text.Split('/');
                for (int i = 0; i < options.Count; i++) parts.Add(new Part(Cmd.ChoiceCase, options[i], [i]));
                if (A(0) == 5) parts.Add(new Part(Cmd.ChoiceCase, "", [4]));
                return (false, parts, Cmd.ChoiceEnd);
            case Cmd.EnemyEncounter:
                if (A(3) != 2 && A(4) != 1) return (false, parts, 0);
                parts.Add(new Part(Cmd.BattleVictory, "", []));
                if (A(3) == 2) parts.Add(new Part(Cmd.BattleEscape, "", []));
                if (A(4) == 1) parts.Add(new Part(Cmd.BattleDefeat, "", []));
                return (false, parts, Cmd.BattleEnd);
            case Cmd.OpenShop:
                if (A(2) == 0) return (false, parts, 0);
                parts.Add(new Part(Cmd.ShopTransaction, "", []));
                parts.Add(new Part(Cmd.ShopNoTransaction, "", []));
                return (false, parts, Cmd.ShopEnd);
            case Cmd.ShowInn:
                if (A(2) == 0) return (false, parts, 0);
                parts.Add(new Part(Cmd.InnStay, "", []));
                parts.Add(new Part(Cmd.InnNoStay, "", []));
                return (false, parts, Cmd.InnEnd);
            default:
                return (false, parts, 0);
        }
    }

    private static bool IsCancelCase(EventCommand c) => c.Code == Cmd.ChoiceCase && c.Arg(0) == 4;

    internal static bool Closes(int code) =>
        code is Cmd.EndBranch or Cmd.BattleEndBranch or Cmd.EndLoop or Cmd.ChoiceEnd or Cmd.BattleEnd or Cmd.ShopEnd or Cmd.InnEnd;

    public static List<EventCommand> PartOpeners(EventCommand[] list, int head)
    {
        int depth = list[head].Indent, end = End(list, head), further = FurtherLine(list[head].Code);
        var openers = new List<EventCommand>();
        for (int i = head + 1; i < end; i++)
            if (list[i].Indent == depth && list[i].Code != further && !Closes(list[i].Code)) openers.Add(list[i]);
        return openers;
    }

    public static List<string> ChoiceOptions(EventCommand[] list, int head, Encoding encoding) =>
        [.. PartOpeners(list, head).Where(c => c.Code == Cmd.ChoiceCase && !IsCancelCase(c)).Select(c => c.Text(encoding))];

    public static bool HasElse(EventCommand[] list, int head) => PartOpeners(list, head).Any(c => c.Code is Cmd.Else or Cmd.BattleElse);

    public static EventCommand[] Replace(EventCommand[] list, int head, int code, string text, int[] args, Encoding encoding,
                                         IReadOnlyList<string>? options = null)
    {
        if (code == Cmd.ShowChoice && options == null && list[head].Code == Cmd.ShowChoice) options = ChoiceOptions(list, head, encoding);
        int depth = list[head].Indent, oldFurther = FurtherLine(list[head].Code), own = head + 1, end = End(list, head);
        while (oldFurther != 0 && own < list.Length && list[own].Code == oldFurther && list[own].Indent == depth) own++;
        int further = FurtherLine(code);
        var lines = new List<EventCommand>();
        if (further == 0) lines.Add(new EventCommand(code, depth, encoding.GetBytes(text), args));
        else
        {
            string[] texts = text.Replace("\r", "").Split('\n');
            for (int i = 0; i < texts.Length; i++)
                lines.Add(new EventCommand(i == 0 ? code : further, depth, encoding.GetBytes(texts[i]), i == 0 ? args : []));
        }

        var oldBody = new List<EventCommand>();
        var oldParts = new List<(EventCommand Opener, List<EventCommand> Lines)>();
        var into = oldBody;
        for (int i = own; i < end; i++)
        {
            if (list[i].Indent > depth) into.Add(list[i]);
            else oldParts.Add((list[i], into = []));
        }

        var (body, parts, closer) = Shape(code, text, args, options);
        var empty = new EventCommand(Cmd.End, depth + 1, [], []);
        if (body) lines.AddRange(oldBody.Count > 0 ? oldBody : [empty]);
        int option = 0;
        foreach (var part in parts)
        {
            lines.Add(new EventCommand(part.Code, depth, encoding.GetBytes(part.Text), part.Args));
            List<EventCommand>? kept = null;
            if (part.Code == Cmd.ChoiceCase)
            {
                bool cancel = part.Args[0] == 4;
                int at = 0;
                foreach (var (opener, held) in oldParts)
                {
                    if (opener.Code != Cmd.ChoiceCase || IsCancelCase(opener) != cancel) continue;
                    if (cancel || at++ == option)
                    {
                        kept = held;
                        break;
                    }
                }
                if (!cancel) option++;
            }
            else
                foreach (var (opener, held) in oldParts)
                    if (opener.Code == part.Code)
                    {
                        kept = held;
                        break;
                    }
            lines.AddRange(kept is { Count: > 0 } ? kept : [empty]);
        }
        if (closer != 0) lines.Add(new EventCommand(closer, depth, [], closer == Cmd.EndLoop ? args : []));
        return [.. list[..head], .. lines, .. list[end..]];
    }

    private static readonly Dictionary<int, int[]> Starts = new()
    {
        [Cmd.MessageOptions] = [0, 2, 1, 0], [Cmd.InputNumber] = [1, 1], [Cmd.Switch] = [0, 1, 1, 0], [Cmd.Variable] = [0, 1, 1, 0, 0, 0, 0],
        [Cmd.Timer] = [0, 0, 0, 0, 0], [Cmd.Gold] = [0, 0, 1], [Cmd.Item] = [0, 0, 1, 0, 1], [Cmd.Party] = [0, 0, 1],
        [Cmd.Exp] = [0, 1, 0, 0, 1, 0], [Cmd.Level] = [0, 1, 0, 0, 1, 0], [Cmd.Hp] = [0, 1, 0, 0, 1, 0], [Cmd.Sp] = [0, 1, 0, 0, 1],
        [Cmd.Parameters] = [0, 1, 0, 0, 0, 1], [Cmd.Skills] = [0, 1, 0, 0, 1], [Cmd.Equipment] = [0, 1, 0, 0, 1], [Cmd.Condition] = [0, 1, 0, 1],
        [Cmd.FullHeal] = [0, 1], [Cmd.SimulatedAttack] = [0, 1, 10, 100, 100, 5, 0, 1],
        [Cmd.HeroName] = [1], [Cmd.HeroTitle] = [1], [Cmd.HeroSprite] = [1, 0, 0], [Cmd.HeroFace] = [1, 0],
        [Cmd.SystemBgm] = [0, 0, 100, 100, 50], [Cmd.SystemSe] = [0, 100, 100, 50],
        [Cmd.EnemyEncounter] = [0, 1, 0, 0, 0, 0], [Cmd.OpenShop] = [0, 0, 0, 0], [Cmd.ShowInn] = [0, 0, 0], [Cmd.EnterHeroName] = [1, 0, 1],
        [Cmd.Teleport] = [1, 0, 0], [Cmd.MemorizeLocation] = [1, 2, 3], [Cmd.RecallLocation] = [1, 2, 3],
        [Cmd.SetVehicleLocation] = [0, 0, 1, 0, 0], [Cmd.SetEventLocation] = [10005, 0, 0, 0], [Cmd.SwapEventLocations] = [10005, 10005],
        [Cmd.StoreTerrainId] = [0, 0, 0, 1], [Cmd.StoreEventId] = [0, 0, 0, 1], [Cmd.EraseScreen] = [-1], [Cmd.ShowScreen] = [-1],
        [Cmd.TintScreen] = [100, 100, 100, 100, 10, 0], [Cmd.FlashScreen] = [31, 31, 31, 31, 10, 0], [Cmd.ShakeScreen] = [5, 5, 10, 0],
        [Cmd.PanScreen] = [0, 0, 1, 4, 0], [Cmd.Weather] = [0, 1],
        [Cmd.ShowPicture] = [1, 0, 160, 120, 0, 100, 0, 1, 100, 100, 100, 100, 0, 0],
        [Cmd.MovePicture] = [1, 0, 160, 120, 0, 100, 0, 1, 100, 100, 100, 100, 0, 0, 10, 0],
        [Cmd.ErasePicture] = [1], [Cmd.BattleAnimation] = [1, 10005, 0, 0], [Cmd.FlashSprite] = [10005, 31, 31, 31, 31, 10, 0],
        [Cmd.MoveEvent] = [10005, 8, 0, 0], [Cmd.Wait] = [10], [Cmd.PlayBgm] = [0, 100, 100, 50], [Cmd.FadeOutBgm] = [1000],
        [Cmd.PlaySound] = [100, 100, 50], [Cmd.PlayMovie] = [0, 0, 0, 320, 240], [Cmd.KeyInput] = [1, 1, 1, 1, 1, 1, 1, 1, 1, 1],
        [Cmd.ChangeTileset] = [1], [Cmd.EncounterRate] = [25], [Cmd.TeleportTargets] = [0, 1, 0, 0, 0, 1], [Cmd.EscapeTarget] = [1, 0, 0, 0, 1],
        [Cmd.Branch] = [0, 1, 0, 0, 0, 0], [Cmd.Label] = [1], [Cmd.JumpToLabel] = [1], [Cmd.CallEvent] = [0, 1, 0],
        [Cmd.ChangeEnemyHp] = [0, 0, 0, 1, 0], [Cmd.ChangeEnemyMp] = [0, 0, 0, 1], [Cmd.ChangeEnemyState] = [0, 0, 1],
        [Cmd.BattleShowAnimation] = [1, -1, 0], [Cmd.BattleBranch] = [0, 1, 0, 0, 0, 0], [Cmd.ChangeClass] = [0, 1, 0, 0, 0, 0, 0],
        [Cmd.ChangeBattleCommands] = [0, 1, 1, 1],
        [Cmd.BattleCallCommonEvent] = [1], [Cmd.ForceFlee] = [0, 0, 0], [Cmd.EnableCombo] = [1, 1, 2],
        [Cmd.TriggerEventAt] = [0, 0, 0, 0, 1], [Cmd.Pathfinder] = [0, 10005, 0, 0, 0, 0, 0, 100, 0, 100, 0, 0, 0, 0, 3],
        [Cmd.WaitForSingleMovement] = [0, 10005, 0, 0, 0, 0], [Cmd.SetInterpreterFlag] = [0, 1, 3],
        [Cmd.ProcessJson] = [0, 0, 0, 0, 0, 1, 0, 1, 0, 0, 0], [Cmd.CloneMapEvent] = [0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0],
        [Cmd.DestroyMapEvent] = [0, 10005], [Cmd.GetSaveInfo] = [0, 1, 1, 1, 1, 1, 4212, 0, 0, 0, 0, 0], [Cmd.SaveGame] = [0, 1, 0, 1],
        [Cmd.LoadGame] = [0, 1, 0], [Cmd.GetMousePosition] = [1, 2], [Cmd.SetMousePosition] = [0, 0, 0],
        [Cmd.ControlVariableArray] = [0, 0, 1, 1, 1], [Cmd.KeyInputEx] = [0, 1], [Cmd.RewriteMap] = [0, 0, 0, 0, 0, 0, 1, 1, 0],
        [Cmd.ControlGlobalSave] = [0], [Cmd.ChangePictureId] = [0, 0, 1, 1, 1, 0], [Cmd.SetGameOption] = [0, 0, 0, 0],
        [Cmd.CallCommand] = [0, 0, 1, 0], [Cmd.GetGameInfo] = [0, 0, 1, 0, 0, 1, 1, 1],
        [Cmd.ShowStringPicture] = [0, 1, 160, 120, 100, 0, 100, 100, 100, 100, 0, 0, 0, 94464, 262144, 7, 0, 97, 0, 0, 12],
        [Cmd.GetPictureInfo] = [0, 0, 0, 1, 1, 2, 3, 4], [Cmd.ControlBattle] = [0, 0, 0, 1], [Cmd.ControlAtbGauge] = [0, 0, 1, 0, 0, 0, 0],
        [Cmd.ChangeBattleCommandEx] = [0, 0], [Cmd.GetBattleInfo] = [0, 0, 0, 1, 1], [Cmd.ControlStrings] = [0, 1, 0, 0, 0, 0, 0, 0],
        [Cmd.Script] = [0, 0, 0, 0, 0], [Cmd.EditPicture] = [0, 1, 0, 0, 0, 0, 1, 0], [Cmd.WritePicture] = [0, 0, 0, 0, 0], [Cmd.AddMoveRoute] = [0, 0, 0, 1],
        [Cmd.EditTile] = [0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0], [Cmd.Console] = [0, 0, 0, 0, 0], [Cmd.CallMovementAction] = [0, 10005, 0, 0, 0, 0], [Cmd.AnimateVariable] = [0, 1, 0, 0, 0, 0, 0, 30],
        [Cmd.StringPictureMenu] = [0, 0, 1, 0, 0, 0, 0], [Cmd.BreakLoop] = [], [Cmd.Zoom] = [0, 160, 120, 100, 0, 0, 0], [Cmd.ControlMessage] = [0, 0, 0, 0, 0, 0, 0],
    };

    public static EventCommand[] NewCommand(int code, bool is2003 = false)
    {
        int[] args = Starts.GetValueOrDefault(code) is { } start ? [.. start] : new int[CommandForms.Of(code, is2003)?.Count([]) ?? 0];
        if (is2003 && code == Cmd.KeyInput) args = [1, 1, 1, 1, 1, 0, 0, 0, 0, 1, 1, 1, 1, 1];
        string text = code switch
        {
            Cmd.ShowChoice => "Yes/No",
            Cmd.PlayBgm or Cmd.PlaySound or Cmd.SystemBgm or Cmd.SystemSe => "(OFF)",
            Cmd.ShowStringPicture => TextPieces.Join([0, 0, 0], ["", "", ""]),
            _ => "",
        };
        return Replace([new EventCommand(Cmd.Wait, 0, [], [])], 0, code, text, args, Encoding.ASCII);
    }

    private static readonly (int Code, string Name)[] NameTable =
    [
        (Cmd.ShowMessage, "Show text"), (Cmd.MessageOptions, "Display text options"), (Cmd.ChangeFace, "Change faceset"),
        (Cmd.ShowChoice, "Show choices"), (Cmd.InputNumber, "Input number"), (Cmd.Switch, "Control switches"),
        (Cmd.Variable, "Control variables"), (Cmd.Timer, "Control timer"), (Cmd.Gold, "Change gold"), (Cmd.Item, "Change items"),
        (Cmd.Party, "Change party member"), (Cmd.Exp, "Change EXP"), (Cmd.Level, "Change level"), (Cmd.Parameters, "Change parameters"),
        (Cmd.Skills, "Change skills"), (Cmd.Equipment, "Change equipment"), (Cmd.Hp, "Change HP"), (Cmd.Sp, "Change MP"),
        (Cmd.Condition, "Change state"), (Cmd.FullHeal, "Recover all"), (Cmd.SimulatedAttack, "Damage processing"),
        (Cmd.HeroName, "Change actor name"), (Cmd.HeroTitle, "Change actor nickname"), (Cmd.HeroSprite, "Change actor graphic"),
        (Cmd.HeroFace, "Change actor faceset"), (Cmd.VehicleGraphic, "Change vehicle graphic"), (Cmd.SystemBgm, "Change system BGM"),
        (Cmd.SystemSe, "Change system SE"), (Cmd.SystemGraphic, "Change system graphic"), (Cmd.ScreenTransition, "Change screen transition"),
        (Cmd.EnemyEncounter, "Battle processing"), (Cmd.OpenShop, "Shop processing"), (Cmd.ShowInn, "Inn processing"),
        (Cmd.EnterHeroName, "Name input processing"), (Cmd.Teleport, "Transfer player"), (Cmd.MemorizeLocation, "Get player location"),
        (Cmd.RecallLocation, "Move to variable location"), (Cmd.EnterExitVehicle, "Get on/off vehicle"),
        (Cmd.SetVehicleLocation, "Set vehicle location"), (Cmd.SetEventLocation, "Set event location"),
        (Cmd.SwapEventLocations, "Swap event location"), (Cmd.StoreTerrainId, "Get terrain ID"), (Cmd.StoreEventId, "Get event ID"),
        (Cmd.EraseScreen, "Hide screen"), (Cmd.ShowScreen, "Show screen"), (Cmd.TintScreen, "Tint screen"), (Cmd.FlashScreen, "Flash screen"),
        (Cmd.ShakeScreen, "Shake screen"), (Cmd.PanScreen, "Scroll map"), (Cmd.Weather, "Set weather effects"),
        (Cmd.ShowPicture, "Show picture"), (Cmd.MovePicture, "Move picture"), (Cmd.ErasePicture, "Erase picture"),
        (Cmd.BattleAnimation, "Show animation"), (Cmd.HeroTransparency, "Show/hide player"), (Cmd.FlashSprite, "Flash event"),
        (Cmd.MoveEvent, "Set move route"), (Cmd.ProceedWithMovement, "Wait for all movement"), (Cmd.HaltAllMovement, "Stop all movement"),
        (Cmd.Wait, "Wait"), (Cmd.PlayBgm, "Play BGM"), (Cmd.FadeOutBgm, "Fadeout BGM"), (Cmd.MemorizeBgm, "Memorize current BGM"),
        (Cmd.PlayMemorizedBgm, "Play memorized BGM"), (Cmd.PlaySound, "Play SE"), (Cmd.PlayMovie, "Play movie"),
        (Cmd.KeyInput, "Key input processing"), (Cmd.ChangeTileset, "Change tileset"), (Cmd.ChangeParallax, "Change parallax back"),
        (Cmd.EncounterRate, "Set encounter rate"), (Cmd.TileSubstitution, "Change tile"), (Cmd.TeleportTargets, "Set teleportation point"),
        (Cmd.TeleportAccess, "Teleportation on/off"), (Cmd.EscapeTarget, "Set escape location"), (Cmd.EscapeAccess, "Change escape access"),
        (Cmd.OpenSaveMenu, "Open save menu"), (Cmd.SaveAccess, "Change save access"), (Cmd.OpenMainMenu, "Open menu screen"),
        (Cmd.MainMenuAccess, "Change menu access"), (Cmd.Branch, "Conditional branch"), (Cmd.Label, "Label"),
        (Cmd.JumpToLabel, "Jump to label"), (Cmd.Loop, "Loop"), (Cmd.BreakLoop, "Break loop"), (Cmd.EndEvent, "End event processing"),
        (Cmd.EraseEvent, "Erase event"), (Cmd.CallEvent, "Call event"), (Cmd.Comment, "Comment"), (Cmd.GameOver, "Game over"),
        (Cmd.ReturnToTitle, "Return to title screen"),
        (Cmd.ChangeEnemyHp, "Change enemy HP"), (Cmd.ChangeEnemyMp, "Change enemy MP"), (Cmd.ChangeEnemyState, "Change enemy state"),
        (Cmd.EnemyAppears, "Enemy encounter"), (Cmd.ChangeBattleBackground, "Change battleback"),
        (Cmd.BattleShowAnimation, "Show animation"), (Cmd.BattleBranch, "Conditional branch"), (Cmd.AbortBattle, "Abort battle"),
        (Cmd.BattleCallCommonEvent, "Call common event"), (Cmd.ForceFlee, "Force escape"), (Cmd.EnableCombo, "Action times +"),
        (Cmd.ChangeClass, "Change actor class"), (Cmd.ChangeBattleCommands, "Change battle commands"), (Cmd.OpenLoadMenu, "Open load menu"),
        (Cmd.ExitGame, "Exit game"), (Cmd.ToggleAtbMode, "Toggle ATB wait mode"), (Cmd.ToggleFullscreen, "Toggle fullscreen mode"),
        (Cmd.OpenVideoOptions, "Open video options"),
    ];

    public const string ManiacGroup = "Maniac Patch", EasyRpgGroup = "EasyRPG Player";

    private static readonly (int Code, string Name)[] EasyRpgNames =
    [
        (Cmd.TriggerEventAt, "Trigger event at"), (Cmd.Pathfinder, "Pathfinder"), (Cmd.CallMovementAction, "Call movement action"),
        (Cmd.WaitForSingleMovement, "Wait for single movement"), (Cmd.AnimateVariable, "Animate variable"),
        (Cmd.SetInterpreterFlag, "Set interpreter flag"), (Cmd.ProcessJson, "Process JSON"), (Cmd.CloneMapEvent, "Clone map event"),
        (Cmd.DestroyMapEvent, "Destroy map event"), (Cmd.StringPictureMenu, "String picture menu"),
    ];

    private static readonly (int Code, string Name)[] ManiacNames =
    [
        (Cmd.GetSaveInfo, "Get save info"), (Cmd.SaveGame, "Save"), (Cmd.LoadGame, "Load"), (Cmd.EndLoadProcess, "End load process"),
        (Cmd.GetMousePosition, "Get mouse position"), (Cmd.SetMousePosition, "Set mouse position"),
        (Cmd.ShowStringPicture, "Show string picture"), (Cmd.GetPictureInfo, "Get picture info"), (Cmd.ControlBattle, "Control battle"),
        (Cmd.ControlAtbGauge, "Control ATB gauge"), (Cmd.ChangeBattleCommandEx, "Battle command EX"),
        (Cmd.GetBattleInfo, "Get battle info"), (Cmd.ControlVariableArray, "Control variable array"), (Cmd.KeyInputEx, "Key input processing EX"),
        (Cmd.RewriteMap, "Rewrite map"), (Cmd.ControlGlobalSave, "Control shared save"), (Cmd.ChangePictureId, "Set picture ID"),
        (Cmd.SetGameOption, "Set game option"), (Cmd.CallCommand, "Call command"), (Cmd.ControlStrings, "Control string variables"),
        (Cmd.GetGameInfo, "Get game info"), (Cmd.EditPicture, "Edit picture"), (Cmd.WritePicture, "Output image"),
        (Cmd.AddMoveRoute, "Add move route"), (Cmd.EditTile, "Edit picture (tile)"), (Cmd.ControlMessage, "Control message"),
        (Cmd.Script, "Script"), (Cmd.Zoom, "Zoom screen"), (Cmd.Console, "Console"),
    ];

    private static readonly int[] BattleOnlyCodes = [Cmd.ControlBattle, Cmd.ControlAtbGauge, Cmd.ChangeBattleCommandEx, Cmd.GetBattleInfo];

    private static readonly int[] MapOnlyCodes = [Cmd.TriggerEventAt, Cmd.Pathfinder, Cmd.WaitForSingleMovement];

    private static readonly Dictionary<int, string> NameOf = NameTable.Concat(EasyRpgNames).Concat(ManiacNames).ToDictionary(n => n.Code, n => n.Name);

    public static string Name(int code) => NameOf.GetValueOrDefault(code, "Unknown command");

    public static bool Known(int code) => NameOf.ContainsKey(code);

    public static bool Unreleased(int code) => code is Cmd.CallMovementAction or Cmd.AnimateVariable or Cmd.StringPictureMenu;

    public static bool IsManiac(int code) => code is >= Cmd.GetSaveInfo and <= Cmd.Console;

    public static bool OnlyManiacRuns(int code) => code is Cmd.SetMousePosition or (>= Cmd.AddMoveRoute and <= Cmd.Console);

    public static bool IsEasyRpg(int code) => code is >= Cmd.TriggerEventAt and <= Cmd.StringPictureMenu;

    public static bool Extended(int code) => IsManiac(code) || IsEasyRpg(code);

    private static readonly int[] BattleCodes =
    [
        Cmd.ShowMessage, Cmd.ChangeFace, Cmd.ShowChoice, Cmd.InputNumber, Cmd.Switch, Cmd.Variable, Cmd.Item, Cmd.Party, Cmd.Skills,
        Cmd.Equipment, Cmd.Hp, Cmd.Sp, Cmd.Condition, Cmd.FullHeal, Cmd.ChangeEnemyHp, Cmd.ChangeEnemyMp, Cmd.ChangeEnemyState,
        Cmd.EnemyAppears, Cmd.ChangeBattleBackground, Cmd.TintScreen, Cmd.FlashScreen, Cmd.ShakeScreen, Cmd.BattleShowAnimation, Cmd.Wait,
        Cmd.PlayBgm, Cmd.FadeOutBgm, Cmd.PlaySound, Cmd.BattleBranch, Cmd.EndEvent, Cmd.Comment, Cmd.GameOver, Cmd.AbortBattle,
    ];

    private static readonly int[] BattleCodes2003 =
    [
        Cmd.ShowMessage, Cmd.ChangeFace, Cmd.ShowChoice, Cmd.InputNumber, Cmd.Switch, Cmd.Variable, Cmd.Gold, Cmd.Item, Cmd.Party, Cmd.Level,
        Cmd.Skills, Cmd.Equipment, Cmd.Hp, Cmd.Sp, Cmd.Condition, Cmd.FullHeal, Cmd.ChangeEnemyHp, Cmd.ChangeEnemyMp, Cmd.ChangeEnemyState,
        Cmd.EnemyAppears, Cmd.ChangeBattleBackground, Cmd.TintScreen, Cmd.FlashScreen, Cmd.ShakeScreen, Cmd.ShowPicture, Cmd.MovePicture,
        Cmd.ErasePicture, Cmd.BattleShowAnimation, Cmd.EnableCombo, Cmd.ForceFlee, Cmd.Wait, Cmd.PlayBgm, Cmd.FadeOutBgm, Cmd.PlaySound,
        Cmd.BattleBranch, Cmd.EndEvent, Cmd.BattleCallCommonEvent, Cmd.Comment, Cmd.GameOver, Cmd.AbortBattle,
    ];

    public static IReadOnlyList<(int Code, string Name, string Group)> Addable(bool battle, bool is2003)
    {
        var all = new List<(int, string, string)>();
        if (battle)
        {
            foreach (int code in is2003 ? BattleCodes2003 : BattleCodes) all.Add((code, Name(code), ""));
        }
        else
        {
            foreach (var (code, name) in NameTable)
                if (code is >= 10000 and < 13000) all.Add((code, name, ""));
            if (is2003)
                foreach (var (code, name) in NameTable)
                    if (code is >= Cmd.ChangeClass and < 10000) all.Add((code, name, ""));
        }
        foreach (var (code, name) in ManiacNames)
            if (!(!battle && Array.IndexOf(BattleOnlyCodes, code) >= 0)) all.Add((code, name, ManiacGroup));
        foreach (var (code, name) in EasyRpgNames)
            if (!(battle && Array.IndexOf(MapOnlyCodes, code) >= 0)) all.Add((code, name, EasyRpgGroup));
        return all;
    }
}
