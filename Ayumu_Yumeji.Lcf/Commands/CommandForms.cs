using System.Text.RegularExpressions;
using static Ayumu_Yumeji.Lcf.PlayerLimits;

namespace Ayumu_Yumeji.Lcf;

public enum ParamKind
{
    Number, Flag, Choice, Options, Slider, Time, Switch, Variable, Item, Actor, Skill, State, CommonEvent, Animation, Tileset,
    Target, Event, Troop, Place, Square, Tile, Class, BattleCommand, Terrain,
    TintSample, FlashSample, StringVariable, Events, Results, Rest, Part, Segment, Expression, ExpressionTail, ExpressionList,
}

public readonly record struct Slot(int Index, int Nibble = -1, int Shift = -1, int Width = 1)
{
    private int Mask => (1 << Width * 4) - 1;

    public int Bits => Nibble < 0 ? -1 : Mask << Nibble * 4;

    public int At(IReadOnlyList<int> args) => Index + (Shift >= 0 && Shift < args.Count ? args[Shift] : 0);

    public int Read(IReadOnlyList<int> args)
    {
        int at = At(args), value = at < args.Count ? args[at] : 0;
        return Nibble < 0 ? value : value >> Nibble * 4 & Mask;
    }

    public int Written(int whole, int value) => Nibble < 0 ? value : whole & ~(Mask << Nibble * 4) | (value & Mask) << Nibble * 4;
}

public readonly record struct Condition(Slot Slot, int[] Values);

public sealed record ParamDef(int Index, string Label, ParamKind Kind, string[] Choices, Condition[] When)
{
    public int Nibble { get; init; } = -1;
    public int Shift { get; init; } = -1;
    public int Width { get; init; } = 1;
    public int Reference { get; init; } = -1;
    public int Until { get; init; } = -1;
    public bool Ends { get; init; }
    public string Folder { get; init; } = "";
    public int Counted { get; init; } = -1;
    public bool Writes { get; init; }
    public bool Points { get; init; }
    public bool Through { get; init; }
    public int Run { get; init; } = 1;
    public bool[] ChoiceManiac { get; init; } = [];
    public string Group { get; init; } = "";
    public bool SameRow { get; init; }
    public string After { get; init; } = "";
    public int Min { get; init; }
    public int Max { get; init; }
    public int Scale { get; init; } = 1;
    public int First { get; init; }
    public string Zero { get; init; } = "";
    public int ZeroIs { get; init; }
    public bool Only2003 { get; init; }
    public bool Newer { get; init; }
    public bool Maniac { get; init; }
    public bool Plain { get; init; }
    public bool[] ChoiceOnly2003 { get; init; } = [];
    public bool[] ChoiceNewer { get; init; } = [];
    public int Absent { get; init; }
    public int Mask { get; init; }
    public bool Numbering { get; init; }
    public bool Past { get; init; }

    public int[] Order { get; init; } = [];

    public IEnumerable<int> Listed => Order.Length > 0 ? Order : Enumerable.Range(0, Choices.Length);

    public bool Bounded => Min != 0 || Max != 0;

    public string Name => Label.Length > 0 ? Label : Group;

    public int Most => Numbering ? FileLimits.Names : Past ? MostInt / Scale : Max;

    public int Span => Kind switch { ParamKind.Place => 3, ParamKind.Square => 2, ParamKind.TintSample or ParamKind.FlashSample => 4, _ => 1 };

    public bool IsMode => Kind == ParamKind.Choice && Choices.Length > 0 && Choices[0] is CommandForms.ConstantMode or CommandForms.TextMode;

    public Slot Slot => new(Index, Nibble, Shift, Width);

    public int Bits => Mask == 0 ? Slot.Bits : Mask << Math.Max(0, Nibble) * 4;

    public int At(IReadOnlyList<int> args) => Slot.At(args);

    public int Read(IReadOnlyList<int> args) => Slot.Read(args);

    public int Length(IReadOnlyList<int> args) =>
        Kind switch
        {
            ParamKind.Events => Math.Clamp(Counted < args.Count ? args[Counted] : 0, 0, Math.Max(0, args.Count - At(args))),
            ParamKind.Expression => Math.Clamp(At(args) is >= 1 and var at && at - 1 < args.Count ? args[at - 1] : 0, 0, Math.Max(0, args.Count - At(args))),
            ParamKind.Results => Math.Clamp(Counted < args.Count ? args[Counted] : 0, 0, Math.Max(0, (args.Count - At(args)) / 2)) * 2,
            ParamKind.ExpressionTail or ParamKind.ExpressionList => Math.Max(0, args.Count - At(args)),
            _ => Span,
        };

    public bool Used(IReadOnlyList<int> args) => CommandForms.Holds(When, args);

    public bool ManiacHeld(IReadOnlyList<int> args) => Maniac && (Kind, First) switch
    {
        (ParamKind.Flag, _) when Mask != 0 => (Read(args) & Mask) != 0,
        (_, > 0) => Read(args) - First is >= 0 and var at && at < Choices.Length,
        _ => Read(args) != 0,
    };
}

public sealed record CommandDef(int Code, string TextLabel, string TextFolder, bool Lines, ParamDef[] Params)
{
    public bool HasText { get; init; }
    public int TextIndex { get; init; } = -1;
    public int TextAfter { get; init; }
    public Condition[][] TextWhen { get; init; } = [];

    public bool Covered(ParamDef param, IReadOnlyList<int> args) =>
        Array.Exists(Params, other => !other.Maniac && other.Used(args) && other.Index <= param.Index && param.Index < other.Index + other.Span);

    public bool ManiacOnly(ParamDef param, IReadOnlyList<int> args) =>
        param.Maniac && (param.Nibble > 0 || param.Mask != 0 || !Covered(param, args)) && param.ManiacHeld(args);

