namespace Ayumu_Yumeji.Lcf;

public static class RuntimeSupport
{
    private readonly record struct Since(int Code, int Version, Func<IReadOnlyList<int>, bool>? When = null);

    private readonly record struct Gap(int Code, Func<IReadOnlyList<int>, bool>? When = null);

    public static readonly Feature StringVariables = new(Maniac: 210519);

    public static readonly Feature ManiacTerms = new(Maniac: 241028);

    public static readonly Feature ManiacField = new(Maniac: 1, EasyRpgAnyway: true);

    public static Feature Trigger(int trigger) => trigger >= 6 ? new Feature(Maniac: 1, EasyRpgSkips: true) : default;

    private static int Arg(IReadOnlyList<int> args, int index) => index < args.Count ? args[index] : 0;

    private static int Nibble(IReadOnlyList<int> args, int index, int nibble) => Arg(args, index) >> nibble * 4 & 15;

    private static int Low(IReadOnlyList<int> args, int index) => Arg(args, index) & 255;

    private static int High(IReadOnlyList<int> args, int index) => Arg(args, index) >> 8 & 255;

    private static bool AnyFrom(IReadOnlyList<int> args, int first, int last)
    {
        for (int i = first; i <= last; i++)
            if (Arg(args, i) != 0) return true;
        return false;
    }

    private static readonly Since[] ManiacSince =
    [
        new(Cmd.ControlStrings, 210519), new(Cmd.GetGameInfo, 210519), new(Cmd.EditPicture, 210519), new(Cmd.WritePicture, 210519),
        new(Cmd.AddMoveRoute, 210519), new(Cmd.EditTile, 210809), new(Cmd.ControlMessage, 241028), new(Cmd.Script, 241028),
        new(Cmd.ScriptLine, 241028), new(Cmd.Zoom, 241028), new(Cmd.Console, 241028), new(Cmd.EraseEvent, 241028),
        new(Cmd.Variable, 210530, a => Arg(a, 4) is >= 22 and <= 25),
        new(Cmd.Variable, 210809, a => Arg(a, 4) is 5 or 9 && Arg(a, 6) == 17),
        new(Cmd.ControlVariableArray, 210530, a => Arg(a, 0) is 16 or 17 or 18),
        new(Cmd.ControlVariableArray, 241028, a => Arg(a, 0) is >= 19 and <= 22),
        new(Cmd.SetGameOption, 211010, a => Arg(a, 1) == 6),
        new(Cmd.SetGameOption, 241028, a => Arg(a, 1) == 7),
        new(Cmd.GetGameInfo, 210530, a => Arg(a, 1) == 4),
        new(Cmd.GetGameInfo, 210809, a => Arg(a, 1) is >= 5 and <= 8),
        new(Cmd.GetGameInfo, 241028, a => Arg(a, 1) is 9 or 10),
        new(Cmd.ControlStrings, 211010, a => Low(a, 3) is 9 or 10 || Low(a, 3) <= 1 && High(a, 3) is 13 or 14),
        new(Cmd.ControlStrings, 241028, a => Low(a, 3) <= 1 && High(a, 3) == 4),
        new(Cmd.EditPicture, 210809, a => (Arg(a, 7) & 1) != 0),
        new(Cmd.Branch, 210809, a => Arg(a, 0) == 6 && Arg(a, 4) == 1),
        new(Cmd.Branch, 211010, a => Arg(a, 0) == 12 && Arg(a, 1) == 3),
        new(Cmd.BattleAnimation, 211010, a => Arg(a, 3) is 2 or 3 or 4 || Arg(a, 5) != 0 || Arg(a, 8) != 0 || Nibble(a, 4, 2) != 0 || Nibble(a, 4, 5) != 0),
        new(Cmd.ShowPicture, 211010, a => Nibble(a, 20, 1) != 0),
        new(Cmd.MovePicture, 211010, a => Nibble(a, 20, 1) != 0),
        new(Cmd.MovePicture, 241028, a => (Arg(a, 15) & 256) != 0),
        new(Cmd.ChangeFace, 241028, a => (Arg(a, 5) & 2) != 0),
    ];

    private static readonly int[] UnreadKeys = [12, 91, 92, 93, 164, 165, 186, 187, 188, 189, 190, 191, 192, 219, 220, 221, 222];

