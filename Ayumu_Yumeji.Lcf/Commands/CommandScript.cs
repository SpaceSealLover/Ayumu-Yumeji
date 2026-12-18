using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed record ScriptRead(EventCommand[] Commands, int[] Lines, IReadOnlyList<CommandProblem> Problems);

public static partial class CommandScript
{
    private static readonly (int Code, string Name, int Count)[] Names =
    [
        (Cmd.ShowMessage, "Text", 0), (Cmd.MessageLine, "SubT", 0), (Cmd.Comment, "Note", 0), (Cmd.CommentLine, "SubN", 0), (Cmd.Script, "Script", 0), (Cmd.ScriptLine, "SubScript", 0),
        (Cmd.MessageOptions, "TextOption", 4), (Cmd.ChangeFace, "Faice", 3), (Cmd.ShowChoice, "Choice", 1), (Cmd.ChoiceCase, "Branch", 0),
        (Cmd.ChoiceEnd, "EndChoice", 0), (Cmd.InputNumber, "ValueEntry", 2), (Cmd.Switch, "Switch", 4), (Cmd.Variable, "Variable", 7),
        (Cmd.Timer, "Timer", 5), (Cmd.Gold, "Money", 3), (Cmd.Item, "Item", 5), (Cmd.Party, "Member", 3), (Cmd.Exp, "XP", 6),
        (Cmd.Level, "Level", 6), (Cmd.Parameters, "Status", 6), (Cmd.Skills, "Skill", 5), (Cmd.Equipment, "Equipment", 5), (Cmd.Hp, "HP", 6),
        (Cmd.Sp, "MP", 5), (Cmd.Condition, "Condition", 4), (Cmd.FullHeal, "FullCure", 2), (Cmd.SimulatedAttack, "Damage", 8),
        (Cmd.HeroName, "Name", 1), (Cmd.HeroTitle, "Post", 1), (Cmd.HeroSprite, "WalkingGraphic", 3), (Cmd.HeroFace, "FaiceGraphic", 2),
        (Cmd.VehicleGraphic, "VehicleGraphic", 2), (Cmd.SystemBgm, "SystemBGM", 5), (Cmd.SystemSe, "SystemSE", 4),
        (Cmd.SystemGraphic, "SystemGraphic", 2), (Cmd.ScreenTransition, "Screen", 2), (Cmd.EnemyEncounter, "Battle", 6),
        (Cmd.BattleVictory, "BattleWin", 0), (Cmd.BattleEscape, "BattleEscape", 0), (Cmd.BattleDefeat, "BattleLose", 0),
        (Cmd.BattleEnd, "EndBattle", 0), (Cmd.OpenShop, "Shop", 3), (Cmd.ShopTransaction, "Buy", 0), (Cmd.ShopNoTransaction, "NotBuy", 0),
        (Cmd.ShopEnd, "EndShop", 0), (Cmd.ShowInn, "Inn", 3), (Cmd.InnStay, "Stay", 0), (Cmd.InnNoStay, "NotStay", 0), (Cmd.InnEnd, "EndInn", 0),
        (Cmd.EnterHeroName, "NameEntry", 3), (Cmd.Teleport, "MovePlace", 3), (Cmd.MemorizeLocation, "StorePlace", 3),
        (Cmd.RecallLocation, "MoveStoredPlace", 3), (Cmd.EnterExitVehicle, "RideVehicle", 0), (Cmd.SetVehicleLocation, "SetVehicle", 5),
        (Cmd.SetEventLocation, "SetEvent", 4), (Cmd.SwapEventLocations, "ExchangeEvent", 2), (Cmd.StoreTerrainId, "GetGroundID", 4),
        (Cmd.StoreEventId, "GetEventID", 4), (Cmd.EraseScreen, "ScreenDel", 1), (Cmd.ShowScreen, "ScreenDisplay", 1),
        (Cmd.TintScreen, "ScreenTone", 6), (Cmd.FlashScreen, "ScreenFlash", 6), (Cmd.ShakeScreen, "ScreenShake", 4),
        (Cmd.PanScreen, "Screenscroll", 5), (Cmd.Weather, "Weather", 2), (Cmd.ShowPicture, "Picture", 14), (Cmd.MovePicture, "PictureMove", 16),
        (Cmd.ErasePicture, "PictureDel", 1), (Cmd.BattleAnimation, "Anim", 4), (Cmd.HeroTransparency, "Transparency", 1),
        (Cmd.FlashSprite, "CharacterFlash", 7), (Cmd.MoveEvent, "SetAction", 4), (Cmd.ProceedWithMovement, "ActionStart", 0),
        (Cmd.HaltAllMovement, "ActionCancel", 0), (Cmd.Wait, "Wait", 1), (Cmd.PlayBgm, "PlayBGM", 4), (Cmd.FadeOutBgm, "FadeoutBGM", 1),
        (Cmd.MemorizeBgm, "StoreBGM", 0), (Cmd.PlayMemorizedBgm, "PlayStoredBGM", 0), (Cmd.PlaySound, "PlaySE", 3), (Cmd.PlayMovie, "PlayMovie", 5),
        (Cmd.KeyInput, "KeyEntry", 5), (Cmd.ChangeTileset, "Chipset", 1), (Cmd.ChangeParallax, "Panorama", 6), (Cmd.EncounterRate, "EncountSteps", 1),
        (Cmd.TileSubstitution, "ChipSubstitution", 3), (Cmd.TeleportTargets, "TeleportPosition", 6), (Cmd.TeleportAccess, "TeleportProhibition", 1),
        (Cmd.EscapeTarget, "EscapePosition", 5), (Cmd.EscapeAccess, "EscapeProhibition", 1), (Cmd.OpenSaveMenu, "Save", 0),
        (Cmd.SaveAccess, "SaveProhibition", 1), (Cmd.OpenMainMenu, "Menu", 0), (Cmd.MainMenuAccess, "MenuProhibition", 1), (Cmd.Branch, "If", 6),
        (Cmd.Else, "Else", 0), (Cmd.EndBranch, "EndIf", 0), (Cmd.Label, "Label", 1), (Cmd.JumpToLabel, "LabelJump", 1), (Cmd.Loop, "Loop", 0),
        (Cmd.EndLoop, "EndLoop", 0), (Cmd.BreakLoop, "Break", 0), (Cmd.EndEvent, "Exit", 0), (Cmd.EraseEvent, "EventDel", 0),
        (Cmd.CallEvent, "Call", 3), (Cmd.GameOver, "GameOver", 0), (Cmd.ReturnToTitle, "Title", 0), (Cmd.ChangeEnemyHp, "EnemyHP", 5),
        (Cmd.ChangeEnemyMp, "EnemyMP", 4), (Cmd.ChangeEnemyState, "EnemyCondition", 3), (Cmd.EnemyAppears, "EnemyAppear", 1),
        (Cmd.ChangeBattleBackground, "Backdrop", 0), (Cmd.BattleBranch, "IfBattle", 6), (Cmd.BattleElse, "ElseBattle", 0),
        (Cmd.BattleEndBranch, "EndIfBattle", 0), (Cmd.AbortBattle, "BattleStop", 0), (Cmd.EnableCombo, "ContinuousAttack", 3),
        (Cmd.ForceFlee, "Ejection", 3), (Cmd.BattleCallCommonEvent, "CommonEvent", 1), (Cmd.ChangeClass, "JobChange", 7),
        (Cmd.ChangeBattleCommands, "BattleCommand", 4), (Cmd.BattleShowAnimation, "BattleAnim", 3),
        (Cmd.TriggerEventAt, "TriggerEventAt", 5), (Cmd.Pathfinder, "Pathfinder", 15), (Cmd.CallMovementAction, "CallMovementAction", 6),
        (Cmd.WaitForSingleMovement, "WaitForSingleMovement", 6), (Cmd.AnimateVariable, "AnimateVariable", 8), (Cmd.SetInterpreterFlag, "SetInterpreterFlag", 3),
        (Cmd.ProcessJson, "ProcessJson", 11), (Cmd.CloneMapEvent, "CloneMapEvent", 12), (Cmd.DestroyMapEvent, "DestroyMapEvent", 2),
        (Cmd.StringPictureMenu, "StringPictureMenu", 7), (Cmd.GetSaveInfo, "GetSaveInfo", 12), (Cmd.SaveGame, "SaveGame", 4),
        (Cmd.LoadGame, "LoadGame", 3), (Cmd.EndLoadProcess, "EndLoadProcess", 0), (Cmd.GetMousePosition, "GetMousePosition", 2),
        (Cmd.SetMousePosition, "SetMousePosition", 3), (Cmd.ShowStringPicture, "ShowStringPicture", 21), (Cmd.GetPictureInfo, "GetPictureInfo", 8),
        (Cmd.ControlBattle, "ControlBattle", 4), (Cmd.ControlAtbGauge, "ControlATBGauge", 7), (Cmd.ChangeBattleCommandEx, "BattleCommandEx", 2),
        (Cmd.GetBattleInfo, "GetBattleInfo", 5), (Cmd.ControlVariableArray, "ControlVarArray", 5), (Cmd.KeyInputEx, "KeyEntryEx", 2),
        (Cmd.RewriteMap, "RewriteMap", 9), (Cmd.ControlGlobalSave, "ControlSharedSave", 1), (Cmd.ChangePictureId, "SetPictureID", 6),
        (Cmd.SetGameOption, "SetGameOption", 3), (Cmd.CallCommand, "CallCommand", 4), (Cmd.ControlStrings, "ControlStrings", 7),
        (Cmd.GetGameInfo, "GetGameInfo", 3), (Cmd.EditPicture, "EditPicture", 7), (Cmd.WritePicture, "OutputImage", 0),
        (Cmd.AddMoveRoute, "AddMoveRoute", 2), (Cmd.EditTile, "EditPictureTile", 12), (Cmd.ControlMessage, "ControlMessage", 0),
        (Cmd.Zoom, "ZoomScreen", 7), (Cmd.Console, "Console", 5), (Cmd.OpenLoadMenu, "OpenLoadMenu", 0), (Cmd.ExitGame, "ExitGame", 0),
        (Cmd.ToggleAtbMode, "ToggleATBWait", 0), (Cmd.ToggleFullscreen, "ToggleFullscreen", 0), (Cmd.OpenVideoOptions, "OpenVideoOptions", 0),
    ];

