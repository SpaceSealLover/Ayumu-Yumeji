using static Ayumu_Yumeji.Lcf.PlayerLimits;

namespace Ayumu_Yumeji.Lcf;

public static partial class CommandForms
{
    private const string Modes = ConstantMode + ";Variable;Variable ID", EasyModes = ConstantMode + ";Variable;?Variable ID";
    private const string Wordings = TextMode + ";String;String by variable";

    private static string Mode(string mode, string label, string under = "", string modes = Modes, string flag = "") =>
        $"{mode}:{label}:C({modes}){flag}{under}";

    private static string Values(string mode, string at, string label, string number = "N", string under = "", bool target = false, string flag = "") =>
        $"{at}:{label}:{number}{flag}@{mode}=0{under};{at}:{label}:{(target ? "V~" : "V")}{flag}@{mode}=1{under};{at}:{label}:{(target ? "V~" : "V*")}{flag}@{mode}=2{under}";

    private static string Operand(string mode, string at, string label, string number = "N", string under = "", string modes = Modes, bool target = false,
                                  string flag = "") =>
        $"{Mode(mode, label, under, modes, flag)};{Values(mode, at, "+", number, under, target, flag)}";

    private static string Easy(string mode, string at, string label, string number = "N") => Operand(mode, at, label, number, modes: EasyModes);

    private static string Wording(string mode, string at, string label, string under = "", string flag = "") =>
        $"{Mode(mode, label, under, Wordings, flag)};{at}:+:Str{flag}@{mode}=1{under};{at}:+:V*{flag}@{mode}=2{under}";

    private static string Beyond() => $"""
        2002;;{Easy("0", "1", "X")};{Easy("2", "3", "Y")};4:Option|Face the player:B(1)^1
        2003;;{Easy("0", "1", "Event", "T")};{Easy("2", "3", "X")};{Easy("4", "5", "Y")};{Easy("6", "7", "Search limit")};{Easy("8", "9", "Route length")};{Pathfinding()}
        2050;Movement action;{Easy("0", "1", "Event", "T")};{Easy("2", "3", "Value")};{Easy("4", "5", "Second value")}
        2051;;{Easy("0", "1", "Event", "T")};{Easy("2", "3", "Failure limit")};{Operand("4", "5", "Store in variable", "V<(none)", modes: EasyModes, target: true)}
        2052;Easing;{Operand("0", "1", "Variable", "V<", modes: EasyModes, target: true)};{Easy("2", "3", "Start value")};{Easy("4", "5", "End value")};{Easy("6", "7", "Time", $"N(1,{MostInt},frames)")}
        2053;Flag name;2:Flag:C(By name;Destiny Patch;DynRPG;Maniac Patch;Common This Event;Picture unlock;Ineluki Key Patch;RPG Maker 2003 commands;RPG Maker 2000 battle system);*@2=0;{Easy("0", "1", "State", "C(Off;On)")}
        2055;;{ProcessJson()}
        2056;;{Easy("0", "1", "Map")};{Easy("2", "3", "Event")};{Easy("4", "5", "X")};{Easy("6", "7", "Y")};{Easy("8", "9", "New event ID")};{Wording("10", "11", "Name")};*@10=0
        2057;;{Easy("0", "1", "Event", "T")}
        2058;;0:Menu:O(Enable;Disable);{Easy("1", "2", "Picture", "N(1,#)")};{Operand("3", "4", "Store item in", "V<", modes: EasyModes, target: true)};{Operand("5", "6", "Store input state in", "V<", modes: EasyModes, target: true)}
        3001;;{Operand("0", "1", "Save number", $"N(1,{MostInt})")};2:Date variable:V<;3:Time variable:V<;4:Level variable:V<;5:HP variable:V<;{Mode("7", "Face pictures")};{Values("7", "8", "Face 1")};{Values("7", "9", "Face 2")};{Values("7", "10", "Face 3")};{Values("7", "11", "Face 4")}
        3002;;{Operand("0", "1", "Save number", $"N(1,{MostInt})")};2:Variable to store result|Use:B;3::V<@2=1
        3003;;{Operand("0", "1", "Save number", $"N(1,{MostInt})")};2:Option|Skip file check:B
        3005;;0:X coordinate:V<;1:Y coordinate:V<
        3006;;{Mode("0", "Position")};{Values("0", "1", "X")};{Values("0", "2", "Y")}
        3013;;{VariableArray()}
        3014;;0:Operation:C(Keyboard with bind;Keyboard;Key code;Gamepad;Get bind;Set bind);1:Store in variable:V<50@0=0,1;1:Store in variable:V<@0=2;1:Store in variable:V<*@0=3,4;1:Read from variable:V@0=5;{Operand("2", "3", "Key code", "N(0,255)", "@0=2")}
        3015;;2:Layer:O(Lower;Upper);1:Option|Tiles from variables:B;{Operand("0.0", "3", "Tile", "N(0,161)", "@1=0@2=0")};{Operand("0.0", "3", "Tile", "N(0,143)", "@1=0@2=1")};{Operand("0.0", "3", "First variable", "V", "@1=1")};{Operand("0.1", "4", "X")};{Operand("0.2", "5", "Y")};{Operand("0.3", "6", "Width")};{Operand("0.4", "7", "Height")};8:Option|Disable autotile:B@2=0
        3016;;0:Operation:C(Open;Close;Save;Save and close;Copy from shared save;Copy to shared save);2:Type:O(Switches;Variables;Strings)@0=4,5;{Operand("1.0", "3", "First in game", "N", "@0=4,5")};{Operand("1.1", "4", "First in shared save", "N", "@0=4,5")};{Operand("1.2", "5", "Count", "N", "@0=4,5")}
        3017;;0:Operation:O(Move;Swap;Slide);{Operand("1.0", "2", "Picture")};{Operand("1.1", "3", "Count")};{Operand("1.2", "4", "Move to", "N", "@0=0")};{Operand("1.2", "4", "Swap with", "N", "@0=1")};{Operand("1.2", "4", "Slide by", "N", "@0=2")};5:Option|Ignore errors:B
        3018;;{GameOption()}
        3019;;{CallCommand()}
        3021;;{GameInfo()}
        """;