    private static readonly Gap[] EasyRpgGaps =
    [
        new(Cmd.SetMousePosition), new(Cmd.AddMoveRoute), new(Cmd.EditTile), new(Cmd.ControlMessage), new(Cmd.Script), new(Cmd.ScriptLine),
        new(Cmd.Zoom), new(Cmd.Console),
        new(Cmd.KeyInputEx, a => Arg(a, 0) is 3 or 4 or 5 || Arg(a, 0) == 2 && Arg(a, 2) == 0 && (Arg(a, 3) is >= 124 and <= 135 || Array.IndexOf(UnreadKeys, Arg(a, 3)) >= 0)),
        new(Cmd.ControlGlobalSave, a => Arg(a, 0) is 4 or 5 && Arg(a, 2) == 2),
        new(Cmd.SetGameOption, a => Arg(a, 1) is 5 or 6 or 7),
        new(Cmd.CallCommand, a => (Arg(a, 0) >> 4 & 15) == 2),
        new(Cmd.ControlStrings, a => Low(a, 3) == 7 && (Arg(a, 0) & 15) is 1 or 3 || Low(a, 3) <= 1 && High(a, 3) == 3 && Arg(a, 4) == 12),
        new(Cmd.MessageOptions, a => AnyFrom(a, 4, 10)),
        new(Cmd.ChangeFace, a => AnyFrom(a, 5, 10)),
        new(Cmd.Variable, a => Arg(a, 0) == 1 && Arg(a, 1) != Arg(a, 2) && Arg(a, 4) == 3 && Arg(a, 7) != 0),
        new(Cmd.SetEventLocation, a => Arg(a, 1) > 1 || Arg(a, 5) != 0),
        new(Cmd.MovePicture, a => (Arg(a, 15) & 0x17E) != 0 || Nibble(a, 20, 1) == 3),
        new(Cmd.BattleAnimation, a => Arg(a, 3) is 2 or 3 or 4 || (Arg(a, 2) & 2) != 0 || AnyFrom(a, 4, 8)),
        new(Cmd.Branch, a => Arg(a, 0) == 12 && Arg(a, 1) is 1 or 2),
        new(Cmd.BreakLoop, a => Arg(a, 0) == 1 || Arg(a, 1) != 0),
    ];

    private static bool Unreleased(int code) => code is Cmd.CallMovementAction or Cmd.AnimateVariable or Cmd.StringPictureMenu;

    private static bool ReadAsManiac(int code, int index) => code == Cmd.MovePicture || code == Cmd.ShowPicture && index is not (18 or 19 or >= 22 and <= 26);

    public static Feature Of(EventCommand command, bool is2003)
    {
        int code = command.Code;
        IReadOnlyList<int> args = command.Args;
        var feature = CommandEdit.IsEasyRpg(code) ? new Feature(EasyRpgOnly: true, Unreleased: Unreleased(code))
                    : CommandEdit.IsManiac(code) ? new Feature(Maniac: 1)
                    : default;
        if (CommandForms.Of(code, is2003) is { } def)
            foreach (var param in def.Params)
            {
                if ((param.Only2003 && !is2003) || !param.Used(args)) continue;
                if (NeedsManiac(def, param, args)) feature = feature.With(new Feature(Maniac: 1));
                if (RunsOnlyInNewer(def, param, args))
                    feature = feature.With(ReadAsManiac(code, param.Index) ? new Feature(NewerOrManiac: true) : new Feature(Newer: true));
            }
        if (feature.Maniac == 0) return feature;
        foreach (var since in ManiacSince)
            if (since.Code == code && (since.When == null || since.When(args))) feature = feature.With(new Feature(Maniac: since.Version));
        foreach (var gap in EasyRpgGaps)
            if (gap.Code == code && (gap.When == null || gap.When(args))) feature = feature.With(new Feature(EasyRpgSkips: true));
        return code == Cmd.Branch && Arg(args, 0) == 16 ? feature with { EasyRpgAnyway = true } : feature;
    }

    private static bool NeedsManiac(CommandDef def, ParamDef param, IReadOnlyList<int> args) =>
        param.Maniac && param.ManiacHeld(args) && (param.Mask != 0 ? OnlyKnownFlags(def, param, args) : param.Nibble > 0 || !def.Covered(param, args))
        || param.Read(args) - param.First is var at && at >= 0 && at < param.ChoiceManiac.Length && param.ChoiceManiac[at];

    private static bool OnlyKnownFlags(CommandDef def, ParamDef param, IReadOnlyList<int> args)
    {
        int known = 0;
        foreach (var other in def.Params)
            if (other.Kind == ParamKind.Flag && other.Slot == param.Slot) known |= other.Mask == 0 ? 1 : other.Mask;
        return (param.Read(args) & ~known) == 0;
    }

    private static bool RunsOnlyInNewer(CommandDef def, ParamDef param, IReadOnlyList<int> args)
    {
        if (param.Index >= args.Count) return false;
        int value = args[param.Index], at = value - param.First;
        if (param.Newer) return ((value ^ def.Absent(args, param.Index)) & (param.Mask == 0 ? -1 : param.Mask)) != 0;
        return at >= 0 && at < param.ChoiceNewer.Length && param.ChoiceNewer[at];
    }
}
