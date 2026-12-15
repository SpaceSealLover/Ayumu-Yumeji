using static Ayumu_Yumeji.Lcf.PlayerLimits;

namespace Ayumu_Yumeji.Lcf;

public static partial class CommandForms
{
    private const string Battlers = "Actor;Party member;Entire party;Enemy;Entire monster troop";
    internal const string Origins = "Center;Top left;Bottom left;Top right;Bottom right;Top;Bottom;Left;Right";
    private const string Picture = "N(1,#)";

    public static string[] WordingNames { get; } = Wordings.Split(';');

    public static string[] ResultNames { get; } = ["Switch", "Switch ID", "Variable", "Variable ID", "String", "String ID"];

    public static string? RouteFolder(IReadOnlyList<int> args) =>
        args.Count > 1 ? args[1] switch { GraphicAction => "CharSet", SoundAction => "Sound", _ => null } : null;

    private const int GraphicAction = 7, SoundAction = 8;

    private static string Pair(string mode, string firstAt, string first, string secondAt, string second, string number = "N") =>
        $"{firstAt}:{first}:{number}@{mode}=0;{secondAt}:+{second}:{number}@{mode}=0;{firstAt}:{first}:V@{mode}=1;{secondAt}:+{second}:V@{mode}=1;" +
        $"{firstAt}:{first}:V*@{mode}=2;{secondAt}:+{second}:V*@{mode}=2";

    private static string Piece(string mode, int piece, string at, string label, string under = "", bool counted = true) =>
        $"{Mode(mode, label, under, Wordings)};{piece}:+:Part({(counted ? at : "")};)@{mode}=0{under};{at}:+:Str@{mode}=1{under};{at}:+:V*@{mode}=2{under}";

    private static string Battler(string mode, string at, string under = "") =>
        $"{Operand(mode, at, "Actor", "A", "@0=0" + under)};{Operand(mode, at, "Member", "N(0,3)", "@0=1" + under)};" +
        $"{Operand(mode, at, "Enemy", "N(0,7)", "@0=3" + under)}";

    private static string Whole => $"N({-MostInt},{MostInt})";

    private static string Added(string mode, string at, string label, string number, string under, string plainLabel = "") =>
        $"{at}:{plainLabel}:{number}-@{mode}=0{under};{Operand(mode, at, label, number, under, Modes, false, "?")}";

    private const string ActorFacts = "Level;Experience;HP;MP;Maximum HP;Maximum MP;Attack;Defense;Mind;Agility;Weapon ID;Shield ID;Body ID;Head ID;Accessory ID";

    private static string VariableOperands()
    {
        string[] rows =
        [
            Operand("7", "5", "Party member", "N(0,3)", "@4=9"), $"6::C({ActorFacts};ID;ATB gauge;Required experience)@4=9",
            Mode("6", "Switch", "@4=10", "Switch;Switch by variable"), "5:+:S@4=10@6=0", "5:+:V*@4=10@6=1",
            Operand("7.0", "5", "Base", Whole, "@4=11"), Operand("7.1", "6", "Exponent", Whole, "@4=11"),
            Operand("7.0", "5", "Number", Whole, "@4=12"), "6:Multiplier:N@4=12",
            Operand("7.0", "5", "Angle", Whole, "@4=13"), Operand("7.1", "8", "Divisor", Whole, "@4=13"), "6:Multiplier:N@4=13",
            Operand("7.0", "5", "Angle", Whole, "@4=14"), Operand("7.1", "8", "Divisor", Whole, "@4=14"), "6:Multiplier:N@4=14",
            Operand("8.0", "5", "Y", Whole, "@4=15"), Operand("8.1", "6", "X", Whole, "@4=15"), "7:Multiplier:N@4=15",
            Operand("7.0", "5", "First", Whole, "@4=16"), Operand("7.1", "6", "Second", Whole, "@4=16"),
            Operand("7.0", "5", "First", Whole, "@4=17"), Operand("7.1", "6", "Second", Whole, "@4=17"),
            Operand("6.0", "5", "Number", Whole, "@4=18"),
            "5:Operation:C(=1;Add;Subtract;Multiply;Divide;Modulo;OR;AND;XOR;Shift left;Shift right)@4=19",
            Operand("8.0", "6", "First", Whole, "@4=19"), Operand("8.1", "7", "Second", Whole, "@4=19"),
            Operand("10.0", "6", "First", Whole, "@4=20"), $"5:Condition:{Compare}@4=20", Operand("10.1", "7", "Second", Whole, "@4=20"),
            Operand("10.2", "8", "If true", Whole, "@4=20"), Operand("10.3", "9", "If false", Whole, "@4=20"),
            "6:Expression:Expr@4=21",
            Operand("5.0", "6", "Start", Whole, "@4=22"), Operand("5.1", "7", "End", Whole, "@4=22"),
            Operand("5.2", "8", "Numerator", Whole, "@4=22"), Operand("5.3", "9", "Denominator", Whole, "@4=22"),
            Operand("5.0", "6", "First variable", "V", "@4=23,24,25"), Operand("5.1", "7", "Count", Whole, "@4=23,24,25"),
        ];
        return string.Join(';', rows);
    }

