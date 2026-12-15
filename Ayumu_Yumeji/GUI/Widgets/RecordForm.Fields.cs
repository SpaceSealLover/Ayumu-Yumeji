using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class RecordForm
{
    public bool Touched;

    public bool Locked => work.ReadOnly;

    public bool Is2003 => _is2003;

    public Bound On(StructDef def, ChunkList record) => new(this, def, record);

    private static FieldDef Field(StructDef def, string key) =>
        def.Field(key) ?? throw new ArgumentException($"{def.Name} has no field called {key}.");

    public int Int(StructDef def, ChunkList c, string key) => LcfValue.Int(c, Field(def, key), _is2003);

    public string Str(StructDef def, ChunkList c, string key) => Text(c, Field(def, key));

    public void Set(StructDef def, ChunkList c, string key, int value)
    {
        if (Locked) return;
        LcfValue.SetInt(c, Field(def, key), value);
        Touched = true;
    }

    public void Set(StructDef def, ChunkList c, string key, string value)
    {
        if (Locked) return;
        LcfValue.SetText(c, Field(def, key), value, _db.Encoding);
        Touched = true;
    }

    private readonly ByBytes<short[]> _shorts = new();

    public short[] Shorts(StructDef def, ChunkList c, string key)
    {
        if (c.Get(Field(def, key).Id) is not { } data) return [];
        if (_shorts.Find(data) is not { } values) _shorts.Put(data, values = LcfIO.Numbers<short>(data));
        return values;
    }

    public void SetShorts(StructDef def, ChunkList c, string key, short[] values)
    {
        if (Locked) return;
        byte[] data = LcfIO.NumberBytes<short>(values);
        c.Set(Field(def, key).Id, data);
        _shorts.Put(data, values);
        Touched = true;
    }

    public int Count(string table) => SourceOf(table).Count;

    public string NameOf(string table, int id) => SourceOf(table).Named(id);

    public string LineOf(string table, int id) => SourceOf(table).Line(id - 1);

    public static bool OpenRows(string id = "##rows", float name = 0f, float width = 0f) => BeginFacts(id, name, width);

    public static void Row(string label) => FactName(label, framed: true);

    public static void CloseRows() => EndFacts();

    public bool TextBox(StructDef def, ChunkList c, string key, float width = Fill, string? hint = null)
    {
        var f = Field(def, key);
        string text = Text(c, f);
        ImGui.SetNextItemWidth(width);
        ImGui.BeginDisabled(Locked);
        bool typed = hint == null ? Input(Id("##", key), ref text, 1024) : InputHint(Id("##", key), hint, ref text, 1024);
        ImGui.EndDisabled();
        if (!typed) return false;
        if (hint != null && text.Length == 0) c.Drop(f.Id);
        else LcfValue.SetText(c, f, text, _db.Encoding);
        return Touched = true;
    }

    public bool Number(StructDef def, ChunkList c, string key, int least, int most, float width = 0f)
    {
        var f = Field(def, key);
        int value = LcfValue.Int(c, f, _is2003);
        ImGui.SetNextItemWidth(width != 0f ? width : NumberWidth);
        ImGui.BeginDisabled(Locked);
        bool typed = NumberInput(Id("##", key), ref value, _game!.Runtime.Note(RuntimeLimits.Of(def.Name, key), value));
        ImGui.EndDisabled();
        if (!typed) return false;
        LcfValue.SetInt(c, f, Math.Clamp(value, least, most));
        return Touched = true;
    }

    public bool Optional(StructDef def, ChunkList c, string key, int least, int most, int usual, string hint, float width = Fill)
    {
        var f = Field(def, key);
        int value = LcfValue.Int(c, f, _is2003);
        string text = value == usual ? "" : value.ToString();
        ImGui.SetNextItemWidth(width);
        ImGui.BeginDisabled(Locked);
        bool typed = InputHint(Id("##", key), hint, ref text, 16, ImGuiInputTextFlags.CharsDecimal);
        ImGui.EndDisabled();
        if (!typed) return false;
        int to = usual;
        if (text.Length > 0)
        {
            if (!int.TryParse(text, out int parsed)) return false;
            to = Math.Clamp(parsed, least, most);
        }
        if (to == value) return false;
        LcfValue.SetInt(c, f, to);
        return Touched = true;
    }

    public bool Slider(StructDef def, ChunkList c, string key, int least, int most, float width = Fill, bool past = false)
    {
        var f = Field(def, key);
        int value = LcfValue.Int(c, f, _is2003);
        ImGui.SetNextItemWidth(width);
        ImGui.BeginDisabled(Locked);
        bool moved = SliderInt(Id("##", key), ref value, least, most);
        ImGui.EndDisabled();
        if (!moved) return false;
        LcfValue.SetInt(c, f, Math.Clamp(value, least, past ? PlayerLimits.MostInt : most));
        return Touched = true;
    }

    public bool Check(StructDef def, ChunkList c, string key, string label)
    {
        var f = Field(def, key);
        bool on = LcfValue.Int(c, f, _is2003) != 0;
        ImGui.BeginDisabled(Locked);
        bool ticked = ImGui.Checkbox(Id(label, "##", key), ref on);
        ImGui.EndDisabled();
        if (!ticked) return false;
        LcfValue.SetInt(c, f, on ? 1 : 0);
        return Touched = true;
    }

    public bool Choice(StructDef def, ChunkList c, string key, string[] labels, float width = Fill, int first = 0)
    {
        var f = Field(def, key);
        int value = LcfValue.Int(c, f, _is2003) - first;
        ImGui.SetNextItemWidth(width);
        ImGui.BeginDisabled(Locked);
        int to = value;
        if (ImGui.BeginCombo(Id("##", key), value >= 0 && value < labels.Length ? labels[value] : (value + first).ToString()))
        {
            for (int i = 0; i < labels.Length; i++)
                if (ImGui.Selectable(labels[i], i == value)) to = i;
            ImGui.EndCombo();
        }
        ImGui.EndDisabled();
        if (to == value) return false;
        LcfValue.SetInt(c, f, to + first);
        return Touched = true;
    }

    public bool Radios(StructDef def, ChunkList c, string key, string[] labels, bool down = false)
    {
        var f = Field(def, key);
        int value = LcfValue.Int(c, f, _is2003), to = value;
        ImGui.PushID(f.Id);
        ImGui.BeginDisabled(Locked);
        var row = new OptionRow();
        for (int i = 0; i < labels.Length; i++)
        {
            if (down)
            {
                if (ImGui.RadioButton(labels[i], i == value)) to = i;
            }
            else if (row.Radio(labels[i], i == value)) to = i;
        }
        ImGui.EndDisabled();
        ImGui.PopID();
        if (to == value) return false;
        LcfValue.SetInt(c, f, to);
        return Touched = true;
    }

    public bool Pick(StructDef def, ChunkList c, string key, float width = Fill, bool none = false)
    {
        var f = Field(def, key);
        int value = LcfValue.Int(c, f, _is2003), to = value;
        if (!Pick(Id("##", key), f.Of, ref to, width, none)) return false;
        LcfValue.SetInt(c, f, to);
        return Touched = true;
    }

    public bool Pick(string id, string table, ref int value, float width = Fill, bool none = false)
    {
        var source = SourceOf(table);
        ImGui.SetNextItemWidth(width);
        string shown = value >= 1 ? source.Line(value - 1) : none ? "(none)" : value.ToString();
        ImGui.BeginDisabled(Locked);
        int most = DbSections.Of(table) is { } section && DbSections.Grows(section) ? Math.Max(source.Count, FileLimits.Names) : 0;
        int picked = NamePicker.Pick(id, shown, none ? source.Count + 1 : source.Count, none ? source.LineOrNone : source.Line,
                                     none ? Math.Max(0, value) : value - 1, first: none ? 0 : 1, most: most);
        ImGui.EndDisabled();
        if (picked < 0) return false;
        int to = none ? picked : picked + 1;
        if (to == value) return false;
        value = to;
        return true;
    }

    public bool File(StructDef def, ChunkList c, string key, float width = Fill)
    {
        var f = Field(def, key);
        string text = Text(c, f);
        ImGui.SetNextItemWidth(width);
        ImGui.BeginDisabled(Locked);
        bool named = NamePicker.Name(Id("##", key), ref text, Assets(f.Of), "(none)", Pictures(f.Of));
        ImGui.EndDisabled();
        if (!named) return false;
        LcfValue.SetText(c, f, text, _db.Encoding);
        return Touched = true;
    }

    public bool Sound(StructDef def, ChunkList c, string key, float width = Fill)
    {
        var f = Field(def, key);
        var parts = LcfSchema.Struct(f.Of);
        var sound = Struct(c.Get(f.Id));
        var file = parts.Field("name")!;
        string name = Text(sound, file);
        var style = ImGui.GetStyle();
        float play = ImGui.GetFrameHeight() + style.ItemInnerSpacing.X;
        ImGui.SetNextItemWidth(width < 0f ? ImGui.GetContentRegionAvail().X - play : MathF.Max(Em(4f), width - play));
        ImGui.BeginDisabled(Locked);
        bool opened = ImGui.BeginCombo(Id("##", key), name, ImGuiComboFlags.HeightLargest);
        if (!opened)
        {
            ImGui.EndDisabled();
            ImGui.SameLine(0, style.ItemInnerSpacing.X);
            PlayOrStop(Id("##play_", key), f.Of, name, sound, parts);
            return false;
        }
        bool changed = false;
        ImGui.PushID(f.Id);
        foreach (var part in parts.Fields)
        {
            if (part.Kind != FieldKind.Number) continue;
            ImGui.AlignTextToFramePadding();
            ColoredText(Gray, part.Label);
            ImGui.SameLine(0, style.ItemInnerSpacing.X);
            int value = LcfValue.Int(sound, part, _is2003);
            ImGui.SetNextItemWidth(ShortNumberWidth);
            if (ImGui.InputInt(Id("##", part.Key), ref value, 0, 0))
            {
                LcfValue.SetInt(sound, part, value);
                changed = true;
            }
            ImGui.SameLine();
        }
        PlayOrStop("##play", f.Of, name, sound, parts);
        var files = Assets(f.Of);
        int current = name is "(OFF)" or "" ? 0 : files.FindIndex(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) + 1;
        int picked = NamePicker.Inside(files.Count + 1, i => i == 0 ? "(OFF)" : files[i - 1], current);
        if (picked >= 0 && picked != current)
        {
            LcfValue.SetText(sound, file, picked == 0 ? "(OFF)" : files[picked - 1], _db.Encoding);
            changed = true;
        }
        ImGui.PopID();
        ImGui.EndCombo();
        ImGui.EndDisabled();
        if (!changed) return false;
        Store(c, f.Id, sound);
        return Touched = true;
    }

    private void PlayOrStop(string id, string folder, string name, ChunkList sound, StructDef parts)
    {
        bool playing = work.IsPlaying(folder, name);
        if (!PlayButton(id, playing)) return;
        if (playing) work.Player(folder).Stop();
        else work.PlaySound(folder, name, Part(sound, parts, "volume", 100), Part(sound, parts, "tempo", 100), Part(sound, parts, "balance", 50));
    }

    private int Part(ChunkList sound, StructDef parts, string key, int fallback) =>
        parts.Field(key) is { } part ? LcfValue.Int(sound, part, _is2003) : fallback;

    public bool RankList(StructDef def, ChunkList c, string key, float height)
    {
        var f = Field(def, key);
        var source = SourceOf(f.Index);
        int count = source.Count, change = -1, to = 0;
        int[] ranks = LcfValue.Numbers(c, f);
        var style = ImGui.GetStyle();
        ImGui.BeginChild(Id("##", key), new Vector2(0f, height), ImGuiChildFlags.Borders);
        ImGui.BeginDisabled(Locked);
        float letter = TextWidth("A") + style.ItemSpacing.X, left = ImGui.GetCursorPosX();
        float line = ImGui.GetTextLineHeightWithSpacing();
        var (columns, rows, width) = Flow(source.Named, count, letter, line);
        foreach (var (i, column) in Flowed(count, columns, rows, left, width, line))
        {
            int rank = i < ranks.Length ? Math.Clamp(ranks[i], 0, 4) : 2;
            ImGui.PushID(i);
            if (ImGui.Selectable("##rank", false, ImGuiSelectableFlags.AllowOverlap, new Vector2(width - style.ItemSpacing.X, 0f)))
                (change, to) = (i, (rank + (ImGui.GetIO().KeyShift && EnterKey() ? 4 : 1)) % 5);
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) (change, to) = (i, (rank + 4) % 5);
            ImGui.SameLine(left + column * width);
            ColoredText(rank == 2 ? Gray : Theme.AccentActive, Ranks[rank]);
            ImGui.SameLine(left + column * width + letter);
            TextFitted(source.Named(i + 1));
            ImGui.PopID();
        }
        ImGui.EndDisabled();
        ImGui.EndChild();
        if (change < 0) return false;
        var all = new int[Math.Max(count, ranks.Length)];
        System.Array.Fill(all, 2);
        ranks.CopyTo(all, 0);
        all[change] = to;
        LcfValue.SetNumbers(c, f, all);
        return Touched = true;
    }

    internal static (int Columns, int Rows, float Width) Flow(Func<int, string> name, int count, float before, float line)
    {
        Vector2 room = ImGui.GetContentRegionAvail();
        float widest = 0f;
        for (int id = 1; id <= count; id++) widest = MathF.Max(widest, ImGui.CalcTextSize(name(id)).X);
        int fit = Math.Max(1, (int)(room.Y / line)), most = Math.Max(1, (int)(room.X / (before + widest + Em(1.5f))));
        int columns = Math.Clamp((count + fit - 1) / fit, 1, most), rows = Math.Max(1, (count + columns - 1) / columns);
        return (columns, rows, MathF.Floor(room.X / columns));
    }

    internal static IEnumerable<(int Index, int Column)> Flowed(int count, int columns, int rows, float left, float width, float line)
    {
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(rows, line);
        try
        {
            while (clipper.Step())
                for (int row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
                    for (int column = 0; column < columns; column++)
                    {
                        int i = column * rows + row;
                        if (i >= count) break;
                        if (column > 0) ImGui.SameLine(left + column * width);
                        yield return (i, column);
                    }
        }
        finally
        {
            clipper.End();
            clipper.Destroy();
        }
    }

    public bool Checks(StructDef def, ChunkList c, string key, float height)
    {
        var f = Field(def, key);
        var source = SourceOf(f.Index);
        int count = source.Count, change = -1;
        var bits = c.Get(f.Id) is { } stored ? stored.Span : default;
        ImGui.BeginChild(Id("##", key), new Vector2(0f, height), ImGuiChildFlags.Borders);
        ImGui.BeginDisabled(Locked);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(ImGui.GetStyle().FramePadding.X, 1f));
        float left = ImGui.GetCursorPosX();
        float line = ImGui.GetFrameHeightWithSpacing();
        var (columns, rows, width) = Flow(source.Named, count, ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X, line);
        foreach (var (i, _) in Flowed(count, columns, rows, left, width, line))
        {
            bool on = i < bits.Length && bits[i] != 0;
            ImGui.PushID(i);
            if (ImGui.Checkbox(source.Named(i + 1), ref on)) change = i;
            ImGui.PopID();
        }
        ImGui.PopStyleVar();
        ImGui.EndDisabled();
        ImGui.EndChild();
        if (change < 0) return false;
        var all = new byte[Math.Max(count, bits.Length)];
        bits.CopyTo(all);
        all[change] = (byte)(all[change] != 0 ? 0 : 1);
        if (f.CountId > 0) c.SetInt(f.CountId, all.Length);
        c.Set(f.Id, all);
        return Touched = true;
    }

    public SortedDictionary<int, ChunkList> Records(StructDef def, ChunkList c, string key) => Array(c.Get(Field(def, key).Id));

    public void StoreRecords(StructDef def, ChunkList c, string key, SortedDictionary<int, ChunkList> records)
    {
        if (Locked) return;
        Store(c, Field(def, key).Id, records);
        Touched = true;
    }

    public ChunkList Nested(StructDef def, ChunkList c, string key) => Struct(c.Get(Field(def, key).Id));

    public void StoreNested(StructDef def, ChunkList c, string key, ChunkList nested)
    {
        if (Locked) return;
        Store(c, Field(def, key).Id, nested);
        Touched = true;
    }

    public static int AddRecord(SortedDictionary<int, ChunkList> records) => Add(records);

    public static bool RemoveRecord(SortedDictionary<int, ChunkList> records, int id) => Remove(records, id);
}

