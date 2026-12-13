using System.Text;

namespace Ayumu_Yumeji.Lcf;

public static class Transcode
{
    public static bool Same(Encoding from, Encoding to) => from.CodePage == to.CodePage;

    public static byte[] Text(byte[] bytes, Encoding from, Encoding to, ICollection<string>? lost) =>
        bytes.Length == 0 || Same(from, to) ? bytes : Moved(bytes, from, to, lost);

    public static ReadOnlyMemory<byte> Text(ReadOnlyMemory<byte> bytes, Encoding from, Encoding to, ICollection<string>? lost) =>
        bytes.Length == 0 || Same(from, to) ? bytes : Moved(bytes.Span, from, to, lost);

    private static byte[] Moved(ReadOnlySpan<byte> bytes, Encoding from, Encoding to, ICollection<string>? lost)
    {
        string text = from.GetString(bytes);
        var strict = Encoding.GetEncoding(to.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback);
        try { return strict.GetBytes(text); }
        catch (EncoderFallbackException)
        {
            lost?.Add(text);
            return to.GetBytes(text);
        }
    }

    public static EventCommand[] Commands(EventCommand[] commands, Encoding from, Encoding to, ICollection<string>? lost)
    {
        if (Same(from, to)) return commands;
        var moved = new EventCommand[commands.Length];
        for (int i = 0; i < commands.Length; i++)
        {
            var c = commands[i];
            int[] args = c.Args;
            if (c.Code == Cmd.MoveEvent && args.Length > 4 && MoveRoute.StepsFromArgs(args, 4, from) is var steps && steps.Exists(HasText))
                args = [.. args.AsSpan(0, 4), .. MoveRoute.ArgsFromSteps(steps.Select(step => Step(step, to, lost)), to)];
            moved[i] = c.RawText.Length == 0 && ReferenceEquals(args, c.Args) ? c : new EventCommand(c.Code, c.Indent, Text(c.RawText, from, to, lost), args);
        }
        return moved;
    }

    private static bool HasText(MoveStep step) => step.Text.Length > 0;

    public static MoveStep Step(MoveStep step, Encoding to, ICollection<string>? lost)
    {
        if (step.Text.Length > 0 && !Fits(step.Text, to)) lost?.Add(step.Text);
        return step;
    }

    public static bool Fits(string text, Encoding to)
    {
        if (to.CodePage == Encoding.UTF8.CodePage) return true;
        try
        {
            Encoding.GetEncoding(to.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback).GetByteCount(text);
            return true;
        }
        catch (EncoderFallbackException) { return false; }
    }

    public static ReadOnlyMemory<byte>? DatabasePart(DbSection section, ReadOnlyMemory<byte>? bytes, Encoding from, Encoding to, ICollection<string>? lost, bool rewrite = false)
    {
        if (bytes == null || (Same(from, to) && !rewrite)) return bytes;
        var def = LcfSchema.Struct(section.Struct);
        if (!section.IsTable) return LcfIO.StructBytes(Struct(LcfIO.ReadStruct(bytes), def, from, to, lost));
        var records = LcfIO.ReadArray(bytes);
        foreach (int id in records.Keys.ToList()) records[id] = Struct(records[id], def, from, to, lost);
        return LcfIO.ArrayBytes(records);
    }

    private static ChunkList Struct(ChunkList record, StructDef def, Encoding from, Encoding to, ICollection<string>? lost)
    {
        var moved = new ChunkList(record);
        for (int i = 0; i < moved.Count; i++)
        {
            var (id, data) = moved[i];
            if (def.Field(id) is not { } field) continue;
            ReadOnlyMemory<byte>? now = field.Kind switch
            {
                FieldKind.Text => Text(data, from, to, lost),
                FieldKind.Struct => LcfIO.StructBytes(Struct(LcfIO.ReadStruct(data), LcfSchema.Struct(field.Of), from, to, lost)),
                FieldKind.Records => Records(data, LcfSchema.Struct(field.Of), from, to, lost),
                FieldKind.Commands => EventCommand.WriteList(Commands(EventCommand.ReadList(data), from, to, lost)),
                _ => null,
            };
            if (now is { } bytes) moved[i] = new Chunk(id, bytes);
        }
        foreach (var field in def.Fields)
            if (field.Kind == FieldKind.Commands && field.CountId > 0 && moved.Get(field.Id) is { } list && moved.Has(field.CountId))
                moved.SetInt(field.CountId, list.Length);
        return moved;
    }

    private static byte[] Records(ReadOnlyMemory<byte> data, StructDef def, Encoding from, Encoding to, ICollection<string>? lost)
    {
        var records = LcfIO.ReadArray(data);
        foreach (int id in records.Keys.ToList()) records[id] = Struct(records[id], def, from, to, lost);
        return LcfIO.ArrayBytes(records);
    }
}