    private static string ConditionStrings() => string.Join(';',
        Mode("1.0", "", "@0=15", "String;String by variable"), "2:+:Str@0=15@1.0=0", "2:+:V*@0=15@1.0=1",
        "4.0::C(Equal to;Not equal to;Contains;Does not contain)@0=15", Wording("1.1", "3", "", "@0=15"));

    private static string ConditionByVariable() => string.Join(';',
        "1::V*@0=14", $"4:is:{Compare}@0=14", "2::O(Constant;Variable;Variable ID)@0=14", $"3::{Whole}@0=14@2=0", "3::V@0=14@2=1", "3::V*@0=14@2=2");

    private static string Tone(string angleMode, string divisorMode, string divisorAt) =>
        Mode("17.3", "Tint", "", "Constant;Variable", "?") + ";" + Hues(8, "@17.3=0") + ";" +
        string.Join(';', HueNames.Select((name, hue) => $"{8 + hue}:{name}:V@17.3=1")) +
        ";12:Special effects:O(None;Rotation;Sine wave;?Fixed angle);13:Speed:P(0,9+)@12=1;13:Strength:P(0,9+)@12=2;" +
        Operand(angleMode, "13", "Angle", Whole, "@12=3") + ";" + Operand(divisorMode, divisorAt, "Divisor", "N", "@12=3");

    private static string ZoomHeight(string mode, string at, bool flagged = false)
    {
        var (choices, variable, pointer) = flagged ? ("Same as zoom;Constant;;Variable;;Variable ID", 3, 5) : ("Same as zoom;Constant;Variable;Variable ID", 2, 3);
        return $"{mode}:Zoom height:C({choices})?;{at}:+:N(0,2000,%)@{mode}=1;{at}:+:V@{mode}={variable};{at}:+:V*@{mode}={pointer}";
    }

    private static string Blending(string at) =>
        $"{at}.2:Blending:C(Normal;Multiply;Add;Overlay)?;{at}.3:Flip|Horizontally:B(1)?;{at}.3:Flip|Vertically:B(2)?";

    private static string MoveOptions() =>
        "15:Options|Move relative to the current position:B(2)?;15:Options|Keep tint:B(4)?;15:Options|Keep special effects:B(8)?;" +
        "15:Options|Keep blending:B(16)?;15:Options|Keep flipping:B(32)?;15:Options|Keep time:B(64)?;15:Options|Origin follows zoom:B(256)?";

    private static string Sound(string mode, string nameAt, int first, bool fades)
    {
        var rows = new List<string> { Wording(mode + ".0", nameAt, "File name", "", "?"), $"*@{mode}.0=0" };
        var values = new List<(string Label, string Kind)> { ("Volume", "P(0,100,%)"), ("Tempo", $"P({LeastTempo},{MostTempo},%)"), ("Balance", "P(0,100)") };
        if (fades) values.Insert(0, ("Fadein time", "P(0,10,sec,1000)"));
        for (int i = 0; i < values.Count; i++)
            rows.Add(Added($"{mode}.{i + 1}", (first + i).ToString(), values[i].Label, values[i].Kind, "", values[i].Label));
        return string.Join(';', rows);
    }

