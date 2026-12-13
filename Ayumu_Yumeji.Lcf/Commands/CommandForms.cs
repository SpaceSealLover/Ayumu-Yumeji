using static Ayumu_Yumeji.Lcf.PlayerLimits;

namespace Ayumu_Yumeji.Lcf;

public enum ParamKind
{
    Number, Flag, Choice, Options, Slider, Time, Switch, Variable, Item, Actor, Skill, State, CommonEvent, Animation, Tileset,
    Target, Event, Troop, Place, Square, Tile, Class, BattleCommand, Terrain,
    TintSample, FlashSample,
}

public sealed record ParamDef(int Index, string Label, ParamKind Kind, string[] Choices, (int Index, int[] Values)[] When)
{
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
    public bool[] ChoiceOnly2003 { get; init; } = [];
    public bool Numbering { get; init; }
    public bool Past { get; init; }

    public bool Bounded => Min != 0 || Max != 0;

    public string Name => Label.Length > 0 ? Label : Group;

    public int Most => Numbering ? FileLimits.Names : Past ? MostInt / Scale : Max;

    public int Span => Kind switch { ParamKind.Place => 3, ParamKind.Square => 2, ParamKind.TintSample or ParamKind.FlashSample => 4, _ => 1 };

    public bool Used(IReadOnlyList<int> args) => CommandForms.Holds(When, args);
}

public sealed record CommandDef(int Code, string TextLabel, string TextFolder, bool Lines, ParamDef[] Params)
{
    public bool HasText { get; init; }
    public int TextIndex { get; init; } = -1;
    public int TextAfter { get; init; }
    public (int Index, int[] Values)[] TextWhen { get; init; } = [];

    public bool TextUsed(IReadOnlyList<int> args) => HasText && CommandForms.Holds(TextWhen, args);

    public int Count(IReadOnlyList<int> args)
    {
        int count = TextIndex + 1;
        foreach (var param in Params)
            if (param.Used(args)) count = Math.Max(count, param.Index + param.Span);
        return count;
    }
}

public static class CommandForms
{
    private static readonly Dictionary<int, CommandDef> Defs = [], Defs2003 = [];

    static CommandForms() => Parse();

    public static CommandDef? Of(int code, bool is2003 = false) =>
        is2003 && Defs2003.TryGetValue(code, out var def) ? def : Defs.GetValueOrDefault(code);

    internal static bool Holds((int Index, int[] Values)[] when, IReadOnlyList<int> args)
    {
        foreach (var (index, values) in when)
            if (Array.IndexOf(values, index < args.Count ? args[index] : 0) < 0) return false;
        return true;
    }

    private const string Who = "0:Actor:O(Entire party;Fixed;Variable);1::A@0=1;1::V@0=2";
    private const string Hides =
        "Random blocks across screen;Random blocks from above;Random blocks from below;Close blinds;Horizontal blinds;Vertical blinds;" +
        "Inwards;Center outwards;Scroll up;Scroll down;Scroll left;Scroll right;Horizontal split;Vertical split;Quadrisection;" +
        "Zoom in;Mosaic;Raster scroll;Cut out";
    private const string Shows =
        "Random blocks across screen;Random blocks from above;Random blocks from below;Open blinds;Horizontal blinds;Vertical blinds;" +
        "Inwards;Center outwards;Scroll down;Scroll up;Scroll right;Scroll left;Join horizontally;Join vertically;Omnidirectional;" +
        "Zoom out;Mosaic;Raster scroll;Cut in";
    private const string Enemies = "C(1;2;3;4;5;6;7;8)";
    private const string Tone = "8:Red:P(0,200,%);9:Green:P(0,200,%);10:Blue:P(0,200,%);11:Saturation:P(0,200,%);8:Sample:M;" +
                                "12:Special effects:O(None;Rotation;Sine wave);13:Speed:P(0,9+)@12=1;13:Strength:P(0,9+)@12=2";
    private const string Compare = "C(Equal to;Greater than or equal to;Less than or equal to;Greater than;Less than;Not equal to)";

