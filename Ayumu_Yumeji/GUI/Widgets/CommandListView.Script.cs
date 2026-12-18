using System.Numerics;
using System.Text;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class CommandListView
{
    private const string ReplaceTitle = "Replace";
    private static readonly string[] ReplaceNames = ["Text", "Switches", "Variables", "Pictures", "Labels", "Actors", "Events"];
    private static readonly string[] ReplaceKeys = ["text", "switches", "variables", "pictures", "labels", "actors", "events"];

    private readonly ScriptBox _box = new();
    private readonly ScriptReport _report = new();
    private bool _asText;
    private string _script = "", _written = "", _replaceProblem = "";
    private string? _reportFor;
    private EventCommand[]? _scriptOf, _applied, _replacedWith;

    private enum ReplaceTarget { Script, Commands, Memo }

    private ReplaceTarget _replaceIn;
    private readonly HashSet<int> _replaceLines = [];
    private bool _openReplace;

    private void AskReplace(ReplaceTarget target)
    {
        (_replaceIn, _replaceProblem) = (target, "");
        _replaceLines.Clear();
        if (target == ReplaceTarget.Commands)
            foreach (int head in Tops())
                for (int line = head; line < CommandEdit.End(_commands, head); line++) _replaceLines.Add(line);
        ImGui.OpenPopup(ReplaceTitle);
    }

    private void DrawAsText(string id, Workspace work, Game game, int mapId, bool editable, float height)
    {
        var style = ImGui.GetStyle();
        if (!ReferenceEquals(_scriptOf, _commands))
        {
            if (_applied == null || !Same(_applied, _commands)) Reload(game.Encoding);
            (_scriptOf, _applied) = (_commands, null);
        }
        if (_report.Any && !ReferenceEquals(_reportFor, _script)) _report.Clear();

        float gap = style.ItemSpacing.X, pad = style.FramePadding.X * 2f;
        Span<float> widths = [TextWidth("Replace...") + pad, Glyphs.Width("Revert", Glyph.Revert), TextWidth("Apply") + pad];
        int rows = OptionRow.Lines(widths, gap);
        float report = _report.Any ? _report.Height(ImGui.GetContentRegionAvail().X) + style.ItemSpacing.Y : 0f;
        float total = height > 0f ? height : ImGui.GetContentRegionAvail().Y;
        float tall = MathF.Max(ImGui.GetFrameHeightWithSpacing() * 3f, total - rows * ImGui.GetFrameHeightWithSpacing() - report);
        bool is2003 = game.Runtime.Commands2003;
        _box.Draw(id, ref _script, new Vector2(0f, tall), !editable, _report.Marks, line => CommandScript.Help(line, is2003, game.Database));

        ImGui.PushID(id);
        var row = new OptionRow(gap);
        bool one = Begin(ref row, rows, widths);
        ImGui.BeginDisabled(!editable);
        Step(ref row, one, widths[0], first: true);
        if (ImGui.Button("Replace...")) AskReplace(ReplaceTarget.Script);
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("Changes text, or one kind of number such as variables, all through the text.");
        ImGui.EndDisabled();
        Step(ref row, one, widths[1], first: false);
        ImGui.BeginDisabled(_script == _written);
        if (Glyphs.Button("Revert", Glyph.Revert)) Reload(game.Encoding);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("Puts back the TKcode of the commands as they are now.");
        Step(ref row, one, widths[2], first: false);
        ImGui.BeginDisabled(!editable);
        if (Theme.PrimaryButton("Apply")) Apply(work, game, mapId);
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip("Replaces the commands with what the text says, and lists anything it had to fix or leave out.");
        ImGui.EndDisabled();

        if (_report.Any) _report.Draw(report - style.ItemSpacing.Y, _box);
        DrawReplace(work.Settings, game);
        ImGui.PopID();
    }

    private static bool Begin(ref OptionRow row, int rows, ReadOnlySpan<float> widths)
    {
        if (rows > 1) return false;
        float all = ImGui.GetStyle().ItemSpacing.X * (widths.Length - 1);
        foreach (float width in widths) all += width;
        row.Right(all);
        return true;
    }

    private static void Step(ref OptionRow row, bool one, float width, bool first)
    {
        if (!one) row.Place(width);
        else if (!first) ImGui.SameLine(0, ImGui.GetStyle().ItemSpacing.X);
    }

    private void Reload(Encoding encoding)
    {
        string written = CommandScript.Write(_commands, encoding);
        _script = _written = written.EndsWith('\n') ? written[..^1] : written;
        _report.Clear();
    }

    private static bool Same(EventCommand[] a, EventCommand[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
            if (!a[i].Same(b[i])) return false;
        return true;
    }

    private void Apply(Workspace work, Game game, int mapId)
    {
        var read = CommandScript.Read(_script, game.Encoding);
        _report.Show(read, CommandRules.Check(read.Commands, Rules(work, game, mapId)));
        _reportFor = _script;
        if (_report.Blocks) return;
        _applied = read.Commands;
        Changed?.Invoke(read.Commands);
    }

    private void DrawReplace(AppSettings settings, Game game)
    {
        if (!BeginDialog(ReplaceTitle)) return;
        bool is2003 = game.Runtime.Commands2003;
        float label = LabelWidth("Replace", "Find", "With"), field = Em(16f);
        bool text = settings.ScriptReplace == ReplaceKeys[0];
        FormLabel("Replace", label);
        Pick("##kind", ref settings.ScriptReplace, ReplaceNames, ReplaceKeys, field);
        if (HelpHovered())
            WrappedTooltip((_replaceIn == ReplaceTarget.Commands ? "Text changes the chosen commands' own text, such as messages, choices and file names. " : "Text changes any text as typed. ") +
                           "The others change only that kind of number, wherever a command uses one. " +
                           "Find takes a number, or a small letter such as a for any number, with limits such as 20 < a < 100. With takes a number or a sum with that letter, such as a + 100.");
        FormLabel("Find", label);
        ImGui.SetNextItemWidth(field);
        if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
        InputHint("##find", text ? "" : "21, or 20 < a < 100", ref settings.ScriptFind, 256);
        FormLabel("With", label);
        ImGui.SetNextItemWidth(field);
        bool enter = InputHint("##with", text ? "" : "31, or a + 100", ref settings.ScriptWith, 256, ImGuiInputTextFlags.EnterReturnsTrue);
        if (_replaceProblem.Length > 0)
        {
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + label + ImGui.GetStyle().ItemSpacing.X + field);
            ColoredText(Yellow, _replaceProblem);
            ImGui.PopTextWrapPos();
        }
        ImGui.Spacing();
        var style = ImGui.GetStyle();
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, ImGui.GetContentRegionAvail().X - DialogButton.X * 2f - style.ItemSpacing.X));
        if (Theme.PrimaryButton("Replace", DialogButton) || enter)
        {
            var kind = (ScriptReplace)Math.Max(0, Array.IndexOf(ReplaceKeys, settings.ScriptReplace));
            if (_replaceIn == ReplaceTarget.Commands)
            {
                if (CommandScript.ReplaceIn(_commands, _replaceLines.Contains, kind, settings.ScriptFind, settings.ScriptWith, game.Encoding, is2003, out _replaceProblem) is { } list)
                {
                    _replacedWith = list;
                    Changed?.Invoke(list);
                }
            }
            else
            {
                string replaced = CommandScript.Replace(_replaceIn == ReplaceTarget.Memo ? _memo : _script, kind, settings.ScriptFind, settings.ScriptWith, is2003, out _, out _replaceProblem);
                if (_replaceProblem.Length == 0 && _replaceIn == ReplaceTarget.Memo) _memo = replaced;
                else if (_replaceProblem.Length == 0) _script = replaced;
            }
            if (_replaceProblem.Length == 0) ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        CancelButton();
        ImGui.EndPopup();
    }
}