    private static string Pathfinding()
    {
        string frequency = "C(=1;1;2;3;4;5;6;7;8)";
        return string.Join(';',
            "10:Option|Wait when moving:B(1)", "10:Option|Skip when moving:B(8)", "10:Option|Allow diagonal:B(2)", "10:Option|Skippable route:B(16)",
            "10:Option|Debug log:B(4)", "11:Ignore events:O(Listed;Variable;Variable ID)", "12::V*@11=1,2", "13:Events:Events(12)@11=0",
            Operand("13+12", "14+12", "Frequency", frequency, "@11=0", EasyModes), Operand("13", "14", "Frequency", frequency, "@11=1,2", EasyModes));
    }

    private static string ProcessJson()
    {
        var rows = new List<string>
        {
            Operand("0", "1", "Operation", "C(Get value;Set value;Get length;Get keys;Get type;Remove;Push;Pop;Contains)", modes: EasyModes),
            Mode("2", "JSON", modes: Wordings + ";String by variable ID") + ";3:+:Str@2=1;3:+:V*@2=2;3:+:V*@2=3",
            Wording("8", "9", "Path"), "*",
            Operand("4", "5", "Target type", "C(Switch;Variable;String)", modes: EasyModes),
        };
        (string Read, string Write)[] kinds = [("S", "S<"), ("V", "V<"), ("Str", "Str<")];
        for (int type = 0; type < kinds.Length; type++)
        {
            string known = $"@0=0@4=0@5={type}";
            rows.Add(Operand("6", "7", "Target", kinds[type].Read, known + "@1=1,6", EasyModes));
            rows.Add(Operand("6", "7", "Target", kinds[type].Write, known + "@1=0,2,3,4,5,7,8", EasyModes, true));
        }
        rows.Add(Operand("6", "7", "Target", "N", "@0=1,2", EasyModes));
        rows.Add(Operand("6", "7", "Target", "N", "@0=0@4=1,2", EasyModes));
        rows.AddRange(["10:Option|Text codes in path:B(1)", "10:Option|Hex numbers in text codes:B(2)", "10:Option|Pretty print:B(4)@4=0@5=2",
                       "10:Option|Keys in object:B(8)@0=0@1=3"]);
        return string.Join(';', rows);
    }