    private static readonly string Table = $$"""
        10110;Text*
        12410;Comment*
        10120;;0:Windowskin opacity:O(Normal;Transparent);1:Window position:O(Top;Middle;Bottom);2:Options|Prevent the window from obscuring the player:B;3:Options|Allow other events to move:B
        10130;Faceset@FaceSet#0;1:Display position:O(Left;Right);2:Options|Flip horizontally:B
        10140;;0:When cancel:C(Disallow;Choice 1;Choice 2;Choice 3;Choice 4;Branch)
        10150;;0:Digits:N(1,{{Digits}});1:Variable:V
        10210;;0:Switch:O(Single;Batch;Variable);1::S@0=0;1::N(1,#)@0=1;2:+~:N(1,#)@0=1;1::V@0=2;3:Operation:O(Turn ON;Turn OFF;Toggle ON/OFF)
        10220;;0:Variable:O(Single;Batch;Variable);1::V@0=0;1::N(1,#)@0=1;2:+~:N(1,#)@0=1;1::V@0=2;3:Operation:O(Set;Add;Sub;Mul;Div;Mod);4:Operand:C(Constant;Variable;Variable ID;Random;Item;Actor;Event;Other);5::N({{-MostInt}},{{MostInt}})@4=0;5::V@4=1,2;5::N({{-MostInt}},{{MostInt}})@4=3;6:+~:N({{-MostInt}},{{MostInt}})@4=3;5::I@4=4;6::O(In inventory;Equipped)@4=4;5::A@4=5;6::C(Level;Experience;HP;MP;Maximum HP;Maximum MP;Attack;Defense;Mind;Agility;Weapon ID;Shield ID;Body ID;Head ID;Accessory ID)@4=5;5::T@4=6;6::C(Map ID;X coordinate;Y coordinate;Direction;Screen X;Screen Y)@4=6;5::C(Money;Timer's remaining time;Party size;Save count;Battle count;Win count;Loss count;Escape count;MIDI play location (tick);!Timer 2's remaining time)@4=7
        10230;;0:Operation:O(Set time;Start;Stop);1:Operand:O(Constant;Variable)@0=0;2::Q@0=0@1=0;2::V@0=0@1=1;3:Options|Show timer:B@0=1;4:Options|Continue in battles:B@0=1;5:Timer:O(Timer 1;Timer 2)!
        10310;;0:Operation:O(Increase;Decrease);1:Operand:O(Constant;Variable);2::N({{-MostInt}},{{MostInt}})@1=0;2::V@1=1
        10320;;0:Operation:O(Increase;Decrease);1:Item:O(Fixed;Variable);2::I@1=0;2::V@1=1;3:Operand:O(Constant;Variable);4::N(1,{{MostByte}})@3=0;4::V@3=1
        10330;;0:Operation:O(Add;Remove);1:Actor:O(Fixed;Variable);2::A@1=0;2::V@1=1
        10410;;{who};2:Operation:O(Increase;Decrease);3:Operand:O(Constant;Variable);4::N({{-MostInt}},{{MostInt}})@3=0;4::V@3=1;5:Option|Show level up message:B
        10420;;{who};2:Operation:O(Increase;Decrease);3:Operand:O(Constant;Variable);4::N({{-MostInt}},{{MostInt}})@3=0;4::V@3=1;5:Option|Show level up message:B
        10430;;{who};2:Operation:O(Increase;Decrease);3:Parameter:C(Maximum HP;Maximum MP;Attack;Defense;Mind;Agility);4:Operand:O(Constant;Variable);5::N({{-MostInt}},{{MostInt}})@4=0;5::V@4=1
        10440;;{who};2:Operation:O(Learn;Forget);3:Skill:O(Fixed;Variable);4::K@3=0;4::V@3=1
        10450;;{who};2:Operation:O(Change;Remove);3:Item:O(Fixed;Variable)@2=0;4::I@2=0@3=0;4::V@2=0@3=1;3:Remove type:C(Weapon;Shield;Body;Head;Accessory;All)@2=1
        10460;;{who};2:Operation:O(Increase;Decrease);3:Operand:O(Constant;Variable);4::N({{-MostInt}},{{MostInt}})@3=0;4::V@3=1;5:Option|Allow death:B
        10470;;{who};2:Operation:O(Increase;Decrease);3:Operand:O(Constant;Variable);4::N({{-MostInt}},{{MostInt}})@3=0;4::V@3=1
        10480;;{who};2:Operation:O(Add;Remove);3:State:D
        10490;;{who}
        10500;;{who};2:Attack:N(0,{{MostInt}});3:Defense modifier:N(0,{{MostInt}},%);4:Mind modifier:N(0,{{MostInt}},%);5:Variance:N(0,{{MostInt}});6:Variable to store damage value|Use:B;7::V@6=1
        10610;Name;0:Actor:A;*
        10620;Nickname;0:Actor:A;*
        10630;Walking graphic@CharSet#1;0:Actor:A;*;2:|Transparent:B
        10640;Faceset@FaceSet#1;0:Actor:A;*
        10650;Graphic@CharSet#1;0:Vehicle:O(Boat;Ship;Airship);*
        10660;BGM@Music;0:System BGM type:C(Battle;Battle end;Inn;Boat;Ship;Airship;Game over);*;1:Fadein time:P(0,10,sec,1000);2:Volume:P(0,100,%);3:Tempo:P({{LeastTempo}},{{MostTempo}},%);4:Balance:P(0,100)
        10670;Sound effect@Sound;0:System SE type:C(Cursor;Select;Cancel;Buzzer;Battle start;Escape;Enemy attack;Enemy damage;Actor damage;Evasion;Enemy collapse;Use item);*;1:Volume:P(0,100,%);2:Tempo:P({{LeastTempo}},{{MostTempo}},%);3:Balance:P(0,100)
        10680;System graphic@System;0:Window background:O(Stretch to fit;Tiled pattern);1:Font:O(RPG2000;RPG2000G)
        10690;;0:Screen transition type:C(Transfer player (hide);Transfer player (show);Start battle (hide);Start battle (show);End battle (hide);End battle (show));1:Hide screen:C(Fadeout screen;{hides};Instantaneous)@0=0,2,4;1:Show screen:C(Fadein screen;{shows};Instantaneous)@0=1,3,5
        10710;@Backdrop;0:Encounter troop:O(Enemy troop;Variable);1::R@0=0;1::V@0=1;2:Battle background:O(Defined map setting;Specified background;!Terrain);*@2=1;7:Formation:O(Terrain;Loose;Tight)!@2=1;8::Z@2=2;3:If escaped:O(Can't escape;Interrupt event;Conditional branch);4:If defeated:O(Game over;Conditional branch);6:Special conditions:C(None;Initiative;Back attack;Surround attack;Pincer attack)!;5:Option|Preemptive attack:B
        10720;;0:Type:O(Normal;Buy only;Sell only);1:Message type:O(A;B;C);2:Option|If player bought or sold...:B
        10730;;0:Message type:O(A;B);1:Cost:N({{-MostInt}},{{MostInt}});2:Options|If player stayed...:B
        10740;;0:Actor:A;1:Initial entry mode:O(Letters;Symbols);2:Option|Show default name:B
        10810;;0::W;3:Direction:O(Retain;Up;Right;Down;Left)!
        10820;;0:Map ID:V;1:X coordinate:V;2:Y coordinate:V
        10830;;0:Map ID:V;1:X coordinate:V;2:Y coordinate:V
        10850;;0:Vehicle:C(=-1;Player;Boat;Ship;Airship);1:Transfer:O(Constant;Variable);2::W@1=0;2:Map ID:V@1=1;3:X coordinate:V@1=1;4:Y coordinate:V@1=1
        10860;;0:Event:T;1:Location:O(Constant;Variable);2::H@1=0;2:X coordinate:V@1=1;3:Y coordinate:V@1=1
        10870;;0:Event 1:T;1:Event 2:T
        10910;;0:Location:O(Constant;Variable);1::H@0=0;1:X coordinate:V@0=1;2:Y coordinate:V@0=1;3:Store in variable:V
        10920;;0:Location:O(Constant;Variable);1::H@0=0;1:X coordinate:V@0=1;2:Y coordinate:V@0=1;3:Store in variable:V
        11010;;0:Transition setting:C(=-1;Default;Fade out;{hides})
        11020;;0:Transition setting:C(=-1;Default;Fade in;{shows})
        11030;;0:Red:P(0,200,%);1:Green:P(0,200,%);2:Blue:P(0,200,%);3:Saturation:P(0,200,%);0:Sample:M;4:Time:N(0,{{Tenths}},x0.1 sec);5:Option|Wait for completion:B
        11040;;0:Red:P(0,31);1:Green:P(0,31);2:Blue:P(0,31);3:Value:P(0,31);0:Sample:F;4:Time:N(0,{{Tenths}},x0.1 sec);5:Option|Wait for completion:B;6:Flash:O(Once;Begin;Stop)!
        11050;;0:Power:P(1,9+);1:Speed:P(1,9+);2:Time:N(0,{{Tenths}},x0.1 sec);3:Options|Wait for completion:B;4:Shake:O(Once;Begin;Stop)!
        11060;;0:Operation:C(Fix;Unfix;Shift position;Return to origin);1:Direction:O(Up;Right;Down;Left)@0=2;2:Distance:N({{-PanSquares}},{{PanSquares}})@0=2;3:Speed:C(=1;1: x8 slower;2: x4 slower;3: x2 slower;4: Normal;5: x2 faster;6: x4 faster)@0=2,3;4:Option|Wait for completion:B@0=2,3
        11070;;0:Type:O(None;Rain;Snow;!Fog;!Sandstorm);1:Power:O(Weak;Medium;Strong)
        11110;Picture graphic@Picture;0:Number:N(1,#);*;1:Display position:O(Constant;Variable);2:X:N({{-MostInt}},{{MostInt}})@1=0;3:+Y:N({{-MostInt}},{{MostInt}})@1=0;2:X:V@1=1;3:Y:V@1=1;4:|Scroll picture with map:B;7:Transparent color:O(No;Yes);5:Zoom:N(0,2000,%);6:Transparency:N(0,100,%);{tone}
        11120;;0:Number:N(1,#);1:Display position:O(Constant;Variable);2:X:N({{-MostInt}},{{MostInt}})@1=0;3:+Y:N({{-MostInt}},{{MostInt}})@1=0;2:X:V@1=1;3:Y:V@1=1;5:Zoom:N(0,2000,%);6:Transparency:N(0,100,%);{tone};14:Time:N(0,10000,x0.1 sec);15:Option|Wait for completion:B
        11130;;0:Number:N(1,#)
        11210;;0:Animation:G;1:Character:T;2:Options|Wait for completion:B;3:Options|Show on the entire map:B
        11310;;0:Transparency:O(ON;OFF)
        11320;;0:Event:T;1:Red:P(0,31);2:Green:P(0,31);3:Blue:P(0,31);4:Value:P(0,31);1:Sample:F;5:Time:N(0,{{Tenths}},x0.1 sec);6:Option|Wait for completion:B
        11330;;0:Event:T;1:Frequency:O(=1;1;2;3;4;5;6;7;8)
        11410;;0:Time:N(0,{{Tenths}},x0.1 sec);1:Option|Wait for key input:B!
        11510;BGM@Music;0:Fadein time:P(0,10,sec,1000);1:Volume:P(0,100,%);2:Tempo:P({{LeastTempo}},{{MostTempo}},%);3:Balance:P(0,100)
        11520;;0:Time:P(0,20+,sec,1000)
        11550;Sound effect@Sound;0:Volume:P(0,100,%);1:Tempo:P({{LeastTempo}},{{MostTempo}},%);2:Balance:P(0,100)
        11560;File@Movie;*;3:Display size:N(1,{{MostInt}});4:+x:N(1,{{MostInt}});0:Display position (upper left):O(Constant;Variable);1:X:N({{-MostInt}},{{MostInt}})@0=0;2:+Y:N({{-MostInt}},{{MostInt}})@0=0;1:X:V@0=1;2:Y:V@0=1
        11610;;0:Variable:V;1:Options|Wait for key input:B;6:Allowed keys|Down (1):B;7:Allowed keys|Left (2):B;8:Allowed keys|Right (3):B;9:Allowed keys|Up (4):B;3:Allowed keys|Decision key (5):B;4:Allowed keys|Cancel key (6):B;5:Allowed keys|Shift key (7):B
        11610/3;;0:Variable:V;1:Options|Wait for key input:B;8:Options|Store the time taken:B;7::V@8=1;10:Allowed keys|Down (1):B;11:Allowed keys|Left (2):B;12:Allowed keys|Right (3):B;13:Allowed keys|Up (4):B;3:Allowed keys|Decision key (5):B;4:Allowed keys|Cancel key (6):B;9:Allowed keys|Shift key (7):B;5:Allowed keys|Number keys (10 to 19):B;6:Allowed keys|Symbol keys (20 to 24):B
        11710;;0:Tileset:L
        11720;Graphic@Panorama;0:Options|Loop horizontal:B;2:|Automatic scroll:B@0=1;3:Speed:N({{-ParallaxSpeed}},{{ParallaxSpeed}})@0=1@2=1;1:|Loop vertical:B;4:|Automatic scroll:B@1=1;5:Speed:N({{-ParallaxSpeed}},{{ParallaxSpeed}})@1=1@4=1
        11740;;0:Average steps:N(0,{{MostInt}})
        11750;;0:Layer:O(Lower;Upper);1:Original tile:U(0,143);2:New tile:U(0,143)
        11810;;0:Operation:O(Add;Remove);1:Location:W;4:Switch to turn ON after transfer|Use:B@0=0;5::S@0=0@4=1
        11820;;0:Operation:O(Disable;Enable)
        11830;;0:Location:W;3:Turn ON switch after escaping|Use:B;4::S@3=1
        11840;;0:Operation:O(Disable;Enable)
        11930;;0:Operation:O(Disable;Enable)
        11960;;0:Operation:O(Disable;Enable)
        12010;;0:Condition:C(Switch;Variable;Timer;Money;Item;Actor;Event;Vehicle;Event was triggered by decision key;Current BGM has completed a loop;!Timer 2);1::S@0=0;2:+is:O(ON;OFF)@0=0;1::V@0=1;4:is:{compare}@0=1;2::O(Constant;Variable)@0=1;3::N({{-MostInt}},{{MostInt}})@0=1@2=0;3::V@0=1@2=1;1::Q@0=2,10;2::O(or more;or less)@0=2,10;1::N(0,{{MostInt}})@0=3;2::O(or more;or less)@0=3;1::I@0=4;2:is:O(in inventory;not in inventory)@0=4;1::A@0=5;2::C(is in the party;'s name is;'s level is;'s HP is;'s skill;'s item;'s state)@0=5;*@0=5@2=1;3:>or more:N(0,{{MostInt}})@0=5@2=2;3:>or more:N(0,{{MostInt}})@0=5@2=3;3:>learned:K@0=5@2=4;3:>equipped:I@0=5@2=5;3:>inflicted:D@0=5@2=6;1::T@0=6;2:is facing:O(Up;Right;Down;Left)@0=6;1:>is driven:O(Boat;Ship;Airship)@0=7;5:Option|Set handling when conditions do not apply:B
        12110;;0:Number:N(1,{{MostInt}})
        12120;;0:Number:N(1,{{MostInt}})
        12330;;0:Call:C(Common event;Map event (constant);Map event (variable));1::E@0=0;1::J@0=1;2:Page:N(1,#)@0=1;1:Event ID:V@0=2;2:Page:V@0=2
        1005;;0:Common event:E
        1006;;0:Target:O(Party;Entire monster troop;Enemy);1::{enemies}@0=2;2:Option|Ignore if the target is surrounded:B@0=0,1
        1007;;0:Actor:A;1:Battle command:X;2:Times:N(1,{{MostInt}})
        1008;;{who};2:Class:Y(none);3:Options|Set level to 1:B;6:Options|Show message:B;4:Skills:C(No change;Replace;Add);5:Parameters:C(No change;Halve;Level 1;Current level)
        1009;;{who};2:Battle command:X(all);3:Operation:O(Remove;Add)
        13110;;0:Enemy:{enemies};1:Operation:O(Increase;Decrease);2:Operand:O(Constant;Variable;!Current HP percent);3::N({{-MostInt}},{{MostInt}})@2=0,2;3::V@2=1;4:Option|Allow knockout:B
        13120;;0:Enemy:{enemies};1:Operation:O(Increase;Decrease);2:Operand:O(Constant;Variable);3::N({{-MostInt}},{{MostInt}})@2=0;3::V@2=1
        13130;;0:Enemy:{enemies};1:Operation:O(Add;Remove);2:State:D
        13150;;0:Enemy:{enemies}
        13210;Battle background@Backdrop
        13260;;0:Animation:G;1:Target:C(=-1;Entire monster troop;1;2;3;4;5;6;7;8);2:Options|Wait for completion:B
        13260/3;;0:Animation:G;3:Target:O(Enemy;Actor);1::C(=-1;Entire monster troop;1;2;3;4;5;6;7;8)@3=0;1::A(=-1;Entire party)@3=1;2:Options|Wait for completion:B
        13310;;0:Condition:C(Switch;Variable;Actor can move;Enemy can move;!Enemy is the target;!Actor uses a command);1::S@0=0;2:+is:O(ON;OFF)@0=0;1::V@0=1;4:is:{compare}@0=1;2::O(Constant;Variable)@0=1;3::N({{-MostInt}},{{MostInt}})@0=1@2=0;3::V@0=1@2=1;1::A@0=2,5;1::{enemies}@0=3,4;2:Battle command:X@0=5;5:Option|Set handling when conditions do not apply:B
        """;

