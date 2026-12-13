using System.Globalization;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public enum CommandKind { Other, Comment, Message, Flow, Data, Travel, Picture, Sound, Screen, Call, Character, System }

public sealed class CommandText(Database db, MapTree tree, Encoding encoding, Translation? translation = null)
{
    private static readonly string[] Operators = ["=", "+=", "-=", "*=", "/=", "%="];
    private static readonly string[] Compares = ["==", ">=", "<=", ">", "<", "!="];
    private static readonly string[] Directions = ["Up", "Right", "Down", "Left"];
    private static readonly string[] Vehicles = ["Boat", "Ship", "Airship"];
    private static readonly string[] ActorFields =
        ["Level", "Experience", "HP", "MP", "Maximum HP", "Maximum MP", "Attack", "Defense", "Mind", "Agility",
         "Weapon ID", "Shield ID", "Body ID", "Head ID", "Accessory ID"];
    private static readonly string[] EventFields = ["Map ID", "X coordinate", "Y coordinate", "Direction", "Screen X", "Screen Y"];
    private static readonly string[] OtherFields =
        ["Money", "Timer's remaining time", "Party size", "Save count", "Battle count", "Win count", "Loss count", "Escape count",
         "MIDI play location (tick)", "Timer 2's remaining time"];
    private static readonly string[] Parameters = ["Maximum HP", "Maximum MP", "Attack", "Defense", "Mind", "Agility"];
    private static readonly string[] RemoveTypes = ["Weapon", "Shield", "Body", "Head", "Accessory", "All"];
    private static readonly string[] SystemBgms = ["Battle", "Battle end", "Inn", "Boat", "Ship", "Airship", "Game over"];
    private static readonly string[] SystemSes =
        ["Cursor", "Select", "Cancel", "Buzzer", "Battle start", "Escape", "Enemy attack", "Enemy damage", "Actor damage", "Evasion",
         "Enemy collapse", "Use item"];
    private static readonly string[] TransitionTypes =
        ["Transfer player (hide)", "Transfer player (show)", "Start battle (hide)", "Start battle (show)", "End battle (hide)",
         "End battle (show)"];
    private static readonly string[] Hides =
        ["Fade out", "Random blocks across screen", "Random blocks from above", "Random blocks from below", "Close blinds",
         "Horizontal blinds", "Vertical blinds", "Inwards", "Center outwards", "Scroll up", "Scroll down", "Scroll left", "Scroll right",
         "Horizontal split", "Vertical split", "Quadrisection", "Zoom in", "Mosaic", "Raster scroll", "Cut out", "Instantaneous"];
    private static readonly string[] Shows =
        ["Fade in", "Random blocks across screen", "Random blocks from above", "Random blocks from below", "Open blinds",
         "Horizontal blinds", "Vertical blinds", "Inwards", "Center outwards", "Scroll down", "Scroll up", "Scroll right", "Scroll left",
         "Join horizontally", "Join vertically", "Omnidirectional", "Zoom out", "Mosaic", "Raster scroll", "Cut in", "Instantaneous"];
    private static readonly string[] Weathers = ["None", "Rain", "Snow", "Fog", "Sandstorm"];
    private static readonly string[] Powers = ["Weak", "Medium", "Strong"];