    public bool HoldsManiac(IReadOnlyList<int> args) =>
        Array.Exists(Params, param => param.Used(args) &&
            (ManiacOnly(param, args)
             || param.Kind == ParamKind.Choice && param.ChoiceManiac.ElementAtOrDefault(param.Read(args) - param.First)));

    public bool TextAdded => TextLabel.Length == 0 && TextFolder.Length == 0 && !Lines;

    public bool TextUsed(IReadOnlyList<int> args) => HasText && (TextWhen.Length == 0 || TextWhen.Any(when => CommandForms.Holds(when, args)));

    public string FolderFor(IReadOnlyList<int> args) => Code == Cmd.AddMoveRoute ? CommandForms.RouteFolder(args) ?? TextFolder : TextFolder;

    public bool HasPieces => Array.Exists(Params, param => param.Kind == ParamKind.Part);

    public IEnumerable<ParamDef> Pieces(IReadOnlyList<int> args) => Params.Where(param => param.Kind == ParamKind.Part && param.Used(args));

    public string[] PieceTexts(string text, IReadOnlyList<int> args) =>
        TextPieces.Cut(text, [.. Pieces(args).Select(param => param.Reference >= 0 && param.Reference < args.Count ? args[param.Reference] : 0)]);

    public int Count(IReadOnlyList<int> args)
    {
        int count = TextIndex + 1;
        foreach (var param in Params)
            if (param.Used(args)) count = Math.Max(count, param.At(args) + param.Length(args));
        return count;
    }

    public int Absent(IReadOnlyList<int> args, int index)
    {
        foreach (var (code, echo, source) in CommandForms.Echoes)
            if (code == Code && echo == index) return source < args.Count ? args[source] : 0;
        return Array.Find(Params, param => param.Index == index && param.Absent != 0)?.Absent ?? 0;
    }

    public IEnumerable<int> Echoing(int source) =>
        CommandForms.Echoes.Where(echo => echo.Code == Code && echo.Source == source).Select(echo => echo.Index);

    public int Kept(IReadOnlyList<int> args, int original)
    {
        int end = Params.Select(param => param.Index + param.Span).Append(TextIndex + 1).Max();
        if (args.Count > end || original >= args.Count) return args.Count;
        for (int index = original; index < args.Count; index++)
            if (args[index] != Absent(args, index)) return args.Count;
        return original;
    }
}

public static partial class CommandForms
{
    internal const string ConstantMode = "Constant", TextMode = "Text";

    private static readonly Dictionary<int, CommandDef> Defs = [], Defs2003 = [];

    static CommandForms() => Parse();

    public static CommandDef? Of(int code, bool is2003 = false) =>
        is2003 && Defs2003.TryGetValue(code, out var def) ? def : Defs.GetValueOrDefault(code);

    private const int Nonzero = int.MinValue;

    internal static readonly (int Code, int Index, int Source)[] Echoes = [(Cmd.ShowPicture, 14, 6), (Cmd.MovePicture, 16, 6)];

    internal static bool Holds(Condition[] when, IReadOnlyList<int> args)
    {
        foreach (var (slot, values) in when)
        {
            int held = slot.Read(args);
            if (values is [Nonzero] ? held == 0 : Array.IndexOf(values, held) < 0) return false;
        }
        return true;
    }

    private const string Who = "0:Actor:O(Entire party;Fixed;Variable);1::A@0=1;1::V@0=2";
    private const string Hides =
        "Random blocks across screen;Random {blocks||block} from above;Random blocks from below;Close blinds;Horizontal blinds;Vertical blinds;" +
        "Inwards;Center outwards;Scroll up;Scroll down;Scroll left;Scroll right;Horizontal split;Vertical split;Quadrisection;" +
        "Zoom in;Mosaic;Raster scroll;Cut out";
    private const string Shows =
        "Random blocks across screen;Random {blocks||block} from above;Random blocks from below;Open blinds;Horizontal blinds;Vertical blinds;" +
        "Inwards;Center outwards;Scroll down;Scroll up;Scroll right;Scroll left;Join horizontally;Join vertically;Omnidirectional;" +
        "Zoom out;Mosaic;Raster scroll;Cut in";
    private const string Enemies = "C(1;2;3;4;5;6;7;8)";
    private static readonly string[] HueNames = ["Red", "Green", "Blue", "Saturation"];

    private static string Hues(int at, string under = "") =>
        string.Join(';', HueNames.Select((name, hue) => $"{at + hue}:{name}:P(0,200,%){under}")) + $";{at}:Sample:M{under}";

    private static string Layers(int at, string only = "") =>
        $"{at}:On map:C(None;{MapLayerNames})^7{only};" +
        $"{at + 1}:During battle:C(None;0: Above background;3: Above battlers and animations;6: Above weather effects;" +
        $"8: Above windows and actor status;9: Above timers (highest priority)){only}";

    private static string Affects(int at, string only = "") =>
        $"{at}:Erase on|Map change:B(1)^97{only};{at}:Erase on|Battle end:B(2){only};{at}:Affected by|Tint:B(16){only};" +
        $"{at}:Affected by|Flash:B(32){only};{at}:Affected by|Shake:B(64){only}";

    private const string Others = "Savestate is available;Playtest mode is active;ATB mode is \"Wait ON\";Fullscreen mode is active";

    private const string Compare = "C(Equal to;Greater than or equal to;Less than or equal to;Greater than;Less than;Not equal to)";

