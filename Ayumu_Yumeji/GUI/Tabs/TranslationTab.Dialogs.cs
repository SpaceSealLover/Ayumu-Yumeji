using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class TranslationTab
{
    private const string NewDialog = "New translation", DetailsDialog = "Translation details";

    private readonly Background<List<PoFile>> _reading = new();
    private Action<List<PoFile>>? _then;
    private string _folder = "", _name = "", _description = "", _code = "";
    private bool _openNew, _openDetails;

    private void AskNew()
    {
        (_folder, _name, _description, _code) = ("", "", "", "");
        _openNew = true;
    }

    private void AskDetails()
    {
        if (_language is not { } language) return;
        (_name, _description, _code) = (language.Meta.Name, language.Meta.Description, language.Meta.Code);
        _openDetails = true;
    }

    private void DrawDialogs(Game game)
    {
        if (_openNew) ImGui.OpenPopup(NewDialog);
        if (_openDetails) ImGui.OpenPopup(DetailsDialog);
        (_openNew, _openDetails) = (false, false);
        DrawDialog(game, NewDialog, creating: true);
        DrawDialog(game, DetailsDialog, creating: false);
    }

    private void DrawDialog(Game game, string title, bool creating)
    {
        if (!BeginDialog(title)) return;
        var style = ImGui.GetStyle();
        float label = LabelWidth("Folder", "Name", "Description", "Language code"), width = Em(22f);
        FormLabel("Folder", label);
        if (creating)
        {
            ImGui.SetNextItemWidth(width);
            if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
            InputHint("##tr_folder", "de or pt_br", ref _folder, 64);
        }
        else
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(Path.GetFileName(_language!.Folder));
        }
        FormLabel("Name", label);
        ImGui.SetNextItemWidth(width);
        InputHint("##tr_name", "Deutsch", ref _name, 128);
        FormLabel("Description", label);
        ImGui.SetNextItemWidth(width);
        InputHint("##tr_description", "Translated by", ref _description, 256);
        FormLabel("Language code", label);
        ImGui.SetNextItemWidth(width - ImGui.GetFrameHeight() - style.ItemInnerSpacing.X);
        InputHint("##tr_code", "de_DE", ref _code, 16);
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        if (ImGui.ArrowButton("##tr_codes", ImGuiDir.Down)) ImGui.OpenPopup("##tr_code_list");
        if (HelpHovered()) WrappedTooltip("EasyRPG Player switches to a font that fits these languages.");
        if (ImGui.BeginPopup("##tr_code_list"))
        {
            foreach (string code in Translation.FontCodes)
                if (ImGui.Selectable(code, code == _code)) _code = code;
            ImGui.EndPopup();
        }
        string? problem = creating && _folder.Trim().Length > 0 ? Translation.FolderProblem(game, _folder.Trim()) : null;
        if (problem != null) ColoredText(Yellow, problem);
        ImGui.Spacing();
        bool valid = !creating || _folder.Trim().Length > 0 && problem == null;
        ImGui.BeginDisabled(!valid);
        if (Theme.PrimaryButton(creating ? "Create" : "OK", DialogButton) || valid && EnterInBox())
        {
            if (creating) Create(game);
            else Details();
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        CancelButton();
        ImGui.EndPopup();
    }

    private LanguageMeta Meta(string fallbackName) =>
        new(_name.Trim().Length > 0 ? _name.Trim() : fallbackName, _description.Trim(), _code.Trim());

    private void Create(Game game)
    {
        if (work.ReadOnly) return;
        string folder = _folder.Trim();
        var meta = Meta(folder);
        _then = files => CreateWith(game, folder, meta, files);
        StartReading(game);
    }

    private void Details()
    {
        if (work.ReadOnly || _language is not { } language) return;
        try
        {
            language.SaveMeta(Meta(language.Code));
            bool mounted = work.Translation?.Folder == language.Folder;
            Choose(Translation.Of(work.Game!, language.Folder));
            if (mounted) work.Mount(_language);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogError($"Could not save the details of {language.Code}: {ex.Message}");
        }
    }

    private void Update()
    {
        if (work.Game is not { } game || _language is not { } language) return;
        _then = files => UpdateWith(language, files);
        StartReading(game);
    }

    private void StartReading(Game game)
    {
        var source = TranslationSource.Take(game);
        _reading.Start((cancel, report) => source.Build(cancel, report));
    }

    private void TakeReading()
    {
        if (!_reading.TryTake(out var files, out var error)) return;
        var then = _then;
        _then = null;
        if (files == null || then == null)
        {
            work.Log.LogError($"Could not read the game's text: {error?.Message}");
            return;
        }
        try { then(files); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            work.Log.LogError($"Could not write the translation: {ex.Message}");
        }
    }

    private void CreateWith(Game game, string folder, LanguageMeta meta, List<PoFile> files)
    {
        var made = Translation.Create(game, folder, meta, files);
        work.Log.Log($"Created the translation {folder}: {Words.Counted(files.Count, "file")}, {files.Sum(f => f.Entries.Count)} entries.");
        _folders = Translation.Folders(game);
        Choose(made);
    }

    private void UpdateWith(Translation language, List<PoFile> files)
    {
        var report = language.Update(files);
        _edited.Clear();
        _filesListed = false;
        _po = _file.Length > 0 ? language.File_(_file) : null;
        _editFor = -1;
        _version++;
        work.TranslationChanged();
        work.Log.Log(report.Files.Count == 0 ? $"{language.Code} is up to date."
            : $"Updated {language.Code}: {Words.Counted(report.Files.Count, "file")} written, {report.Added} new, {report.Changed} changed, {report.Stale} moved to .stale.po files.");
    }
}