    public static CommandKind Kind(int code) => code switch
    {
        Cmd.Comment or Cmd.CommentLine => CommandKind.Comment,
        Cmd.ShowMessage or Cmd.MessageLine or Cmd.MessageOptions or Cmd.ChangeFace or Cmd.ShowChoice or Cmd.ChoiceCase
            or Cmd.ChoiceEnd or Cmd.InputNumber => CommandKind.Message,
        Cmd.Branch or Cmd.Else or Cmd.EndBranch or Cmd.Loop or Cmd.EndLoop or Cmd.BreakLoop or Cmd.Label or Cmd.JumpToLabel
            or Cmd.EndEvent or Cmd.EraseEvent or Cmd.BattleBranch or Cmd.BattleElse or Cmd.BattleEndBranch => CommandKind.Flow,
        Cmd.Switch or Cmd.Variable or Cmd.Timer or Cmd.Gold or Cmd.Item or Cmd.Party or Cmd.Exp or Cmd.Level or Cmd.Parameters
            or Cmd.Skills or Cmd.Equipment or Cmd.Hp or Cmd.Sp or Cmd.Condition or Cmd.FullHeal or Cmd.KeyInput
            or Cmd.StoreTerrainId or Cmd.StoreEventId or Cmd.ChangeEnemyHp or Cmd.ChangeEnemyMp or Cmd.ChangeEnemyState => CommandKind.Data,
        Cmd.Teleport or Cmd.MemorizeLocation or Cmd.RecallLocation or Cmd.EnterExitVehicle or Cmd.SetVehicleLocation
            or Cmd.SetEventLocation or Cmd.SwapEventLocations or Cmd.TeleportTargets or Cmd.EscapeTarget => CommandKind.Travel,
        Cmd.ShowPicture or Cmd.MovePicture or Cmd.ErasePicture or Cmd.BattleAnimation or Cmd.BattleShowAnimation => CommandKind.Picture,
        Cmd.PlayBgm or Cmd.FadeOutBgm or Cmd.MemorizeBgm or Cmd.PlayMemorizedBgm or Cmd.PlaySound or Cmd.PlayMovie
            or Cmd.SystemBgm or Cmd.SystemSe => CommandKind.Sound,
        Cmd.EraseScreen or Cmd.ShowScreen or Cmd.TintScreen or Cmd.FlashScreen or Cmd.ShakeScreen or Cmd.PanScreen
            or Cmd.Weather or Cmd.ChangeTileset or Cmd.ChangeParallax or Cmd.TileSubstitution or Cmd.ScreenTransition
            or Cmd.ChangeBattleBackground => CommandKind.Screen,
        Cmd.CallEvent or Cmd.BattleCallCommonEvent => CommandKind.Call,
        Cmd.HeroTransparency or Cmd.FlashSprite or Cmd.MoveEvent or Cmd.ProceedWithMovement or Cmd.HaltAllMovement
            or Cmd.HeroName or Cmd.HeroTitle or Cmd.HeroSprite or Cmd.HeroFace or Cmd.VehicleGraphic => CommandKind.Character,
        Cmd.Wait => CommandKind.Other,
        _ => CommandKind.System,
    };

    public string Switch(int id) => $"[{id:0000}:{Term(db.SwitchName(id))}]";
    public string Variable(int id) => $"[{id:0000}:{Term(db.VariableName(id))}]";
    public string Item(int id) => $"[{id:0000}:{Term(db.ItemName(id))}]";
    public string MapName(int id) => $"{id:0000} {TreeName(id)}".TrimEnd();

    private string Record(DbSection section, int id) => $"[{id:0000}:{Term(db.Name(section, id))}]";
    private string Actor(int id) => $"[{id:0000}:{Term(db.ActorName(id))}]";
    private string BattleCommand(int id) => $"[{id:0000}:{Term(db.BattleCommandName(id))}]";
    private string Skill(int id) => $"[{id:0000}:{Term(db.SkillName(id))}]";

    private string Term(string name) => translation?.Term(name) ?? name;

    private string TreeName(int map)
    {
        string name = tree.Name(map);
        return translation?.MapName(name) ?? name;
    }

    public string Place(int map, int x, int y) => $"{Node(map)} {Square(x, y)}";
    public static string Square(int x, int y) => $"({x:000},{y:000})";

    public string Node(int map) => $"{map:0000}:{TreeName(map)}";

    private static string At(string[] names, int index) => index >= 0 && index < names.Length ? names[index] : index.ToString();

    public static string EventName(int id) => id switch
    {
        10001 => "Player", 10002 => "Boat", 10003 => "Ship", 10004 => "Airship", 10005 => "This event", _ => $"EV{id:0000}",
    };

