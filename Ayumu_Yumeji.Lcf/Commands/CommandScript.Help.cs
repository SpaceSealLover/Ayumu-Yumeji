using System.Globalization;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed record ScriptField(string Place, string Label, string Value);

public sealed record ScriptHelp(string Title, IReadOnlyList<ScriptField> Fields);

public static partial class CommandScript
{
    public static ScriptHelp? Help(string line, bool is2003, Database? database = null)
    {
        var (name, text, spans) = Pieces(line);
        var reading = new Reading(Encoding.UTF8, null, false);
        int[] values = [.. spans.Select(span => (int)Math.Clamp(reading.Evaluate(line.Substring(span.Start, span.Length)) ?? 0, int.MinValue, int.MaxValue))];
        var fields = new List<ScriptField>();
        if (name.Equals(Step, StringComparison.OrdinalIgnoreCase))
        {
            if (values.Length == 0) return null;
            var shape = new MoveStep(values[0]);
            fields.Add(new ScriptField("1", "Move", MoveRoute.StepName(shape.Code)));
            if (text != null) fields.Add(new ScriptField("Text", shape.Code == MoveStep.PlaySound ? "Sound effect" : "Graphic", text));
            if (shape.HasSwitch && values.Length > 1) fields.Add(new ScriptField("2", "Switch", Numbered(values[1], database?.SwitchName(values[1]))));
            else if (shape.Code == MoveStep.ChangeGraphic && values.Length > 1) fields.Add(new ScriptField("2", "Character", values[1].ToString()));
            else if (shape.Code == MoveStep.PlaySound && CommandForms.Of(Cmd.PlaySound, is2003) is { } sound)
                fields.AddRange(Fields(sound, values[1..], is2003, database, 1));
            return new ScriptHelp(MoveRoute.StepName(shape.Code), fields);
        }
        int code, from = 0;
        if (name.Equals(Exact, StringComparison.OrdinalIgnoreCase))
        {
            if (values.Length < 2) return null;
            (code, from) = (values[0], 2);
            fields.Add(new ScriptField("1", "Command number", code.ToString()));
            fields.Add(new ScriptField("2", "Depth", values[1].ToString()));
        }
        else if (!CodeOf.TryGetValue(name, out code)) return null;
        var def = CommandForms.Of(code, is2003);
        if (text != null || def?.TextUsed(values[from..]) == true) fields.Add(new ScriptField("Text", def?.TextLabel is { Length: > 0 } label ? label : "Text", text ?? ""));
        if (def != null) fields.AddRange(Fields(def, values[from..], is2003, database, from));
        else for (int i = from; i < values.Length; i++) fields.Add(new ScriptField((i + 1).ToString(), "Number", values[i].ToString()));
        return new ScriptHelp(CommandEdit.Known(code) ? CommandEdit.Name(code) : NameOf.TryGetValue(code, out var known) ? known.Name : $"Command {code}", fields);
    }

    private static List<ScriptField> Fields(CommandDef def, int[] values, bool is2003, Database? database, int shift)
    {
        var meant = new Dictionary<int, (string Label, string Value)>();
        foreach (var (param, index, label, value) in Meant(def, values, is2003, database))
            if (!meant.TryGetValue(index, out var packed)) meant[index] = (label, value);
            else if (param.Nibble >= 0) meant[index] = ($"{packed.Label}, {label}", $"{packed.Value}, {value}");
        var fields = new List<ScriptField>();
        for (int i = 0; i < values.Length; i++)
            fields.Add(meant.TryGetValue(i, out var held)
                ? new ScriptField((i + shift + 1).ToString(), held.Label, held.Value)
                : new ScriptField((i + shift + 1).ToString(), "Not used here", values[i].ToString()));
        return fields;
    }

    internal static IEnumerable<(ParamDef Param, int Index, string Label, string Value)> Meant(CommandDef def, int[] values, bool is2003, Database? database)
    {
        string row = "";
        foreach (var param in def.Params)
        {
            if (!param.SameRow && param.Name.Length > 0) row = param.Name;
            if ((param.Only2003 && !is2003) || !param.Used(values) || param.Kind is ParamKind.TintSample or ParamKind.FlashSample) continue;
            for (int part = 0; part < param.Span; part++)
            {
                int index = param.At(values) + part, value = param.Span > 1 ? (index < values.Length ? values[index] : 0) : param.Read(values);
                var (label, meaning) = param.Span > 1
                    ? ((param.Kind == ParamKind.Place ? ["Map", "X", "Y"] : (string[])["X", "Y"])[part], part == 0 && param.Kind == ParamKind.Place ? $"{value:0000}" : value.ToString())
                    : Described(param, row, Meaning(param, value, database));
                yield return (param, index, label, meaning);
            }
        }
    }

    private static (string Label, string Value) Described(ParamDef param, string row, string meaning) =>
        KindName(param.Kind) is { } kind
            ? param.Name.Length > 0 && param.Name != kind ? (param.Name, $"{kind.ToLowerInvariant()} {meaning}") : (kind, meaning)
            : (param.Name.Length > 0 ? param.Name : row, meaning);

    private static string? KindName(ParamKind kind) => kind switch
    {
        ParamKind.Switch => "Switch", ParamKind.Variable => "Variable", ParamKind.Item => "Item", ParamKind.Actor => "Actor",
        ParamKind.Skill => "Skill", ParamKind.State => "State", ParamKind.CommonEvent => "Common event", ParamKind.Animation => "Animation",
        ParamKind.Tileset => "Tileset", ParamKind.Target or ParamKind.Event => "Event", ParamKind.Troop => "Troop", ParamKind.Class => "Class",
        ParamKind.BattleCommand => "Battle command", ParamKind.Terrain => "Terrain",
        _ => null,
    };

    private static string Meaning(ParamDef param, int value, Database? database)
    {
        if (param.Zero.Length > 0 && value == param.ZeroIs) return param.Zero;
        return param.Kind switch
        {
            ParamKind.Flag => (param.Mask == 0 ? value != 0 : (value & param.Mask) != 0) ? "yes" : "no",
            ParamKind.Choice or ParamKind.Options => value - param.First is var at && at >= 0 && at < param.Choices.Length ? param.Choices[at] : value.ToString(),
            ParamKind.Switch => Numbered(value, database?.SwitchName(value)),
            ParamKind.Variable => Numbered(value, database?.VariableName(value)),
            ParamKind.Item => Numbered(value, database?.ItemName(value)),
            ParamKind.Actor => Numbered(value, database?.ActorName(value)),
            ParamKind.Skill => Numbered(value, database?.SkillName(value)),
            ParamKind.CommonEvent => Numbered(value, database?.CommonEventName(value)),
            ParamKind.Target or ParamKind.Event => CommandText.EventName(value),
            ParamKind.Slider when param.Scale > 1 => $"{(value / (double)param.Scale).ToString(CultureInfo.InvariantCulture)} {param.After}".TrimEnd(),
            _ => $"{value} {param.After}".TrimEnd(),
        };
    }

    private static string Numbered(int id, string? name) => name is { Length: > 0 } ? $"{id:0000} {name}" : $"{id:0000}";
}