    private static string SpriteIndex(string mode, string at, string number, string under, string flag = "?") => string.Join(';',
        Mode(mode, "Graphic index", under, Modes, flag), $"{at}:+:{number}{under}@{mode}=0", $"{at}:+:V{under}@{mode}=1", $"{at}:+:V*{under}@{mode}=2");

    private static string LoopCount() => string.Join(';',
        "0:Repeat:O(Infinite;Times;Count up;Count down;While;Do while)?",
        Operand("1.0", "2", "Times", Whole, "@0=1", Modes, false, "?"),
        Operand("1.0", "2", "Start", Whole, "@0=2,3", Modes, false, "?"), Operand("1.1", "3", "End", Whole, "@0=2,3", Modes, false, "?"),
        Operand("1.0", "2", "First", Whole, "@0=4,5", Modes, false, "?"), $"1.2x2:Condition:{Compare}?@0=4,5",
        Operand("1.1", "3", "Second", Whole, "@0=4,5", Modes, false, "?"),
        "4:Store count in variable:V<(none)?@0=1,2,3,4,5");

    private static string PixelScroll() => string.Join(';',
        Operand("1.0", "2", "Horizontal", Whole, "@0=4,5,6,7"), Operand("1.1", "3", "Vertical", Whole, "@0=4,5,6,7"),
        Operand("1.2", "5", "Speed", Whole, "@0=4,6"), Operand("1.2", "5", "Time", Whole, "@0=5,7"),
        "4:Options|Wait for completion:B(1)@0=4,5,6,7", "4:Options|Center on the player:B(2)@0=6,7", "4:Options|Relative to the current position:B(4)@0=6,7");

    private const string FaceAnimating = "@5.0=2,3,6,7,10,11,14,15";

    private const string MapLayerNames =
        "0: Above parallax background;1: Above tileset below player;2: Above events below player;3: Above events same level as player;" +
        "4: Above tileset above player;5: Above events above player;6: Above weather effects;7: Above animations;8: Above message window;" +
        "9: Above timers (highest priority)";

    private static string FaceAnimation() => string.Join(';',
        Operand("3.2", "6", "Last index", "N(0,15)", FaceAnimating, Modes, false, "?"),
        Operand("3.5", "9", "Frames per cell", "N", FaceAnimating, Modes, false, "?"),
        Operand("3.6", "10", "Frames variation", Whole, FaceAnimating, Modes, false, "?"),
        Operand("3.3", "7", "Interval", "N", FaceAnimating, Modes, false, "?"),
        Operand("3.4", "8", "Interval variation", Whole, FaceAnimating, Modes, false, "?"));

    private static string FaceAnimationOptions() => "5:Options|Animation:B(2)?;" + string.Join(';',
        new (int Bit, string Label)[]
        {
            (1, "Force update"), (4, "Turn around"), (64, "Interval at turnaround"), (8, "Play once"),
            (32, "Positive frames variation only"), (16, "Positive interval variation only"),
        }.Select(option => $"5:Options|{option.Label}:B({option.Bit})?{FaceAnimating}"));

    private static string TextWindow() => string.Join(';',
        Operand("4.0", "5", "Window width", Whole, "", Modes, false, "?"), Operand("4.1", "6", "Window height", Whole, "", Modes, false, "?"),
        Wording("4.2", "7", "Font", "", "?"), "*@4.2=0",
        Operand("4.3", "8", "Font size", "N(0,255)", "", Modes, false, "?"),
        Operand("4.4", "9", "Character spacing", "N(0,255)", "", Modes, false, "?"), Operand("4.5", "10", "Line spacing", "N(0,255)", "", Modes, false, "?"));

    private static string SetEventLocation()
    {
        string[] rows =
        [
            Added("1.2", "0", "Event", "T", "", "Event"),
            "1:Location:O(Constant;Variable)-", "2::H-@1=0", "2:X coordinate:V-@1=1", "3:Y coordinate:V-@1=1",
            Mode("1.0", "Location", "@5=0,2", Modes, "?"), "2::H?@1.0=0@5=0",
            $"2:X:N({-MostInt},{MostInt})?@1.0=0@5=2", $"3:+Y:N({-MostInt},{MostInt})?@1.0=0@5=2",
            "2:X:V?@1.0=1@5=0,2", "3:+Y:V?@1.0=1@5=0,2", "2:X:V*?@1.0=2@5=0,2", "3:+Y:V*?@1.0=2@5=0,2",
            Operand("1.0", "2", "X", Whole, "@5=1,3", Modes, false, "?"), Operand("1.1", "3", "Y", Whole, "@5=1,3", Modes, false, "?"),
            Added("1.3", "4", "Direction", "C(Retain;Up;Right;Down;Left)!", "", "Direction"),
            "5:Options|Individual X and Y:B(1)?", "5:Options|Relative:B(2)?",
        ];
        return string.Join(';', rows);
    }

