using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class CommandListView
{
    private EventCommand[] _commands = [];
    private string[] _lines = [], _numbers = [];
    private string?[] _unrun = [], _warnings = [];
    private CommandKind[] _kinds = [];
    private CommandText? _text;
    private int _menuLine = -1;
    private int _mark = -1;
    private bool _scrollToMark;
    private int _picked = -1;
    private readonly HashSet<int> _chosen = [];
    private int _anchor = -1;
    private bool[] _lit = [];
    private bool _litStale = true;
    private bool _openMenu;
    private bool _takeKeys;
    private int _cursorLine = -1;
    private int _focusedFrame = -2;

    public Action<EventCommand[]>? Changed;

    public bool Tools { get; init; } = true;

    public bool Leads { get; init; } = true;

    private int[]? _aligned;
    private LineMark[] _marks = [];
    private string[] _unsaid = [];
    private ListPair? _pair;

    public void Align(ListPair? pair, int[]? lines = null, LineMark[]? marks = null, string[]? unsaid = null) =>
        (_pair, _aligned, _marks, _unsaid) = (pair, lines, marks ?? [], unsaid ?? []);

    private static Vector4 Color(LineMark mark) => mark switch { LineMark.Added => Theme.Added, LineMark.Removed => Theme.Removed, _ => Theme.Changed };

    private bool _locked;

    private EventCommand[] _editList = [];
    private int _editHead = -1, _editCode, _editOriginal;
    private string _editText = "";
    private readonly List<int> _editArgs = [];
    private bool _openEdit;
    private int _editNext = -1;
    private List<MoveStep> _editRoute = [];
    private bool _editRouteStale;
    private readonly RouteEditor _route = new();
    private readonly string[] _editChoices = ["", "", "", ""];
    private bool _editChoicesStale;

    private static CommandContext Rules(Workspace work, Game game, int mapId)
    {
        (int, int)? Size(int id) =>
            work.MapInMemory?.Invoke(id) is { } open ? (open.Width, open.Height)
            : work.Index?.MapSizes.TryGetValue(id, out var size) == true ? (size.Width, size.Height)
            : game.HasMap(id) ? (int.MaxValue, int.MaxValue) : null;
        var events = mapId > 0 && work.MapInMemory?.Invoke(mapId) is { } map ? new HashSet<int>(map.Events.Keys) : null;
        return new CommandContext(game.Database, Size, game.Runtime.Commands2003, mapId, events, (folder, name) => game.MediaPath(folder, name) != null,
                                  game.Runtime.ManiacLoops);
    }

    private int _translationVersion = -1;
    private RuntimeLimits? _runtime;

    public void Set(EventCommand[] commands, CommandText text, Workspace work, int mapId)
    {
        var runtime = work.Game?.Runtime;
        if (ReferenceEquals(commands, _commands) && ReferenceEquals(text, _text) && _translationVersion == work.TranslationVersion && ReferenceEquals(runtime, _runtime)) return;
        bool same = ReferenceEquals(commands, _commands) || ReferenceEquals(commands, _replacedWith);
        _replacedWith = null;
        (_commands, _text, _translationVersion, _runtime) = (commands, text, work.TranslationVersion, runtime);
        _lines = text.Describe(commands, mapId, Battle);
        _kinds = new CommandKind[commands.Length];
        if (_numbers.Length != commands.Length) _numbers = [.. Enumerable.Range(1, commands.Length).Select(n => n.ToString())];
        (_unrun, _warnings) = (new string?[commands.Length], new string?[commands.Length]);
        bool maniac = runtime?.ManiacLoops ?? false;
        for (int i = 0; i < commands.Length; i++)
        {
            (_kinds[i], _unrun[i]) = (CommandText.Kind(commands[i].Code), runtime?.Runs(RuntimeSupport.Of(commands[i], runtime.Commands2003)));
            if (commands[i].Code == Cmd.BreakLoop && CommandRules.BreakExit(commands, i) is var exit && exit.Misses(maniac)) _warnings[i] = CommandRules.BreakText(exit, maniac);
        }
        if (!same)
        {
            _mark = -1;
            if (_picked >= commands.Length) _picked = -1;
            _chosen.Clear();
            _anchor = _picked;
            if (CommandEdit.Movable(commands, _picked)) _chosen.Add(CommandEdit.Head(commands, _picked));
            _litStale = true;
        }
    }

    private void Choose(int line)
    {
        _picked = _anchor = line;
        _chosen.Clear();
        if (CommandEdit.Movable(_commands, line)) _chosen.Add(CommandEdit.Head(_commands, line));
        _litStale = true;
    }

    private void Toggle(int line)
    {
        _picked = _anchor = line;
        if (CommandEdit.Movable(_commands, line))
        {
            int head = CommandEdit.Head(_commands, line);
            if (!_chosen.Remove(head)) _chosen.Add(head);
        }
        _litStale = true;
    }

    private void Extend(int line)
    {
        if (_anchor < 0 || _anchor >= _commands.Length) _anchor = line;
        _picked = line;
        _chosen.Clear();
        for (int k = Math.Min(_anchor, line); k <= Math.Max(_anchor, line); k++)
            if (!CommandEdit.Continues(_commands[k].Code) && CommandEdit.Movable(_commands, k)) _chosen.Add(k);
        if (_chosen.Count == 0 && CommandEdit.Movable(_commands, line)) _chosen.Add(CommandEdit.Head(_commands, line));
        _litStale = true;
    }

    private void ChooseAll()
    {
        _chosen.Clear();
        for (int k = 0; k < _commands.Length; k++)
            if (!CommandEdit.Continues(_commands[k].Code) && CommandEdit.Movable(_commands, k)) _chosen.Add(k);
        _anchor = 0;
        _litStale = true;
    }

    private void Light()
    {
        if (!_litStale && _lit.Length == _commands.Length) return;
        _litStale = false;
        if (_lit.Length != _commands.Length) _lit = new bool[_commands.Length];
        else Array.Clear(_lit);
        foreach (int head in _chosen)
        {
            if (head < 0 || head >= _commands.Length) continue;
            int end = CommandEdit.End(_commands, head);
            for (int k = head; k < end; k++) _lit[k] = true;
        }
    }

    private List<int> Tops()
    {
        var tops = new List<int>();
        int covered = 0;
        foreach (int head in _chosen.Order())
        {
            if (head < covered || head >= _commands.Length || !CommandEdit.Movable(_commands, head)) continue;
            tops.Add(head);
            covered = CommandEdit.End(_commands, head);
        }
        return tops;
    }

    public void Edit(int line) => _editNext = line;

    public void Mark(int line)
    {
        _mark = line;
        _scrollToMark = line >= 0;
        if (line >= 0) (_picked, _anchor, _takeKeys) = (line, line, true);
    }

    public static Vector4 Color(CommandKind kind) => kind switch
    {
        CommandKind.Comment => Rgb(118, 158, 118),
        CommandKind.Message => Rgb(232, 222, 170),
        CommandKind.Flow => Rgb(120, 176, 255),
        CommandKind.Data => Rgb(255, 178, 102),
        CommandKind.Travel => Rgb(240, 132, 214),
        CommandKind.Picture => Rgb(110, 204, 204),
        CommandKind.Sound => Rgb(184, 156, 242),
        CommandKind.Screen => Rgb(150, 196, 150),
        CommandKind.Call => Rgb(255, 232, 110),
        CommandKind.Character => Rgb(196, 200, 255),
        CommandKind.System => Rgb(170, 170, 170),
        _ => Rgb(223, 226, 232),
    };

    private const double WarnedSeconds = 4;
    private const float WarnedRowAlpha = 0.14f, MarkedRowAlpha = 0.16f;

    private static Vector4 Warned(Vector4 yellow, Vector4 red) =>
        Vector4.Lerp(yellow, red, 0.5f - 0.5f * MathF.Cos((float)(ImGui.GetTime() % WarnedSeconds / WarnedSeconds * Math.Tau)));

    private bool Follows(EventCommand c) => Leads && (c.PartyTarget != null || c.Code == Cmd.CallEvent);

    public void Draw(string id, Workspace work, int mapId, float height = 0f)
    {
        _mapId = mapId;
        _locked = work.ReadOnly;
        bool editable = Changed != null;
        bool textual = Tools && work.Settings.Experiment("commands_as_text");
        if (editable)
        {
            ImGui.BeginDisabled(_asText || _locked);
            int line = _picked >= 0 && _picked < _commands.Length ? _picked : _commands.Length - 1;
            if (Glyphs.Button("Add command...", Glyph.Add)) AskAdd(line);
            if (textual)
            {
                ImGui.SameLine();
                if (Glyphs.Button("Add from TKcode...", Glyph.Code)) AskGenerate(line);
                if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                    WrappedTooltip("Writes commands as TKcode, with TkoolBridge's repeats, sums and messages, and adds them at the chosen line.");
            }
            ImGui.EndDisabled();
            ImGui.SameLine(0, OptionGap);
            ImGui.AlignTextToFramePadding();
        }
        if (textual)
        {
            ImGui.Checkbox("As TKcode", ref _asText);
            if (HelpHovered())
                WrappedTooltip("Shows the commands as TKcode, the text TkoolBridge reads and writes, like MovePlace(5, 10, 7). Apply replaces the list with what the text says. F1 on a line shows what its numbers mean.");
        }
        else if (editable) ImGui.NewLine();
        if (textual && _asText && work.Game is { } game)
        {
            DrawAsText(id, work, game, mapId, editable && !_locked, height);
            return;
        }
        const ImGuiWindowFlags paired = ImGuiWindowFlags.AlwaysHorizontalScrollbar | ImGuiWindowFlags.AlwaysVerticalScrollbar;
        ImGui.BeginChild(id, new Vector2(0, height), ImGuiChildFlags.Borders, ImGuiWindowFlags.HorizontalScrollbar | (_pair != null ? paired : ImGuiWindowFlags.None));
        if (_commands.Length == 0) ColoredText(Gray, "No commands.");
        float indent = ImGui.CalcTextSize("  ").X;
        float rowHeight = ImGui.GetTextLineHeightWithSpacing();
        float textWidth = ImGui.CalcTextSize("Text").X, commentWidth = ImGui.CalcTextSize("Comment").X, scriptWidth = ImGui.CalcTextSize("Script").X;
        float numberWidth = ImGui.CalcTextSize("0").X * (Math.Max(3, _commands.Length.ToString().Length) + 0.5f);
        if (_scrollToMark && _mark >= 0)
        {
            ImGui.SetScrollY(MathF.Max(0f, _mark * rowHeight - ImGui.GetWindowHeight() * 0.35f));
            _scrollToMark = false;
        }
        bool take = _takeKeys && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopup);
        if (take)
        {
            _takeKeys = false;
            if (_picked < 0 || _picked >= _commands.Length) ImGui.SetWindowFocus();
        }
        if (_editNext >= 0 && _editNext < _commands.Length)
        {
            BeginEdit(work, _editNext);
            _editNext = -1;
        }

        Light();
        var io = ImGui.GetIO();
        uint frame = ImGui.GetColorU32(ImGuiCol.HeaderActive);
        uint warnedRow = ImGui.GetColorU32(Warned(Rgb(255, 226, 60), Rgb(255, 105, 90)) with { W = WarnedRowAlpha });
        var warnedText = Warned(Rgb(250, 226, 110), Rgb(246, 150, 140));
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(_aligned?.Length ?? _commands.Length, rowHeight);
        if (take && _picked >= 0 && _picked < _commands.Length) clipper.IncludeItemByIndex(_aligned == null ? _picked : Array.IndexOf(_aligned, _picked));
        while (clipper.Step())
            for (int row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
            {
                int i = _aligned?[row] ?? row;
                if (i < 0)
                {
                    NoLine();
                    continue;
                }
                var c = _commands[i];
                var mark = _aligned == null ? LineMark.None : _marks[row];
                ImGui.PushID(i);
                bool lit = _lit[i], selected = lit || (i == _picked && _chosen.Count == 0), warned = _warnings[i] != null && !selected;
                bool pressed = ImGui.Selectable("##line", selected, ImGuiSelectableFlags.AllowOverlap | ImGuiSelectableFlags.AllowDoubleClick);
                if ((warned || i == _mark || mark != LineMark.None && !selected) && !ImGui.IsItemHovered())
                    ImGui.GetWindowDrawList().AddRectFilled(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(),
                        warned ? warnedRow : i == _mark ? frame : ImGui.GetColorU32(Color(mark) with { W = MarkedRowAlpha }));
                if (i == _picked && !lit && _chosen.Count > 0) ImGui.GetWindowDrawList().AddOutline(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), frame);
                if (ImGui.IsItemClicked(ImGuiMouseButton.Left))
                {
                    if (io.KeyShift) Extend(i);
                    else if (io.KeyCtrl) Toggle(i);
                    else Choose(i);
                    _cursorLine = i;
                }
                if (pressed && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
                {
                    if (!editable)
                    {
                        if (Follows(c)) Follow(c, work, mapId);
                    }
                    else if (CommandEdit.Movable(_commands, i)) BeginEdit(work, i);
                    else AskAdd(i);
                }
                else if (pressed && io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.Space, false)) Toggle(i);
                if (take && i == _picked)
                {
                    _cursorLine = i;
                    ImGuiP.FocusItem();
                }
                else if (ImGui.IsItemFocused() && _cursorLine != i)
                {
                    _cursorLine = i;
                    if (take) { }
                    else if (io.KeyShift) Extend(i);
                    else if (io.KeyCtrl) _picked = i;
                    else Choose(i);
                }
                if (ImGui.IsItemHovered())
                {
                    if (ImGui.IsMouseReleased(ImGuiMouseButton.Right))
                    {
                        if (lit) _picked = i;
                        else Choose(i);
                        (_menuLine, _openMenu) = (i, true);
                    }
                    if ((_warnings[i] ?? _unrun[i]) is { } note)
                    {
                        if (ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip)) WrappedTooltip(note);
                    }
                    else if (Follows(c) && !editable && HelpHovered()) ImGui.SetTooltip("Double-click or press Enter to follow.");
                }
                ImGui.SameLine(0, 0);
                float start = ImGui.GetCursorPosX();
                ImGui.SetCursorPosX(start + numberWidth - ImGui.CalcTextSize(_numbers[i]).X);
                ColoredText(PrefixGray, _numbers[i]);
                ImGui.SameLine(0, 0);
                float further = c.Code == Cmd.MessageLine ? textWidth : c.Code == Cmd.CommentLine ? commentWidth : c.Code == Cmd.ScriptLine ? scriptWidth : 0f;
                ImGui.SetCursorPosX(start + numberWidth + ImGui.GetStyle().ItemSpacing.X + c.Indent * indent + further);
                if (editable && c.Code is Cmd.EmptyLine or Cmd.End) ColoredText(PrefixGray, "@>");
                else
                {
                    var color = _warnings[i] != null ? warnedText : _unrun[i] != null ? Theme.Beyond : Color(_kinds[i]);
                    ColoredText(color, _lines[i]);
                    if (_aligned != null && _unsaid[row].Length > 0)
                    {
                        ImGui.SameLine(0, 0);
                        ColoredText(color, _unsaid[row]);
                    }
                }
                ImGui.PopID();
            }
        clipper.End();
        clipper.Destroy();
        _pair?.Scroll(this, rowHeight);

        int now = ImGui.GetFrameCount();
        if (ImGui.IsWindowFocused() && !io.WantTextInput)
        {
            Keys(work, mapId, stepped: _focusedFrame != now - 1);
            _focusedFrame = now;
        }
        DrawMenu(work, mapId);
        if (_openReplace && work.Game != null)
        {
            _openReplace = false;
            AskReplace(ReplaceTarget.Commands);
        }
        if (work.Game is { } open) DrawReplace(work.Settings, open);
        DrawEditor(work);
        DrawAdd(work);
        DrawGenerator(work);
        ImGui.EndChild();
    }

    private static void NoLine()
    {
        Vector2 at = ImGui.GetCursorScreenPos();
        float left = ImGui.GetWindowPos().X, gap = ImGui.GetStyle().ItemSpacing.Y;
        ImGui.GetWindowDrawList().AddRectFilled(new Vector2(left, at.Y - MathF.Floor(gap * 0.5f)),
            new Vector2(left + ImGui.GetWindowWidth(), at.Y + ImGui.GetTextLineHeight() + MathF.Ceiling(gap * 0.5f)), Rgba(0, 0, 0, 70));
        ImGui.Dummy(new Vector2(0f, ImGui.GetTextLineHeight()));
    }

    private int _addAt = -1, _addLast = -1;
    private bool _openAdd;
    private readonly ListFilter _addFilter = new();
    private readonly RowKeys _addKeys = new();
    private IReadOnlyList<(int Code, string Name, string Group)> _addable = [];

    private void AskAdd(int line)
    {
        if (Changed == null || _locked || _commands.Length == 0) return;
        (_addAt, _openAdd, _addFilter.Text) = (Math.Clamp(line, 0, _commands.Length - 1), true, "");
    }

    private void DrawAdd(Workspace work)
    {
        bool is2003 = work.Game?.Runtime.Commands2003 ?? false;
        if (_openAdd)
        {
            _openAdd = false;
            _addFilter.Refresh();
            _addable = CommandEdit.Addable(Battle, is2003);
            ImGui.OpenPopup("Add command");
        }
        if (!BeginDialog("Add command")) return;
        var all = _addable;
        float width = Em(24f);
        ImGui.SetNextItemWidth(width);
        FilterBox("##add_filter", "Filter by name", ref _addFilter.Text);
        bool entered = EnterPressed();
        _addFilter.Apply(all.Count, i => $"{all[i].Name} {all[i].Group}");
        var rows = _addFilter.Rows;
        int picked = entered && rows.Count > 0 ? rows[0] : -1;
        ImGui.BeginChild("##add_rows", new Vector2(width, ImGui.GetTextLineHeightWithSpacing() * 16f), ImGuiChildFlags.Borders | ImGuiChildFlags.NavFlattened);
        if (rows.Count == 0) ColoredText(Gray, "No command by that name.");
        _addKeys.Begin(rows.Count, row => all[rows[row]].Name, () => Math.Max(0, rows.FindIndex(i => all[i].Code == _addLast)));
        string group = "";
        for (int row = 0; row < rows.Count; row++)
        {
            int i = rows[row];
            if (all[i].Group != group && (group = all[i].Group).Length > 0) ImGui.SeparatorText(group);
            ImGui.PushStyleColor(ImGuiCol.Text, Color(CommandText.Kind(all[i].Code)));
            if (ImGui.Selectable(Id(all[i].Name, "##add", all[i].Code.ToString())) || EnterOnItem()) picked = i;
            ImGui.PopStyleColor();
            _addKeys.Row(row);
        }
        ImGui.EndChild();
        if (picked >= 0 && _addAt >= 0 && _addAt < _commands.Length && Changed != null && !_locked)
        {
            _addLast = all[picked].Code;
            var added = CommandEdit.NewCommand(_addLast, is2003);
            if (_mapId != 0 && CommandForms.Of(added[0].Code, is2003) is { } form)
                foreach (var param in form.Params)
                    if (param.Kind == ParamKind.Place && param.Index < added[0].Args.Length) added[0].Args[param.Index] = _mapId;
            int at = CommandEdit.InsertPoint(_commands, _addAt);
            var list = CommandEdit.Insert(_commands, _addAt, added);
            if (HasEditor(added[0].Code, is2003, work.Game?.Runtime.Maniac ?? false, added[0].Args)) BeginEdit(work, at, list);
            else
            {
                (_picked, _takeKeys) = (at + added.Length, true);
                Changed(list);
            }
            ImGui.CloseCurrentPopup();
        }
        if (CancelButton()) _takeKeys = true;
        ImGui.EndPopup();
    }

    private void Keys(Workspace work, int mapId, bool stepped)
    {
        var io = ImGui.GetIO();
        bool picked = _picked >= 0 && _picked < _commands.Length, enter = !stepped && EnterKey();
        if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.A, false)) ChooseAll();
        else if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.C, false)) CopyChosen(work);
        else if (MenuKey() && picked) (_menuLine, _openMenu) = (_picked, true);
        else if (Changed == null)
        {
            if (enter && picked && Follows(_commands[_picked])) Follow(_commands[_picked], work, mapId);
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.Delete, false)) DeleteChosen();
        else if (io.KeyCtrl && !_locked && ImGui.IsKeyPressed(ImGuiKey.H, false) && Tops().Count > 0) _openReplace = true;
        else if (io.KeyCtrl && !_locked && ImGui.IsKeyPressed(ImGuiKey.X, false))
        {
            CopyChosen(work);
            DeleteChosen();
        }
        else if (!picked) return;
        else if (ImGui.IsKeyPressed(ImGuiKey.Insert, false)) AskAdd(_picked);
        else if (enter)
        {
            if (CommandEdit.Movable(_commands, _picked)) BeginEdit(work, _picked);
            else AskAdd(_picked);
        }
        else if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.V, false)) Paste(work, _picked);
    }

    private void CopyChosen(Workspace work)
    {
        var tops = Tops();
        if (tops.Count == 0 || work.Game is not { } game) return;
        var block = new List<EventCommand>();
        foreach (int head in tops) block.AddRange(CommandEdit.Whole(_commands, head));
        Clips.Put(CommandClip.Copy(game, block, _text?.Encoding ?? game.Encoding));
    }

    private static CommandClip? Copied => Clips.Held(CommandClip.Kind, CommandClip.Of);

    private void DeleteChosen()
    {
        var tops = Tops();
        if (tops.Count == 0 || Changed == null || _locked) return;
        var list = _commands;
        for (int i = tops.Count - 1; i >= 0; i--) list = CommandEdit.Remove(list, tops[i]);
        (_picked, _takeKeys) = (Math.Min(tops[0], list.Length - 1), true);
        Changed(list);
    }

    private void Paste(Workspace work, int line)
    {
        if (Changed == null || _locked || line < 0 || line >= _commands.Length || work.Game is not { } game || Copied is not { } clip) return;
        if (work.Unpacked(game, "commands", clip.For, out var lost, out var lacks) is not { } pasted) return;
        (_picked, _takeKeys) = (CommandEdit.InsertPoint(_commands, line) + pasted.Length, true);
        Changed(CommandEdit.Insert(_commands, line, pasted));
        work.LogPasted("commands", lost, lacks);
    }

    private static void Follow(EventCommand c, Workspace work, int mapId)
    {
        if (c.PartyTarget is { } to)
        {
            work.OpenMap(new MapTarget(to.Map, to.X, to.Y));
        }
        else if (c.Code == Cmd.CallEvent && c.Arg(0) == 0)
        {
            work.OpenRecord(DbSections.CommonEvents, c.Arg(1));
        }
        else if (c.Code == Cmd.CallEvent && c.Arg(0) == 1 && mapId != 0 && c.Arg(1) <= MapEvent.MostId)
        {
            work.OpenMap(new MapTarget(mapId, -1, -1, c.Arg(1)));
        }
    }

    private void DrawMenu(Workspace work, int mapId)
    {
        if (_openMenu)
        {
            _openMenu = false;
            ImGui.OpenPopup("##command_menu");
        }
        if (!ImGui.BeginPopup("##command_menu")) return;
        if (_menuLine >= 0 && _menuLine < _commands.Length)
        {
            var c = _commands[_menuLine];
            bool movable = CommandEdit.Movable(_commands, _menuLine), any = Tops().Count > 0;
            if (Changed != null)
            {
                if (ImGui.MenuItem("Edit...", "Enter", false, movable)) BeginEdit(work, _menuLine);
                if (ImGui.MenuItem("Add command above...", "Ins", false, !_locked)) AskAdd(_menuLine);
                if (ImGui.MenuItem("Cut", "Ctrl+X", false, any && !_locked))
                {
                    CopyChosen(work);
                    DeleteChosen();
                }
                if (ImGui.MenuItem("Copy", "Ctrl+C", false, any)) CopyChosen(work);
                if (ImGui.MenuItem("Paste above", "Ctrl+V", false, Copied != null && !_locked)) Paste(work, _menuLine);
                if (ImGui.MenuItem("Delete", "Del", false, any && !_locked)) DeleteChosen();
                if (ImGui.MenuItem("Replace...", "Ctrl+H", false, any && !_locked)) _openReplace = true;
                ImGui.Separator();
            }
            else
            {
                if (ImGui.MenuItem("Copy", "Ctrl+C", false, any)) CopyChosen(work);
                ImGui.Separator();
            }
            if (ImGui.MenuItem("Copy line as text")) ImGui.SetClipboardText(_lines[_menuLine]);
            if (ImGui.MenuItem("Copy all lines as text"))
                ImGui.SetClipboardText(string.Join("\n", _commands.Select((cmd, i) => new string(' ', cmd.Indent * 2) + _lines[i])));
            if (Follows(c) && ImGui.MenuItem("Follow")) Follow(c, work, mapId);
            int sw = c.Code == Cmd.Switch && c.Arg(0) == 0 ? c.Arg(1) : c.Code == Cmd.Branch && c.Arg(0) == 0 ? c.Arg(1) : 0;
            int variable = c.Code == Cmd.Variable && c.Arg(0) == 0 ? c.Arg(1) : c.Code == Cmd.Branch && c.Arg(0) == 1 ? c.Arg(1) : 0;
            if (sw > 0 && ImGui.MenuItem($"Show uses of switch {sw:0000}"))
            {
                work.OpenRecord(DbSections.Switches, sw);
            }
            if (variable > 0 && ImGui.MenuItem($"Show uses of variable {variable:0000}"))
            {
                work.OpenRecord(DbSections.Variables, variable);
            }
        }
        ImGui.EndPopup();
    }
}