internal readonly struct Bound(RecordForm form, StructDef def, ChunkList record)
{
    public StructDef Def => def;
    public ChunkList Record => record;
    public bool Locked => form.Locked;

    public int Int(string key) => form.Int(def, record, key);
    public string Str(string key) => form.Str(def, record, key);
    public void Set(string key, int value) => form.Set(def, record, key, value);
    public void Set(string key, string value) => form.Set(def, record, key, value);
    public bool TextBox(string key, float width = Fill, string? hint = null) => form.TextBox(def, record, key, width, hint);
    public bool Optional(string key, int least, int most, int usual, string hint, float width = Fill) =>
        form.Optional(def, record, key, least, most, usual, hint, width);
    public bool Number(string key, int least, int most, float width = 0f) => form.Number(def, record, key, least, most, width);
    public bool Slider(string key, int least, int most, float width = Fill, bool past = false) => form.Slider(def, record, key, least, most, width, past);
    public bool Check(string key, string label) => form.Check(def, record, key, label);
    public bool Choice(string key, string[] labels, float width = Fill, int first = 0) => form.Choice(def, record, key, labels, width, first);
    public bool Radios(string key, string[] labels, bool down = false) => form.Radios(def, record, key, labels, down);
    public bool Pick(string key, float width = Fill, bool none = false) => form.Pick(def, record, key, width, none);
    public bool File(string key, float width = Fill) => form.File(def, record, key, width);
    public bool Sound(string key, float width = Fill) => form.Sound(def, record, key, width);
    public bool RankList(string key, float height) => form.RankList(def, record, key, height);
    public bool Checks(string key, float height) => form.Checks(def, record, key, height);
    public SortedDictionary<int, ChunkList> Records(string key) => form.Records(def, record, key);
    public void Store(string key, SortedDictionary<int, ChunkList> records) => form.StoreRecords(def, record, key, records);
}