    private static readonly Dictionary<int, (string Name, int Count)> NameOf = Names.ToDictionary(n => n.Code, n => (n.Name, n.Count));

    private static readonly Dictionary<string, int> CodeOf =
        new(Names.Select(n => KeyValuePair.Create(n.Name, n.Code)).Append(KeyValuePair.Create("Coll", Cmd.CallEvent)), StringComparer.OrdinalIgnoreCase);

    private const string Step = "SubAct", Exact = "Code", Break = "\\k", Inline = "#{";
    private const char Shortcut = '/';

    public static string Write(IReadOnlyList<EventCommand> commands, Encoding encoding)
    {
        var text = new StringBuilder();
        foreach (var (line, _) in Written(commands, encoding)) text.Append(line).Append('\n');
        return text.ToString();
    }

    private static List<(string Text, int Command)> Written(IReadOnlyList<EventCommand> commands, Encoding encoding)
    {
        var lines = new List<(string Text, int Command)>();
        var nesting = new Nesting();
        int count = commands.Count > 0 && commands[^1] is { Code: Cmd.EmptyLine, Indent: 0, RawText.Length: 0, Args.Length: 0 } ? commands.Count - 1 : commands.Count;
        for (int i = 0; i < count; i++)
        {
            var c = commands[i];
            bool blank = c is { Code: Cmd.End, RawText.Length: 0, Args.Length: 0 } && i + 1 < count;
            if (blank && Fits(ref nesting, commands[i + 1], c, c.Indent, lines.Count + 1, encoding) is { } after)
            {
                lines.Add((Tabs(c.Indent), i));
                lines.Add((after, ++i));
            }
            else if (Fits(ref nesting, c, i > 0 ? commands[i - 1] : null, -1, lines.Count, encoding) is { } line) lines.Add((line, i));
            else
            {
                nesting.Place(c.Code, lines.Count, exact: true);
                lines.Add((Spelled(c, encoding), i));
            }
        }
        foreach (var (line, _, _) in nesting.Closing()) lines[line] = (Spelled(commands[lines[line].Command], encoding), lines[line].Command);
        return lines;
    }