    private static void Parse()
    {
        string table = Table.Replace("{who}", Who).Replace("{hides}", Hides).Replace("{shows}", Shows).Replace("{enemies}", Enemies)
                            .Replace("{tone}", Tone).Replace("{compare}", Compare);
        foreach (string raw in table.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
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
            (int, int[])[] textWhen = [];
            for (int i = 2; i < parts.Length; i++)
            {
                string part = parts[i];
                var conditions = new List<(int, int[])>();
                for (int mark = part.LastIndexOf('@'); mark > part.LastIndexOf(')') && mark > part.LastIndexOf(':'); mark = part.LastIndexOf('@'))
                {
                    string[] when = part[(mark + 1)..].Split('=');
                    conditions.Insert(0, (int.Parse(when[0]), [.. when[1].Split(',').Select(int.Parse)]));
                    part = part[..mark];
                }
                if (part == "*")
                {
                    (hasText, textAfter, textWhen) = (true, all.Count, [.. conditions]);
                    continue;
                }
                all.Add(Param(part, [.. conditions]));
            }
            var def = new CommandDef(code, text, folder, lines, [.. all]) { HasText = hasText, TextIndex = textIndex, TextAfter = textAfter, TextWhen = textWhen };
            (for2003 ? Defs2003 : Defs)[code] = def;
        }
    }