    private static readonly string Table = $$"""
        10110;Text*
        12410;Comment*
        10120;;0:Windowskin opacity:O(Normal;Transparent);1:Window position:O(Top;Middle;Bottom);2:Options|Prevent the window from obscuring the player:B;3:Options|Allow other events to move:B;{{TextWindow()}}
        10130;Faceset@FaceSet#0;{{Wording("3.0", "4", "File name", "", "?")}};*@3.0=0;{{SpriteIndex("3.1", "0", "N(0,15)", "@3.0=1,2")}};1:Display position:O(Left;Right);2:Options|Flip horizontally:B;{{FaceAnimationOptions()}};{{FaceAnimation()}}
        10140;;0:When cancel:C(Disallow;Choice 1;Choice 2;Choice 3;Choice 4;Branch)
        10150;;0:Digits:N(1,{{Digits}});1:Variable:V
        10210;;0:Switch:O(Single;Batch;Variable);1::S@0=0;1::N(1,#)@0=1;2:+~:N(1,#)@0=1;1::V@0=2;3:Operation:O(Turn ON;Turn OFF;Toggle ON/OFF)
        10220;;0:Variable:O(Single;Batch;Variable;?Variable batch;?Expression);1::V@0=0;1::N(1,#)@0=1;2:+~:N(1,#)@0=1;1::V@0=2;1::V@0=3;2:+~:V@0=3;1+1:Expression:Expr@0=4;3:Operation:O(Set;Add;Sub;Mul;Div;Mod);3::O(=6;OR;AND;XOR;Shift left;Shift right)?;4:Operand:C(Constant;Variable;Variable ID;Random;Item;Player;Event;Other;!Enemy;?Party member;?Switch;?Power;?Square root;?Sine;?Cosine;?Arctangent;?Minimum;?Maximum;?Absolute value;?Binary operation;?Ternary;?Expression;?Interpolation;?Variable sum;?Variable minimum;?Variable maximum);5::N({{-MostInt}},{{MostInt}})@4=0;5::V@4=1,2;{{Added("7.0", "5", "Minimum", Whole, "@4=3")}};{{Added("7.1", "6", "Maximum", Whole, "@4=3", "+~")}};{{Added("7", "5", "Item", "I", "@4=4")}};6::O(In inventory;{Not in inventory||Equipped})@4=4;{{Added("7", "5", "Actor", "A", "@4=5")}};6::C(Level;Experience;HP;MP;Maximum HP;Maximum MP;Attack;Defense;Mind;Agility;Weapon ID;Shield ID;Body ID;Head ID;Accessory ID;?ID;?ATB gauge;?Required experience)@4=5;{{Added("7", "5", "Event", "T", "@4=6")}};6::C(Map ID;X coordinate;Y coordinate;Direction;Screen X;Screen Y;?ID)@4=6;5::C(Money;{Timer's remaining time||Timer 1 remaining time};Party size;Save count;Battle count;Win count;Loss count;Escape count;MIDI play location (tick);!Timer 2 remaining time;?Date;?Time;?Frames;?Version)/9>1@4=7;{{Added("7", "5", "Enemy", Enemies, "@4=8", "Enemy")}};6::C(HP;MP;Maximum HP;Maximum MP;Attack;Defense;Mind;Agility;?ID;?ATB gauge)@4=8;{{VariableOperands()}}
        10230;;5:Target timer:O(Timer 1;Timer 2)!;0:Operation:O(Set time;Start;Stop);1:Operand:O(Constant;Variable)@0=0;2::Q@0=0@1=0;2::V@0=0@1=1;3:Options|Show timer:B@0=1;4:Options|Continue in battles:B@0=1
        10310;;0:Operation:O(Increase;Decrease);1:Operand:O(Constant;Variable);2::N({{-MostInt}},{{MostInt}})@1=0;2::V@1=1
        10320;;0:Operation:O(Increase;Decrease);1:Item:O(Fixed;Variable);2::I@1=0;2::V@1=1;3:Operand:O(Constant;Variable);4::N(1,{{MostByte}})@3=0;4::V@3=1
        10330;;0:Operation:O(Add;Remove);1:Actor:O(Fixed;Variable);2::A@1=0;2::V@1=1
        10410;;{who};2:Operation:O(Increase;Decrease);3:Operand:O(Constant;Variable);4::N({{-MostInt}},{{MostInt}})@3=0;4::V@3=1;5:Option|Show level up message:B
        10420;;{who};2:Operation:O(Increase;Decrease);3:Operand:O(Constant;Variable);4::N({{-MostInt}},{{MostInt}})@3=0;4::V@3=1;5:Option|Show level up message:B
        10430;;{who};2:Operation:O(Increase;Decrease);3:Parameter:C(Maximum HP;Maximum MP;Attack;Defense;Mind;Agility);4:Operand:O(Constant;Variable);5::N({{-MostInt}},{{MostInt}})@4=0;5::V@4=1
        10440;;{who};2:Operation:O(Learn;Forget);3:Skill:O(Fixed;Variable);4::K@3=0;4::V@3=1
        10450;;{who};2:Operation:O(Change;Remove);3:Item:O(Fixed;Variable)@2=0;4::I@2=0@3=0;4::V@2=0@3=1;3:Remove type:C(Weapon;Shield;Body;Head;Accessory;All)/5>-1@2=1
        10460;;{who};2:Operation:O(Increase;Decrease);3:Operand:O(Constant;Variable);4::N({{-MostInt}},{{MostInt}})@3=0;4::V@3=1;5:Option|Allow death:B
        10470;;{who};2:Operation:O(Increase;Decrease);3:Operand:O(Constant;Variable);4::N({{-MostInt}},{{MostInt}})@3=0;4::V@3=1
        10480;;{who};2:Operation:O(Add;Remove);3:State:D
        10490;;{who}
        10500;;{who};2:Attack:N(0,{{MostInt}});3:Defense modifier:N(0,{{MostInt}},%);4:Mind modifier:N(0,{{MostInt}},%);5:Variance:N(0,{{MostInt}});6:Variable to store damage value|Use:B;7::V@6=1
        10610;Name;{{Added("1.0", "0", "Actor", "A", "", "Actor")}};{{Wording("1.1", "2", "Name", "", "?")}};*@1.1=0
        10620;Nickname;{{Added("1.0", "0", "Actor", "A", "", "Actor")}};{{Wording("1.1", "2", "Nickname", "", "?")}};*@1.1=0
        10630;Walking graphic@CharSet#1;{{Added("3.0", "0", "Actor", "A", "", "Actor")}};{{Wording("3.1", "4", "File name", "", "?")}};*@3.1=0;{{SpriteIndex("3.2", "1", "N(0,7)", "@3.1=1,2")}};2:|Transparent:B
        10640;Faceset@FaceSet#1;{{Added("2.0", "0", "Actor", "A", "", "Actor")}};{{Wording("2.1", "3", "File name", "", "?")}};*@2.1=0;{{SpriteIndex("2.2", "1", "N(0,15)", "@2.1=1,2")}}
        10650;Graphic@CharSet#1;0:Vehicle:O(Boat;Ship;Airship);*
        10660;BGM@Music;0:System BGM type:C(Battle;Battle end;Inn;Boat;Ship;Airship;Game over);{{Sound("5", "6", 1, true)}}
        10670;Sound effect@Sound;0:System SE type:C(Cursor;Select;Cancel;Buzzer;Battle start;Escape;Enemy attack;Enemy damage;Actor damage;Evasion;Enemy collapse;Use item);{{Sound("4", "5", 1, false)}}
        10680;System graphic@System;{{Wording("2.0", "3", "File name", "", "?")}};*@2.0=0;0:Window background:O(Stretch to fit;Tiled pattern);1:Font:O(RPG2000;RPG2000G)
        10690;;0:Screen transition type:C(Transfer player (hide);Transfer player (show);Start battle (hide);Start battle (show);End battle (hide);End battle (show));1:Hide screen:C(Fadeout screen;{hides};Instantaneous)@0=0,2,4;1:Show screen:C(Fadein screen;{shows};Instantaneous)@0=1,3,5
        10710;@Backdrop;6:Battle format:O(Normal;Preemptive attack;Back attack;Surprise attack;Pincer attack)/3>0,1>2!;0:Encounter troop:O(Enemy troop;Variable);1::R@0=0;1::V@0=1;2:Battle background:O(Defined map setting;Specific background;!Terrain setting);*@2=1;7:Formation:O(Terrain;Shallow;Deep)!@2=1;8::Z@2=2;3:If escaped:O(Can't escape;Interrupt event;Conditional branch);4:If defeated:O(Game over;Conditional branch);5:Option|Preemptive attack:B
        10720;;0:Type:O(Normal;Buy only;Sell only);1:Message type:O(A;B;C);2:Option|If player bought or sold...:B
        10730;;0:Message type:O(A;B);1:Cost:N({{-MostInt}},{{MostInt}});2:Options|If player stayed...:B
        10740;;0:Actor:A;1:Initial entry mode:O(Letters;Symbols);2:Option|Show default name:B
        10810;;0::W;3:Direction:O(Retain;Up;Right;Down;Left)!
        10820;;0:Map ID:V;1:X coordinate:V;2:Y coordinate:V
        10830;;0:Map ID:V;1:X coordinate:V;2:Y coordinate:V
        10850;;0:Vehicle:C(=-1;Player;Boat;Ship;Airship);1:Transfer:O(Constant;Variable);2::W@1=0;2:Map ID:V@1=1;3:X coordinate:V@1=1;4:Y coordinate:V@1=1
        10860;;{{SetEventLocation()}}
        10870;;{{Added("2.0", "0", "Event 1", "T", "", "Event 1")}};{{Added("2.1", "1", "Event 2", "T", "", "Event 2")}}
        10910;;0:Location:O(Constant;Variable);1::H@0=0;1:X coordinate:V@0=1;2:Y coordinate:V@0=1;3:Store in variable:V
        10920;;0:Location:O(Constant;Variable);1::H@0=0;1:X coordinate:V@0=1;2:Y coordinate:V@0=1;3:Store in variable:V
        11010;;0:Transition setting:C(=-1;Default;Fade out;{hides})
        11020;;0:Transition setting:C(=-1;Default;Fade in;{shows})
        11030;;0:Red:P(0,200,%);1:Green:P(0,200,%);2:Blue:P(0,200,%);3:Saturation:P(0,200,%);0:Sample:M;4:Time:N(0,{{Tenths}},x0.1 sec);5:Option|Wait for completion:B
        11040;;0:Red:P(0,31);1:Green:P(0,31);2:Blue:P(0,31);3:Value:P(0,31);0:Sample:F;4:Time:N(0,{{Tenths}},x0.1 sec);5:{Option||Options}|Wait for completion:B;6::O(Flash once;Start flash;End flash)!
        11050;;0:Power:P(1,9+);1:Speed:P(1,9+);2:Time:N(0,{{Tenths}},x0.1 sec);3:Options|Wait for completion:B;4::O(Shake once;Start shake;End shake)!
        11060;;0:Operation:C(Fix;Unfix;Shift position;Return to origin;?Shift by pixels;?Shift by pixels over time;?Move to pixel;?Move to pixel over time);1:Direction:O(Up;Right;Down;Left)@0=2;2:Distance:N({{-PanSquares}},{{PanSquares}})@0=2;3:Speed:C(=1;1: x8 slower;2: x4 slower;3: x2 slower;4: Normal;5: x2 faster;6: x4 faster)@0=2,3;4:Option|Wait for completion:B@0=2,3;{{PixelScroll()}}
        11070;;0:Type:O(None;Rain;Snow;!Mist;!Sandstorm);1:Power:O(Weak;Medium;Strong)
        11110;Picture graphic@Picture;0:Number:N(1,#)@17.0=0;17.0:+:O(Constant;Variable;?Variable ID)!!@17.0=0;0:Number:V@17.0=1;17.0:+:O(Constant;Variable;?Variable ID)!!@17.0=1;0:Number:V*@17.0=2;17.0:+:O(Constant;Variable;?Variable ID)!!@17.0=2;{{Wording("17.2", "30", "File name", "", "?")}};*@17.2=0;18:Replace last>chars:N(0,99)!!;19:with value of variable:V(none)!!;1.0x2:Display position:O(Constant;Variable);2:X:N({{-MostInt}},{{MostInt}})@1.0x2=0;3:+Y:N({{-MostInt}},{{MostInt}})@1.0x2=0;2:X:V@1.0x2=1;3:Y:V@1.0x2=1;1.2x2:Origin:C({{Origins}})?;4:|Scroll picture with map:B;7:{Transparent color||Use transparent color}:O(No;Yes)/1>-1;5:Zoom:N(0,2000,%)@20.0=0;20.0:+:O(Constant;Variable;?Variable ID)!!@20.0=0;5:Zoom:V@20.0=1;20.0:+:O(Constant;Variable;?Variable ID)!!@20.0=1;5:Zoom:V*@20.0=2;20.0:+:O(Constant;Variable;?Variable ID)!!@20.0=2;{{ZoomHeight("20.1", "31", flagged: true)}};6:Transparency:N(0,100,%)@21=0;21:+:O(Constant;Variable)!!@21=0;6:Transparency:V@21=1;21:+:O(Constant;Variable)!!@21=1;{{Tone("16.0", "16.1", "15")}};{{Blending("14")}};22:Spritesheet|Columns:N(0,{{MostShort}})!!;23:+Rows:N(0,{{MostShort}})!!;24:Spritesheet|Frame:O(Constant;Variable;Animated)!!@22=*;25:Spritesheet|:N(1,{{MostShort}})^1!!@22=*@24=0;25:Spritesheet|:V!!@22=*@24=1;25:Spritesheet|Speed:N(1,{{MostByte}},frames per second)!!@22=*@24=2;26:Option|Play once:B!!@22=*@24=2;{{Layers(27, "!!")}};{{Affects(29, "!!")}}
        11120;;0:Number:N(1,#)@17.0=0;17.0:+:O(Constant;Variable;?Variable ID)!!@17.0=0;0:Number:V@17.0=1;17.0:+:O(Constant;Variable;?Variable ID)!!@17.0=1;0:Number:V*@17.0=2;17.0:+:O(Constant;Variable;?Variable ID)!!@17.0=2;1.0x2:Display position:O(Constant;Variable);2:X:N({{-MostInt}},{{MostInt}})@1.0x2=0;3:+Y:N({{-MostInt}},{{MostInt}})@1.0x2=0;2:X:V@1.0x2=1;3:Y:V@1.0x2=1;1.2x2:Origin:C({{Origins}})?;5:Zoom:N(0,2000,%)@20.0=0;20.0:+:O(Constant;Variable;?Variable ID)!!@20.0=0;5:Zoom:V@20.0=1;20.0:+:O(Constant;Variable;?Variable ID)!!@20.0=1;5:Zoom:V*@20.0=2;20.0:+:O(Constant;Variable;?Variable ID)!!@20.0=2;{{ZoomHeight("20.1", "18")}};6:Transparency:N(0,100,%)@21=0;21:+:O(Constant;Variable)!!@21=0;6:Transparency:V@21=1;21:+:O(Constant;Variable)!!@21=1;{{Tone("4.0", "4.1", "7")}};{{Blending("16")}};{{Added("17.2", "14", "Time", $"N(0,{Tenths},x0.1 sec)", "", "Time")}};15:{Options||Operation}|Wait for completion:B(1);{{MoveOptions()}}
        11130;;1:Picture:O(Single;Variable;Batch;?Variable range;?Variable ID;?All)/2>0!!;0:Number:N(1,#)@1=0;0:Number:V@1=1;0:Number:V*@1=4;0:First:N(1,#)@1=2;2:Last:N(1,#)^1!!@1=2;0:First:V@1=3;2:Last:V@1=3
        11210;;{{ShowAnimation()}}
        11310;;0:Transparency:O(ON;OFF)
        11320;;{{Added("7.0", "0", "Event", "T", "", "Event")}};{{Added("7.1", "1", "Red", "P(0,31)", "", "Red")}};{{Added("7.2", "2", "Green", "P(0,31)", "", "Green")}};{{Added("7.3", "3", "Blue", "P(0,31)", "", "Blue")}};{{Added("7.4", "4", "Value", "P(0,31)", "", "Value")}};1:Sample:F@7=0;5:Time:N(0,{{Tenths}},x0.1 sec);6:Option|Wait for completion:B
        11330;;0:Event:T;1:Frequency:O(=1;1;2;3;4;5;6;7;8)
        11410;;1.0:Type:O(Time;Wait for key input)!;{{Added("2", "0", "Time", $"N(0,{Tenths},x0.1 sec)", "@1=0,1", "Time")}};{{Added("2", "0", "Time", $"N(0,{MostInt},frames)", "@1=256", "Time")}};1:Option|Count in frames:B(256)?
        11510;BGM@Music;{{Sound("4", "5", 0, true)}}
        11520;;0:Time:P(0,20+,sec,1000)
        11550;Sound effect@Sound;{{Sound("3", "4", 0, false)}}
        11560;File@Movie;*;3:Display size:N(1,{{MostInt}});4:+x:N(1,{{MostInt}});0:Display position (upper left):O(Constant;Variable);1:X:N({{-MostInt}},{{MostInt}})@0=0;2:+Y:N({{-MostInt}},{{MostInt}})@0=0;1:X:V@0=1;2:Y:V@0=1
        11610;;0:Variable:V;1:Options|Wait for key input:B;6:Allowed keys|Down (1):B;7:Allowed keys|Left (2):B;8:Allowed keys|Right (3):B;9:Allowed keys|Up (4):B;3:Allowed keys|Decision key (5):B(1);3:Allowed keys|Left mouse button:B(2)?;4:Allowed keys|Cancel key (6):B(1);4:Allowed keys|Right mouse button:B(2)?;5:Allowed keys|Shift key (7):B
        11610/3;;0:Variable:V;1:Options|Wait for key input:B;8:Options|Count time until key is pressed:B;7::V@8=1;10:Allowed keys|Direction key down (1):B(1);10:Allowed keys|Mouse wheel down:B(2)?;11:Allowed keys|Direction key left (2):B;12:Allowed keys|Direction key right (3):B;13:Allowed keys|Direction key up (4):B(1);13:Allowed keys|Mouse wheel up:B(2)?;3:Allowed keys|Select key (5):B(1);3:Allowed keys|Left mouse button:B(2)?;4:Allowed keys|Cancel key (6):B(1);4:Allowed keys|Right mouse button:B(2)?;9:Allowed keys|Shift key (7):B(1);9:Allowed keys|Middle mouse button:B(2)?;5:Allowed keys|Number keys (10~19):B;6:Allowed keys|Symbol "+, -, *, /, ." keys (20, 21, 22, 23, 24):B
        11710;;{{Added("1.0", "0", "Tileset", "L", "", "Tileset")}}
        11720;Graphic@Panorama;{{Wording("6.0", "7", "File name", "", "?")}};*@6.0=0;0:Options|Loop horizontal:B;2:|Automatic scroll:B@0=1;{{Added("6.4", "3", "Speed", $"N({-ParallaxSpeed},{ParallaxSpeed})", "@0=1@2=1", "Speed")}};1:|Loop vertical:B;4:|Automatic scroll:B@1=1;{{Added("6.6", "5", "Speed", $"N({-ParallaxSpeed},{ParallaxSpeed})", "@1=1@4=1", "Speed")}}
        11740;;0:Average steps:N(0,{{MostInt}})
        11750;;0:Layer:O(Lower;Upper);1:Original tile:U(0,143);2:New tile:U(0,143)
        11810;;0:Operation:O(Add;Remove);1:Location:W;4:Switch to turn ON after transfer|Use:B@0=0;5::S@0=0@4=1
        11820;;0:Operation:O(Disable;Enable)
        11830;;0:Location:W;3:Turn ON switch after escaping|Use:B;4::S@3=1
        11840;;0:Operation:O(Disable;Enable)
        11930;;0:Operation:O(Disable;Enable)
        11960;;0:Operation:O(Disable;Enable)
        12010;;0:Condition:C(Switch;Variable;{Timer||Timer 1};Money;Item;Actor;Event;Vehicle;Event was triggered by decision key;Current BGM has completed a loop;!Timer 2;!!Other;?System;?Switch of variable;?Variable of variable;?String;?Expression)/10>2;1::S@0=0;2:+is:O(ON;OFF)@0=0;1::V@0=1;4:is:{compare}@0=1;2::O(Constant;Variable;?Variable ID)@0=1;3::N({{-MostInt}},{{MostInt}})@0=1@2=0;3::V@0=1@2=1;3::V*@0=1@2=2;1::Q@0=2,10;2::O(or more;or less)@0=2,10;1::N(0,{{MostInt}})@0=3;2::O(or more;or less)@0=3;{{Added("3", "1", "Item", "I", "@0=4")}};2:is:O(in inventory;not in inventory)@0=4;{{Added("4", "1", "Actor", "A", "@0=5")}};2::C(is in the party;'s name is;'s level is;'s HP is;'s skill;'s item;'s state)@0=5;{{ConditionStrings()}};*@0=5@2=1;*@0=15@1.1=0;3:>or more:N(0,{{MostInt}})@0=5@2=2;3:>or more:N(0,{{MostInt}})@0=5@2=3;3:>learned:K@0=5@2=4;3:>equipped:I@0=5@2=5;3:>inflicted:D@0=5@2=6;{{Added("3", "1", "Event", "T", "@0=6")}};4:Check:O(Direction;Exists)?@0=6;2:is facing:O(Up;Right;Down;Left)@0=6@4=0;1:>is driven:O(Boat;Ship;Airship)@0=7;1::C({others})@0=11;1::C(Loaded this frame;Gamepad connected;Window is active;File output possible)@0=12;1::V@0=13;2:+is:O(ON;OFF)@0=13;{{ConditionByVariable()}};4.2:Option|Ignore case:B(1)@0=15;6:Expression:ExprTail@0=16;5:Option|Set handling when conditions do not apply:B
        12110;;0:Number:N(1,{{MostInt}})
        12120;;0:Number:N(1,{{MostInt}})
        12210;;{{LoopCount()}}
        12220;;0:Operation:O(Break;Continue)?;1:Outer loops:N(0,{{MostInt}})?
        12320;;{{Operand("0.1", "2", "Event", "T", "", Modes, false, "?")}};1:Operation:O(Erase;Restore)?
        12330;;0:Call:C(Common event;Map event (constant);Map event (variable);?Common event (variable);?Common event (variable ID));1::E@0=0;1::J@0=1;2:Page:N(1,#)@0=1;1:Event ID:V@0=2;2:Page:V@0=2;1::V@0=3;1::V*@0=4
        1005;;0:Call event:E
        1006;;0:Target:O(Entire party;All enemies;Single enemy);1::{enemies}@0=2;2:Option|Ignore if target is surrounded:B@0=0,1
        1007;;0:Actor:A;1:Command:X;2:will execute>times consecutively:N(1,{{MostInt}})
        1008;;{who};2:Class:Y(none);3:Level:O(No change;Set to 1);4:Skills:O(No change;Learn based on level;Learn additionally);5:Parameters:O(No change;Halve;Set to Level 1;Change based on level);6:Option|Show level up message:B
        1009;;{who};2:Command:X(all);3:Operation:O(Remove;Add)
        13110;;0:Enemy:{enemies};1:Operation:O(Increase;Decrease);2:Operand:O(Constant;Variable;!Percentage)/2>0;3::N({{-MostInt}},{{MostInt}})@2=0;3::N(1,100,%)@2=2;3::V@2=1;4:Option|Allow knockout:B
        13120;;0:Enemy:{enemies};1:Operation:O(Increase;Decrease);2:Operand:O(Constant;Variable);3::N({{-MostInt}},{{MostInt}})@2=0;3::V@2=1
        13130;;0:Enemy:{enemies};1:Operation:O(Add;Remove);2:State:D
        13150;;0:Enemy:{enemies}
        13210;Battle background@Backdrop
        13260;;0:Animation:G;1:Target:C(=-1;Entire monster troop;1;2;3;4;5;6;7;8);2:Options|Wait for completion:B
        13260/3;;0:Animation:G;3:Target:O(Enemy;Actor);1::C(=-1;Entire monster troop;1;2;3;4;5;6;7;8)@3=0;1::A(=-1;Entire party)@3=1;2:Options|Wait for completion:B
        13310;;0:Condition:C(Switch;Variable;Actor can move;Enemy can move;!Enemy is the target;!Battle command);1::S@0=0;2:+is:O(ON;OFF)@0=0;1::V@0=1;4:is:{compare}@0=1;2::O(Fixed;Variable)@0=1;3::N({{-MostInt}},{{MostInt}})@0=1@2=0;3::V@0=1@2=1;1::A@0=2,5;1::{enemies}@0=3,4;2:has>selected:X@0=5;1::C({others})@0=11;5:Option|Set handling when conditions do not apply:B
        """;