    private static string Bound(string mode, string at, string label, string under = "", string flag = "") =>
        $"{mode}:{label}:C(Variable;Variable ID){flag}{under};{at}:+:V{flag}{under}@{mode}=0;{at}:+:V*{flag}{under}@{mode}=1";

    private static string ShowAnimation() => string.Join(';',
        Added("4.0", "0", "Animation", "G", "", "Animation"),
        "3:Target:C(Character;Entire map;?Picture;?Fixed position;?Binding)",
        Added("4.1", "1", "Character", "T", "@3=0,1", "Character"),
        Operand("4.1", "1", "Picture", Picture, "@3=2", Modes, false, "?"),
        Operand("4.3", "6", "X", Whole, "@3=3", Modes, false, "?"), Operand("4.4", "7", "Y", Whole, "@3=3", Modes, false, "?"),
        Bound("4.3", "6", "X", "@3=4", "?"), Bound("4.4", "7", "Y", "@3=4", "?"),
        Operand("4.2", "5", "Buffer", "N", "", Modes, false, "?"), Operand("4.5", "8", "Flip", "C(No;Yes)", "", Modes, false, "?"),
        "2:Options|Wait for completion:B(1)", "2:Options|Cache source:B(2)?");

    private static string ZoomScreen() => string.Join(';',
        Operand("0.0", "1", "Center X", Whole), Operand("0.1", "2", "Center Y", Whole),
        Operand("0.2", "3", "Scale", $"N({-MostInt},{MostInt},%)"), Operand("0.3", "4", "Time", $"N(0,{MostInt},frames)"),
        Operand("0.4", "5", "Layer", $"C({MapLayerNames})"), "6:Options|Wait for completion:B");

    private static string ConsoleWindow() => string.Join(';',
        "1:Operation:C(Open;Close;Output;Input;Text color)",
        Wording("0.2", "3", "Output", "@1=2"), "*@1=2@0.2=0",
        Mode("0.2", "Store input in", "@1=3", "String;String by variable"), "3:+:Str<@1=3@0.2=0", "3:+:V*@1=3@0.2=1",
        Operand("0.3", "4", "Maximum length", Whole, "@1=3"),
        Operand("0.2", "3", "Text color", "N(0,15)", "@1=4"), Operand("0.3", "4", "Background color", "N(0,15)", "@1=4"),
        "2:Options|Extract text:B(1)@1=2,3", "2:Options|Hexadecimal:B(2)@1=2,3", "2:Options|No line break:B(4)@1=2",
        "2:Options|Change text color:B(8)@1=4", "2:Options|Change background color:B(16)@1=4");