    public static ScriptRead Read(string text, Encoding encoding) => Run(new Reading(encoding, null, false), text, 1);

    public static ScriptRead Generate(string text, Encoding encoding, int repeat, Func<string, string?>? files) => Run(new Reading(encoding, files, true), text, repeat);

    private static ScriptRead Run(Reading reading, string text, int repeat)
    {
        string[] lines = text.Split('\n');
        for (int index = 0; index < Math.Max(1, repeat); index++) reading.Run(lines, index);
        return reading.Finish();
    }

    private static string? Fits(ref Nesting nesting, EventCommand c, EventCommand? previous, int blank, int line, Encoding encoding)
    {
        if (Line(c, previous, encoding) is not { } text) return null;
        var trial = nesting.Copy();
        if (trial.Place(c.Code, line, exact: false) is not var (depth, before) || depth != c.Indent || before != blank) return null;
        nesting = trial;
        return text;
    }

    private static string? Line(EventCommand c, EventCommand? previous, Encoding encoding)
    {
        if (!NameOf.TryGetValue(c.Code, out var known) || c.Args.Length < known.Count) return null;
        int further = Continuation(c.Code);
        if (further == c.Code && previous?.Code != c.Code && previous?.Code != CommandRules.HeadCode(c.Code)) return null;
        if (Plain(c.RawText, encoding) is not { } text || (further != 0 && text.Contains(Break, StringComparison.Ordinal))) return null;
        if (c.Code == Cmd.MoveEvent) return text.Length == 0 ? Route(c, encoding) : null;
        string inside = string.Join(", ", c.Args);
        if (text.Length > 0 || further != 0 || c.Code == Cmd.ChangeBattleBackground) inside = c.Args.Length > 0 ? $"\"{text}\", {inside}" : $"\"{text}\"";
        return Tabs(c.Indent) + known.Name + (inside.Length > 0 ? $"({inside})" : "");
    }

