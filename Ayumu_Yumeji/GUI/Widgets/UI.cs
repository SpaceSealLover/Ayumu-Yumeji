using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal static class UI
{
    public static float LabelCol => LabelWidth("Game folder", "Times slept", "Steps taken", "First clear", "Dream bank", "Phone shortcut");

    public static float SettingsLabelCol =>
        LabelWidth("Help text and popups", "Rounded corners", "Text encoding", "Debug areas");

    public static float FieldPad => HelpMarkerWidth;

    public static float FillBeforeMarker => FieldPad > 0f ? -FieldPad : Fill;

    public const float Fill = -1.17549435e-38f;

    public static Vector2 Snap(Vector2 at) => new(Whole(at.X), Whole(at.Y));
    public static float Whole(float at) => MathF.Ceiling(at - 0.5f);
    private static int Pixels(float width) => Math.Max(1, (int)MathF.Round(width));

    public static void AddOutline(this ImDrawListPtr dl, Vector2 min, Vector2 max, uint color, float width = 1f, float rounding = 0f)
    {
        (min, max) = (Snap(min), Snap(max));
        int w = Pixels(width);
        if (rounding > 0f)
        {
            for (int i = 0; i < w; i++) dl.AddRect(min + new Vector2(i), max - new Vector2(i), color, MathF.Max(0f, rounding - i));
            return;
        }
        if (max.X - min.X <= 2 * w || max.Y - min.Y <= 2 * w)
        {
            if (max.X > min.X && max.Y > min.Y) dl.AddRectFilled(min, max, color);
            return;
        }
        dl.AddRectFilled(min, new Vector2(max.X, min.Y + w), color);
        dl.AddRectFilled(new Vector2(min.X, max.Y - w), max, color);
        dl.AddRectFilled(new Vector2(min.X, min.Y + w), new Vector2(min.X + w, max.Y - w), color);
        dl.AddRectFilled(new Vector2(max.X - w, min.Y + w), new Vector2(max.X, max.Y - w), color);
    }

    public static void AddHLine(this ImDrawListPtr dl, float y, float x0, float x1, uint color, float width = 1f) =>
        dl.AddRectFilled(new Vector2(Whole(x0), Whole(y)), new Vector2(Whole(x1), Whole(y) + Pixels(width)), color);

    public static void AddVLine(this ImDrawListPtr dl, float x, float y0, float y1, uint color, float width = 1f) =>
        dl.AddRectFilled(new Vector2(Whole(x), Whole(y0)), new Vector2(Whole(x) + Pixels(width), Whole(y1)), color);

    public const float OptionGap = 24f;

    public static float Em(float sizes) => ImGui.GetFontSize() * sizes;

    public static float PixelZoom(float zoom) => MathF.Max(zoom, MathF.Floor(zoom * ImGui.GetStyle().FontScaleDpi));

    public static float NumberWidth => Em(7f);

    public static float ShortNumberWidth => Em(4.5f);

    public static float NumberFits(float width, long least, long most) =>
        MathF.Max(width, MathF.Max(TextWidth(least.ToString()), TextWidth(most.ToString())) + ImGui.GetStyle().FramePadding.X * 2f);

    public static bool NumberInput(string id, ref int value, string? note)
    {
        BeginNote(note);
        bool typed = ImGui.InputInt(id, ref value, 0, 0);
        EndNote(note);
        return typed;
    }

    public static void BeginNote(string? note)
    {
        if (note != null) ImGui.PushStyleColor(ImGuiCol.Text, Theme.Beyond);
    }

    public static void EndNote(string? note)
    {
        if (note == null) return;
        ImGui.PopStyleColor();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip(note);
    }

    public static bool Tab(string label, string name, string? asked) =>
        ImGui.BeginTabItem(label, ref Unsafe.NullRef<bool>(), asked == name ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None);

    public static void TabGap(float bar, params string[] labels)
    {
        var style = ImGui.GetStyle();
        float used = 0f;
        foreach (string label in labels)
        {
            Vector2 size = default;
            ImGuiP.TabItemCalcSize(ref size, label, false);
            used += MathF.Max(size.X, style.TabMinWidthBase) + style.ItemInnerSpacing.X;
        }
        if (bar > used) ImGuiP.TabItemSpacing("##tab_gap", ImGuiTabItemFlags.None, bar - used);
    }

    public static void NumberColumn(string label, int most) => TextColumn(label, TextWidth(most.ToString("0000")));

    public static string NumberedTable(string id, int most) => most < 10000 ? id : Id(id, most.ToString().Length.ToString());

    public const ImGuiTableFlags Grid = ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX | ImGuiTableFlags.BordersInnerV |
                                        ImGuiTableFlags.Resizable | ImGuiTableFlags.SizingFixedFit;

    // ImGui draws the column lines half a pixel past the table's bottom, and for scrolling tables in a separate window on top,
    // so the outline is drawn here after the table, one pixel taller.
    public static void EndGrid()
    {
        var rows = ImGui.GetWindowDrawList();
        ImGui.EndTable();
        Vector2 min = ImGui.GetItemRectMin(), max = ImGui.GetItemRectMax() + new Vector2(0f, 1f);
        var clip = ImGuiP.GetCurrentWindow().ClipRect;
        if (max.Y > clip.Max.Y && max.Y <= clip.Max.Y + 1.5f) max.Y = clip.Max.Y;
        rows.PushClipRect(Vector2.Max(min, clip.Min), Vector2.Min(max, clip.Max), false);
        rows.AddOutline(min, max, ImGui.GetColorU32(ImGuiCol.TableBorderStrong));
        rows.PopClipRect();
    }

    private static readonly Dictionary<string, float> ColumnLeasts = [];

    public static void TextColumn(string label, float widest, ImGuiTableColumnFlags flags = ImGuiTableColumnFlags.None, float least = 0f)
    {
        ImGui.TableSetupColumn(label, flags | ImGuiTableColumnFlags.WidthFixed, MathF.Max(widest, HeaderWidth(label)));
        if (least > 0f) ColumnLeasts[label] = least;
    }

    public static float HeaderWidth(string label) => TextWidth(label) is var text and > 0f ? text + SortRoom : 0f;

    public static void ControlColumn(string label, float width, bool stretch = false, float weight = 0f, ImGuiTableColumnFlags flags = ImGuiTableColumnFlags.None)
    {
        ImGui.TableSetupColumn(label, flags | (stretch ? ImGuiTableColumnFlags.WidthStretch : ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize),
                               stretch ? weight : MathF.Max(width, HeaderWidth(label)));
        if (stretch) ColumnLeasts[label] = width;
    }

    // Hexa's ImGuiTableColumn is shorter than ImGui's own, so the columns are stepped through by the native size.
    private static unsafe ImGuiTableColumnPtr TableColumn(ImGuiTablePtr table, int column)
    {
        long size = ((byte*)table.Columns.DataEnd - (byte*)table.Columns.Data) / table.ColumnsCount;
        return new ImGuiTableColumnPtr((ImGuiTableColumn*)((byte*)table.Columns.Data + column * size));
    }

    public static void HeadersRow(string? sort = null)
    {
        var table = ImGuiP.GetCurrentTable();
        int count = table.ColumnsCount;
        Span<float> least = stackalloc float[count];
        float room = table.WorkRect.Max.X - table.WorkRect.Min.X - table.OuterPaddingX * 2f - (table.CellSpacingX1 + table.CellSpacingX2) * (count - 1) -
                     table.CellPaddingX * 2f * count, over = -room;
        for (int i = 0; i < count; i++)
        {
            if ((ImGui.TableGetColumnFlags(i) & ImGuiTableColumnFlags.WidthStretch) != 0)
                least[i] = MathF.Ceiling(MathF.Max(ColumnLeasts.Count > 0 ? ColumnLeasts.GetValueOrDefault(ImGui.TableGetColumnNameS(i)) : 0f, table.MinColumnWidth));
            over += least[i] > 0f ? least[i] : MathF.Max(TableColumn(table, i).WidthRequest, 0f);
        }
        foreach (bool toLeast in (ReadOnlySpan<bool>)[true, false])
            for (int i = count - 1; i >= 0 && over > 0f; i--)
            {
                if (least[i] > 0f || (ImGui.TableGetColumnFlags(i) & ImGuiTableColumnFlags.NoResize) != 0) continue;
                var column = TableColumn(table, i);
                float floor = toLeast && ColumnLeasts.Count > 0 ? ColumnLeasts.GetValueOrDefault(ImGui.TableGetColumnNameS(i)) : 0f;
                float cut = MathF.Min(over, column.WidthRequest - MathF.Max(floor, table.MinColumnWidth));
                if (cut <= 0f) continue;
                column.WidthRequest -= cut;
                over -= cut;
            }
        ColumnLeasts.Clear();
        for (int i = 0; i < count; i++)
            if (least[i] == 0f) room -= MathF.Max(TableColumn(table, i).WidthRequest, 0f);
        Hold(table, least, room);
        Span<float> kept = stackalloc float[count * 2];
        bool pinned = Pin(table, least, room, kept);
        Headers(table, sort);
        if (pinned) Unpin(table, least, kept);
    }

    public static Dictionary<string, (string Column, bool Down)> Sorts { get; set; } = [];

    public static readonly StringComparer Natural = StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.NumericOrdering | CompareOptions.IgnoreCase);

    public static Comparison<int> ByText(int count, Func<int, string> text)
    {
        var texts = new string[count];
        for (int i = 0; i < count; i++) texts[i] = text(i);
        return (a, b) => Natural.Compare(texts[a], texts[b]);
    }

    private sealed class Order
    {
        public string? Clicked;
        public (string Column, bool Down)? By;
        public bool Waiting;
        public object? Built, Shown;
        public readonly HashSet<string> Columns = [];
    }

    private static readonly Dictionary<string, Order> Orders = [];

    public static void HeadersRow<T>(string sort, List<T> rows, bool fresh, Func<string, Comparison<T>?> compare)
    {
        HeadersRow(sort);
        var order = Orders[sort];
        var by = Sorts.TryGetValue(sort, out var wanted) && order.Columns.Contains(wanted.Column) ? wanted : ((string Column, bool Down)?)null;
        if (order.Built is not List<T> built || order.Shown is not List<T> shown)
        {
            (order.Built, order.Shown) = (built = [], shown = []);
            fresh = true;
        }
        bool editing = ImGui.IsAnyItemActive();
        fresh |= !rows.SequenceEqual(shown);
        if (fresh)
        {
            built.Clear();
            built.AddRange(rows);
            if (by != null && by == order.By && editing && rows.Count == shown.Count && new HashSet<T>(shown).SetEquals(rows))
            {
                rows.Clear();
                rows.AddRange(shown);
                order.Waiting = true;
                return;
            }
        }
        else if (by == order.By && (!order.Waiting || editing)) return;
        (order.By, order.Waiting) = (by, false);
        rows.Clear();
        rows.AddRange(built);
        if (by is { } sorted && compare(sorted.Column) is { } compared) Stable(rows, compared, sorted.Down);
        shown.Clear();
        shown.AddRange(rows);
    }

    public static List<int> Sorted(string sort, int count, Func<string, Comparison<int>?> compare)
    {
        var rows = new List<int>(count);
        for (int i = 0; i < count; i++) rows.Add(i);
        if (Sorts.TryGetValue(sort, out var by) && compare(by.Column) is { } compared) Stable(rows, compared, by.Down);
        return rows;
    }

    private static void Stable<T>(List<T> rows, Comparison<T> compare, bool down)
    {
        var placed = new (T Row, int At)[rows.Count];
        for (int i = 0; i < placed.Length; i++) placed[i] = (rows[i], i);
        Array.Sort(placed, (a, b) => compare(a.Row, b.Row) is var c and not 0 ? down ? -c : c : a.At.CompareTo(b.At));
        for (int i = 0; i < placed.Length; i++) rows[i] = placed[i].Row;
    }

    private static void Headers(ImGuiTablePtr table, string? sort)
    {
        var order = sort == null ? null : Orders.TryGetValue(sort, out var kept) ? kept : Orders[sort] = new Order();
        if (order?.Clicked is { } clicked)
        {
            order.Clicked = null;
            if (!Sorts.TryGetValue(sort!, out var now) || now.Column != clicked) Sorts[sort!] = (clicked, false);
            else if (!now.Down) Sorts[sort!] = (clicked, true);
            else Sorts.Remove(sort!);
        }
        order?.Columns.Clear();
        var by = sort != null && Sorts.TryGetValue(sort, out var chosen) ? chosen : default;
        float height = ImGuiP.TableGetHeaderRowHeight(), room = SortRoom;
        ImGui.TableNextRow(ImGuiTableRowFlags.Headers, height);
        float top = ImGui.GetCursorScreenPos().Y;
        uint plain = ImGui.GetColorU32(ImGuiCol.TableHeaderBg);
        int count = table.ColumnsCount;
        for (int i = 0; i < count; i++)
        {
            if (!ImGui.TableSetColumnIndex(i)) continue;
            var flags = ImGui.TableGetColumnFlags(i);
            string label = (flags & ImGuiTableColumnFlags.NoHeaderLabel) != 0 ? "" : ImGui.TableGetColumnNameS(i);
            ImGui.PushID(i);
            if (order == null || (flags & ImGuiTableColumnFlags.NoSort) != 0 || TextWidth(label) == 0f)
            {
                ImGui.PushStyleColor(ImGuiCol.HeaderHovered, plain);
                ImGui.PushStyleColor(ImGuiCol.HeaderActive, plain);
                ImGui.TableHeader(label);
                ImGui.PopStyleColor(2);
                ImGui.PopID();
                continue;
            }
            float x = ImGui.GetCursorScreenPos().X;
            string shown = Fit(label, ImGui.GetContentRegionAvail().X - (by.Column == label ? room : 0f));
            ImGui.TableHeader(Id(shown, "###", label));
            var column = TableColumn(table, i);
            column.ContentMaxXHeadersIdeal = MathF.Max(column.ContentMaxXHeadersIdeal, x + TextWidth(label) + room);
            var source = ImGui.GetCurrentContext().ActiveIdSource;
            if (ImGui.IsItemDeactivated() && source == ImGuiInputSource.Mouse && MouseOver() || ImGui.IsItemActivated() && source != ImGuiInputSource.Mouse)
                order.Clicked = label;
            if (!ReferenceEquals(shown, label) && MouseOver()) WrappedTooltip(label);
            order.Columns.Add(label);
            if (by.Column == label) SortArrow(by.Down);
            ImGui.PopID();
        }
        if (ImGui.IsMouseReleased(ImGuiMouseButton.Right) && ImGui.TableGetHoveredColumn() == count && ImGui.GetMousePos().Y is var y && y >= top && y < top + height)
            ImGuiP.TableOpenContextMenu(count);
    }

    private static int ArrowSide => (int)MathF.Round(ImGui.GetFontSize() * 0.25f) * 2 + 1;

    private static float SortRoom => ImGui.GetStyle().ItemInnerSpacing.X + ArrowSide;

    private static void SortArrow(bool down)
    {
        Vector2 min = ImGui.GetItemRectMin(), max = ImGui.GetItemRectMax();
        int side = ArrowSide, rows = side / 2 + 1;
        float left = Whole(max.X - ImGui.GetStyle().CellPadding.X) - side, top = Whole((min.Y + max.Y - rows) * 0.5f);
        var draw = ImGui.GetWindowDrawList();
        uint color = ImGui.GetColorU32(ImGuiCol.Text);
        for (int row = 0; row < rows; row++)
        {
            int inset = down ? row : rows - 1 - row;
            draw.AddRectFilled(new Vector2(left + inset, top + row), new Vector2(left + side - inset, top + row + 1), color);
        }
    }

    private static void Hold(ImGuiTablePtr table, ReadOnlySpan<float> least, float room)
    {
        int count = least.Length, dragged = -1;
        uint active = ImGuiP.GetActiveID();
        float total = 0f;
        for (int i = 0; i < count; i++)
        {
            if (least[i] == 0f) continue;
            var column = TableColumn(table, i);
            if ((ImGui.TableGetColumnFlags(i) & ImGuiTableColumnFlags.NoResize) != 0 && column.StretchWeight > 0f)
                column.InitStretchWeightOrWidth = column.StretchWeight;
            total += column.StretchWeight > 0f ? column.StretchWeight : column.InitStretchWeightOrWidth;
            if (active != 0 && active == ImGuiP.TableGetColumnResizeID(table, i, 0)) dragged = i;
        }
        int next = dragged + 1;
        while (next < count && (ImGui.TableGetColumnFlags(next) & ImGuiTableColumnFlags.IsEnabled) == 0) next++;
        if (dragged < 0 || next >= count || least[next] == 0f || room <= 0f) return;
        var (left, right) = (TableColumn(table, dragged), TableColumn(table, next));
        float pair = left.StretchWeight + right.StretchWeight, unit = total / room, leftLeast = least[dragged] * unit, rightLeast = least[next] * unit;
        if (left.StretchWeight <= 0f || right.StretchWeight <= 0f || pair < leftLeast + rightLeast) return;
        right.StretchWeight = Math.Clamp(right.StretchWeight, rightLeast, pair - leftLeast);
        left.StretchWeight = pair - right.StretchWeight;
        foreach (var column in (ReadOnlySpan<ImGuiTableColumnPtr>)[left, right])
            if ((column.Flags & ImGuiTableColumnFlags.NoResize) != 0) column.InitStretchWeightOrWidth = column.StretchWeight;
    }

    private static bool Pin(ImGuiTablePtr table, ReadOnlySpan<float> least, float room, Span<float> kept)
    {
        int count = least.Length;
        Span<float> weight = stackalloc float[count];
        Span<bool> held = stackalloc bool[count];
        float total = 0f;
        for (int i = 0; i < count; i++)
        {
            if (least[i] == 0f) continue;
            var column = TableColumn(table, i);
            bool own = column.StretchWeight > 0f && (ImGui.TableGetColumnFlags(i) & ImGuiTableColumnFlags.NoResize) == 0;
            total += weight[i] = own ? column.StretchWeight : column.InitStretchWeightOrWidth > 0f ? column.InitStretchWeightOrWidth : 1f;
        }
        float free = room, loose = total;
        bool any = false;
        for (bool again = true; again && loose > 0f;)
        {
            again = false;
            for (int i = 0; i < count; i++)
                if (least[i] > 0f && !held[i] && free * weight[i] / loose < least[i])
                {
                    (held[i], again, any) = (true, true, true);
                    (free, loose) = (free - least[i], loose - weight[i]);
                }
        }
        if (!any) return false;
        float shared = 0f;
        for (int i = 0; i < count; i++)
            if (least[i] > 0f) shared += weight[i] = held[i] ? least[i] : MathF.Max(free, 0f) * weight[i] / loose;
        for (int i = 0; i < count; i++)
        {
            if (least[i] == 0f) continue;
            var column = TableColumn(table, i);
            (kept[i * 2], kept[i * 2 + 1]) = (column.StretchWeight, column.InitStretchWeightOrWidth);
            column.StretchWeight = column.InitStretchWeightOrWidth = MathF.Max(weight[i] * total / shared, 1e-3f);
        }
        return true;
    }

    private static void Unpin(ImGuiTablePtr table, ReadOnlySpan<float> least, ReadOnlySpan<float> kept)
    {
        for (int i = 0; i < least.Length; i++)
        {
            if (least[i] == 0f) continue;
            var column = TableColumn(table, i);
            (column.StretchWeight, column.InitStretchWeightOrWidth) = (kept[i * 2], kept[i * 2 + 1]);
        }
    }

    public static float TextWidth(string label) => ImGui.CalcTextSize(label, true).X;

    public static float LabelWidth(params ReadOnlySpan<string> labels)
    {
        float widest = 0f;
        foreach (string label in labels)
            widest = MathF.Max(widest, ImGui.CalcTextSize(label).X);
        return widest + ImGui.GetStyle().ItemSpacing.X;
    }

    public static void FieldRow(string label, float labelWidth)
    {
        FormLabel(label, labelWidth);
        ImGui.SetNextItemWidth(FillBeforeMarker);
    }

    public static void FormLabel(string text, float labelWidth)
    {
        float x0 = ImGui.GetCursorPosX();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(text);
        ImGui.SameLine(0, 0);
        ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX() + ImGui.GetStyle().ItemSpacing.X, x0 + labelWidth));
    }

    public static float ButtonWidth(string label) => TextWidth(label) + ImGui.GetStyle().FramePadding.X * 2f;

    public static void BeginRowChild(string id, ImGuiWindowFlags flags = ImGuiWindowFlags.None, float width = 0f, float height = 0f,
                                     ImGuiChildFlags child = ImGuiChildFlags.None)
    {
        var spacing = ImGui.GetStyle().ItemSpacing;
        float margin = MathF.Ceiling(spacing.X * 0.5f);
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() - margin);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(margin, height > 0f ? MathF.Floor(spacing.Y * 0.5f) : 0f));
        ImGui.BeginChild(id, new Vector2(width > 0f ? width + margin : ImGui.GetContentRegionAvail().X + margin, height), child | ImGuiChildFlags.AlwaysUseWindowPadding, flags);
        ImGui.PopStyleVar();
    }

    public static float Splitter(string id, Vector2 size, bool sideBySide, bool wholeLine)
    {
        ImGui.PushItemFlag(ImGuiItemFlags.NoTabStop, true);
        ImGui.InvisibleButton(id, size, ImGuiButtonFlags.EnableNav);
        ImGui.PopItemFlag();
        bool hovered = ImGui.IsItemHovered(), active = ImGui.IsItemActive();
        float moved = 0f;
        if (active && ImGui.IsMouseDown(ImGuiMouseButton.Left)) moved = sideBySide ? ImGui.GetIO().MouseDelta.X : ImGui.GetIO().MouseDelta.Y;
        if (ImGui.IsItemFocused())
        {
            var context = ImGui.GetCurrentContext();
            var dir = context.NavMoveDir;
            if (dir == (sideBySide ? ImGuiDir.Left : ImGuiDir.Up) || dir == (sideBySide ? ImGuiDir.Right : ImGuiDir.Down))
            {
                float step = ImGui.GetTextLineHeightWithSpacing();
                moved = dir is ImGuiDir.Left or ImGuiDir.Up ? -step : step;
                ImGuiP.NavMoveRequestCancel();
            }
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.NoNavOverride) || active)
            ImGui.SetMouseCursor(sideBySide ? ImGuiMouseCursor.ResizeEw : ImGuiMouseCursor.ResizeNs);
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        uint color = ImGui.GetColorU32(active || hovered ? ImGuiCol.SeparatorActive : ImGuiCol.Separator);
        if (sideBySide)
        {
            float x = (min.X + max.X) * 0.5f;
            if (wholeLine) x = MathF.Round(x);
            ImGui.GetWindowDrawList().AddVLine(x - 1f, min.Y, max.Y, color, 2f);
        }
        else
        {
            float y = (min.Y + max.Y) * 0.5f;
            if (wholeLine) y = MathF.Round(y);
            ImGui.GetWindowDrawList().AddHLine(y - 1f, min.X, max.X, color, 2f);
        }
        return moved;
    }

    public static bool ShowHelp { get; set; } = true;

    public static float HelpMarkerWidth => ShowHelp
        ? ImGui.CalcTextSize("(?)").X + ImGui.GetStyle().ItemInnerSpacing.X
        : 0f;


    public static void HelpMarker(string desc)
    {
        if (!ShowHelp) return;
        var style = ImGui.GetStyle();
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        ImGui.PushID(unchecked(desc.GetHashCode() ^ (int)ImGui.GetItemID()));
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(0f, style.FramePadding.Y));
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 0f);
        ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));
        ImGui.PushStyleColor(ImGuiCol.Button, 0u);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, 0u);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, 0u);
        ImGui.PushItemFlag(ImGuiItemFlags.NoTabStop, true);
        ImGui.Button("(?)");
        ImGui.PopItemFlag();
        ImGui.PopStyleColor(4);
        ImGui.PopStyleVar(2);
        ImGui.PopID();
        if (ImGui.IsItemHovered()) WrappedTooltip(desc);
    }


    public static bool HelpHovered(ImGuiHoveredFlags flags = ImGuiHoveredFlags.None) =>
        ShowHelp && ImGui.IsItemHovered(flags | ImGuiHoveredFlags.ForTooltip);


    public static void HelpLine(string text)
    {
        if (!ShowHelp) return;
        ImGui.PushStyleColor(ImGuiCol.Text, Gray);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
    }


    // In font sizes, since Theme scales the font with the display. Wide enough that ImGui's breaks after a period
    // don't split numbers like -0.1.
    private const float TooltipWrapFontSizes = 25f;

    public static bool BeginPanel(string name)
    {
        bool open = ImGui.Begin(name, ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoSavedSettings |
            ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.AlwaysAutoResize);
        ImGuiP.BringWindowToDisplayFront(ImGuiP.GetCurrentWindow());
        return open;
    }

    public static void WrappedTooltip(string desc)
    {
        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * TooltipWrapFontSizes);
        ImGui.TextUnformatted(desc);
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }


    private static readonly Vector4 CardBg = new(28f / 255f, 31f / 255f, 38f / 255f, 1f);

    private static readonly Dictionary<string, float> CardContentHeights = [];
    private static readonly Stack<string> OpenCards = new();

    public static float CardHeight(string id) => CardContentHeights.GetValueOrDefault(id);

    public static void BeginCard(string id, float width, string title, float height = 0f, bool set = false)
    {
        OpenCard(id, width, title, height, set);
        EndCardTitle();
    }

    public static bool BeginCard(string id, float width, string title, string button, Glyph glyph, bool enabled)
    {
        BeginCardTitle(id, width, title, Glyphs.Width(button, glyph, name: false));
        ImGui.BeginDisabled(!enabled);
        bool pressed = Glyphs.Button(button, glyph, name: false, small: true);
        ImGui.EndDisabled();
        EndCardTitle();
        return pressed;
    }

    public static void BeginCardTitle(string id, float width, string title, float right)
    {
        OpenCard(id, width, title, 0f, false);
        ImGui.SameLine();
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, ImGui.GetContentRegionAvail().X - right));
    }

    public static void EndCardTitle()
    {
        ImGui.Separator();
        ImGui.Spacing();
    }

    private static void OpenCard(string id, float width, string title, float height, bool set)
    {
        if (height > 0f && !set && CardContentHeights.TryGetValue(id, out float needed))
            height = MathF.Max(height, needed);

        ImGui.PushStyleColor(ImGuiCol.ChildBg, CardBg);
        var flags = ImGuiChildFlags.Borders | ImGuiChildFlags.AlwaysUseWindowPadding;
        if (height <= 0f) flags |= ImGuiChildFlags.AutoResizeY;
        ImGui.BeginChild(id, new Vector2(width, height), flags, set ? ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse : ImGuiWindowFlags.None);
        OpenCards.Push(id);
        ImGui.PushStyleColor(ImGuiCol.Text, Theme.Accent);
        ImGui.TextUnformatted(title);
        ImGui.PopStyleColor();
    }

    public static void EndCard()
    {

        if (OpenCards.Count > 0)
            CardContentHeights[OpenCards.Pop()] = ImGui.GetCursorPosY() + ImGui.GetStyle().WindowPadding.Y;
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }


    public static bool Input(string label, ref string value, int maxBytes, ImGuiInputTextFlags flags = ImGuiInputTextFlags.None)
    {
        value ??= "";
        return ImGui.InputText(label, ref value, (nuint)maxBytes, flags);
    }


    public static Dictionary<string, (float W, float H)> DialogSizes { get; set; } = [];

    public static bool BeginResizable(string title, string name, Vector2 first, Vector2 least, Dictionary<string, (float W, float H)>? sizes = null)
    {
        sizes ??= DialogSizes;
        var size = PlaceResizable(name, first, least, sizes);
        if (!ImGui.BeginPopupModal(title)) return false;
        KeepSize(name, size, sizes);
        return true;
    }

    public static bool BeginResizable(string title, string name, Vector2 first, Vector2 least, Dictionary<string, (float W, float H)> sizes, ref bool open)
    {
        var size = PlaceResizable(name, first, least, sizes);
        if (!ImGui.BeginPopupModal(title, ref open)) return false;
        KeepSize(name, size, sizes);
        return true;
    }

    private static Vector2 PlaceResizable(string name, Vector2 first, Vector2 least, Dictionary<string, (float W, float H)> sizes)
    {
        var viewport = ImGui.GetMainViewport();
        var most = Vector2.Max(viewport.WorkSize, least);
        var size = Vector2.Clamp(sizes.TryGetValue(name, out var kept) ? new Vector2(kept.W, kept.H) : first, least, most);
        ImGui.SetNextWindowPos(viewport.WorkPos + viewport.WorkSize * 0.5f, ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));
        ImGui.SetNextWindowSize(size, ImGuiCond.Appearing);
        ImGui.SetNextWindowSizeConstraints(least, most);
        return size;
    }

    private static void KeepSize(string name, Vector2 size, Dictionary<string, (float W, float H)> sizes)
    {
        var now = ImGui.GetWindowSize();
        if (now != size) sizes[name] = (now.X, now.Y);
    }

    private static readonly Dictionary<string, Vector2> Held = [];

    public static bool BeginGrowing(string title, string name, out Vector2 grown)
    {
        grown = Vector2.Zero;
        bool known = Held.TryGetValue(name, out var held);
        if (!BeginResizable(title, name, Vector2.Zero, known ? DialogAround(held) : Vector2.Zero)) return false;
        if (known) grown = Vector2.Max(Vector2.Zero, ImGui.GetContentRegionAvail() - held);
        ImGui.BeginGroup();
        return true;
    }

    public static void EndGrowing(string name, Vector2 grown)
    {
        ImGui.EndGroup();
        Held[name] = ImGui.GetItemRectSize() - grown;
    }

    public static Vector2 DialogAround(Vector2 inside) => inside + ImGui.GetStyle().WindowPadding * 2f + new Vector2(0f, ImGui.GetFrameHeight());

    private static readonly Dictionary<uint, int> DialogOpenedAt = [];

    public static bool BeginDialog(string title)
    {
        var viewport = ImGui.GetMainViewport();
        uint id = ImGui.GetID(title);
        int frame = ImGui.GetFrameCount();
        bool settling = DialogOpenedAt.TryGetValue(id, out int openedAt) && frame - openedAt <= 1;
        ImGui.SetNextWindowPos(viewport.WorkPos + viewport.WorkSize * 0.5f, settling ? ImGuiCond.Always : ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));
        if (!ImGui.BeginPopupModal(title, ImGuiWindowFlags.AlwaysAutoResize))
        {
            DialogOpenedAt.Remove(id);
            return false;
        }
        if (ImGui.IsWindowAppearing()) DialogOpenedAt[id] = frame;
        return true;
    }

    public static Vector2 DialogButton => new(Em(6f), 0f);

    private const int MostListed = 12;

    public static void DialogList(IReadOnlyList<string> names)
    {
        ImGui.Indent();
        NameLines(names);
        ImGui.Unindent();
    }

    public static void NameLines(IReadOnlyList<string> names)
    {
        for (int i = 0; i < Math.Min(names.Count, MostListed); i++) ImGui.TextUnformatted(names[i]);
        if (names.Count > MostListed) ImGui.TextUnformatted($"and {names.Count - MostListed} more");
    }

    public static bool CancelButton()
    {
        if (!ImGui.Button("Cancel", DialogButton) && !EscapePressed()) return false;
        ImGui.CloseCurrentPopup();
        return true;
    }

    public static bool InputHint(string label, string hint, ref string value, int maxBytes, ImGuiInputTextFlags flags = ImGuiInputTextFlags.None)
    {
        value ??= "";
        return ImGui.InputTextWithHint(label, hint, ref value, (nuint)maxBytes, flags);
    }

    public const ImGuiFocusedFlags InDialog = ImGuiFocusedFlags.RootAndChildWindows | ImGuiFocusedFlags.NoPopupHierarchy;

    public static void StartTyping(string label)
    {
        ImGuiP.ActivateItemByID(ImGui.GetID(label));
        ImGui.GetCurrentContext().NavNextActivateFlags = ImGuiActivateFlags.PreferInput;
    }

    public static bool FilterBox(string label, string hint, ref string value)
    {
        if (ImGui.IsKeyChordPressed((int)(ImGuiKey.ModCtrl | ImGuiKey.F)) && ImGui.IsWindowFocused(InDialog)) StartTyping(label);
        return InputHint(label, hint, ref value, 128);
    }

    public static bool EscapePressed()
    {
        int frame = ImGui.GetFrameCount();
        if (_keyboardFrame != frame) (_keyboardWas, _keyboardNow, _keyboardFrame) = (_keyboardNow, KeyboardRoot(), frame);
        if (_escapeTaken == frame || !ImGui.IsKeyPressed(ImGuiKey.Escape, false) ||
            !ImGui.IsWindowFocused(ImGuiFocusedFlags.ChildWindows | ImGuiFocusedFlags.NoPopupHierarchy) ||
            _keyboardWas != ImGuiP.GetCurrentWindow().RootWindow.ID)
            return false;
        _escapeTaken = frame;
        return true;
    }

    private static int _escapeTaken = -1;
    private static int _keyboardFrame = -1;
    private static uint _keyboardWas, _keyboardNow;

    private static uint KeyboardRoot()
    {
        var window = ImGui.GetCurrentContext().NavWindow;
        return window.IsNull ? 0 : window.RootWindowForNav.ID;
    }

    public static bool EnterPressed() => ImGui.IsItemDeactivated() && EnterKey();

    public static bool EnterKey() => ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false);

    public static bool EnterInBox()
    {
        if (!EnterKey()) return false;
        var context = ImGui.GetCurrentContext();
        uint box = context.ActiveIdPreviousFrame;
        return box != 0 && context.ActiveId != box && context.NavId == box && context.InputTextState.ID == box &&
               ImGui.IsWindowFocused(InDialog);
    }

    // ImGui also activates items on Space and Enter. Canvases that act at the mouse position use this instead of IsItemActivated.
    public static bool MouseActivated() =>
        ImGui.IsItemActivated() && ImGui.GetCurrentContext().ActiveIdSource == ImGuiInputSource.Mouse;

    public static bool MouseActive() =>
        ImGui.IsItemActive() && ImGui.GetCurrentContext().ActiveIdSource == ImGuiInputSource.Mouse;

    public static bool MouseOver(ImGuiHoveredFlags flags = ImGuiHoveredFlags.None) =>
        ImGui.IsItemHovered(flags | ImGuiHoveredFlags.NoNavOverride);

    public static int UndoPressed()
    {
        var io = ImGui.GetIO();
        return !io.KeyCtrl || io.WantTextInput ? 0 : ImGui.IsKeyPressed(ImGuiKey.Y) ? 1 : !ImGui.IsKeyPressed(ImGuiKey.Z) ? 0 : io.KeyShift ? 1 : -1;
    }

    public static bool SavePressed() => ImGui.GetIO() is { KeyCtrl: true, WantTextInput: false } && ImGui.IsKeyPressed(ImGuiKey.S, false) && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup);

    public static bool Inside(Vector2 at, Vector2 min, Vector2 max) => at.X >= min.X && at.Y >= min.Y && at.X < max.X && at.Y < max.Y;

    public static bool EnterOnItem() => EnterKey() && !ImGui.GetIO().WantTextInput && KeyboardOnItem();

    public static bool KeyboardOnItem()
    {
        if (ImGui.IsItemFocused()) return true;
        if (ImGui.GetItemID() != 0 || !KeyboardRect(out var on)) return false;
        return Inside((on.Min + on.Max) * 0.5f, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    }

    private static bool KeyboardRect(out ImRect rect)
    {
        rect = default;
        var context = ImGui.GetCurrentContext();
        var window = ImGuiP.GetCurrentWindow();
        if (context.NavId == 0 || context.NavLayer != ImGuiNavLayer.Main || context.NavWindow != window) return false;
        rect = ImGuiP.WindowRectRelToAbs(window, window.NavRectRel[0]);
        return true;
    }

    public static bool EnterOn(string label)
    {
        if (!EnterKey()) return false;
        var context = ImGui.GetCurrentContext();
        uint id = ImGui.GetID(label);
        if (context.NavId != id || ImGui.GetIO().WantTextInput) return false;
        if (context.NavActivateId == id) context.NavActivateId = 0;
        if (context.NavActivatePressedId == id) context.NavActivatePressedId = 0;
        if (context.NavActivateDownId == id) context.NavActivateDownId = 0;
        return true;
    }

    public static bool MenuKey() =>
        !ImGui.GetIO().WantTextInput &&
        (ImGui.IsKeyPressed(ImGuiKey.Menu, false) || ImGui.IsKeyChordPressed((int)(ImGuiKey.ModShift | ImGuiKey.F10)));

    public static bool MenuKeyOnItem() => MenuKey() && KeyboardOnItem();

    public static bool DeleteOnItem() =>
        ImGui.IsKeyPressed(ImGuiKey.Delete, false) && !ImGui.GetIO().WantTextInput && KeyboardOnItem();


    public static bool SliderInt(string label, ref int value, int min, int max, string format = "%d",
                                 ImGuiSliderFlags flags = ImGuiSliderFlags.None)
    {
        uint id = BeforeTyping(label);
        int before = value;
        bool changed = ImGui.SliderInt(label, ref value, min, max, format, flags);
        if (AfterSlider(id, before) is double back)
        {
            value = (int)back;
            changed = true;
        }
        TypeMenu(id);
        return changed;
    }

    private static uint _typeInto, _pressed;
    private static double _pressedFrom;

    private static uint BeforeTyping(string label)
    {
        uint id = ImGui.GetID(label);
        if (_typeInto == id)
        {
            _typeInto = 0;
            ImGui.SetKeyboardFocusHere();
        }
        return id;
    }

    private static double? AfterSlider(uint id, double before)
    {
        bool twice = ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
        if (ImGui.IsItemActivated() && !twice)
        {
            _pressed = id;
            _pressedFrom = before;
        }
        if (!twice || !ImGui.IsItemHovered()) return null;
        _typeInto = id;
        return _pressed == id ? _pressedFrom : before;
    }

    private static void TypeMenu(uint id)
    {
        if (!ImGui.BeginPopupContextItem()) return;
        if (ImGui.MenuItem("Type in value")) _typeInto = id;
        ImGui.EndPopup();
    }


    public static string FittingHint(params ReadOnlySpan<string> hints) =>
        Fitting(ImGui.CalcItemWidth() - ImGui.GetStyle().FramePadding.X * 2f, hints);

    public static bool FittedCombo(string id, string preview, ImGuiComboFlags flags = ImGuiComboFlags.None)
    {
        string shown = Fit(preview, ImGui.CalcItemWidth() - ImGui.GetFrameHeight() - ImGui.GetStyle().FramePadding.X * 2f);
        if (ImGui.BeginCombo(id, shown, flags)) return true;
        if (!ReferenceEquals(shown, preview) && ImGui.IsItemHovered()) WrappedTooltip(preview);
        return false;
    }

    private const int RowsAboveCurrent = 4;

    public static bool ComboRow(string label, bool current)
    {
        float top = ImGui.GetCursorPosY();
        bool picked = ImGui.Selectable(label, current);
        if (!current || !ImGui.IsWindowAppearing()) return picked;
        ImGui.SetItemDefaultFocus();
        ImGui.SetScrollY(MathF.Max(0f, top - ImGuiP.GetCurrentWindow().WindowPadding.Y - RowsAboveCurrent * ImGui.GetTextLineHeightWithSpacing()));
        return picked;
    }

    public static bool Pick(string id, ref string key, string[] names, string[] keys, float width)
    {
        int current = Math.Max(0, Array.IndexOf(keys, key));
        ImGui.SetNextItemWidth(width);
        if (!ImGui.BeginCombo(id, names[current])) return false;
        bool changed = false;
        for (int i = 0; i < names.Length; i++)
            if (ComboRow(names[i], i == current) && i != current) (key, changed) = (keys[i], true);
        ImGui.EndCombo();
        return changed;
    }

    public static float ComboWidth(string[] names)
    {
        float widest = 0f;
        foreach (string name in names) widest = MathF.Max(widest, TextWidth(name));
        return widest + ImGui.GetStyle().FramePadding.X * 2f + ImGui.GetFrameHeight();
    }

    public static string Fitting(float room, params ReadOnlySpan<string> labels)
    {
        foreach (string label in labels)
            if (TextWidth(label) <= room) return label;
        return labels[^1];
    }


    public static bool PlayButton(string id, bool playing)
    {
        float side = ImGui.GetFrameHeight();
        bool clicked = ImGui.Button(id, new Vector2(side, side));
        Vector2 min = ImGui.GetItemRectMin(), middle = min + new Vector2(side * 0.5f);
        uint color = ImGui.GetColorU32(ImGuiCol.Text);
        float half = MathF.Round(side * 0.2f);
        var dl = ImGui.GetWindowDrawList();
        if (playing) dl.AddRectFilled(middle - new Vector2(half), middle + new Vector2(half), color);
        else dl.AddTriangleFilled(middle + new Vector2(-half, -half * 1.2f), middle + new Vector2(-half, half * 1.2f), middle + new Vector2(half * 1.2f, 0f), color);
        return clicked;
    }

    public static float ClearButtonSize => ImGui.GetFrameHeight();

    // ImGui pins a label larger than the padded box to its top left, so the padding leaves the label just its own room to keep the glyph centred.
    public static bool GlyphButton(string label, float size)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(0f, MathF.Max(0f, (size - ImGui.GetFontSize()) * 0.5f)));
        bool clicked = ImGui.Button(label, new Vector2(size, size));
        ImGui.PopStyleVar();
        return clicked;
    }


    public static bool ClearButton(string clearId, string clearTooltip, ref string value)
    {
        ImGui.BeginDisabled(string.IsNullOrEmpty(value));
        bool clicked = GlyphButton(clearId, ClearButtonSize);
        if (clicked) value = "";
        bool hovered = HelpHovered();
        ImGui.EndDisabled();
        if (hovered) ImGui.SetTooltip(clearTooltip);
        return clicked;
    }


    public static readonly Vector4 Gray = Rgb(170, 170, 170);
    public static readonly Vector4 PrefixGray = Rgb(120, 120, 120);
    public static readonly Vector4 Yellow = Rgb(255, 253, 0);
    public static readonly Vector4 Red = Rgb(255, 60, 60);
    public static readonly Vector4 Green = Rgb(80, 220, 120);

    public static Vector4 Rgb(int r, int g, int b) => new(r / 255f, g / 255f, b / 255f, 1f);
    public static uint Rgba(int r, int g, int b, int a = 255) => (uint)(r | g << 8 | b << 16 | a << 24);

    public static float SwatchSide => MathF.Round(ImGui.GetTextLineHeight()) - 4f;

    public static void Swatch(uint color, bool framed = false)
    {
        float side = SwatchSide, line = framed ? ImGui.GetFrameHeight() : ImGui.GetTextLineHeight();
        ImGui.Dummy(new Vector2(side + 4f, line));
        Vector2 min = Snap(ImGui.GetItemRectMin() + new Vector2(2f, (line - side) * 0.5f));
        ImGui.GetWindowDrawList().AddRectFilled(min, min + new Vector2(side), color);
        ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
    }

    public static void ColoredText(Vector4 color, string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        ImGui.TextUnformatted(text);
        ImGui.PopStyleColor();
    }


    public static void TextFitted(string text, float before = 0f) => ShowFitted(text, ImGui.GetContentRegionAvail().X - before);

    public static void TextSlot(Vector4 color, string text, float width)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        string shown = ShowFitted(text, width);
        ImGui.PopStyleColor();
        ImGui.SameLine(0, 0);
        ImGui.Dummy(new Vector2(MathF.Max(0f, width - ImGui.CalcTextSize(shown).X), 0f));
    }

    private static string ShowFitted(string text, float room)
    {
        string shown = Fit(text, room);
        ImGui.TextUnformatted(shown);
        if (!ReferenceEquals(shown, text) && (ImGui.IsItemHovered() || OnFocusedRow())) WrappedTooltip(text);
        return shown;
    }

    private static bool OnFocusedRow()
    {
        if (!ImGui.GetCurrentContext().NavCursorVisible || !KeyboardRect(out var row)) return false;
        var middle = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;
        return middle.X >= row.Min.X && middle.X < row.Max.X && middle.Y >= row.Min.Y && middle.Y < row.Max.Y;
    }

    public static string Fit(string text, float room)
    {
        if (ImGui.CalcTextSize(text).X <= room) return text;
        var key = (text, (int)room);
        if (!Fitted.TryGetValue(key, out string? shown))
        {
            if (Fitted.Count > 4000) Fitted.Clear();
            Fitted[key] = shown = Shorten(text, room);
        }
        return shown;
    }

    public static void TextFitted(Vector4 color, string text, float before = 0f)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        TextFitted(text, before);
        ImGui.PopStyleColor();
    }

    private static readonly Dictionary<(string Text, int Room), string> Fitted = [];

    private static string Shorten(string text, float room)
    {
        string dots = char.ConvertFromUtf32((int)ImGui.GetFont().EllipsisChar);
        float left = room - ImGui.CalcTextSize(dots).X;
        int low = 0, high = text.Length;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (ImGui.CalcTextSize(text[..middle]).X <= left) low = middle;
            else high = middle - 1;
        }
        if (low > 0 && char.IsHighSurrogate(text[low - 1])) low--;
        return string.Concat(text.AsSpan(0, low).TrimEnd(), dots);
    }


    // ImGui's selectable highlight stops short of a table row's edges, more so in rows a box or button makes taller.
    // framed aligns the label like a box's text, and overlap lets controls drawn later in the row take the mouse.
    public static bool RowSelectable(string label, bool selected = false, bool framed = false, bool overlap = false)
    {
        var style = ImGui.GetStyle();
        if (framed) ImGui.AlignTextToFramePadding();
        float reach = style.CellPadding.Y + (framed ? style.FramePadding.Y : 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(style.ItemSpacing.X, reach * 2f));
        ImGui.PushStyleColor(ImGuiCol.Header, 0u);
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered, 0u);
        ImGui.PushStyleColor(ImGuiCol.HeaderActive, 0u);
        bool clicked = ImGui.Selectable(label, selected,
            ImGuiSelectableFlags.SpanAllColumns | (overlap ? ImGuiSelectableFlags.AllowOverlap : ImGuiSelectableFlags.None));
        ImGui.PopStyleColor(3);
        ImGui.PopStyleVar();
        bool hovered = ImGui.IsItemHovered();
        if (selected || hovered)
            ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1,
                ImGui.GetColorU32(hovered && ImGui.IsItemActive() ? ImGuiCol.HeaderActive : hovered ? ImGuiCol.HeaderHovered : ImGuiCol.Header));
        return clicked;
    }

    public static bool BeginFacts(string id, float name = 0f, float width = 0f)
    {
        if (!ImGui.BeginTable(id, 2, ImGuiTableFlags.SizingFixedFit, new Vector2(width, 0f))) return false;
        ImGui.TableSetupColumn("##name", ImGuiTableColumnFlags.WidthFixed, name);
        ImGui.TableSetupColumn("##value", ImGuiTableColumnFlags.WidthStretch);
        return true;
    }

    public static void FactName(string name, bool framed = false)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        if (framed) ImGui.AlignTextToFramePadding();
        ColoredText(Gray, name);
        ImGui.TableNextColumn();
    }

    public static void Fact(string name, string value)
    {
        FactName(name);
        ImGui.PushTextWrapPos(0f);
        ImGui.TextUnformatted(value);
        ImGui.PopTextWrapPos();
    }

    public static void EndFacts() => ImGui.EndTable();

    private static readonly Dictionary<(string, string, string), string> Ids = [];

    internal static string Id(string head, string id, string tail = "")
    {
        if (!Ids.TryGetValue((head, id, tail), out string? joined)) Ids[(head, id, tail)] = joined = head + id + tail;
        return joined;
    }
}