    private static string VariableArray()
    {
        const string Writing = "1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,17,18,19,20,21,22", Reading = "0,16";
        string[] rows =
        [
            "0:Operation:C(Copy;Swap;Sort ascending;Sort descending;Shuffle;Enumerate;Add;Subtract;Multiply;Divide;Modulo;OR;AND;XOR;Shift left;" +
            "Shift right;Dereference;Sort ascending with sync;Sort descending with sync;Shuffle with sync;Fill;Reverse;Copy from)",
            Operand("1.0", "2", "Variables", "V<*", "@0=" + Writing, target: true), Operand("1.0", "2", "Variables", "V", "@0=" + Reading),
            Operand("1.1", "3", "Count"),
            Operand("1.2", "4", "To variables", "V<*", "@0=0", target: true), Operand("1.2", "4", "Swap with", "V<*", "@0=1", target: true),
            Operand("1.2", "4", "Store in", "V<*", "@0=16", target: true), Operand("1.2", "4", "Sync with", "V<*", "@0=17,18,19", target: true),
            Operand("1.2", "4", "Operand", "V", "@0=6,7,8,9,10,11,12,13,14,15"), Operand("1.2", "4", "From variables", "V", "@0=22"),
            Operand("1.2", "4", "Start value", "N", "@0=5"), Operand("1.2", "4", "Value", "N", "@0=20"),
        ];
        return string.Join(';', rows);
    }

    private static string GameOption()
    {
        string[] rows =
        [
            "1:Option:C(Run when inactive;Game speed;Picture limit;Frame skip;Mouse in messages;Battle UI position;Animation limit;Face size)",
            Operand("0", "2", "Run when inactive", "C(No;Yes)", "@1=0"),
            Operand("0", "2", "Game speed", $"N(1,{MostInt},frames per second)", "@1=1"),
            "3.0:Test play:O(Keep;Off;On)@1=1", "3.1:Option|Fast forward text:B(1)@1=1",
            Operand("0", "2", "Picture limit", "N", "@1=2"),
            "2:Frame skip:C(Full frame;1/5;1/3;1/2)@1=3",
            Operand("0", "2", "Disable mouse in messages", "C(No;Yes)", "@1=4"),
            "2:Position:C(Center;Top left;Bottom left;Top right;Bottom right;Top;Bottom;Left;Right)@1=5",
            Operand("0", "2", "Animation limit", "N", "@1=6"),
            Mode("0", "Face size", "@1=7"), Values("0", "2", "Width", "N", "@1=7"), Values("0", "3", "Height", "N", "@1=7"),
        ];
        return string.Join(';', rows);
    }

    private static string CallCommand()
    {
        string[] rows =
        [
            Operand("0.0", "1", "Command"),
            Wording("0.3", "4", "Text"), "*@0.3=0",
            "0.1:Arguments:C(Variables;Variable;Not supported;Values;Expressions)",
            "2:First variable:V@0.1=0", "2:First variable:V*@0.1=1", Operand("0.2", "3", "Count", "N", "@0.1=0,1"),
            "2:Parameters:Rest@0.1=2,3,4",
        ];
        return string.Join(';', rows);
    }

    private static string GameInfo()
    {
        string[] rows =
        [
            "1:Information:C(Map size;Tile info;Window size;Pixel info;Interpreter state;Tileset ID;Face graphic;Body graphic;Screen position;" +
            "Screen shake;Current BGM)",
            "2:Store in variable:V<2@1=0,2,8,9", "2:Store in variable:V<5@1=4", "2:Store in variable:V<@1=5",
            "2:Layer:O(Lower;Upper)@1=1", "2:Option|Ignore alpha:B(1)@1=3",
            Operand("0.1", "3", "X", "N", "@1=1,3"), Operand("0.2", "4", "Y", "N", "@1=1,3"), Operand("0.3", "5", "Width", "N", "@1=1,3"),
            Operand("0.4", "6", "Height", "N", "@1=1,3"), "7:Store in variable:V<*@1=1,3",
            Operand("0.2", "4", "Nest", "N", "@1=4"),
            "4:Source:O(Actor;Message)@1=6", "4:Source:O(Actor;Event)@1=7",
            Operand("0.0", "5", "Actor", "A", "@1=6,7@4=0"), Operand("0.0", "5", "Event", "T", "@1=7@4=1"),
            "6:Graphic:O(Original;Current)@1=6@4=0", "6:Graphic:O(Original;Current)@1=7",
            "2:Store name in:Str<@1=6,7,10", "3:Store index in:V<@1=6,7", "3:Store in variable:V<4@1=10",
        ];
        return string.Join(';', rows);
    }
}