    private static string? Route(EventCommand c, Encoding encoding)
    {
        var steps = MoveRoute.StepsFromArgs(c.Args, 4, encoding);
        if (c.Args.Skip(4).Any(a => a is < 0 or > 255) || !MoveRoute.ArgsFromSteps(steps, encoding).AsSpan().SequenceEqual(c.Args.AsSpan(4)) ||
            steps.Any(s => s.Text.Any(Unsafe))) return null;
        var text = new StringBuilder(Tabs(c.Indent)).Append(NameOf[Cmd.MoveEvent].Name).Append('(').AppendJoin(", ", c.Args.Take(4)).Append(')');
        foreach (var step in steps)
        {
            text.Append('\n').Append(Tabs(c.Indent + 1)).Append(Step).Append('(').Append(step.Code);
            if (step.HasText) text.Append(", \"").Append(step.Text).Append('"');
            foreach (int value in step.Values) text.Append(", ").Append(value);
            text.Append(')');
        }
        return text.ToString();
    }

    private static string Spelled(EventCommand c, Encoding encoding)
    {
        var line = new StringBuilder(Tabs(c.Indent)).Append(Exact).Append('(');
        if (c.RawText.Length > 0) line.Append('"').Append(Escaped(c.RawText, encoding)).Append("\", ");
        line.Append(c.Code).Append(", ").Append(c.Indent);
        foreach (int a in c.Args) line.Append(", ").Append(a);
        return line.Append(')').ToString();
    }

    private static string Squeezed(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));

    private static string Tabs(int depth) => new('\t', Math.Max(0, depth));

    private static int Continuation(int code) =>
        CommandEdit.FurtherLine(code) is var further and not 0 ? further : CommandEdit.FurtherLine(CommandRules.HeadCode(code)) == code ? code : 0;

    private static bool Unsafe(char c) => c < ' ' && c != '\t';

    private static string? Plain(byte[] raw, Encoding encoding)
    {
        if (raw.Length == 0) return "";
        string text = encoding.GetString(raw);
        return Survives(raw, encoding) && !text.Any(Unsafe) ? text : null;
    }

    private static bool Survives(ReadOnlySpan<byte> raw, Encoding encoding) => encoding.GetBytes(encoding.GetString(raw)).AsSpan().SequenceEqual(raw);

    private static string Escaped(byte[] raw, Encoding encoding)
    {
        var text = new StringBuilder();
        for (int at = 0; at < raw.Length;)
        {
            int size = 1;
            while (size <= 4 && at + size <= raw.Length && !Survives(raw.AsSpan(at, size), encoding)) size++;
            string piece = size <= 4 && at + size <= raw.Length ? encoding.GetString(raw, at, size) : "";
            if (piece.Length == 0 || (piece is [var only] && Unsafe(only) && only is not ('\n' or '\r')))
            {
                text.Append($"\\x{raw[at]:X2}");
                at++;
                continue;
            }
            text.Append(piece switch { "\\" => "\\\\", "\n" => "\\n", "\r" => "\\r", _ => piece });
            at += size;
        }
        return text.ToString();
    }

    private sealed class Nesting
    {
        private readonly List<(int Code, bool PartsFirst, int Line, bool Exact)> _open = [];

        public Nesting Copy()
        {
            var copy = new Nesting();
            copy._open.AddRange(_open);
            return copy;
        }

        public (int Depth, int Blank)? Place(int code, int line, bool exact)
        {
            int head = CommandRules.HeadCode(code);
            bool closes = CommandEdit.Closes(code);
            if (_open.Count > 0 && _open[^1].PartsFirst && (closes || head != _open[^1].Code)) _open.RemoveAt(_open.Count - 1);
            bool continues = _open.Count > 0 && head == _open[^1].Code;
            if (!continues && !exact && CommandRules.CloserCode(head) != 0) return null;
            int depth = _open.Count, blank = -1;
            if (continues)
            {
                if (!exact && (closes || !_open[^1].PartsFirst)) blank = depth;
                if (closes) _open.RemoveAt(_open.Count - 1);
                depth--;
            }
            if (_open.Count > 0 && _open[^1].PartsFirst) _open[^1] = _open[^1] with { PartsFirst = false };
            if (CommandRules.CloserCode(code) != 0) _open.Add((code, !CommandRules.Opens(code), line, exact));
            return (depth, blank);
        }

        public IEnumerable<(int Line, int Closer, int Depth)> Closing()
        {
            for (int i = _open.Count - 1; i >= 0; i--)
                if (_open[i] is { PartsFirst: false, Exact: false } open) yield return (open.Line, CommandRules.CloserCode(open.Code), i + 1);
        }
    }
}