    private static void Parse()
    {
        string table = (Table + "\n" + Beyond() + "\n" + Maniac()).Replace("{who}", Who).Replace("{hides}", Hides).Replace("{shows}", Shows).Replace("{enemies}", Enemies)
                                                 .Replace("{compare}", Compare).Replace("{others}", Others);
        foreach (string line in Lines(table))
        {
            string[] parts = SplitOutside(line, ';');
            bool for2003 = parts[0].EndsWith("/3", StringComparison.Ordinal);
            int code = int.Parse(for2003 ? parts[0][..^2] : parts[0]);

            string text = parts.Length > 1 ? parts[1] : "";
            bool lines = text.EndsWith('*');
            if (lines) text = text[..^1];
            int textIndex = -1;
            if (text.IndexOf('#') is >= 0 and var hash) (text, textIndex) = (text[..hash], int.Parse(text[(hash + 1)..]));
            string folder = "";
            if (text.IndexOf('@') is >= 0 and var at) (text, folder) = (text[..at], text[(at + 1)..]);
            bool hasText = text.Length > 0 || folder.Length > 0 || lines;

            var all = new List<ParamDef>();
            int textAfter = 0;
            var textWhen = new List<Condition[]>();
            bool starred = false;
            for (int i = 2; i < parts.Length; i++)
            {
                string part = parts[i];
                var conditions = new List<Condition>();
                for (int mark = part.LastIndexOf('@'); mark > part.LastIndexOf(')') && mark > part.LastIndexOf(':'); mark = part.LastIndexOf('@'))
                {
                    string[] when = part[(mark + 1)..].Split('=');
                    conditions.Insert(0, new Condition(Slotted(when[0]), when[1] == "*" ? [Nonzero] : [.. when[1].Split(',').Select(int.Parse)]));
                    part = part[..mark];
                }
                if (part == "*")
                {
                    if (!starred) textAfter = all.Count;
                    (hasText, starred) = (true, true);
                    textWhen.Add([.. conditions]);
                    continue;
                }
                all.Add(Param(part, [.. conditions]));
            }
            var def = new CommandDef(code, text, folder, lines, [.. all]) { HasText = hasText, TextIndex = textIndex, TextAfter = textAfter, TextWhen = [.. textWhen] };
            (for2003 ? Defs2003 : Defs)[code] = def;
        }
    }

