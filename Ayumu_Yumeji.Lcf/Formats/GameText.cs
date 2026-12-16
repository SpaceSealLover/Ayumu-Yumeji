using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public static partial class GameText
{
    public const string NewPage = "<easyrpg:new_page>", DeletePage = "<easyrpg:delete_page>";
    public const int BoxLines = 4;

    public static List<List<string>> Boxes(string text)
    {
        var boxes = new List<List<string>> { new() };
        foreach (string line in text.Split('\n'))
            if (line == NewPage) boxes.Add([]);
            else if (line == DeletePage && boxes[^1].Count == 0)
            {
                boxes.RemoveAt(boxes.Count - 1);
                break;
            }
            else boxes[^1].Add(line);
        return boxes;
    }

    public static string Shown(string line) => line switch { NewPage => "(next message box)", DeletePage => "(box removed)", _ => line };

    public static int Width(char c) =>
        c is >= '\u1100' and <= '\u115F' or >= '\u2E80' and <= '\uA4CF' or >= '\uAC00' and <= '\uD7A3' or >= '\uF900' and <= '\uFAFF'
            or >= '\uFE30' and <= '\uFE4F' or >= '\uFF01' and <= '\uFF60' or >= '\uFFE0' and <= '\uFFE6' || char.IsHighSurrogate(c) ? 2
        : char.IsLowSurrogate(c) ? 0 : 1;

    [GeneratedRegex(@"\$\$|\$[A-Za-z]")]
    private static partial Regex Symbol();

    public static int Width(string line)
    {
        string plain = PoEntry.ControlCode().Replace(line, code => code.Value switch { @"\\" => @"\", @"\_" => " ", _ => "" });
        int width = 0;
        foreach (char c in Symbol().Replace(plain, symbol => symbol.Value == "$$" ? "$" : "  ")) width += Width(c);
        return width;
    }

    public static bool FaceShown(EventCommand[] commands, int line)
    {
        int indent = commands[line].Indent;
        for (int i = line - 1; i >= 0; i--)
        {
            var command = commands[i];
            if (command.Indent > indent) continue;
            indent = command.Indent;
            if (command.Code == Cmd.ChangeFace) return command.RawText.Length > 0;
        }
        return false;
    }
}
