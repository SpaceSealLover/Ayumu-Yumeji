using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal sealed class RowKeys
{
    private int _focused = -1, _first = -1, _jump = -1;

    public int Begin(int count, Func<int, string> label, Func<int>? current = null)
    {
        bool appearing = ImGui.IsWindowAppearing();
        _first = appearing && count > 0 && current != null ? current() : -1;
        _jump = Typed(count, label, appearing ? -1 : _focused);
        _focused = -1;
        return _jump;
    }

    public void Jump(int row) => _jump = row;

    public void Include(ImGuiListClipperPtr clipper)
    {
        if (Math.Max(_first, _jump) is >= 0 and int row) clipper.IncludeItemByIndex(row);
    }

    public void Row(int row)
    {
        if (row == _jump)
        {
            ImGuiP.ClearActiveID();
            ImGuiP.SetFocusID(ImGui.GetItemID(), ImGuiP.GetCurrentWindow());
            ImGuiP.ScrollToItem(ImGuiScrollFlags.None);
            ImGui.SetNavCursorVisible(true);
        }
        if (row == _first) ImGui.SetItemDefaultFocus();
        if (ImGui.IsItemFocused()) _focused = row;
    }

    public void Center(int above, float rowHeight)
    {
        if (_first < 0) return;
        float room = ImGui.GetWindowHeight() - ImGuiP.GetCurrentWindow().WindowPadding.Y * 2f + ImGui.GetStyle().ItemSpacing.Y;
        ImGui.SetScrollY(MathF.Max(0f, (above + _first - (int)(room / rowHeight) / 2) * rowHeight));
    }

    private static unsafe int Typed(int count, Func<int, string> label, int from)
    {
        if (count == 0 || ImGui.IsAnyItemActive() || !ImGui.IsWindowFocused(UI.InDialog)) return -1;
        ref var ime = ref ImGui.GetCurrentContext().PlatformImeData;
        (ime.WantVisible, ime.InputPos, ime.InputLineHeight, ime.ViewportId) = (1, ImGui.GetWindowPos(), ImGui.GetTextLineHeight(), ImGui.GetMainViewport().ID);
        var request = ImGuiP.GetTypingSelectRequest(ImGuiTypingSelectFlags.AllowBackspace | ImGuiTypingSelectFlags.AllowSingleCharMode);
        if (request.IsNull) return -1;
        ImGuiP.SetKeyOwner(ImGuiKey.Space, ImGui.GetID("##typed"));
        if (!request.SelectRequest) return -1;
        string typed = Encoding.UTF8.GetString(request.SearchBuffer, request.SearchBufferLen);
        bool digit = char.IsAsciiDigit(typed[0]);
        if (int.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out int number))
            for (int i = 0; i < count; i++)
                if (label(i) is var row && int.TryParse(row.AsSpan(0, NumberLength(row)), NumberStyles.None, CultureInfo.InvariantCulture, out int own) && own == number) return i;
        var text = new List<byte>(count * 16);
        int[] starts = new int[count];
        for (int i = 0; i < count; i++)
        {
            string row = label(i);
            starts[i] = text.Count;
            text.AddRange(Encoding.UTF8.GetBytes(digit ? row : row[NumberLength(row)..].TrimStart(':', ' ')));
            text.Add(0);
        }
        byte[] bytes = [.. text];
        fixed (byte* names = bytes)
        fixed (int* at = starts)
        {
            var read = new Names(names, at);
            var lookup = (delegate*<ImGuiTypingSelectRequest*, int, delegate*<void*, int, byte*>, void*, int, byte*>)(void*)(delegate* unmanaged[Cdecl]<void*, int, byte*>)&NameOf;
            return ImGuiP.TypingSelectFindMatch(request, count, lookup, &read, from);
        }
    }

    private static int NumberLength(string label)
    {
        int digits = label.AsSpan().IndexOfAnyExceptInRange('0', '9');
        if (digits < 0) digits = label.Length;
        return digits >= 4 ? digits : 0;
    }

    private readonly unsafe struct Names(byte* text, int* starts)
    {
        public readonly byte* Text = text;
        public readonly int* Starts = starts;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe byte* NameOf(void* names, int row) => ((Names*)names)->Text + ((Names*)names)->Starts[row];
}
