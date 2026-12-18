using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class ResourceManager
{
    private const string Title = "Resource manager", ColorTitle = "Select color to be transparent";
    private const string MessageId = Title + "###res_message", ReplaceId = Title + "###res_replace", DeleteId = Title + "###res_delete";

    private bool _open;
    private ResourceFolder _folder = Resources.Folders[0];
    private List<Resources.Entry> _entries = [];
    private readonly ListFilter _filter = new();
    private string _picked = "";
    private bool _reveal;
    private int _focused = -1;
    private bool _xyz;
    private string _importFrom = "", _exportTo = "";

    private string _message = "", _replace = "", _delete = "";
    private bool _openMessage, _openReplace, _openDelete, _openColor;
    private Action? _replaceWith;

    private Resources.Prepared? _prepared;
    private string _importName = "", _importFile = "";
    private uint _transparent;
    private Texture? _shown;
    private int _zoom = 1;

    public void Ask() => _open = true;

    private Resources.Entry? Picked => _entries.FirstOrDefault(e => e.File == _picked);

    private void Select(Game game, ResourceFolder folder)
    {
        _folder = folder;
        _picked = "";
        Refresh(game);
    }

    private void Refresh(Game game)
    {
        _entries = Resources.List(game, _folder);
        _filter.Refresh();
        if (Picked == null) _picked = _entries.Count > 0 ? _entries[0].File : "";
    }

    public void Draw(Game game, Workspace work)
    {
        var all = Resources.FoldersOf(game);
        if (_open)
        {
            _open = false;
            _filter.Reset();
            _focused = -1;
            Select(game, all.Contains(_folder) ? _folder : all[0]);
            ImGui.OpenPopup(Title);
        }
        var style = ImGui.GetStyle();
        float frame = ImGui.GetFrameHeight(), gap = style.ItemSpacing.Y, inner = style.ItemInnerSpacing.X, apart = style.ItemSpacing.X;
        float folders = Em(15f), files = Em(20f), side = MathF.Max(Em(15f), GameArt.Screen.X + 2f), under = gap * 2f + frame;
        float lists = ImGui.GetTextLineHeightWithSpacing() * all.Count + style.WindowPadding.Y * 2f - gap + 2f;
        float tools = (frame + gap) * 5f + ImGui.GetTextLineHeightWithSpacing() + gap * 2f + GameArt.Screen.Y + 2f;
        var least = DialogAround(new Vector2(folders + files + side + apart * 2f, MathF.Max(lists, tools) + under));
        if (!BeginResizable(Title, "resource_manager", least, least, work.Settings.DialogSizes)) return;
        var space = ImGui.GetContentRegionAvail();
        float height = space.Y - under;
        side = MathF.Max(side, (space.X - folders - apart * 2f) * 0.45f);
        files = space.X - folders - side - apart * 2f;

        ImGui.BeginChild("##res_folders", new Vector2(folders, height), ImGuiChildFlags.Borders | ImGuiChildFlags.NavFlattened);
        foreach (var folder in all)
            if (ImGui.Selectable(folder.Label, ReferenceEquals(folder, _folder)) && !ReferenceEquals(folder, _folder)) Select(game, folder);
        ImGui.EndChild();

        ImGui.SameLine();
        ImGui.BeginGroup();
        ImGui.SetNextItemWidth(files);
        InputHint("##res_filter", "Filter by name", ref _filter.Text, 128);
        bool typed = EnterPressed();
        string filter = _filter.Apply(_entries.Count, i => _entries[i].File);
        var rows = _filter.Rows;
        if (typed && rows.Count > 0 && !rows.Exists(i => _entries[i].File == _picked)) _picked = _entries[rows[0]].File;
        ImGui.BeginChild("##res_files", new Vector2(files, height - frame - gap), ImGuiChildFlags.Borders | ImGuiChildFlags.NavFlattened);
        if (rows.Count == 0) ColoredText(Gray, filter.Length > 0 ? "Nothing matches." : "No files.");
        int jump = TypedRow(rows.Count, row => _entries[rows[row]].File, _focused);
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(rows.Count, ImGui.GetTextLineHeightWithSpacing());
        if (_reveal && rows.FindIndex(i => _entries[i].File == _picked) is >= 0 and int target) clipper.IncludeItemByIndex(target);
        if (jump >= 0) clipper.IncludeItemByIndex(jump);
        while (clipper.Step())
            for (int row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
            {
                var entry = _entries[rows[row]];
                ImGui.PushID(rows[row]);
                if (ImGui.Selectable("##row", entry.File == _picked) || (ImGui.IsItemFocused() && entry.File != _picked && ImGui.GetIO().NavVisible)) _picked = entry.File;
                if (_reveal && entry.File == _picked) ImGui.SetScrollHereY();
                if (row == jump) FocusRow();
                if (ImGui.IsItemFocused()) _focused = row;
                if (!work.ReadOnly && DeleteOnItem() && !entry.Rtp && !game.IsBaseFile(entry.Path)) (_delete, _openDelete) = (entry.File, true);
                ImGui.SameLine(0, 0);
                TextFitted(NameList.Label(entry.File, entry.Rtp));
                ImGui.PopID();
            }
        clipper.End();
        clipper.Destroy();
        _reveal = false;
        ImGui.EndChild();
        ImGui.EndGroup();

        ImGui.SameLine();
        ImGui.BeginGroup();
        float whole = side;
        ImGui.BeginDisabled(work.ReadOnly);
        if (ImGui.Button("Import...", new Vector2(whole, 0f))) Import(game, work);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled) && work.ReadOnly) WrappedTooltip("The game is open read-only.");
        var picked = Picked;
        ImGui.BeginDisabled(picked == null);
        if (ImGui.Button("Export...", new Vector2(whole, 0f))) Export(picked!);
        ImGui.EndDisabled();
        ImGui.BeginDisabled(picked == null || picked.Rtp || work.ReadOnly || game.IsBaseFile(picked.Path));
        if (Glyphs.Button("Delete", Glyph.Delete, width: whole) && picked != null) (_delete, _openDelete) = (picked.File, true);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled) && picked != null && game.IsBaseFile(picked.Path))
            WrappedTooltip("This file is part of the game folder, which contribution mode leaves as it is.");

        ImGui.Spacing();
        ImGui.TextUnformatted("Import format");
        ImGui.BeginDisabled(!_folder.IsPicture || work.ReadOnly);
        if (ImGui.RadioButton("PNG (Standard)", !_xyz)) _xyz = false;
        if (ImGui.RadioButton("XYZ (Custom)", _xyz)) _xyz = true;
        ImGui.EndDisabled();

        ImGui.Spacing();
        float room = height - (ImGui.GetCursorPosY() - ImGui.GetCursorStartPos().Y);
        Preview(work, picked, new Vector2(whole, MathF.Max(room, frame * 2f + gap)));
        ImGui.EndGroup();

        ImGui.Spacing();
        bool nested = ImGui.IsPopupOpen(MessageId) || ImGui.IsPopupOpen(ReplaceId) || ImGui.IsPopupOpen(DeleteId) || ImGui.IsPopupOpen(ColorTitle);
        if (ImGui.Button("Close", DialogButton) || (EscapePressed() && !nested))
        {
            work.StopSounds();
            ImGui.CloseCurrentPopup();
        }

        Popups(game, work);
        ImGui.EndPopup();
    }

    private void Preview(Workspace work, Resources.Entry? entry, Vector2 size)
    {
        if (_folder.IsPicture)
        {
            if (entry != null && work.Previews.File(entry.Path, keyed: Keyed.Contains(_folder.Name)) is { } texture)
                GameArt.PictureBox("##res_picture", texture, size);
        }
        else if (_folder.Kind != ResourceKind.Movie)
        {
            float half = (size.X - ImGui.GetStyle().ItemInnerSpacing.X) * 0.5f;
            ImGui.BeginDisabled(entry == null);
            if (Glyphs.Button("Play", Glyph.Play, width: half) && entry != null)
            {
                var player = work.Player(_folder.Name);
                player.Stop();
                if (player.Play(entry.Path, loop: work.Loops(_folder.Name)) is { } why) work.Log.LogError($"Could not play {_folder.Name}\\{entry.File}: {why}");
            }
            ImGui.EndDisabled();
            ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
            ImGui.BeginDisabled(!work.Player(_folder.Name).Playing);
            if (ImGui.Button("Stop", new Vector2(half, 0f))) work.Player(_folder.Name).Stop();
            ImGui.EndDisabled();
        }
    }

    private static readonly HashSet<string> Keyed =
        ["Battle", "Battle2", "BattleCharSet", "BattleWeapon", "CharSet", "ChipSet", "FaceSet", "Frame", "Monster", "Picture"];

    private void Import(Game game, Workspace work)
    {
        if (work.ReadOnly) return;
        string spec = Resources.Importable(_folder, game.Runtime.Targets);
        string kind = _folder.Kind switch { ResourceKind.Picture => "Picture", ResourceKind.Music => "Music", ResourceKind.Sound => "Sound", _ => "Movie" };
        if (!NativeDialogs.PickFile(_importFrom, $"{kind} files ({spec.Replace(";", ", ")})", spec, out string path)) return;
        _importFrom = Path.GetDirectoryName(path) ?? "";
        string file = Path.GetFileName(path);
        try
        {
            if (!_folder.IsPicture)
            {
                string name = Path.GetFileNameWithoutExtension(path);
                var folder = _folder;
                var (keep, keepDeleted) = (work.Settings.SaveBackups, work.Settings.KeepDeleted);
                Replacing(game, work, name, () => Resources.ImportFile(game, folder, path, replace: true, keep, keepDeleted), () => Resources.ImportFile(game, folder, path, replace: false, keep, keepDeleted), file);
                return;
            }
            if (Resources.Prepare(File.ReadAllBytes(path), file, _folder, out string error) is not { } prepared)
            {
                (_message, _openMessage) = (error, true);
                return;
            }
            (_prepared, _importName, _importFile, _transparent) = (prepared, Path.GetFileNameWithoutExtension(path), file, prepared.Transparent);
            _zoom = Math.Clamp((int)MathF.Min(Em(36f) / prepared.Picture.Width, Em(17f) / prepared.Picture.Height), 1, 16);
            Recolor();
            _openColor = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            (_message, _openMessage) = ($"Could not import {file}: {ex.Message}", true);
        }
    }

    private void Replacing(Game game, Workspace work, string name, Action replace, Action write, string file)
    {
        var old = Resources.Existing(game, _folder, name);
        if (old.Count == 0)
        {
            Run(game, work, write, file);
            return;
        }
        _replace = $"{Path.GetFileName(old[0])} already exists in {_folder.Name}. Replace it?";
        _replaceWith = () => Run(game, work, replace, file);
        _openReplace = true;
    }

    private void Run(Game game, Workspace work, Action write, string file)
    {
        try
        {
            work.StopSounds();
            write();
            work.Previews.Clear();
            Refresh(game);
            _picked = _entries.FirstOrDefault(e => !e.Rtp && Path.GetFileNameWithoutExtension(e.File) == Path.GetFileNameWithoutExtension(file))?.File ?? _picked;
            _reveal = true;
            work.Log.Log($"Imported {file} into {_folder.Name}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            (_message, _openMessage) = ($"Could not import {file}: {ex.Message}", true);
        }
    }

    private void Export(Resources.Entry entry)
    {
        if (!NativeDialogs.SaveAnyFile(_exportTo, entry.File, out string path)) return;
        _exportTo = Path.GetDirectoryName(path) ?? "";
        try { File.Copy(entry.Path, path, overwrite: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            (_message, _openMessage) = ($"Could not export {entry.File}: {ex.Message}", true);
        }
    }

    private void Recolor()
    {
        _shown?.Release();
        var picture = _prepared!.Picture;
        var pixels = new uint[picture.Pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            uint pixel = picture.Pixels[i];
            pixels[i] = pixel >> 24 < 128 || (pixel & 0xFFFFFF) == _transparent ? 0u : pixel | 0xFF000000;
        }
        _shown = new Texture(pixels, picture.Width, picture.Height);
    }

    private void Popups(Game game, Workspace work)
    {
        if (_openMessage) { _openMessage = false; ImGui.OpenPopup(MessageId); }
        if (_openReplace) { _openReplace = false; ImGui.OpenPopup(ReplaceId); }
        if (_openDelete) { _openDelete = false; ImGui.OpenPopup(DeleteId); }
        if (_openColor) { _openColor = false; ImGui.OpenPopup(ColorTitle); }

        if (BeginDialog(MessageId))
        {
            Wrapped(_message);
            ImGui.Spacing();
            if (Theme.PrimaryButton("OK", DialogButton) || EscapePressed()) ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }

        if (BeginDialog(ReplaceId))
        {
            Wrapped(_replace);
            ImGui.Spacing();
            if (Theme.DangerButton("Replace", DialogButton))
            {
                ImGui.CloseCurrentPopup();
                _replaceWith?.Invoke();
            }
            ImGui.SameLine();
            CancelButton();
            ImGui.SetItemDefaultFocus();
            ImGui.EndPopup();
        }

        if (BeginDialog(DeleteId))
        {
            Wrapped($"Delete {_delete} from {_folder.Name}?");
            ImGui.Spacing();
            if (Theme.DangerButton("Delete", DialogButton))
            {
                ImGui.CloseCurrentPopup();
                DeleteFile(game, work);
            }
            ImGui.SameLine();
            CancelButton();
            ImGui.SetItemDefaultFocus();
            ImGui.EndPopup();
        }

        if (BeginGrowing(ColorTitle, "transparent_colour", out var grown)) DrawColor(game, work, grown);
    }

    private static void Wrapped(string text)
    {
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + Em(30f));
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
    }

    private void DeleteFile(Game game, Workspace work)
    {
        if (work.ReadOnly) return;
        var entry = _entries.FirstOrDefault(e => e.File == _delete && !e.Rtp);
        if (entry == null) return;
        try
        {
            work.StopSounds();
            string? kept = Resources.Delete(game, entry.Path, work.Settings.KeepDeleted);
            work.Previews.Clear();
            Refresh(game);
            work.Log.Log($"Deleted {_delete} from {_folder.Name}" + (kept == null ? "." : $"; the file is kept as {kept}."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            (_message, _openMessage) = ($"Could not delete {_delete}: {ex.Message}", true);
        }
    }

    private readonly GridCursor _colorCursor = new();

    private void DrawColor(Game game, Workspace work, Vector2 grown)
    {
        var picture = _prepared!.Picture;
        var style = ImGui.GetStyle();
        Vector2 view = new Vector2(Em(36f), Em(18f)) + grown;
        float left = ImGui.GetCursorPosX();
        ImGui.BeginChild("##res_color_view", view, ImGuiChildFlags.Borders, ImGuiWindowFlags.HorizontalScrollbar);
        Vector2 size = new(picture.Width * _zoom, picture.Height * _zoom), at = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##res_color_pixels", size, ImGuiButtonFlags.EnableNav);
        var pixel = _colorCursor;
        var io = ImGui.GetIO();
        bool keys = pixel.Update(picture.Width, picture.Height, GridCursor.Shift.Leaves);
        if (keys && io.KeyShift && !io.KeyCtrl && !io.KeyAlt && pixel.Step != (0, 0)) pixel.MoveBy(pixel.Step.X * 8, pixel.Step.Y * 8);
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(at, at + size, 0xFFCCCCCC);
        Vector2 from = Vector2.Max(at, ImGui.GetWindowPos()), to = Vector2.Min(at + size, ImGui.GetWindowPos() + ImGui.GetWindowSize());
        for (float y = at.Y + MathF.Floor((from.Y - at.Y) / Check) * Check; y < to.Y; y += Check)
            for (float x = at.X + MathF.Floor((from.X - at.X) / Check) * Check; x < to.X; x += Check)
                if (((int)((x - at.X) / Check) + (int)((y - at.Y) / Check)) % 2 == 1) dl.AddRectFilled(new Vector2(x, y), new Vector2(x + Check, y + Check), 0xFF999999);
        Sampling.Pixel(dl);
        dl.AddImage(_shown!.Ref, at, at + size);
        Sampling.Smooth(dl);
        Vector2 mouse = (io.MousePos - at) / _zoom;
        bool clicked = MouseActivated();
        if (clicked || pixel.Space || pixel.Enter)
        {
            int x = clicked ? (int)mouse.X : pixel.X, y = clicked ? (int)mouse.Y : pixel.Y;
            if (x >= 0 && y >= 0 && x < picture.Width && y < picture.Height && picture.Pixels[y * picture.Width + x] is var color && color >> 24 >= 128)
            {
                _transparent = color & 0xFFFFFF;
                Recolor();
            }
        }
        if (keys) pixel.Mark(dl, at + new Vector2(pixel.X, pixel.Y) * _zoom, at + new Vector2(pixel.X + 1, pixel.Y + 1) * _zoom);
        else if (MouseOver()) pixel.Place((int)mouse.X, (int)mouse.Y);
        ImGui.EndChild();

        float wide = Em(7f);
        ImGui.BeginDisabled(_zoom >= 16);
        if (Glyphs.Button("Zoom in", Glyph.ZoomIn, width: wide)) _zoom++;
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(_zoom <= 1);
        if (Glyphs.Button("Zoom out", Glyph.ZoomOut, width: wide)) _zoom--;
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.SetCursorPosX(left + view.X - DialogButton.X * 2f - style.ItemSpacing.X);
        bool accept = Theme.PrimaryButton("OK", DialogButton);
        ImGui.SameLine();
        if (CancelButton())
        {
            _shown?.Release();
            (_prepared, _shown) = (null, null);
        }
        else if (accept)
        {
            ImGui.CloseCurrentPopup();
            Accept(game, work);
        }
        EndGrowing("transparent_colour", grown);
        ImGui.EndPopup();
    }

    private const float Check = 8f;

    private void Accept(Game game, Workspace work)
    {
        var prepared = _prepared!;
        _shown?.Release();
        (_prepared, _shown) = (null, null);
        bool xyz = _xyz;
        if (Resources.Encode(prepared.Picture, _transparent, xyz) is not { } bytes)
        {
            (_message, _openMessage) = ($"Could not import {_importFile}: the image has more than 256 colors.", true);
            return;
        }
        var (folder, name) = (_folder, _importName);
        var (keep, keepDeleted) = (work.Settings.SaveBackups, work.Settings.KeepDeleted);
        Replacing(game, work, name, () => Resources.ImportPicture(game, folder, name, bytes, xyz, replace: true, keep, keepDeleted),
                  () => Resources.ImportPicture(game, folder, name, bytes, xyz, replace: false, keep, keepDeleted), _importFile);
    }
}