    private static string Maniac() => $"""
        3007;;{ShowStringPicture()}
        3008;;{PictureInfo()}
        3009;;0:Control:C(ATB gauge;Damage popup;Targeting;State change;Parameter change);{Operand("1", "2", "Common event", "E(none)")};3:Store in variables:V<6
        3010;;0:Target:C({Battlers});{Battler("1", "2")};3:Operation:O(Set;Add;Sub);4:Unit:O(Value;Percent);{Operand("5", "6", "Gauge")}
        3011;;0:Options|Remove row:B;1:Options|Remove fight:B(1);1:Options|Remove auto:B(2);1:Options|Remove escape:B(4);1:Options|Add win:B(8);1:Options|Add lose:B(16)
        3012;;0:Target:C({Battlers});{Battler("2", "3")};1:Information:C(Parameter modifiers;States;Elements;Other)@0=0,1,3;1:Information:C(Members;Living members;Members who can move)@0=2,4;4:Store in variables:V<4@0=0,1,3@1=0;4:Store in variables:V<*@0=0,1,3@1=1,2;4:Store in variables:V<6@0=0,1,3@1=3;4:Store in variable:V<@0=2,4
        3020;;{ControlStrings()}
        3025;;{Operand("0.0", "1", "Picture", Picture)};{Operand("0.1", "2", "X")};{Operand("0.2", "3", "Y")};{Operand("0.3", "4", "Width")};{Operand("0.4", "5", "Height")};{Bound("0.5", "6", "From variable")};7:Options|Ignore alpha:B(1);7:Options|Skip transparent pixels:B(2)
        3026;;1:Target:O(Screen;Picture);{Operand("0.0", "2", "Picture", Picture, "@1=1")};{Piece("0.1", 0, "3", "File name", counted: false)};4:Options|Include effects:B(1)@1=1;4:Options|Opaque:B(2)@1=1
        3027;File@CharSet#2;{MoveRouteStep()}
        3028;;{Operand("0.0", "1", "Picture", Picture)};{Operand("0.1", "2", "X")};{Operand("0.2", "3", "Y")};{Operand("0.3", "4", "Width")};{Operand("0.4", "5", "Height")};8:Source tiles:O(Single;Range);{Operand("0.5", "6", "Tile", "N", "@8=0")};{Bound("0.5", "6", "First variable", "@8=1")};9:Layer:O(Lower;Upper);{Operand("0.6", "10", "Tileset", "L(current map)")};{Operand("0.7", "11", "Pattern", $"N(-1,{MostInt})")};7:Options|Disable autotile:B(1);7:Options|Clear first:B(2)
        3029;;{Operand("0", "2", "Common event", "E(none)")};1:Options|Watch \e in text:B(1);1:Options|Watch window opening:B(2);1:Options|Watch window closing:B(4);1:Options|Watch character drawing:B(8);3:System variables:V<*;4:System strings:Str<;5:User variables:V<*;6:User strings:Str<
        3030;Script*;{Wording("0", "1", "Source")};*@0=0;5:Results:Results(4)
        3032;;{ZoomScreen()}
        3033;;{ConsoleWindow()}
        """;

    private static string ShowStringPicture()
    {
        string[] rows =
        [
            Operand("0.0", "1", "Number", Picture), "0:Text:Segment(22;)", Mode("0.1", "Display position"), Pair("0.1", "2", "X", "3", "Y", $"N({-MostInt},{MostInt})"), $"0.6:Origin:C({Origins})", "13.0x2:|Scroll picture with map:B", "14.0x2:Transparent color:O(No;Yes)",
            Operand("0.2", "4", "Zoom", "N(0,2000,%)"), "0.7:Zoom height:C(Same as zoom;Constant;;Variable;;Variable ID)@10=0",
            "23:+:N(0,2000,%)@0.7=1@10=0", "23:+:V@0.7=3@10=0", "23:+:V*@0.7=5@10=0",
            Operand("0.3", "5", "Transparency", "N(0,100,%)"), Hues(6),
            "10:Special effects:O(None;Rotation;Sine wave;Fixed angle)", "11:Speed:P(0,9+)@10=1", "11:Strength:P(0,9+)@10=2",
            Operand("13.6", "11", "Angle", $"N({-MostInt},{MostInt})", "@10=3"), Operand("13.7", "21", "Divisor", "N", "@10=3"),
            "12.0:Blending:C(Normal;Multiply;Add;Overlay)",
            Mode("0.4", "Window size"), Pair("0.4", "18", "Width", "19", "Height"), "1:System graphic:Segment(;System)",
            "13.2:Window background:C(None;Stretch to fit;Tiled pattern)", "2:Font:Segment(;)", Operand("0.5", "20", "Font size", "N(1,255)"),
            "14.2x2:Character spacing:N(0,255)", "14.4x2:Line spacing:N(0,255)", Layers(15),
            "12:Options|Flip horizontally:B(16)", "12:Options|Flip vertically:B(32)", "13:Options|No frame:B(4096)", "13:Options|No gradation:B(8192)", "13:Options|No shadow:B(16384)", "13:Options|Bold:B(32768)",
            "13:Options|No padding:B(65536)", Affects(17),
        ];
        return string.Join(';', rows);
    }