    [GeneratedRegex(@"\{([^{}|;]*)\|\|([^{}|;]*)\}")]
    private static partial Regex Alternatives();

    private static IEnumerable<string> Lines(string table)
    {
        foreach (string raw in table.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            if (!Alternatives().IsMatch(line))
            {
                yield return line;
                continue;
            }
            yield return Alternatives().Replace(line, match => match.Groups[1].Value);
            int code = line.IndexOf(';');
            yield return line[..code] + "/3" + Alternatives().Replace(line[code..], match => match.Groups[2].Value);
        }
    }

    private static int[] Moved(int count, string moves)
    {
        if (moves.Length == 0) return [];
        var order = Enumerable.Range(0, count).ToList();
        foreach (string move in moves.Split(','))
        {
            string[] pair = move.Split('>');
            int item = int.Parse(pair[0]);
            order.Remove(item);
            order.Insert(order.IndexOf(int.Parse(pair[1])) + 1, item);
        }
        return [.. order];
    }

    private static ParamDef Param(string part, Condition[] when)
    {
        string[] fields = SplitOutside(part, ':');
        string label = fields[1], kind = string.Join(':', fields[2..]);
        bool plain = kind.EndsWith('-');
        if (plain) kind = kind[..^1];
        bool maniac = kind.EndsWith('?');
        if (maniac) kind = kind[..^1];
        bool newer = kind.EndsWith("!!", StringComparison.Ordinal), only2003 = newer || kind.EndsWith('!');
        if (only2003) kind = kind.TrimEnd('!');
        string moves = "";
        if (kind.LastIndexOf('/') is >= 0 and var slash && slash > kind.LastIndexOf(')')) (kind, moves) = (kind[..slash], kind[(slash + 1)..]);
        int absent = 0;
        if (kind.LastIndexOf('^') is >= 0 and var caret && caret > kind.LastIndexOf(')'))
            (kind, absent) = (kind[..caret], int.Parse(kind[(caret + 1)..]));
        string inner = "";
        if (kind.IndexOf('(') is >= 0 and var open) (kind, inner) = (kind[..open], kind[(open + 1)..^1]);
        bool writes = false, points = false, through = false, ends = false;
        int run = 1, until = -1;
        if (kind.IndexOf("..", StringComparison.Ordinal) is >= 0 and var dots)
            (kind, until) = (kind[..dots], int.Parse(kind[(dots + 2)..]));
        if (kind.IndexOfAny(['<', '*', '~', '>']) is >= 0 and var mark)
        {
            string suffix = kind[mark..];
            kind = kind[..mark];
            (writes, points, through, ends) = (suffix[0] == '<', suffix == "*", suffix == "~", suffix == ">");
            if (writes && suffix.Length > 1) run = suffix[1..] == "*" ? -1 : int.Parse(suffix[1..]);
        }

        bool sameRow = label.StartsWith('+');
        if (sameRow) label = label[1..];
        string after = "", group = "";
        if (label.IndexOf('>') is >= 0 and var arrow) (label, after) = (label[..arrow], label[(arrow + 1)..]);
        if (label.IndexOf('|') is >= 0 and var bar) (group, label) = (label[..bar], label[(bar + 1)..]);

        string[] choices = [];
        bool[] choiceOnly2003 = [], choiceNewer = [], choiceManiac = [];
        bool numbering = false, past = false;
        string zero = "", folder = "";
        int first = 0, min = 0, max = 0, scale = 1, zeroIs = 0, mask = 0, counted = -1, reference = -1;
        if (kind is "X" or "Y" or "Z" or "V" or "L" or "E") zero = inner.Length > 0 ? $"({inner})" : "";
        else if (kind == "B" && inner.Length > 0) mask = int.Parse(inner);
        else if (kind == "A" && inner.StartsWith('='))
        {
            string[] entry = inner[1..].Split(';');
            (zeroIs, zero) = (int.Parse(entry[0]), entry[1]);
        }
        else if (kind is "C" or "O")
        {
            var entries = inner.Split(';').ToList();
            if (entries[0].StartsWith('='))
            {
                first = int.Parse(entries[0][1..]);
                entries.RemoveAt(0);
            }
            choiceOnly2003 = [.. entries.Select(e => e.StartsWith('!'))];
            choiceNewer = [.. entries.Select(e => e.StartsWith("!!", StringComparison.Ordinal))];
            choiceManiac = [.. entries.Select(e => e.StartsWith('?'))];
            choices = [.. entries.Select(e => e.TrimStart('!', '?'))];
        }
        else if (kind is "Events" or "Results") counted = int.Parse(inner);
        else if (kind is "Part" or "Segment")
        {
            string[] held = inner.Split(';');
            (reference, folder) = (held[0].Length > 0 ? int.Parse(held[0]) : -1, held[1]);
        }
        else if (inner.Length > 0)
        {
            string[] bounds = inner.Split(',');
            numbering = bounds[1] == "#";
            past = bounds[1].EndsWith('+');
            (min, max) = (int.Parse(bounds[0]), numbering ? 0 : int.Parse(bounds[1].TrimEnd('+')));
            if (bounds.Length > 2) after = bounds[2];
            if (bounds.Length > 3) scale = int.Parse(bounds[3]);
        }
        var slot = Slotted(fields[0]);
        return new ParamDef(slot.Index, label, kind switch
        {
            "B" => ParamKind.Flag, "C" => ParamKind.Choice, "O" => ParamKind.Options, "P" => ParamKind.Slider, "Q" => ParamKind.Time,
            "S" => ParamKind.Switch, "V" => ParamKind.Variable, "I" => ParamKind.Item, "A" => ParamKind.Actor, "K" => ParamKind.Skill,
            "D" => ParamKind.State, "E" => ParamKind.CommonEvent, "G" => ParamKind.Animation, "L" => ParamKind.Tileset,
            "T" => ParamKind.Target, "J" => ParamKind.Event, "R" => ParamKind.Troop, "W" => ParamKind.Place, "H" => ParamKind.Square,
            "U" => ParamKind.Tile, "Y" => ParamKind.Class, "X" => ParamKind.BattleCommand, "Z" => ParamKind.Terrain,
            "M" => ParamKind.TintSample, "F" => ParamKind.FlashSample, "Str" => ParamKind.StringVariable, "Events" => ParamKind.Events, "Results" => ParamKind.Results,
            "Rest" => ParamKind.Rest, "Part" => ParamKind.Part, "Segment" => ParamKind.Segment, "Expr" => ParamKind.Expression,
            "ExprTail" => ParamKind.ExpressionTail, "ExprList" => ParamKind.ExpressionList, _ => ParamKind.Number,
        }, choices, when)
        {
            Group = group, SameRow = sameRow, After = after, Min = min, Max = max, Scale = scale, First = first, Zero = zero, ZeroIs = zeroIs,
            Only2003 = only2003, Newer = newer, ChoiceOnly2003 = choiceOnly2003, ChoiceNewer = choiceNewer, Numbering = numbering, Past = past,
            Absent = absent, Mask = mask, Nibble = slot.Nibble, Shift = slot.Shift, Width = slot.Width, Counted = counted, Reference = reference, Folder = folder, Until = until, Ends = ends, Writes = writes, Points = points, Through = through, Run = run,
            ChoiceManiac = choiceManiac, Maniac = maniac, Plain = plain, Order = Moved(choices.Length, moves),
        };
    }

    private static Slot Slotted(string spec)
    {
        string[] shifted = spec.Split('+'), nibbled = shifted[0].Split('.'), wide = nibbled.Length > 1 ? nibbled[1].Split('x') : [];
        return new Slot(int.Parse(nibbled[0]), wide.Length > 0 ? int.Parse(wide[0]) : -1, shifted.Length > 1 ? int.Parse(shifted[1]) : -1,
                        wide.Length > 1 ? int.Parse(wide[1]) : 1);
    }

    private static string[] SplitOutside(string line, char separator)
    {
        var parts = new List<string>();
        int depth = 0, start = 0;
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == '(') depth++;
            else if (line[i] == ')') depth--;
            else if (line[i] == separator && depth == 0)
            {
                parts.Add(line[start..i]);
                start = i + 1;
            }
        }
        parts.Add(line[start..]);
        return [.. parts];
    }
}
