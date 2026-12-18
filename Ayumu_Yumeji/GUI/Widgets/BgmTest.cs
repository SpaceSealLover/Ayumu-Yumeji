using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class BgmTest
{
    private const string Title = "BGM test";
    private const string Off = "(OFF)";

    private bool _open;
    private List<string> _names = [];
    private NameList _music = [];
    private readonly ListFilter _filter = new();
    private string _picked = Off;
    private int _fadeIn, _volume = 100, _tempo = 100, _balance = 50, _focused = -1;

    public void Ask() => _open = true;

    public void Draw(Game game, Workspace work)
    {
        bool appearing = _open;
        if (_open)
        {
            _open = false;
            _music = game.FileNames("Music");
            _names = [Off, .. _music];
            _filter.Reset();
            _focused = -1;
            if (!_names.Contains(_picked, StringComparer.OrdinalIgnoreCase)) _picked = Off;
            ImGui.OpenPopup(Title);
        }
        var style = ImGui.GetStyle();
        float line = ImGui.GetTextLineHeight(), frame = ImGui.GetFrameHeight(), gap = style.ItemSpacing.Y, inner = style.ItemInnerSpacing.X;
        float listWidth = Em(20f), side = Em(15f), under = gap * 2f + frame;
        float sideHeight = 4f * (line * 2f + frame + gap * 3f) + frame;
        var least = DialogAround(new Vector2(listWidth + style.ItemSpacing.X + side, sideHeight + under));
        if (!BeginResizable(Title, "bgm_test", least, least, work.Settings.DialogSizes)) return;
        var space = ImGui.GetContentRegionAvail();
        side = MathF.Max(side, (space.X - style.ItemSpacing.X) * 0.4f);
        listWidth = space.X - side - style.ItemSpacing.X;
        float listHeight = space.Y - under;
        bool play = false;

        ImGui.BeginGroup();
        ImGui.SetNextItemWidth(listWidth);
        if (appearing) ImGui.SetKeyboardFocusHere();
        InputHint("##bgm_filter", "Filter by name", ref _filter.Text, 128);
        bool typed = EnterPressed();
        _filter.Apply(_names.Count, i => _names[i]);
        var rows = _filter.Rows;
        if (typed && rows.Count > 0)
        {
            if (!rows.Exists(i => string.Equals(_names[i], _picked, StringComparison.OrdinalIgnoreCase))) _picked = _names[rows[0]];
            play = true;
        }
        ImGui.BeginChild("##bgm_list", new Vector2(listWidth, listHeight - frame - gap), ImGuiChildFlags.Borders | ImGuiChildFlags.NavFlattened);
        if (rows.Count == 0) ColoredText(Gray, "Nothing matches.");
        int jump = TypedRow(rows.Count, row => _names[rows[row]], _focused);
        if (jump >= 0) _picked = _names[rows[jump]];
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(rows.Count, ImGui.GetTextLineHeightWithSpacing());
        if (jump >= 0) clipper.IncludeItemByIndex(jump);
        while (clipper.Step())
            for (int row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
            {
                string name = _names[rows[row]];
                ImGui.PushID(rows[row]);
                if (ImGui.Selectable("##row", string.Equals(name, _picked, StringComparison.OrdinalIgnoreCase), ImGuiSelectableFlags.AllowDoubleClick))
                {
                    _picked = name;
                    play |= ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
                }
                if (row == jump) FocusRow();
                if (ImGui.IsItemFocused()) _focused = row;
                if (EnterOnItem()) play = true;
                ImGui.SameLine(0, 0);
                TextFitted(_music.Label(name));
                ImGui.PopID();
            }
        clipper.End();
        clipper.Destroy();
        ImGui.EndChild();
        ImGui.EndGroup();

        ImGui.SameLine();
        ImGui.BeginGroup();
        Slider("Fadein time", "##bgm_fadein", ref _fadeIn, 0, 10, 5, "%d sec", "None", "5 sec", "10 sec", side);
        Slider("Volume", "##bgm_volume", ref _volume, 0, 100, 50, "%d%%", "0%", "50%", "100%", side);
        Slider("Tempo", "##bgm_tempo", ref _tempo, PlayerLimits.LeastTempo, PlayerLimits.MostTempo, 100, "%d%%", $"{PlayerLimits.LeastTempo}%", "100%", $"{PlayerLimits.MostTempo}%", side);
        Slider("Balance", "##bgm_balance", ref _balance, 0, 100, 50, "%d", "Left", "Center", "Right", side);
        var button = new Vector2((side - OptionRow.ControlWidth("Loop", null) - inner * 2f) * 0.5f, 0f);
        play |= Glyphs.Button("Play", Glyph.Play, width: button.X);
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(!work.Sounds.Playing);
        if (ImGui.Button("Stop", button)) work.Sounds.Stop();
        ImGui.EndDisabled();
        ImGui.SameLine(0, inner);
        if (ImGui.Checkbox("Loop", ref work.Settings.LoopMusic) && work.IsPlaying("Music", _picked)) work.Sounds.SetLoop(work.Settings.LoopMusic);
        if (HelpHovered()) WrappedTooltip("Keeps playing music over and over until you press Stop.");
        ImGui.EndGroup();
        if (play) work.PlaySound("Music", _picked, _volume, _tempo, _balance, _fadeIn);

        ImGui.Spacing();
        if (ImGui.Button("Close", DialogButton) || EscapePressed()) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    private const float GrabPadding = 2f;

    private static void Slider(string name, string id, ref int value, int least, int most, int mark, string format, string low, string middle, string high, float width)
    {
        ImGui.TextUnformatted(name);
        ImGui.SetNextItemWidth(width);
        if (SliderInt(id, ref value, least, most, format)) value = Math.Clamp(value, least, most);
        float left = ImGui.GetCursorPosX(), track = width - GrabPadding * 2f, grab = MathF.Max(track / (most - least + 1), ImGui.GetStyle().GrabMinSize);
        ColoredText(Gray, low);
        ImGui.SameLine(0, 0);
        ImGui.SetCursorPosX(left + MathF.Floor(GrabPadding + grab * 0.5f + (track - grab) * (mark - least) / (most - least) - TextWidth(middle) * 0.5f));
        ColoredText(Gray, middle);
        ImGui.SameLine(0, 0);
        ImGui.SetCursorPosX(left + width - TextWidth(high));
        ColoredText(Gray, high);
    }
}