    private static string PictureInfo()
    {
        string[] rows =
        [
            Operand("0.0", "3", "Picture", Picture), "1:Information:C(Base rectangle;Current rectangle;Goal rectangle;Pixels)",
            "2:Store as:C(Center and size;Top left and size;Edges)@1=0,1,2",
            "4:Center X:V<@1=0,1,2@2=0;5:Center Y:V<@1=0,1,2@2=0;6:Width:V<@1=0,1,2@2=0;7:Height:V<@1=0,1,2@2=0",
            "4:X:V<@1=0,1,2@2=1;5:Y:V<@1=0,1,2@2=1;6:Width:V<@1=0,1,2@2=1;7:Height:V<@1=0,1,2@2=1",
            "4:Left:V<@1=0,1,2@2=2;5:Top:V<@1=0,1,2@2=2;6:Right:V<@1=0,1,2@2=2;7:Bottom:V<@1=0,1,2@2=2",
            Operand("0.1", "4", "X", "N", "@1=3"), Operand("0.2", "5", "Y", "N", "@1=3"), Operand("0.3", "6", "Width", "N", "@1=3"),
            Operand("0.4", "7", "Height", "N", "@1=3"), Operand("0.5", "8", "Store in variable", "V<*", "@1=3", target: true),
            "2:Options|Include effects:B(1)@1=3", "2:Options|Ignore alpha:B(2)@1=3",
        ];
        return string.Join(';', rows);
    }

    private static string MoveRouteStep()
    {
        string moves = string.Join(';', MoveRoute.StepNames[..12]), turns = string.Join(';', MoveRoute.StepNames[12..23]);
        string[] rows =
        [
            "1:Action:C(Move;Turn;Wait;Jump;Toggle;Set;Switch;Change graphic;Play SE)",
            Operand("0.1", "2", "Direction", $"C({moves})", "@1=0"), Operand("0.2", "3", "Steps", $"N(1,{MostInt})", "@1=0"),
            Operand("0.1", "2", "Direction", $"C({turns})", "@1=1"),
            Operand("0.1", "2", "X", Whole, "@1=3"), Operand("0.2", "3", "Y", Whole, "@1=3"),
            "2:Setting:C(Jump;Direction fix;Through;Animation)@1=4",
            "3:State:O(End;Begin)@1=4@2=0", "3:State:O(Unfix;Fix)@1=4@2=1", "3:State:O(End;Begin)@1=4@2=2", "3:State:O(Resume;Pause)@1=4@2=3",
            "2:Setting:C(Speed;Frequency;Transparency)@1=5",
            Operand("0.2", "3", "Speed", "N(-3,2)", "@1=5@2=0"), Operand("0.2", "3", "Frequency", "N(0,7)", "@1=5@2=1"),
            Operand("0.2", "3", "Transparency", "N(0,7)", "@1=5@2=2"),
            Operand("0.1", "2", "Switch", "S<", "@1=6", ConstantMode + ";Variable", true), Operand("0.2", "3", "State", "O(OFF;ON)", "@1=6"),
            Wording("0.4", "5", "File name", $"@1={GraphicAction},{SoundAction}"), $"*@1={GraphicAction},{SoundAction}@0.4=0",
            SpriteIndex("0.1", "2", "N(0,7)", $"@1={GraphicAction}@0.4=1,2", ""),
            Operand("0.1", "2", "Volume", "P(0,100,%)", $"@1={SoundAction}"),
            Operand("0.2", "3", "Tempo", $"P({LeastTempo},{MostTempo},%)", $"@1={SoundAction}"), Operand("0.3", "4", "Balance", "P(0,100)", $"@1={SoundAction}"),
        ];
        return string.Join(';', rows);
    }