    private string Who(EventCommand c) => c.Arg(0) switch
    {
        0 => "Entire party",
        1 => Actor(c.Arg(1)),
        _ => "Variable " + Variable(c.Arg(1)),
    };

    private string Operand(int byVariable, int value) => byVariable == 0 ? value.ToString() : "Variable " + Variable(value);

    private static string Sign(int decrease) => decrease == 0 ? "+" : "-";

    private static string Seconds(int tenths) => (tenths / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + " sec";

    private static string Minutes(int seconds) => $"{seconds / 60} min {seconds % 60} sec";

    private static string Wait(int flag) => flag != 0 ? ", Wait" : "";

    private string Coordinates(int byVariable, int x, int y) =>
        byVariable == 0 ? Square(x, y) : $"Variable {Variable(x)}, {Variable(y)}";

    private static string Access(int value) => value == 0 ? "Disable" : "Enable";

    private static string File(string name) => name.Length == 0 ? "(none)" : name;

    private static string Graphic(string name, int index) => name.Length == 0 ? "(none)" : $"{name} {index + 1}";

    public string[] Describe(EventCommand[] commands, int map, bool battle = false)
    {
        var shown = Translated(commands, map, battle);
        var lines = new string[commands.Length];
        for (int i = 0; i < commands.Length; i++) lines[i] = Describe(commands[i], shown[i] ?? commands[i].Text(encoding));
        return lines;
    }

    public static bool Translatable(int code) =>
        code is Cmd.ShowMessage or Cmd.MessageLine or Cmd.ShowChoice or Cmd.ChoiceCase or Cmd.HeroName or Cmd.HeroTitle or Cmd.Branch;

    public string?[] Translated(EventCommand[] commands, int map, bool battle = false)
    {
        var shown = new string?[commands.Length];
        if (translation is not { } language) return shown;
        string? Found(string original) => battle ? language.BattleMessage(original) : language.Message(map, original);
        for (int i = 0; i < commands.Length; i++)
        {
            var c = commands[i];
            switch (c.Code)
            {
                case Cmd.ShowMessage:
                    i = Message(commands, i, shown, Found);
                    break;
                case Cmd.ShowChoice:
                    Choices(commands, i, shown, Found);
                    break;
                case Cmd.HeroName or Cmd.HeroTitle:
                case Cmd.Branch when c.Arg(0) == 5 && c.Arg(2) == 1:
                    shown[i] = Found(c.Text(encoding));
                    break;
            }
        }
        return shown;
    }

    private int Message(EventCommand[] commands, int head, string?[] shown, Func<string, string?> found)
    {
        int end = head + 1;
        while (end < commands.Length && commands[end].Code == Cmd.MessageLine) end++;
        if (found(string.Join('\n', commands[head..end].Select(line => line.Text(encoding)))) is { } text)
        {
            string[] lines = text.Split('\n');
            for (int k = head; k < end; k++)
            {
                int n = k - head;
                shown[k] = n >= lines.Length ? "" : k == end - 1 ? string.Join(" / ", lines[n..]) : lines[n];
            }
        }
        return end - 1;
    }

    private void Choices(EventCommand[] commands, int head, string?[] shown, Func<string, string?> found)
    {
        int indent = commands[head].Indent;
        var cases = new List<int>();
        for (int k = head + 1; k < commands.Length && !(commands[k].Code == Cmd.ChoiceEnd && commands[k].Indent == indent); k++)
            if (commands[k].Code == Cmd.ChoiceCase && commands[k].Indent == indent && commands[k].Arg(0) < 4) cases.Add(k);
        if (cases.Count == 0 || found(string.Join('\n', cases.Select(k => commands[k].Text(encoding)))) is not { } text) return;
        string[] options = text.Split('\n');
        for (int n = 0; n < cases.Count && n < options.Length; n++) shown[cases[n]] = options[n];
        shown[head] = string.Join("/", cases.Select(k => shown[k] ?? commands[k].Text(encoding)));
    }

    private string Describe(EventCommand c, string s)
    {
        int[] p = c.Args;
        int A(int i) => c.Arg(i);
        string name = CommandEdit.Name(c.Code);
        string Line(string detail) => $"{name}: {detail}";
        switch (c.Code)
        {
            case Cmd.EmptyLine or Cmd.End: return "";
            case Cmd.Comment: return "Comment: " + s;
            case Cmd.ShowMessage: return "Text: " + s;
            case Cmd.CommentLine or Cmd.MessageLine: return ": " + s;
            case Cmd.MessageOptions:
                return Line($"{(A(0) == 0 ? "Normal" : "Transparent")}, {At(["Top", "Middle", "Bottom"], A(1))}");
            case Cmd.ChangeFace: return Line(s.Length == 0 ? "Erase" : $"{Graphic(s, A(0))}, {(A(1) == 0 ? "Left" : "Right")}" + (A(2) != 0 ? ", Flip horizontally" : ""));
            case Cmd.ShowChoice: return Line(s);
            case Cmd.ChoiceCase: return c.Arg(0) == 4 && s.Length == 0 ? "When cancel" : $"When [{s}]";
            case Cmd.ChoiceEnd: return "Branch end";
            case Cmd.InputNumber: return Line($"{A(0)} {(A(0) == 1 ? "digit" : "digits")}, {Variable(A(1))}");

            case Cmd.Switch:
            {
                string what = A(0) switch
                {
                    0 => Switch(A(1)),
                    1 => $"[{A(1):0000}..{A(2):0000}]",
                    _ => "Variable " + Variable(A(1)),
                };
                return Line($"{what} {At(["= ON", "= OFF", "Toggle ON/OFF"], A(3))}");
            }
            case Cmd.Variable:
            {
                string what = A(0) switch
                {
                    0 => Variable(A(1)),
                    1 => $"[{A(1):0000}..{A(2):0000}]",
                    _ => "Variable ID " + Variable(A(1)),
                };
                string value = A(4) switch
                {
                    0 => A(5).ToString(),
                    1 => "Variable " + Variable(A(5)),
                    2 => "Variable ID " + Variable(A(5)),
                    3 => $"Random [{A(5)}..{A(6)}]",
                    4 => $"Item {Item(A(5))} {(A(6) == 0 ? "in inventory" : "equipped")}",
                    5 => $"Actor {Actor(A(5))}'s {At(ActorFields, A(6))}",
                    6 => $"{EventName(A(5))}'s {At(EventFields, A(6))}",
                    7 => At(OtherFields, A(5)),
                    _ => $"{A(4)}, {A(5)}, {A(6)}",
                };
                return Line($"{what} {At(Operators, A(3))} {value}");
            }
            case Cmd.Timer:
                return Line((A(5) != 0 ? "Timer 2, " : "") + A(0) switch
                {
                    0 => "Set time " + (A(1) == 0 ? Minutes(A(2)) : "Variable " + Variable(A(2))),
                    1 => "Start",
                    _ => "Stop",
                });
            case Cmd.Gold: return Line($"{Sign(A(0))} {Operand(A(1), A(2))}");
            case Cmd.Item: return Line($"{(A(1) == 0 ? Item(A(2)) : "Variable " + Variable(A(2)))} {Sign(A(0))} {Operand(A(3), A(4))}");
            case Cmd.Party: return Line($"{(A(0) == 0 ? "Add" : "Remove")} {(A(1) == 0 ? Actor(A(2)) : "Variable " + Variable(A(2)))}");
            case Cmd.Exp or Cmd.Level or Cmd.Hp or Cmd.Sp: return Line($"{Who(c)}, {Sign(A(2))} {Operand(A(3), A(4))}");
            case Cmd.Parameters: return Line($"{Who(c)}, {At(Parameters, A(3))} {Sign(A(2))} {Operand(A(4), A(5))}");
            case Cmd.Skills: return Line($"{Who(c)}, {(A(2) == 0 ? "Learn" : "Forget")} {(A(3) == 0 ? Skill(A(4)) : "Variable " + Variable(A(4)))}");
            case Cmd.Equipment:
                return Line(A(2) == 0 ? $"{Who(c)}, Change {(A(3) == 0 ? Item(A(4)) : "Variable " + Variable(A(4)))}"
                                      : $"{Who(c)}, Remove {At(RemoveTypes, A(3))}");
            case Cmd.Condition: return Line($"{Who(c)}, {(A(2) == 0 ? "Add" : "Remove")} {Record(DbSections.States, A(3))}");
            case Cmd.FullHeal: return Line(Who(c));
            case Cmd.SimulatedAttack: return Line($"{Who(c)}, Attack {A(2)}, Defense {A(3)}%, Mind {A(4)}%, Variance {A(5)}");

            case Cmd.HeroName or Cmd.HeroTitle: return Line($"{Actor(A(0))}, {s}");
            case Cmd.HeroSprite: return Line($"{Actor(A(0))}, {Graphic(s, A(1))}" + (A(2) != 0 ? ", Transparent" : ""));
            case Cmd.HeroFace: return Line($"{Actor(A(0))}, {Graphic(s, A(1))}");
            case Cmd.VehicleGraphic: return Line($"{At(Vehicles, A(0))}, {Graphic(s, A(1))}");
            case Cmd.SystemBgm: return Line($"{At(SystemBgms, A(0))}, {s}");
            case Cmd.SystemSe: return Line($"{At(SystemSes, A(0))}, {s}");
            case Cmd.SystemGraphic: return Line(File(s));
            case Cmd.ScreenTransition: return Line($"{At(TransitionTypes, A(0))}, {At(A(0) % 2 == 0 ? Hides : Shows, A(1))}");
            case Cmd.EnterHeroName: return Line(Actor(A(0)));

            case Cmd.EnemyEncounter: return Line(A(0) == 0 ? Record(DbSections.Troops, A(1)) : "Variable " + Variable(A(1)));
            case Cmd.BattleVictory: return "If won";
            case Cmd.BattleEscape: return "If escaped";
            case Cmd.BattleDefeat: return "If defeated";
            case Cmd.BattleEnd or Cmd.ShopEnd or Cmd.InnEnd or Cmd.EndBranch or Cmd.BattleEndBranch: return "Branch end";
            case Cmd.OpenShop:
                return Line(At(["Normal", "Buy only", "Sell only"], A(0)) + string.Concat(p.Skip(4).Select(item => ", " + Item(item))));
            case Cmd.ShopTransaction: return "Transaction";
            case Cmd.ShopNoTransaction: return "No transaction";
            case Cmd.ShowInn: return Line($"Cost {A(1)}");
            case Cmd.InnStay: return "Stay";
            case Cmd.InnNoStay: return "Leave";

            case Cmd.Teleport: return Line(Place(A(0), A(1), A(2)) + (A(3) is >= 1 and <= 4 ? ", " + Directions[A(3) - 1] : ""));
            case Cmd.MemorizeLocation or Cmd.RecallLocation: return Line($"{Variable(A(0))}, {Variable(A(1))}, {Variable(A(2))}");
            case Cmd.EnterExitVehicle: return name;
            case Cmd.SetVehicleLocation:
                return Line($"{(A(0) == -1 ? "Player" : At(Vehicles, A(0)))}, " +
                            (A(1) == 0 ? Place(A(2), A(3), A(4)) : $"Variable {Variable(A(2))}, {Variable(A(3))}, {Variable(A(4))}"));
            case Cmd.SetEventLocation: return Line($"{EventName(A(0))}, {Coordinates(A(1), A(2), A(3))}");
            case Cmd.SwapEventLocations: return Line($"{EventName(A(0))}, {EventName(A(1))}");
            case Cmd.StoreTerrainId or Cmd.StoreEventId: return Line($"{Coordinates(A(0), A(1), A(2))}, {Variable(A(3))}");

            case Cmd.EraseScreen: return Line(A(0) < 0 ? "Default" : At(Hides, A(0)));
            case Cmd.ShowScreen: return Line(A(0) < 0 ? "Default" : At(Shows, A(0)));
            case Cmd.TintScreen: return Line($"(R{A(0)},G{A(1)},B{A(2)},S{A(3)}), {Seconds(A(4))}{Wait(A(5))}");
            case Cmd.FlashScreen: return Line($"(R{A(0)},G{A(1)},B{A(2)},V{A(3)}), {Seconds(A(4))}{Wait(A(5))}");
            case Cmd.ShakeScreen: return Line($"Power {A(0)}, Speed {A(1)}, {Seconds(A(2))}{Wait(A(3))}");
            case Cmd.PanScreen:
                return Line(A(0) switch
                {
                    0 => "Fix",
                    1 => "Unfix",
                    2 => $"{At(Directions, A(1))} {A(2)}, Speed {A(3)}{Wait(A(4))}",
                    _ => $"Return to origin, Speed {A(3)}{Wait(A(4))}",
                });
            case Cmd.Weather: return Line(At(Weathers, A(0)) + (A(0) != 0 ? ", " + At(Powers, A(1)) : ""));
            case Cmd.ShowPicture:
                return Line($"{A(0)}, {File(s)}, {Coordinates(A(1), A(2), A(3))}, Zoom {A(5)}%, Transparency {A(6)}%");
            case Cmd.MovePicture:
                return Line($"{A(0)}, {Coordinates(A(1), A(2), A(3))}, Zoom {A(5)}%, Transparency {A(6)}%, {Seconds(A(14))}{Wait(A(15))}");
            case Cmd.ErasePicture: return Line(A(0).ToString());
            case Cmd.BattleAnimation: return Line($"{Record(DbSections.Animations, A(0))}, {EventName(A(1))}{Wait(A(2))}");
            case Cmd.HeroTransparency: return Line(A(0) == 0 ? "Transparency ON" : "Transparency OFF");
            case Cmd.FlashSprite: return Line($"{EventName(A(0))}, (R{A(1)},G{A(2)},B{A(3)},V{A(4)}), {Seconds(A(5))}{Wait(A(6))}");
            case Cmd.MoveEvent: return Line($"{EventName(A(0))}, {RouteText(p)}");
            case Cmd.ProceedWithMovement or Cmd.HaltAllMovement: return name;
            case Cmd.Wait: return p.Length > 1 && A(1) != 0 ? Line("Key input") : Line(Seconds(A(0)));

            case Cmd.PlayBgm or Cmd.PlaySound or Cmd.PlayMovie or Cmd.ChangeParallax or Cmd.ChangeBattleBackground: return Line(File(s));
            case Cmd.FadeOutBgm: return Line((A(0) / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + " sec");
            case Cmd.MemorizeBgm or Cmd.PlayMemorizedBgm: return name;
            case Cmd.KeyInput: return Line(Variable(A(0)) + Wait(A(1)));
            case Cmd.ChangeTileset: return Line(Record(DbSections.Tilesets, A(0)));
            case Cmd.EncounterRate: return Line($"{A(0)} {(A(0) == 1 ? "step" : "steps")}");
            case Cmd.TileSubstitution: return Line($"{(A(0) == 0 ? "Lower" : "Upper")}, {A(1)} to {A(2)}");
            case Cmd.TeleportTargets:
                return Line(A(0) == 0 ? "Add " + Place(A(1), A(2), A(3)) + (A(4) != 0 ? ", Switch " + Switch(A(5)) : "")
                                      : "Remove " + Node(A(1)));
            case Cmd.EscapeTarget: return Line(Place(A(0), A(1), A(2)) + (A(3) != 0 ? ", Switch " + Switch(A(4)) : ""));
            case Cmd.TeleportAccess or Cmd.EscapeAccess or Cmd.SaveAccess or Cmd.MainMenuAccess: return Line(Access(A(0)));
            case Cmd.OpenSaveMenu or Cmd.OpenMainMenu: return name;

            case Cmd.Branch: return Line(Condition(c, s));
            case Cmd.BattleBranch: return Line(BattleCondition(c));
            case Cmd.Else or Cmd.BattleElse: return "Else";
            case Cmd.Loop: return name;
            case Cmd.EndLoop: return "Repeat above";
            case Cmd.Label or Cmd.JumpToLabel: return Line(A(0).ToString());
            case Cmd.BreakLoop or Cmd.EndEvent or Cmd.EraseEvent or Cmd.GameOver or Cmd.ReturnToTitle or Cmd.AbortBattle: return name;
            case Cmd.CallEvent:
                return Line(A(0) switch
                {
                    0 => Record(DbSections.CommonEvents, A(1)),
                    1 => $"{EventName(A(1))}, Page {A(2)}",
                    _ => $"Variable {Variable(A(1))}, Page {Variable(A(2))}",
                });

            case Cmd.ChangeEnemyHp:
                return Line($"{A(0) + 1}, {Sign(A(1))} {(A(2) == 1 ? "Variable " + Variable(A(3)) : A(3).ToString())}{(A(2) == 2 ? "%" : "")}");
            case Cmd.ChangeEnemyMp: return Line($"{A(0) + 1}, {Sign(A(1))} {Operand(A(2), A(3))}");
            case Cmd.ChangeEnemyState: return Line($"{A(0) + 1}, {(A(1) == 0 ? "Add" : "Remove")} {Record(DbSections.States, A(2))}");
            case Cmd.EnemyAppears: return Line((A(0) + 1).ToString());
            case Cmd.BattleShowAnimation:
            {
                string target = db.Is2003 && A(3) != 0 ? (A(1) < 0 ? "Entire party" : Actor(A(1)))
                                                      : A(1) < 0 ? "Entire monster troop" : (A(1) + 1).ToString();
                return Line($"{Record(DbSections.Animations, A(0))}, {target}{Wait(A(2))}");
            }
            case Cmd.BattleCallCommonEvent: return Line(Record(DbSections.CommonEvents, A(0)));
            case Cmd.ForceFlee:
                return Line(A(0) switch
                {
                    0 => "Party" + (A(2) != 0 ? ", Ignore if surrounded" : ""),
                    1 => "Entire monster troop" + (A(2) != 0 ? ", Ignore if surrounded" : ""),
                    _ => $"Enemy {A(1) + 1}",
                });
            case Cmd.EnableCombo: return Line($"{Actor(A(0))}, {BattleCommand(A(1))} x{A(2)}");

            case Cmd.ChangeClass: return Line($"{Who(c)}, {(A(2) == 0 ? "(none)" : Record(DbSections.Classes, A(2)))}");
            case Cmd.ChangeBattleCommands: return Line($"{Who(c)}, {(A(3) == 0 ? "Remove" : "Add")} {(A(2) == 0 ? "(all)" : BattleCommand(A(2)))}");
            default:
                if (CommandEdit.Known(c.Code)) return name;
                return $"Unknown command {c.Code}" + (s.Length > 0 ? $": {s}" : "") + (p.Length > 0 ? $" ({string.Join(", ", p)})" : "");
        }
    }

    private string Condition(EventCommand c, string s)
    {
        int A(int i) => c.Arg(i);
        switch (A(0))
        {
            case 0: return $"Switch {Switch(A(1))} is {(A(2) == 0 ? "ON" : "OFF")}";
            case 1: return $"Variable {Variable(A(1))} {At(Compares, A(4))} {Operand(A(2), A(3))}";
            case 2 or 10: return $"{(A(0) == 2 ? "Timer" : "Timer 2")} {Minutes(A(1))} {(A(2) == 0 ? "or more" : "or less")}";
            case 3: return $"Money {A(1)} {(A(2) == 0 ? "or more" : "or less")}";
            case 4: return $"Item {Item(A(1))} is {(A(2) == 0 ? "in inventory" : "not in inventory")}";
            case 5:
            {
                string who = "Actor " + Actor(A(1));
                return A(2) switch
                {
                    0 => $"{who} is in the party",
                    1 => $"{who}'s name is {s}",
                    2 => $"{who}'s level is {A(3)} or more",
                    3 => $"{who}'s HP is {A(3)} or more",
                    4 => $"{who}'s skill {Skill(A(3))} learned",
                    5 => $"{who}'s item {Item(A(3))} equipped",
                    6 => $"{who}'s state {Record(DbSections.States, A(3))} inflicted",
                    _ => $"{who}, {A(2)}, {A(3)}",
                };
            }
            case 6: return $"{EventName(A(1))} is facing {At(Directions, A(2))}";
            case 7: return $"{At(Vehicles, A(1))} is driven";
            case 8: return "Event was triggered by decision key";
            case 9: return "Current BGM has completed a loop";
            default: return string.Join(", ", c.Args.Take(5));
        }
    }

    private string BattleCondition(EventCommand c)
    {
        int A(int i) => c.Arg(i);
        return A(0) switch
        {
            0 => $"Switch {Switch(A(1))} is {(A(2) == 0 ? "ON" : "OFF")}",
            1 => $"Variable {Variable(A(1))} {At(Compares, A(4))} {Operand(A(2), A(3))}",
            2 => $"Actor {Actor(A(1))} can move",
            3 => $"Enemy {A(1) + 1} can move",
            4 => $"Enemy {A(1) + 1} is the target",
            5 => $"Actor {Actor(A(1))} uses command {BattleCommand(A(2))}",
            _ => string.Join(", ", c.Args.Take(5)),
        };
    }

    private string RouteText(int[] p)
    {
        var steps = new List<(string Step, int Times)>();
        foreach (var step in MoveRoute.StepsFromArgs(p, 4, encoding))
        {
            string text = StepText(step);
            if (steps.Count > 0 && steps[^1].Step == text) steps[^1] = (text, steps[^1].Times + 1);
            else steps.Add((text, 1));
        }
        return string.Join(", ", steps.Select(s => s.Times == 1 ? s.Step : $"{s.Step} x{s.Times}"));
    }

    public string StepText(MoveStep step) => step.Code switch
    {
        MoveStep.SwitchOn or MoveStep.SwitchOff => $"{MoveRoute.StepName(step.Code)}: {step.A:0000}",
        MoveStep.ChangeGraphic => $"{MoveRoute.StepName(step.Code)}: {Graphic(step.Text, step.A)}",
        MoveStep.PlaySound => $"{MoveRoute.StepName(step.Code)}: {step.Text}",
        _ => MoveRoute.StepName(step.Code),
    };

    public string PageCondition(PageCondition c)
    {
        var parts = new List<string>();
        if ((c.Flags & Lcf.PageCondition.UsesSwitchA) != 0) parts.Add($"Switch {Switch(c.SwitchA)} is ON");
        if ((c.Flags & Lcf.PageCondition.UsesSwitchB) != 0) parts.Add($"Switch {Switch(c.SwitchB)} is ON");
        if ((c.Flags & Lcf.PageCondition.UsesVariable) != 0)
            parts.Add(db.Is2003 ? $"Variable {Variable(c.Variable)} {At(Compares, c.Operator)} {c.Value}" : $"Variable {Variable(c.Variable)} is {c.Value} or above");
        if ((c.Flags & Lcf.PageCondition.UsesItem) != 0) parts.Add($"Item {Item(c.Item)} exists");
        if ((c.Flags & Lcf.PageCondition.UsesActor) != 0) parts.Add($"Actor {Actor(c.Actor)} exists");
        if ((c.Flags & Lcf.PageCondition.UsesTimer) != 0) parts.Add($"Timer {Minutes(c.Timer)} or less");
        if ((c.Flags & Lcf.PageCondition.UsesTimer2) != 0) parts.Add($"Timer 2 {Minutes(c.Timer2)} or less");
        return parts.Count == 0 ? "None" : string.Join(", ", parts);
    }
}
