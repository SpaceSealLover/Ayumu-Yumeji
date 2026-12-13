using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Lcf;

public static partial class CommandScript
{
    private const int LinesPerMessage = 4;

    public static string? FirstCommandLine(string text) => text.Split('\n').FirstOrDefault(line => IsCommandLine(Squeezed(line)))?.Trim();

    public static string MakeMessages(string text, bool commandLinesToo)
    {
        var faces = new Face?[Slots];
        var options = new Option?[Slots];
        var shots = new Shot?[Slots];
        string[] lines = text.Split('\n');
        int shown = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimEnd('\r'), squeezed = Squeezed(line);
            if (!commandLinesToo && (IsCommandLine(squeezed) || (line.Contains('\t') && line.AsSpan().Trim(" \t").IsEmpty)))
            {
                shown = 0;
                continue;
            }
            if (ShortcutLine().Match(squeezed) is { Success: true } match)
            {
                int slot = int.Parse(match.Groups[2].Value);
                string tags = squeezed[match.Length..];
                tags = tags[(tags.LastIndexOf('"') + 1)..].ToUpperInvariant();
                int first = line.IndexOf('"'), last = line.LastIndexOf('"');
                string? name = first < 0 ? null : first == last ? line[(first + 1)..] : line[(first + 1)..last];
                lines[i] = char.ToLowerInvariant(match.Groups[1].Value[0]) switch
                {
                    'f' => FaceLine(faces, slot, tags, name),
                    'o' => OptionLine(options, slot, tags),
                    _ => ShotLine(shots, slot, tags, name),
                };
                shown = 0;
                continue;
            }
            if (line.StartsWith(Shortcut))
            {
                if (!line.StartsWith("//", StringComparison.Ordinal))
                {
                    shown = 0;
                    continue;
                }
                line = line[1..];
            }
            lines[i] = $"{(shown == 0 ? NameOf[Cmd.ShowMessage].Name : NameOf[Cmd.MessageLine].Name)}(\"{line}\")";
            shown = (shown + 1) % LinesPerMessage;
        }
        return string.Join('\n', lines);
    }

    private static bool IsCommandLine(string squeezed) =>
        Letters().Match(squeezed) is { Success: true } name &&
        (CodeOf.ContainsKey(name.Value) || name.Value.Equals(Step, StringComparison.OrdinalIgnoreCase) || name.Value.Equals(Exact, StringComparison.OrdinalIgnoreCase));

    private static int? Tag(string tags, char letter, bool signed = false) =>
        (signed ? Signed() : Unsigned()).Matches(tags).FirstOrDefault(m => m.Value[0] == letter) is { } match ? int.Parse(match.Value[1..]) : null;

    private static T Slot<T>(T?[] slots, int slot, string tags, char copy) where T : class, ICloneable, new() =>
        slots[slot] = Tag(tags, copy) is int from ? (from < Slots ? slots[from]?.Clone() as T : null) ?? new T() : slots[slot] ?? new T();

    private sealed class Face : ICloneable
    {
        public string Name = "";
        public int Index, Right, Flip;

        public object Clone() => MemberwiseClone();
    }

    private static string FaceLine(Face?[] faces, int slot, string tags, string? name)
    {
        var face = Slot(faces, slot, tags, 'F');
        if (name != null) face.Name = name;
        if (Tag(tags, 'N') is { } index) face.Index = index;
        if (tags.Contains('R')) face.Right = 1;
        if (tags.Contains('L')) face.Right = 0;
        if (tags.Contains('M')) face.Flip = 1;
        if (tags.Contains("-M")) face.Flip = 0;
        string called = NameOf[Cmd.ChangeFace].Name;
        return face.Name.Length == 0 ? $"{called}(\"\", 0, 0, 0)" : $"{called}(\"{face.Name}\", {face.Index}, {face.Right}, {face.Flip})";
    }

    private sealed class Option : ICloneable
    {
        public int View, Place, Free, Moving;

        public object Clone() => MemberwiseClone();
    }

    private static string OptionLine(Option?[] options, int slot, string tags)
    {
        var option = Slot(options, slot, tags, 'O');
        if (tags.Contains('T')) option.View = 1;
        if (tags.Contains("-T")) option.View = 0;
        if (tags.Contains('N')) option.View = 0;
        if (tags.Contains('B')) option.Place = 2;
        if (tags.Contains('M')) option.Place = 1;
        if (tags.Contains('U')) option.Place = 0;
        if (tags.Contains('A')) option.Free = 1;
        if (tags.Contains("-A")) option.Free = 0;
        if (tags.Contains('E')) option.Moving = 1;
        if (tags.Contains("-E")) option.Moving = 0;
        return $"{NameOf[Cmd.MessageOptions].Name}({option.View}, {option.Place}, {option.Free}, {option.Moving})";
    }

    private sealed class Shot : ICloneable
    {
        public string Name = "";
        public int Number = 1, X = 160, Y = 120, Variables, Red = 100, Green = 100, Blue = 100, Saturation = 100, Clear, Zoom = 100, Opacity,
                   Time = 10, Waits, Scrolls, Effect, Power, Mode;

        public object Clone() => MemberwiseClone();
    }

    private static string ShotLine(Shot?[] shots, int slot, string tags, string? name)
    {
        var shot = Slot(shots, slot, tags, 'P');
        if (name != null) shot.Name = name;
        shot.Number = Tag(tags, 'N') ?? shot.Number;
        shot.X = Tag(tags, 'X', signed: true) ?? shot.X;
        shot.Y = Tag(tags, 'Y', signed: true) ?? shot.Y;
        if (tags.Contains('V')) shot.Variables = 1;
        if (tags.Contains("-V")) shot.Variables = 0;
        shot.Red = Tag(tags, 'R') ?? shot.Red;
        shot.Green = Tag(tags, 'G') ?? shot.Green;
        shot.Blue = Tag(tags, 'B') ?? shot.Blue;
        shot.Saturation = Tag(tags, 'S') ?? shot.Saturation;
        if (tags.Contains('H')) shot.Clear = 1;
        if (tags.Contains("-H")) shot.Clear = 0;
        shot.Zoom = Tag(tags, 'Z') ?? shot.Zoom;
        shot.Opacity = Tag(tags, 'O') ?? shot.Opacity;
        shot.Time = Tag(tags, 'T') ?? shot.Time;
        if (tags.Contains('W')) shot.Waits = 1;
        if (tags.Contains("-W")) shot.Waits = 0;
        if (tags.Contains('C')) shot.Scrolls = 1;
        if (tags.Contains("-C")) shot.Scrolls = 0;
        shot.Effect = Tag(tags, 'E') ?? shot.Effect;
        shot.Power = Tag(tags, 'Q', signed: true) ?? shot.Power;
        if (tags.Contains('M')) shot.Mode = 1;
        if (tags.Contains("-M")) shot.Mode = 0;
        if (tags.Contains('D')) shot.Mode = 2;
        if (tags.Contains("-D")) shot.Mode = 0;
        if (shot.Mode == 2) return $"{NameOf[Cmd.ErasePicture].Name}({shot.Number})";
        string numbers = string.Join(", ", shot.Number, shot.Variables, shot.X, shot.Y, shot.Scrolls, shot.Zoom, shot.Opacity, shot.Clear,
                                     shot.Red, shot.Green, shot.Blue, shot.Saturation, shot.Effect, shot.Power);
        return shot.Mode == 1 ? $"{NameOf[Cmd.MovePicture].Name}({numbers}, {shot.Time}, {shot.Waits})" : $"{NameOf[Cmd.ShowPicture].Name}(\"{shot.Name}\", {numbers})";
    }

    [GeneratedRegex("^/([fopFOP])([0-9]{1,2})")]
    private static partial Regex ShortcutLine();

    [GeneratedRegex("^[a-zA-Z]+")]
    private static partial Regex Letters();

    [GeneratedRegex("[A-Z][0-9]+")]
    private static partial Regex Unsigned();

    [GeneratedRegex("[A-Z]-?[0-9]+")]
    private static partial Regex Signed();
}