    private static ParamDef Param(string part, (int, int[])[] when)
    {
        string[] fields = SplitOutside(part, ':');
        string label = fields[1], kind = string.Join(':', fields[2..]);
        bool only2003 = kind.EndsWith('!');
        if (only2003) kind = kind[..^1];
        string inner = "";
        if (kind.IndexOf('(') is >= 0 and var open) (kind, inner) = (kind[..open], kind[(open + 1)..^1]);

        bool sameRow = label.StartsWith('+');
        if (sameRow) label = label[1..];
        string after = "", group = "";
        if (label.IndexOf('>') is >= 0 and var arrow) (label, after) = (label[..arrow], label[(arrow + 1)..]);
        if (label.IndexOf('|') is >= 0 and var bar) (group, label) = (label[..bar], label[(bar + 1)..]);

        string[] choices = [];
        bool[] choiceOnly2003 = [];
        bool numbering = false, past = false;
        string zero = "";
        int first = 0, min = 0, max = 0, scale = 1, zeroIs = 0;
        if (kind is "X" or "Y" or "Z") zero = inner.Length > 0 ? $"({inner})" : "";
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
            choices = [.. entries.Select(e => e.TrimStart('!'))];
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
        return new ParamDef(int.Parse(fields[0]), label, kind switch
        {
            "B" => ParamKind.Flag, "C" => ParamKind.Choice, "O" => ParamKind.Options, "P" => ParamKind.Slider, "Q" => ParamKind.Time,
            "S" => ParamKind.Switch, "V" => ParamKind.Variable, "I" => ParamKind.Item, "A" => ParamKind.Actor, "K" => ParamKind.Skill,
            "D" => ParamKind.State, "E" => ParamKind.CommonEvent, "G" => ParamKind.Animation, "L" => ParamKind.Tileset,
            "T" => ParamKind.Target, "J" => ParamKind.Event, "R" => ParamKind.Troop, "W" => ParamKind.Place, "H" => ParamKind.Square,
            "U" => ParamKind.Tile, "Y" => ParamKind.Class, "X" => ParamKind.BattleCommand, "Z" => ParamKind.Terrain,
            "M" => ParamKind.TintSample, "F" => ParamKind.FlashSample, _ => ParamKind.Number,
        }, choices, when)
        {
            Group = group, SameRow = sameRow, After = after, Min = min, Max = max, Scale = scale, First = first, Zero = zero, ZeroIs = zeroIs,
            Only2003 = only2003, ChoiceOnly2003 = choiceOnly2003, Numbering = numbering, Past = past,
        };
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
