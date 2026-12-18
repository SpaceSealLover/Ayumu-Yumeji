using System.Numerics;
using System.Text;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class CommandListView
{
    private const string GeneratorTitle = "Add from TKcode", Messages = "Messages", Question = "Messages###question", Saved = "TKcode.txt";
    private const int MostRepeat = 999;
    private static readonly UTF8Encoding Strict = new(false, true);
    private static readonly ScriptBox Memo = new();
    private static string _memo = "", _example = "";
    private static string? _memoFile;
    private static (int First, int Last) _convert;

    private readonly ScriptReport _made = new();
    private CommandListView? _preview;
    private EventCommand[] _generated = [];
    private string? _generatedFrom, _generatedFile;
    private int _generatedRepeat, _generateAt = -1;
    private bool _openGenerator;

    private void AskGenerate(int line)
    {
        if (Changed == null || _locked || _commands.Length == 0) return;
        (_generateAt, _openGenerator, _generatedFrom) = (Math.Clamp(line, 0, _commands.Length - 1), true, null);
    }

    private void DrawGenerator(Workspace work)
    {
        if (_openGenerator)
        {
            _openGenerator = false;
            ImGui.OpenPopup(GeneratorTitle);
            Memo.GoTo(Memo.Count(_memo) - 1);
        }
        if (work.Game is not { } game ||
            !BeginResizable(GeneratorTitle, "tkcode_generator", new Vector2(Em(52f), Em(30f)), new Vector2(Em(34f), Em(18f)), work.Settings.DialogSizes)) return;
        var settings = work.Settings;
        var style = ImGui.GetStyle();
        int repeat = Math.Clamp(settings.ScriptRepeat, 1, MostRepeat);
        if (!ReferenceEquals(_generatedFrom, _memo) || _generatedRepeat != repeat || _generatedFile != _memoFile) Generate(work, game, repeat);

        float gap = style.ItemSpacing.X, inner = style.ItemInnerSpacing.X, pad = style.FramePadding.X * 2f, count = ImGui.CalcTextSize("999").X + pad;
        Span<float> widths =
        [
            TextWidth(Messages) + pad, TextWidth("Open...") + pad, TextWidth("Save...") + pad, TextWidth("Replace...") + pad, TextWidth("Repeat") + inner + count,
            DialogButton.X, DialogButton.X,
        ];
        int rows = OptionRow.Lines(widths, gap);
        float body = MathF.Max(ImGui.GetFrameHeight() * 3f, ImGui.GetContentRegionAvail().Y - rows * ImGui.GetFrameHeightWithSpacing());
        float half = MathF.Floor((ImGui.GetContentRegionAvail().X - gap) * 0.5f);
        bool is2003 = game.Runtime.Commands2003;
        Memo.Draw("##memo", ref _memo, new Vector2(half, body), false, _made.Marks, line => CommandScript.Help(line, is2003, game.Database));
        if (FileDrop.Take(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), out string dropped)) Open(dropped, settings, game.Encoding);
        if (Memo.Active && ImGui.GetIO().KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.T, false)) Convert(Memo.Selection);
        ImGui.SameLine(0, gap);
        ImGui.BeginGroup();
        float report = _made.Any ? _made.Height(ImGui.GetContentRegionAvail().X) + style.ItemSpacing.Y : 0f;
        _preview?.Draw("##preview", work, _mapId, MathF.Max(ImGui.GetFrameHeight() * 2f, body - report));
        if (_made.Any) _made.Draw(report - style.ItemSpacing.Y, Memo);
        ImGui.EndGroup();

        var row = new OptionRow(gap);
        bool one = Begin(ref row, rows, widths);
        Step(ref row, one, widths[0], first: true);
        if (ImGuiP.ButtonEx(Messages, Vector2.Zero, (ImGuiButtonFlags)ImGuiButtonFlagsPrivate.PressedOnClick)) Convert(Memo.Selection);
        if (HelpHovered())
            WrappedTooltip("Turns the chosen lines, or all of them, into Show text the way TkoolBridge does: four lines to a message, a line with only / starts a new one, " +
                           "and /f, /o and /p lines set the face, the message options and pictures. Ctrl+T in the text does the same.");
        Step(ref row, one, widths[1], first: false);
        if (ImGui.Button("Open...") && NativeDialogs.PickFile(Folder(settings, game), "Text file", "*.txt", out string opened)) Open(opened, settings, game.Encoding);
        if (HelpHovered()) WrappedTooltip("Opens a TKcode text file, such as a TkoolBridge memo, in place of this text. Dropping a file on the text does the same.");
        Step(ref row, one, widths[2], first: false);
        if (ImGui.Button("Save...") && NativeDialogs.SaveTextFile(Folder(settings, game), Path.GetFileName(_memoFile ?? Saved), out string chosen))
            Save(chosen, settings, game.Encoding);
        if (HelpHovered()) WrappedTooltip("Saves this text as a file that TkoolBridge can open too.");
        Step(ref row, one, widths[3], first: false);
        if (ImGui.Button("Replace...")) AskReplace(ReplaceTarget.Memo);
        if (HelpHovered()) WrappedTooltip("Changes text, or one kind of number such as variables, all through the text.");
        Step(ref row, one, widths[4], first: false);
        const string repeats = "How many times the text is written. i counts them from 0, so Variable(0, 10 + i, 10 + i, 0, 0, 1, 0) sets variables 10, 11, 12 " +
                               "and so on, and #{i + 1} puts 1, 2, 3 into text.";
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Repeat");
        if (HelpHovered()) WrappedTooltip(repeats);
        ImGui.SameLine(0, inner);
        ImGui.SetNextItemWidth(count);
        if (ImGui.InputInt("##repeat", ref settings.ScriptRepeat, 0, 0)) settings.ScriptRepeat = Math.Clamp(settings.ScriptRepeat, 1, MostRepeat);
        if (HelpHovered()) WrappedTooltip(repeats);
        Step(ref row, one, widths[5], first: false);
        bool nothing = _generated.Length <= 1;
        ImGui.BeginDisabled(nothing || _made.Blocks);
        if (Theme.PrimaryButton("Add", DialogButton))
        {
            Insert();
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip(nothing ? "There is nothing to add yet." : _made.Blocks ? "The problems in red have to be fixed first." : "Adds these commands to the list at the chosen line.");
        Step(ref row, one, widths[6], first: false);
        bool escape = ImGui.IsKeyPressed(ImGuiKey.Escape, false) && ImGui.IsWindowFocused(ImGuiFocusedFlags.ChildWindows | ImGuiFocusedFlags.NoPopupHierarchy);
        if (ImGui.Button("Close", DialogButton) || escape) ImGui.CloseCurrentPopup();
        if (HelpHovered()) WrappedTooltip("Closes this window and keeps the text for next time.");
        DrawQuestion();
        DrawReplace(settings, game);
        ImGui.EndPopup();
    }

    private void Generate(Workspace work, Game game, int repeat)
    {
        (_generatedFrom, _generatedRepeat, _generatedFile) = (_memo, repeat, _memoFile);
        var made = CommandScript.Generate(_memo, game.Encoding, repeat, name => Load(name, game));
        _generated = made.Commands;
        _made.Show(made, CommandRules.Check(made.Commands, Rules(work, game, _mapId)).Where(p => p.Line < made.Commands.Length - 1));
        if (_text == null) return;
        _preview ??= new CommandListView { Tools = false };
        _preview.Battle = Battle;
        _preview.Set(_generated[..^1], _text, work, _mapId);
    }

    private void Insert()
    {
        if (Changed == null || _locked || _generateAt < 0 || _generateAt >= _commands.Length || _generated.Length <= 1) return;
        var block = _generated[..^1];
        int at = CommandEdit.InsertPoint(_commands, _generateAt);
        (_picked, _takeKeys) = (at + block.Length, true);
        Changed(CommandEdit.Insert(_commands, _generateAt, block));
    }

    private static void Convert((int First, int Last)? chosen)
    {
        _convert = chosen ?? (0, Memo.Count(_memo) - 1);
        string part = Part(_convert);
        if (CommandScript.FirstCommandLine(part) is { } example)
        {
            _example = example;
            ImGui.OpenPopup(Question);
            return;
        }
        Memo.Splice(ref _memo, _convert.First, _convert.Last, CommandScript.MakeMessages(part, false));
        if (!Memo.Active) Memo.GoTo(_convert.First);
    }

    private static string Part((int First, int Last) lines)
    {
        var part = new StringBuilder();
        for (int line = lines.First; line <= lines.Last; line++) part.Append(line > lines.First ? "\n" : "").Append(Memo.Line(_memo, line));
        return part.ToString();
    }

    private static void DrawQuestion()
    {
        if (!BeginDialog(Question)) return;
        ImGui.TextUnformatted($"Some lines are TKcode already, like {_example}");
        ImGui.TextUnformatted("Turn them into Show text too?");
        ImGui.Spacing();
        var style = ImGui.GetStyle();
        float buttons = TextWidth("Turn them too") + TextWidth("Keep them") + style.FramePadding.X * 4f + DialogButton.X + style.ItemSpacing.X * 2f;
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, ImGui.GetContentRegionAvail().X - buttons));
        bool? too = null;
        if (Theme.PrimaryButton("Turn them too")) too = true;
        ImGui.SameLine();
        if (ImGui.Button("Keep them")) too = false;
        ImGui.SameLine();
        CancelButton();
        if (too is { } all)
        {
            Memo.Splice(ref _memo, _convert.First, _convert.Last, CommandScript.MakeMessages(Part(_convert), all));
            Memo.GoTo(_convert.First);
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndPopup();
    }

    private static string Folder(AppSettings settings, Game game) =>
        Directory.Exists(settings.ScriptFolder) ? settings.ScriptFolder : _memoFile != null ? Path.GetDirectoryName(_memoFile) ?? game.Folder : game.Folder;

    private void Open(string path, AppSettings settings, Encoding encoding)
    {
        try
        {
            string text = Decode(File.ReadAllBytes(path), encoding).ReplaceLineEndings("\n");
            Memo.Splice(ref _memo, 0, Memo.Count(_memo) - 1, text.EndsWith('\n') ? text[..^1] : text);
            _memoFile = path;
            settings.ScriptFolder = Path.GetDirectoryName(path) ?? "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _made.Show([new CommandProblem(-1, false, $"Could not open {Path.GetFileName(path)}: {ex.Message}")]);
        }
    }

    private void Save(string path, AppSettings settings, Encoding encoding)
    {
        try
        {
            File.WriteAllBytes(path, encoding.GetBytes(_memo.ReplaceLineEndings("\r\n") + "\r\n"));
            _memoFile = path;
            settings.ScriptFolder = Path.GetDirectoryName(path) ?? "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _made.Show([new CommandProblem(-1, false, $"Could not save {Path.GetFileName(path)}: {ex.Message}")]);
        }
    }

    private static string? Load(string name, Game game)
    {
        foreach (string? folder in (string?[])[_memoFile == null ? null : Path.GetDirectoryName(_memoFile), game.Folder])
        {
            if (folder == null) continue;
            string path = Path.Combine(folder, name);
            try
            {
                if (File.Exists(path)) return Decode(File.ReadAllBytes(path), game.Encoding);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
        return null;
    }

    private static string Decode(byte[] bytes, Encoding encoding)
    {
        try
        {
            var bom = Encoding.UTF8.Preamble;
            return Strict.GetString(bytes.AsSpan(bytes.AsSpan().StartsWith(bom) ? bom.Length : 0));
        }
        catch (DecoderFallbackException)
        {
            return encoding.GetString(bytes);
        }
    }
}