    private static string ControlStrings()
    {
        const string Op = "@3.0x2=", Fn = "@3.0x2=0,1@3.2x2=";
        string Text(int arg, string label, string under) => Piece($"0.{arg + 1}", arg, $"{4 + arg}", label, under);
        string Number(int arg, string label, string under, string number = "N") => Operand($"0.{arg + 1}", $"{4 + arg}", label, number, under);
        string Target(int arg, string label, string under, string number) => Operand($"0.{arg + 1}", $"{4 + arg}", label, number, under, target: true);
        string[] names = ["Actors", "Skills", "Items", "Enemies", "Troops", "Terrain", "Elements", "States", "Animations", "Tilesets", "Switches", "Variables",
                          "Strings", "Common events", "Classes", "Battle animations", "Maps", "Map events", "Party members"];
        string described = string.Join(';', names.Select((name, at) => at is 0 or 1 or 2 or 18 ? name : ""));
        string[] rows =
        [
            "0.0:Target:C(String;Strings;String by variable;Strings by variable)",
            "1:+:Str<@0.0=0", "1:+:Str<..2@0.0=1", "2:+to:Str>@0.0=1", "1:+:V*@0.0=2", "1:+:V*@0.0=3", "2:+to:V*@0.0=3",
            "3.0x2:Operation:C(Set;Add;Convert to number;Get length;Find;Split;;Write to file;Pop line;Find with expression;Match with expression)",
            "3.2x2:Value:C(String;Number;Switch;Database name;Database description;;Concatenation;Insert;Replace;Substring;Join;;File;Remove;Replace with expression)@3.0x2=0,1",
            Text(0, "String", Fn + "0"), Number(1, "Minimum width", Fn + "0"),
            Number(0, "Number", Fn + "1", $"N({-MostInt},{MostInt})"), Number(1, "Minimum digits", Fn + "1"),
            Operand("0.1", "4", "Switch", "S", Fn + "2", ConstantMode + ";Variable"), Number(1, "Minimum width", Fn + "2"),
            $"4:Data:C({string.Join(';', names)})@3.0x2=0,1@3.2x2=3", $"4:Data:C({described})@3.0x2=0,1@3.2x2=4",
            Number(1, "Number", Fn + "3"), Number(1, "Number", Fn + "4"), "6:Option|Current value:B@3.0x2=0,1@3.2x2=3,4",
            Text(0, "First string", Fn + "6"), Text(1, "Second string", Fn + "6"), Text(2, "Third string", Fn + "6"),
            Text(0, "Base string", Fn + "7"), Number(1, "Position", Fn + "7"), Text(2, "Insert string", Fn + "7"),
            Text(0, "Base string", Fn + "8"), Text(1, "Search string", Fn + "8"), Text(2, "Replacement string", Fn + "8"),
            Text(0, "Base string", Fn + "9"), Number(1, "Start", Fn + "9"), Number(2, "Length", Fn + "9"),
            Text(0, "Delimiter", Fn + "10"), "0.2:First:C(String;String by variable;Variable;Variable by variable)" + Fn + "10",
            "5:+:Str" + Fn + "10@0.2=0", "5:+:V" + Fn + "10@0.2=1,2,3", Number(2, "Count", Fn + "10"),
            Text(0, "File name", Fn + "12"), "5:Encoding:O(Shift-JIS;UTF-8)" + Fn + "12",
            Text(0, "Base string", Fn + "13"), Number(1, "Start", Fn + "13"), Number(2, "Length", Fn + "13"),
            Text(0, "Base string", Fn + "14"), Text(1, "Pattern", Fn + "14"), Text(2, "Replacement string", Fn + "14"), "3:Options|First match only:B(524288)" + Fn + "14",
            "4:Store in variable:V<" + Op + "2", "4:Store in variable:V<" + Op + "3",
            Text(0, "Search string", Op + "4"), Target(1, "Store position in variable", Op + "4", "V<"), Number(2, "Start", Op + "4"),
            Text(0, "Delimiter", Op + "5"), Target(1, "Store strings in", Op + "5", "Str<"), Target(2, "Store count in variable", Op + "5", "V<"),
            Text(0, "File name", Op + "7"), Number(1, "Encoding", Op + "7", "C(Shift-JIS;UTF-8)"), "4:Store in string:Str<" + Op + "8",
            Text(0, "Pattern", Op + "9"), Target(1, "Store position in variable", Op + "9", "V<"), Number(2, "Start", Op + "9"),
            Text(0, "Pattern", Op + "10"), Target(1, "Store position in variable", Op + "10", "V<"), Number(2, "Start", Op + "10"),
            "7:Store capture in string:Str<" + Op + "10",
            "3:Options|Expand variables:B(262144)", "3:Options|Hexadecimal:B(131072)",
        ];
        return string.Join(';', rows);
    }
}
