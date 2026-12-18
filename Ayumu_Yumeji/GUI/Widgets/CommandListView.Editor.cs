using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class CommandListView
{
    private bool _editAdded, _editNextAdded;

    public bool Battle;

    public Func<IReadOnlyList<(int Id, string Name)>>? Events;

    public int Own;

    private readonly GraphicPicker _graphics = new();
    private readonly PlacePicker _places = new();
    private readonly TilePicker _tiles = new();
    private float _field, _joint;
    private readonly List<Row> _rows = [];
    private readonly List<float> _radios = [];
    private int _mapId;
    private string _tileset = "";
    private bool _tilesetStale;
    private readonly Dictionary<int, ((int Node, int X, int Y, bool MapOnly, int Version) Of, string Line)> _placeLines = [];

    // A Key Input with 10 arguments in an RPG Maker 2003 game was written by RPG Maker 2000 and uses its layout.
    private CommandDef? Form(int code, bool is2003) => CommandForms.Of(code, is2003 && !(code == Cmd.KeyInput && _editArgs.Count == 10));

    private static bool HasEditor(int code, bool is2003, bool maniac, IReadOnlyList<int> args) =>
        !CommandEdit.Known(code) ||
        CommandForms.Of(code, is2003) is { } def && (def.HasText || Array.Exists(def.Params, param => !param.Maniac || maniac || param.ManiacHeld(args)));

    private void BeginEdit(Workspace work, int line)
    {
        if (work.Game is not { } game || !CommandEdit.Movable(_commands, line)) return;
        bool is2003 = game.Runtime.Commands2003;
        int head = CommandEdit.Head(_commands, line);
        Choose(head);
        if (!HasEditor(_commands[head].Code, is2003, game.Runtime.Maniac, _commands[head].Args)) return;
        _editAdded = false;
        _editHead = head;
        var c = _commands[_editHead];
        _editCode = c.Code;
        _editText = CommandEdit.Text(_commands, _editHead, game.Encoding);
        _editArgs.Clear();
        _expressions.Clear();
        _expressionErrors.Clear();
        _editArgs.AddRange(c.Args);
        if (c.Code is Cmd.Branch or Cmd.BattleBranch)
        {
            while (_editArgs.Count < 6) _editArgs.Add(0);
            _editArgs[5] = CommandEdit.HasElse(_commands, _editHead) ? 1 : 0;
        }
        // RPG Maker 2000 before 1.50 stores one value for all four direction keys.
        if (c.Code == Cmd.KeyInput && !is2003 && _editArgs.Count is > 2 and < 10)
        {
            int directions = _editArgs[2];
            while (_editArgs.Count < 6) _editArgs.Add(0);
            while (_editArgs.Count < 10) _editArgs.Add(directions);
        }
        _editOriginal = _editArgs.Count;
        Array.Fill(_editPieces, "");
        if (Form(c.Code, is2003) is { HasPieces: true } form)
        {
            string[] held = form.PieceTexts(_editText, _editArgs);
            int at = 0;
            foreach (var piece in form.Pieces(_editArgs)) _editPieces[piece.Index] = held[at++];
        }
        _eventLabels.Clear();
        _placeLines.Clear();
        (_editRouteStale, _editChoicesStale, _tilesetStale) = (true, true, true);
        _openEdit = true;
    }

    private void Pad(CommandDef def, int count)
    {
        while (_editArgs.Count < count) _editArgs.Add(def.Absent(_editArgs, _editArgs.Count));
    }

    private readonly string[] _editPieces = new string[TextPieces.Segments];

    private string EditedText(CommandDef? def) =>
        def is { HasPieces: true } ? string.Concat(def.Pieces(_editArgs).Select(piece => _editPieces[piece.Index]))
        : def is { TextWhen.Length: > 0 } && !def.TextUsed(_editArgs) ? "" : _editText;

    private int[] EditedArgs(CommandDef? def) => [.. _editArgs.Take(def?.Kept(_editArgs, _editOriginal) ?? _editArgs.Count)];

    private bool _maniac;

    private bool Shown(ParamDef param, bool is2003) =>
        param.Used(_editArgs) && (!param.Only2003 || is2003 || param.Read(_editArgs) != 0) &&
        (!param.Maniac || _maniac || Form(_editCode, is2003)?.ManiacOnly(param, _editArgs) == true) && !(param.Plain && _maniac);

    private bool TextShown(CommandDef def, bool is2003) =>
        def.TextUsed(_editArgs) && !(def.TextAdded && def.TextWhen.All(when => when.Any(condition =>
            Array.Exists(def.Params, param => param.Maniac && param.Slot == condition.Slot && !Shown(param, is2003)))));

    private bool ChoiceShown(ParamDef param, int choice, bool is2003) =>
        param.Choices[choice].Length > 0 &&
        (is2003 || choice >= param.ChoiceOnly2003.Length || !param.ChoiceOnly2003[choice] ||
        param.Read(_editArgs) == param.First + choice) &&
        (_maniac || choice >= param.ChoiceManiac.Length || !param.ChoiceManiac[choice] || param.Read(_editArgs) == param.First + choice);

    private void DrawEditor(Workspace work)
    {
        if (_openEdit)
        {
            _openEdit = false;
            ImGui.OpenPopup("###edit_command");
        }
        if (!BeginDialog(Id(CommandEdit.Name(_editCode), "###edit_command")))
        {
            _places.Release();
            return;
        }
        if (work.Game is not { } game || _text == null || _editHead < 0 || _editHead >= _commands.Length)
        {
            ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
            return;
        }
        var encoding = game.Encoding;
        bool is2003 = game.Runtime.Commands2003, lines = _editCode is Cmd.ShowMessage or Cmd.Comment or Cmd.Script;
        _maniac = game.Runtime.Maniac;
        var def = Form(_editCode, is2003);
        bool focus = ImGui.IsWindowAppearing();
        Sources(game, work);
        if (def != null)
        {
            int need = def.TextIndex + 1;
            foreach (var param in def.Params)
                if (Shown(param, is2003))
                {
                    if (param.Kind == ParamKind.Expression && param.Shift >= 0) Anchor(def, param, is2003);
                    need = Math.Max(need, param.At(_editArgs) + param.Length(_editArgs));
                }
            Pad(def, need);
        }
        _field = Layout(def, is2003, Em(lines ? 34f : 26f));

        float label = 0f;
        if (def == null) label = LabelWidth("Text", "Parameters");
        else
        {
            if (TextShown(def, is2003)) label = LabelWidth(def.TextLabel);
            foreach (var param in def.Params)
                if (!param.SameRow && Shown(param, is2003)) label = MathF.Max(label, LabelWidth(param.Kind == ParamKind.Flag ? param.Group : param.Label));
        }
        if (_editCode == Cmd.ShowChoice) label = MathF.Max(label, LabelWidth("Choice 1"));
        if (_editCode == Cmd.OpenShop) label = MathF.Max(label, LabelWidth("Available items"));
        if (_editCode == Cmd.MoveEvent) _field = MathF.Max(_field, RouteEditor.Width - label);

        ImGui.BeginDisabled(_locked);

        if (_editCode == Cmd.ShowChoice)
        {
            if (_editChoicesStale)
            {
                _editChoicesStale = false;
                var held = _commands[_editHead].Code == Cmd.ShowChoice ? CommandEdit.ChoiceOptions(_commands, _editHead, encoding) : ["Yes", "No"];
                for (int i = 0; i < _editChoices.Length; i++) _editChoices[i] = i < held.Count ? held[i] : "";
            }
            for (int i = 0; i < _editChoices.Length; i++)
            {
                FormLabel(Id("Choice ", (i + 1).ToString()), label);
                if (focus && i == 0)
                {
                    ImGui.SetKeyboardFocusHere();
                    focus = false;
                }
                ImGui.SetNextItemWidth(_field);
                Input(Id("##choice", i.ToString()), ref _editChoices[i], 256);
            }
            _editText = string.Join("/", Options());
        }

        bool taken = false;
        if (def == null)
        {
            FormLabel("Text", label);
            ImGui.SetNextItemWidth(_field);
            Input("##text", ref _editText, 1024);
            DrawParameters(label, 0);
        }
        else if (_editCode == Cmd.Teleport)
        {
            var facing = Array.Find(def.Params, static param => param.Kind != ParamKind.Place);
            bool faces = facing != null && Shown(facing, is2003);
            if (focus)
                _places.Start(_editArgs[0], _editArgs[1], _editArgs[2], faces ? facing!.Choices : null, faces ? _editArgs[facing!.Index] - facing.First : 0);
            taken = _places.Body(game, work);
            (_editArgs[0], _editArgs[1], _editArgs[2]) = (_places.Node, _places.X, _places.Y);
            if (faces && _places.Direction >= 0) _editArgs[facing!.Index] = facing.First + _places.Direction;
        }
        else
        {
            string? group = null;
            bool text = TextShown(def, is2003);
            foreach (var row in _rows)
            {
                if (text && row.First >= def.TextAfter)
                {
                    DrawText(game, work, def, label, ref focus);
                    (group, text) = (null, false);
                }
                DrawRow(game, work, def, row, label, is2003, ref group, ref focus);
            }
            if (text) DrawText(game, work, def, label, ref focus);
        }

        if (_editCode == Cmd.OpenShop && _editArgs.Count >= 4)
        {
            var items = _sources[ParamKind.Item];
            float inner = ImGui.GetStyle().ItemInnerSpacing.X, remove = ButtonWidth("Remove") + inner;
            for (int i = 4; i < _editArgs.Count; i++)
            {
                FormLabel(i == 4 ? "Available items" : "", label);
                ImGui.PushID(i);
                int item = _editArgs[i];
                if (NamePicker.Number("##item", ref item, items.Count(), items.Name, _field - NumberWidth - inner - remove)) _editArgs[i] = item;
                ImGui.SameLine(0, inner);
                bool removed = ImGui.Button("Remove");
                ImGui.PopID();
                if (!removed) continue;
                _editArgs.RemoveAt(i);
                break;
            }
            FormLabel(_editArgs.Count == 4 ? "Available items" : "", label);
            if (ImGui.Button("Add")) _editArgs.Add(1);
            ImGui.SameLine(0, 0);
            ImGui.Dummy(new Vector2(MathF.Max(0f, _field - ButtonWidth("Add")), 0f));
        }

        if (_editCode == Cmd.MoveEvent && _editArgs.Count >= 4)
        {
            if (_editRouteStale)
            {
                _editRouteStale = false;
                _editRoute = MoveRoute.StepsFromArgs([.. _editArgs], 4, encoding);
                _route.Reset();
            }
            ImGui.Spacing();
            bool repeats = _editArgs[2] != 0, skips = _editArgs[3] != 0;
            if (_route.Draw("##route", _editRoute, Routes(game, work), ref repeats, ref skips))
            {
                (_editArgs[2], _editArgs[3]) = (repeats ? 1 : 0, skips ? 1 : 0);
                _editArgs.RemoveRange(4, _editArgs.Count - 4);
                _editArgs.AddRange(MoveRoute.ArgsFromSteps(_editRoute, encoding));
            }
        }

        ImGui.EndDisabled();
        ImGui.Spacing();
        var io = ImGui.GetIO();
        bool enter = !_locked && EnterKey() && ImGui.GetFrameCount() - NamePicker.PickedAt > 1 && !(_editCode == Cmd.Teleport && _places.TookEnter) &&
                     (io.KeyCtrl ? ImGui.IsWindowFocused(ImGuiFocusedFlags.ChildWindows | ImGuiFocusedFlags.NoPopupHierarchy)
                                 : ImGui.IsWindowFocused() && !lines && (io.WantTextInput || !io.NavVisible));
        var edited = new EventCommand(_editCode, 0, encoding.GetBytes(EditedText(def)), EditedArgs(def));
        var problems = CommandRules.Check(edited, Rules(work, game, _mapId));
        foreach (var problem in problems) ColoredText(problem.Error ? Red : Yellow, problem.Text);
        string[] unreadable = [.. ExpressionErrors(def)];
        foreach (string unread in unreadable) ColoredText(Red, unread);
        if (CommandRules.Note(edited, game.Runtime, is2003) is { } note)
        {
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + label + _field);
            ColoredText(Theme.Beyond, note);
            ImGui.PopTextWrapPos();
        }
        bool refused = problems.Exists(p => p.Error) || unreadable.Length > 0;
        ImGui.BeginDisabled(refused || _locked);
        bool ok = Theme.PrimaryButton("OK", DialogButton);
        ImGui.EndDisabled();
        if (!refused && !_locked && (ok || enter || taken))
        {
            // Older engines read one value for all four direction keys. Set it if any of them is allowed.
            if (_editCode == Cmd.KeyInput && def == CommandForms.Of(Cmd.KeyInput) && _editArgs.Count >= 10)
                _editArgs[2] = _editArgs[6] != 0 || _editArgs[7] != 0 || _editArgs[8] != 0 || _editArgs[9] != 0 ? 1 : 0;
            var replaced = CommandEdit.Replace(_commands, _editHead, _editCode, EditedText(def), EditedArgs(def), encoding,
                                               _editCode == Cmd.ShowChoice ? Options() : null);
            _picked = _editAdded ? Math.Min(CommandEdit.End(replaced, _editHead), replaced.Length - 1) : _editHead;
            _takeKeys = true;
            Changed?.Invoke(replaced);
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        if (CancelButton())
        {
            if (_editAdded) Choose(Math.Min(CommandEdit.End(_commands, _editHead), _commands.Length - 1));
            _takeKeys = true;
        }
        _graphics.Draw(game, work);
        _places.Draw(game, work);
        _tiles.Draw(game, work);
        ImGui.EndPopup();
    }

    private void DrawParameters(float label, int from)
    {
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        for (int i = from; i < _editArgs.Count; i++)
        {
            if ((i - from) % 4 == 0) FormLabel(i == from ? "Parameters" : "", label);
            else ImGui.SameLine(0, inner);
            int value = _editArgs[i];
            ImGui.SetNextItemWidth(NumberWidth);
            if (ImGui.InputInt(Id("##number", i.ToString()), ref value, 0, 0)) _editArgs[i] = value;
        }
        FormLabel(_editArgs.Count == from ? "Parameters" : "", label);
        if (ImGui.Button("Add")) _editArgs.Add(0);
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(_editArgs.Count == from);
        if (ImGui.Button("Remove")) _editArgs.RemoveAt(_editArgs.Count - 1);
        ImGui.EndDisabled();
    }

    private void Anchor(CommandDef def, ParamDef param, bool is2003)
    {
        int floor = 0;
        foreach (var other in def.Params)
            if (other != param && Shown(other, is2003)) floor = Math.Max(floor, other.At(_editArgs) + other.Length(_editArgs));
        if (param.Shift < _editArgs.Count && _editArgs[param.Shift] < floor) _editArgs[param.Shift] = floor;
    }

    private readonly Dictionary<int, string> _expressions = [], _expressionErrors = [];

    private void DrawExpression(CommandDef def, ParamDef param, float label)
    {
        int key = Array.IndexOf(def.Params, param), at = param.At(_editArgs);
        bool many = param.Kind == ParamKind.ExpressionList;
        if (!_expressions.ContainsKey(key))
        {
            bool read = ManiacExpression.TryRead([.. _editArgs.Skip(at).Take(param.Length(_editArgs))], many, out string held, out var failure);
            _expressions[key] = held;
            if (!read) _expressionErrors[key] = failure.Text;
        }
        string text = _expressions[key];
        FormLabel(param.Label, label);
        var style = ImGui.GetStyle();
        if (ImGui.InputTextMultiline(Id("##expression", key.ToString()), ref text, 2048, new Vector2(_field, ImGui.GetTextLineHeight() * 3f + style.FramePadding.Y * 2f)))
        {
            _expressions[key] = text;
            if (!ManiacExpression.TryWrite(text, many, out int[] words, out var error)) _expressionErrors[key] = error.Text;
            else
            {
                _expressionErrors.Remove(key);
                int old = param.Length(_editArgs);
                _editArgs.RemoveRange(at, old);
                _editArgs.InsertRange(at, words);
                if (param.Kind == ParamKind.Expression) _editArgs[at - 1] = words.Length;
                foreach (var pointed in def.Params)
                    if (pointed.Shift >= 0 && pointed != param && pointed.Used(_editArgs) && _editArgs[pointed.Shift] >= at + old)
                        _editArgs[pointed.Shift] += words.Length - old;
            }
        }
    }

    private IEnumerable<string> ExpressionErrors(CommandDef? def) =>
        def == null ? [] : _expressionErrors.Where(held => held.Key < def.Params.Length && def.Params[held.Key].Used(_editArgs)).Select(held => held.Value);

    private void DrawEvents(ParamDef param, float label)
    {
        float inner = ImGui.GetStyle().ItemInnerSpacing.X, remove = ButtonWidth("Remove") + inner;
        int first = param.At(_editArgs), count = param.Length(_editArgs);
        for (int i = 0; i < count; i++)
        {
            FormLabel("", label);
            ImGui.PushID(i);
            int value = _editArgs[first + i];
            DrawTarget(false, ref value, _field - remove);
            _editArgs[first + i] = value;
            ImGui.SameLine(0, inner);
            bool removed = ImGui.Button("Remove");
            ImGui.PopID();
            if (!removed) continue;
            _editArgs.RemoveAt(first + i);
            _editArgs[param.Counted]--;
            return;
        }
        FormLabel("", label);
        if (!ImGui.Button("Add")) return;
        _editArgs.Insert(first + count, 1);
        _editArgs[param.Counted]++;
    }

    private void DrawResults(Game game, Workspace work, CommandDef def, ParamDef param, float label, bool is2003)
    {
        float inner = ImGui.GetStyle().ItemInnerSpacing.X, remove = ButtonWidth("Remove") + inner, kind = ChoiceFit(CommandForms.ResultNames);
        int first = param.At(_editArgs), count = param.Length(_editArgs) / 2;
        for (int i = 0; i < count; i++)
        {
            FormLabel(i == 0 ? param.Label : "", label);
            ImGui.PushID(i);
            int type = _editArgs[first + i * 2], id = _editArgs[first + i * 2 + 1];
            ImGui.SetNextItemWidth(kind);
            if (ImGui.BeginCombo("##type", type >= 0 && type < CommandForms.ResultNames.Length ? CommandForms.ResultNames[type] : type.ToString()))
            {
                for (int k = 0; k < CommandForms.ResultNames.Length; k++)
                    if (ImGui.Selectable(CommandForms.ResultNames[k], k == type) && k != type) (_editArgs[first + i * 2], _editArgs[first + i * 2 + 1]) = (k, 1);
                ImGui.EndCombo();
            }
            ImGui.SameLine(0, inner);
            if (DrawParam(game, work, def, ResultPickers.ElementAtOrDefault(type) ?? ResultNumber, ref id, _field - kind - remove - inner, true, is2003))
                _editArgs[first + i * 2 + 1] = id;
            ImGui.SameLine(0, inner);
            bool removed = ImGui.Button("Remove");
            ImGui.PopID();
            if (!removed) continue;
            _editArgs.RemoveRange(first + i * 2, 2);
            _editArgs[param.Counted]--;
            return;
        }
        FormLabel(count == 0 ? param.Label : "", label);
        if (!ImGui.Button("Add")) return;
        _editArgs.InsertRange(first + count * 2, [2, 1]);
        _editArgs[param.Counted]++;
    }

    private void DrawJson(float label)
    {
        bool pathText = _editArgs[8] == 0, jsonText = _editArgs[2] == 0;
        int split = pathText ? Math.Clamp(_editArgs[9], 0, _editText.Length) : 0;
        string path = pathText ? _editText[..split] : "", json = jsonText ? _editText[split..] : "";
        bool typed = false;
        if (pathText)
        {
            FormLabel("Path text", label);
            ImGui.SetNextItemWidth(_field);
            typed |= Input("##path", ref path, 1024);
        }
        if (jsonText)
        {
            FormLabel("JSON text", label);
            ImGui.SetNextItemWidth(_field);
            typed |= Input("##json", ref json, 4096);
        }
        if (!typed) return;
        _editText = path + json;
        if (pathText) _editArgs[9] = path.Length;
        if (jsonText) _editArgs[3] = json.Length;
    }

    private void DrawText(Game game, Workspace work, CommandDef def, float label, ref bool focus)
    {
        if (_editCode == Cmd.ProcessJson)
        {
            DrawJson(label);
            return;
        }
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X;
        FormLabel(def.TextLabel, label);
        string folder = def.FolderFor(_editArgs);
        if (def.TextIndex >= 0 && !Resources.IsSound(folder))
        {
            bool face = folder == "FaceSet";
            uint field = ImGui.GetID("##graphic");
            Vector2 size = face ? new Vector2(Em(6f)) : new Vector2(Em(4.5f), Em(6f));
            Vector2 at = GameArt.Box("##graphic", size);
            bool ask = ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
            int index = _editArgs[def.TextIndex];
            if (_editText.Length > 0 && work.Previews.Get(game, folder, _editText) is { } sheet)
            {
                var dl = ImGui.GetWindowDrawList();
                if (face) GameArt.Face(dl, sheet, index, at + Vector2.One, size - new Vector2(2f));
                else GameArt.Walking(dl, sheet, index, at + Vector2.One, size - new Vector2(2f), ImGui.GetTime());
            }
            ImGui.SameLine(0, inner);
            ImGui.BeginGroup();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(_editText.Length == 0 ? "(none)" : _editText);
            ask |= ImGui.Button("Set...");
            ImGui.EndGroup();
            if (ask) _graphics.Ask(field, def.TextLabel, folder, _editText, index, face ? GraphicKind.Face : GraphicKind.Character);
            if (_graphics.Took(field, out string name, out int picked)) (_editText, _editArgs[def.TextIndex]) = (name, picked);
            return;
        }
        if (focus)
        {
            ImGui.SetKeyboardFocusHere();
            focus = false;
        }
        if (def.Lines)
        {
            if (_editCode == Cmd.ShowMessage) DrawMessage();
            else ImGui.InputTextMultiline("##text", ref _editText, 4096, new Vector2(_field, ImGui.GetTextLineHeight() * 8f + style.FramePadding.Y * 2f));
        }
        else if (folder.Length > 0)
        {
            bool audio = folder is "Music" or "Sound";
            string file = audio && _editText == "(OFF)" ? "" : _editText;
            ImGui.SetNextItemWidth(_field);
            if (NamePicker.Name("##text", ref file, Files(game, folder), audio ? "(OFF)" : "(none)", Pictures(game, work, folder)))
                _editText = audio && file.Length == 0 ? "(OFF)" : file;
            if (!audio) return;
            ImGui.SameLine(0, inner);
            bool playing = work.IsPlaying(folder, _editText);
            if (!PlayButton("##play", playing)) return;
            int at = _editCode switch { Cmd.PlayBgm => 1, Cmd.SystemBgm => 2, Cmd.SystemSe => 1, Cmd.AddMoveRoute => 2, _ => 0 };
            int Number(int index, int fallback) => index < _editArgs.Count ? _editArgs[index] : fallback;
            if (playing) work.Player(folder).Stop();
            else work.PlaySound(folder, _editText, Number(at, 100), Number(at + 1, 100), Number(at + 2, 50));
        }
        else
        {
            ImGui.SetNextItemWidth(_field);
            Input("##text", ref _editText, 1024);
        }
    }

    private void DrawMessage()
    {
        var guides = TextGuides.Begin(_editText, TextGuides.Message);
        ImGui.InputTextMultiline("##text", ref _editText, 4096, new Vector2(_field, ImGui.GetTextLineHeight() * 4f + ImGui.GetStyle().FramePadding.Y * 2f));
        guides.End("##text");
    }

    private void DrawRow(Game game, Workspace work, CommandDef def, Row row, float label, bool is2003, ref string? group, ref bool focus)
    {
        var (first, last, alone) = row;
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        var lead = def.Params[first];
        for (int k = first; k <= last; k++)
            if (k == first || Shown(def.Params[k], is2003))
                Pad(def, def.Params[k].At(_editArgs) + def.Params[k].Length(_editArgs));
        if (lead.Kind == ParamKind.Events)
        {
            DrawEvents(lead, label);
            return;
        }
        if (lead.Kind == ParamKind.Results)
        {
            DrawResults(game, work, def, lead, label, is2003);
            return;
        }
        if (lead.Kind == ParamKind.Rest)
        {
            DrawParameters(label, lead.Index);
            return;
        }
        if (lead.Kind is ParamKind.Expression or ParamKind.ExpressionTail or ParamKind.ExpressionList)
        {
            DrawExpression(def, lead, label);
            return;
        }
        if (lead.Kind == ParamKind.Flag)
        {
            FormLabel(lead.Group == group ? "" : lead.Group, label);
            group = lead.Group;
        }
        else
        {
            if (lead.Group.Length > 0 && lead.Group != group)
            {
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(lead.Group);
            }
            if (lead.Kind == ParamKind.Tile && Chipset(game, work) != null) ImGui.SetCursorPosY(ImGui.GetCursorPosY() + TileLift);
            FormLabel(lead.Label, label);
            group = lead.Group.Length > 0 ? lead.Group : null;
        }

        var (taken, open) = Measure(def, row, is2003);
        float share = open > 0 ? MathF.Max(Em(8f), (_field - taken) / open) : 0f;
        float start = ImGui.GetCursorPosX();

        for (int k = first; k <= last; k++)
        {
            var param = def.Params[k];
            if (k > first)
            {
                if (!Shown(param, is2003)) continue;
                float pad = param.Label.Length > 0 ? _joint - TextWidth(param.Label) : 0f, before = MathF.Floor(pad * 0.5f);
                if (param.Kind == ParamKind.Options && param.Label.Length == 0) ImGui.SameLine(MathF.Round(start + _field - Natural(param, false, is2003)), 0);
                else ImGui.SameLine(0, inner + before);
                if (param.Label.Length > 0)
                {
                    ImGui.TextUnformatted(param.Label);
                    ImGui.SameLine(0, inner + pad - before);
                }
            }
            ImGui.PushID(HashCode.Combine(param.Index, param.Kind, param.Nibble, param.Shift));
            if (focus && param.Kind is not (ParamKind.Choice or ParamKind.Options or ParamKind.Flag or ParamKind.Target or ParamKind.Event or
                                            ParamKind.Slider or ParamKind.Place or ParamKind.Square or ParamKind.Tile or ParamKind.TintSample or
                                            ParamKind.FlashSample or ParamKind.Segment))
            {
                ImGui.SetKeyboardFocusHere();
                focus = false;
            }
            int value = param.Read(_editArgs), at = param.At(_editArgs);
            float natural = Natural(param, alone, is2003);
            int previous = value;
            if (DrawParam(game, work, def, param, ref value, natural < 0f ? share : natural, alone, is2003))
            {
                _editArgs[at] = param.Slot.Written(_editArgs[at], value);
                if (param.Kind == ParamKind.Number) Follow(def, param.Index, previous, value);
            }
            ImGui.PopID();
            if (param.After.Length > 0)
            {
                ImGui.SameLine(0, inner);
                ImGui.TextUnformatted(param.After);
            }
        }
    }

    private void Follow(CommandDef def, int source, int before, int after)
    {
        foreach (int echo in def.Echoing(source))
            if (echo < _editArgs.Count && (_editArgs[echo] & 0xFF) == before) _editArgs[echo] = _editArgs[echo] & ~0xFF | after;
    }

    private readonly record struct Row(int First, int Last, bool Alone);

    private float Layout(CommandDef? def, bool is2003, float wide)
    {
        _rows.Clear();
        _radios.Clear();
        _joint = 0f;
        if (def == null) return wide;
        float inner = ImGui.GetStyle().ItemInnerSpacing.X, frame = ImGui.GetFrameHeight(), least = 0f;
        for (int i = 0; i < def.Params.Length; i++)
        {
            if (!Shown(def.Params[i], is2003)) continue;
            int last = i;
            bool alone = true;
            while (last + 1 < def.Params.Length && def.Params[last + 1].SameRow)
            {
                var next = def.Params[++last];
                if (!Shown(next, is2003)) continue;
                alone = false;
                if (next.Label.Length > 0) _joint = MathF.Max(_joint, TextWidth(next.Label));
            }
            _rows.Add(new Row(i, last, alone));
            var lead = def.Params[i];
            if (lead.Kind == ParamKind.Options && alone)
            {
                int shown = 0;
                foreach (int c in lead.Listed)
                {
                    if (!ChoiceShown(lead, c, is2003)) continue;
                    float radio = frame + inner + TextWidth(lead.Choices[c]);
                    if (shown == _radios.Count) _radios.Add(radio);
                    else _radios[shown] = MathF.Max(_radios[shown], radio);
                    shown++;
                }
            }
            i = last;
        }
        _combo = 0f;
        foreach (var row in _rows)
            for (int k = row.First; k <= row.Last; k++)
            {
                var param = def.Params[k];
                if (k > row.First && !Shown(param, is2003)) continue;
                if (param.Kind == ParamKind.Choice && !row.Alone) _combo = MathF.Max(_combo, ChoiceFit(param.Choices.Where(c => c.Length > 0)));
                else if (param.Kind == ParamKind.Segment) _combo = MathF.Max(_combo, ChoiceFit(CommandForms.WordingNames));
            }
        foreach (var row in _rows)
        {
            var (taken, open) = Measure(def, row, is2003);
            least = MathF.Max(least, taken + open * Em(8f));
        }
        return MathF.Max(wide - Tail(def, is2003), least);
    }

    private (float Taken, int Open) Measure(CommandDef def, Row row, bool is2003)
    {
        float inner = ImGui.GetStyle().ItemInnerSpacing.X, taken = 0f;
        int open = 0;
        for (int k = row.First; k <= row.Last; k++)
        {
            var param = def.Params[k];
            if (k > row.First && !Shown(param, is2003)) continue;
            if (k > row.First) taken += inner + (param.Label.Length > 0 ? _joint + inner : 0f);
            float natural = Natural(param, row.Alone, is2003);
            if (natural < 0f) open++;
            else taken += natural;
            if (param.After.Length > 0 && !InTail(param, is2003)) taken += inner + TextWidth(param.After);
        }
        return (taken, open);
    }

    private float Tail(CommandDef def, bool is2003)
    {
        float widest = def.TextUsed(_editArgs) && def.FolderFor(_editArgs) is "Music" or "Sound" ? ImGui.GetFrameHeight() : 0f;
        foreach (var param in def.Params)
            if (InTail(param, is2003) && Shown(param, is2003)) widest = MathF.Max(widest, TextWidth(param.After));
        return widest > 0f ? ImGui.GetStyle().ItemInnerSpacing.X + widest : 0f;
    }

    private bool InTail(ParamDef param, bool is2003) => param.After.Length > 0 && Natural(param, false, is2003) < 0f;

    private float Natural(ParamDef param, bool alone, bool is2003)
    {
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X, frame = ImGui.GetFrameHeight();
        switch (param.Kind)
        {
            case ParamKind.Number:
                return NumberWidth;
            case ParamKind.Time:
                return ShortNumberWidth * 2f + TextWidth("min") + TextWidth("sec") + inner * 3f;
            case ParamKind.Flag:
                return frame + inner + TextWidth(param.Label);
            case ParamKind.Options:
            {
                float width = 0f, rest = 0f;
                int shown = 0;
                foreach (int i in param.Listed)
                {
                    if (!ChoiceShown(param, i, is2003)) continue;
                    float radio = frame + inner + TextWidth(param.Choices[i]);
                    width += (shown > 0 ? rest + Em(1.2f) : 0f) + radio;
                    rest = alone && shown < _radios.Count ? _radios[shown] - radio : 0f;
                    shown++;
                }
                return width;
            }
            case ParamKind.Choice when !alone:
                return MathF.Max(ChoiceFit(param.Choices), _combo);
            default:
                return -1f;
        }
    }

    private float _combo;

    private static float ChoiceFit(IEnumerable<string> choices) =>
        choices.Max(TextWidth) + ImGui.GetStyle().FramePadding.X * 2f + ImGui.GetFrameHeight();

    private List<string> Options()
    {
        int count = 1;
        for (int i = 0; i < _editChoices.Length; i++)
            if (_editChoices[i].Length > 0) count = i + 1;
        return [.. _editChoices.AsSpan(0, count)];
    }

    private Game? _sourcesOf;
    private readonly Dictionary<ParamKind, (Func<int> Count, Func<int, string> Name, bool Grows)> _sources = [];
    private readonly Dictionary<string, List<string>> _files = [];
    private readonly Dictionary<string, Func<string, Texture?>> _pictures = [];

    private void Sources(Game game, Workspace work)
    {
        if (ReferenceEquals(_sourcesOf, game)) return;
        _sourcesOf = game;
        _sources.Clear();
        _files.Clear();
        _pictures.Clear();
        (Func<int>, Func<int, string>, bool) Table(DbSection section) =>
            (() => game.Database.Count(section), id => work.Term(game.Database.Name(section, id)), DbSections.Grows(section));
        _sources[ParamKind.Switch] = Table(DbSections.Switches);
        _sources[ParamKind.StringVariable] = Table(DbSections.StringVariables);
        _sources[ParamKind.Variable] = Table(DbSections.Variables);
        _sources[ParamKind.Item] = Table(DbSections.Items);
        _sources[ParamKind.Actor] = Table(DbSections.Actors);
        _sources[ParamKind.Skill] = Table(DbSections.Skills);
        _sources[ParamKind.State] = Table(DbSections.States);
        _sources[ParamKind.CommonEvent] = Table(DbSections.CommonEvents);
        _sources[ParamKind.Animation] = Table(DbSections.Animations);
        _sources[ParamKind.Tileset] = Table(DbSections.Tilesets);
        _sources[ParamKind.Troop] = Table(DbSections.Troops);
        _sources[ParamKind.Class] = Table(DbSections.Classes);
        _sources[ParamKind.Terrain] = Table(DbSections.Terrain);
        _sources[ParamKind.BattleCommand] = (() => game.Database.BattleCommandCount, id => work.Term(game.Database.BattleCommandName(id)), false);
    }

    private List<string> Files(Game game, string folder)
    {
        if (!_files.TryGetValue(folder, out var names))
            _files[folder] = names = Resources.IsSound(folder) ? game.FileNames(folder) : game.AssetNames(folder);
        return names;
    }

    private Func<string, Texture?>? Pictures(Game game, Workspace work, string folder)
    {
        if (Resources.IsSound(folder)) return null;
        if (!_pictures.TryGetValue(folder, out var picture)) _pictures[folder] = picture = name => work.Previews.Get(game, folder, name);
        return picture;
    }

    private RouteSources? _routeSources;
    private Game? _routeSourcesOf;

    private RouteSources Routes(Game game, Workspace work)
    {
        if (_routeSources == null || !ReferenceEquals(_routeSourcesOf, game))
        {
            _routeSourcesOf = game;
            var switches = _sources[ParamKind.Switch];
            _routeSources = new RouteSources(switches.Count, switches.Name, Files(game, "CharSet"), Pictures(game, work, "CharSet"), Files(game, "Sound"), work);
        }
        return _routeSources;
    }

    private bool DrawParam(Game game, Workspace work, CommandDef def, ParamDef param, ref int value, float width, bool alone, bool is2003)
    {
        int before = value;
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        switch (param.Kind)
        {
            case ParamKind.Number:
                ImGui.SetNextItemWidth(width);
                if (NumberInput("##v", ref value, game.Runtime.Note(CommandRules.MeasureOf(_editCode, param, _editArgs), value)) && param.Bounded)
                    value = Math.Clamp(value, param.Min, param.Most);
                break;
            case ParamKind.Time:
            {
                int minutes = value / 60, seconds = value % 60;
                ImGui.SetNextItemWidth(ShortNumberWidth);
                bool typed = ImGui.InputInt("##min", ref minutes, 0, 0);
                ImGui.SameLine(0, inner);
                ImGui.TextUnformatted("min");
                ImGui.SameLine(0, inner);
                ImGui.SetNextItemWidth(ShortNumberWidth);
                typed |= ImGui.InputInt("##sec", ref seconds, 0, 0);
                ImGui.SameLine(0, inner);
                ImGui.TextUnformatted("sec");
                if (typed) value = PlayerLimits.Seconds(minutes, seconds);
                break;
            }
            case ParamKind.Flag:
                bool on = param.Mask == 0 ? value != 0 : (value & param.Mask) != 0;
                if (ImGui.Checkbox(Id(param.Label, "##v"), ref on))
                    value = param.Mask == 0 ? (on ? 1 : 0) : on ? value | param.Mask : value & ~param.Mask;
                break;
            case ParamKind.Options:
            {
                float rest = 0f;
                int shown = 0;
                foreach (int i in param.Listed)
                {
                    if (!ChoiceShown(param, i, is2003)) continue;
                    if (shown > 0) ImGui.SameLine(0, rest + Em(1.2f));
                    if (ImGui.RadioButton(param.Choices[i], value == param.First + i)) value = param.First + i;
                    rest = alone && shown < _radios.Count ? _radios[shown] - ImGui.GetItemRectSize().X : 0f;
                    shown++;
                }
                break;
            }
            case ParamKind.Choice:
            {
                int at = value - param.First;
                ImGui.SetNextItemWidth(width);
                if (ImGui.BeginCombo("##v", at >= 0 && at < param.Choices.Length ? param.Choices[at] : value.ToString()))
                {
                    foreach (int i in param.Listed)
                        if (ChoiceShown(param, i, is2003) && ImGui.Selectable(param.Choices[i], i == at)) value = param.First + i;
                    ImGui.EndCombo();
                }
                break;
            }
            case ParamKind.Slider:
            {
                int shown = value / param.Scale;
                ImGui.SetNextItemWidth(width - NumberWidth - inner);
                bool moved = ImGui.SliderInt("##slide", ref shown, param.Min, param.Max, "");
                ImGui.SameLine(0, inner);
                ImGui.SetNextItemWidth(NumberWidth);
                moved |= ImGui.InputInt("##v", ref shown, 0, 0);
                if (moved) value = Math.Clamp(shown, param.Min, param.Most) * param.Scale;
                break;
            }
            case ParamKind.Target or ParamKind.Event:
                DrawTarget(param.Kind == ParamKind.Target, ref value, width);
                break;
            case ParamKind.Place or ParamKind.Square:
                DrawPlace(game, work, def, param, ref value, width);
                break;
            case ParamKind.Tile:
                DrawTile(game, work, param, ref value);
                break;
            case ParamKind.Part:
                DrawPart(def, param, width);
                break;
            case ParamKind.Segment:
                DrawSegment(game, work, def, param, width, is2003);
                break;
            case ParamKind.TintSample:
                ColorSample.Tint(width, value, _editArgs[param.Index + 1], _editArgs[param.Index + 2], _editArgs[param.Index + 3]);
                break;
            case ParamKind.FlashSample:
                ColorSample.Flash(width, value, _editArgs[param.Index + 1], _editArgs[param.Index + 2], _editArgs[param.Index + 3]);
                break;
            default:
                if (param.Kind == ParamKind.Terrain && value < 1) value = 1;
                if (_sources.TryGetValue(param.Kind, out var source))
                {
                    bool first = param.Zero.Length > 0 && param.ZeroIs != 0;
                    int shown = first && value == param.ZeroIs ? 0 : value;
                    if (NamePicker.Number("##v", ref shown, source.Count(), source.Name, width - NumberWidth - inner, zero: param.Zero, grows: source.Grows))
                        value = first && shown == 0 ? param.ZeroIs : shown;
                }
                else
                {
                    ImGui.SetNextItemWidth(NumberWidth);
                    ImGui.InputInt("##v", ref value, 0, 0);
                }
                break;
        }
        return value != before;
    }

    private void DrawPart(CommandDef def, ParamDef param, float width)
    {
        if (param.Reference >= 0) Pad(def, param.Reference + 1);
        ImGui.SetNextItemWidth(width);
        if (Input("##piece", ref _editPieces[param.Index], 1024) && param.Reference >= 0) _editArgs[param.Reference] = TextPieces.Length(_editPieces[param.Index]);
    }

    private static readonly ParamDef StringChoice = new(0, "", ParamKind.StringVariable, [], []), VariableChoice = new(0, "", ParamKind.Variable, [], []);

    private static readonly ParamDef SwitchChoice = new(0, "", ParamKind.Switch, [], []), ResultNumber = new(0, "", ParamKind.Number, [], []);
    private static readonly ParamDef[] ResultPickers = [SwitchChoice, VariableChoice, VariableChoice, VariableChoice, StringChoice, VariableChoice];

    private void DrawSegment(Game game, Workspace work, CommandDef def, ParamDef param, float width, bool is2003)
    {
        var style = ImGui.GetStyle();
        float inner = style.ItemInnerSpacing.X, combo = _combo;
        var (modes, texts) = TextPieces.Split(_editText);
        int part = param.Index, mode = modes[part];
        ImGui.SetNextItemWidth(combo);
        bool changed = false;
        if (ImGui.BeginCombo("##mode", CommandForms.WordingNames[mode]))
        {
            for (int i = 0; i < CommandForms.WordingNames.Length; i++)
                if (ImGui.Selectable(CommandForms.WordingNames[i], i == mode) && i != mode)
                {
                    modes[part] = i;
                    texts[part] = i == 0 || param.Reference >= 0 ? "" : TextPieces.Reference(1);
                    changed = true;
                }
            ImGui.EndCombo();
        }
        ImGui.SameLine(0, inner);
        float rest = width - combo - inner;
        if (mode == 0)
        {
            ImGui.SetNextItemWidth(rest);
            if (param.Folder.Length > 0) changed |= NamePicker.Name("##text", ref texts[part], Files(game, param.Folder), "(none)", Pictures(game, work, param.Folder));
            else changed |= Input("##text", ref texts[part], 1024);
        }
        else
        {
            Pad(def, param.Reference + 1);
            int id = param.Reference >= 0 ? _editArgs[param.Reference] : TextPieces.Referred(texts[part]) ?? 0;
            if (DrawParam(game, work, def, mode == 1 ? StringChoice : VariableChoice, ref id, rest, true, is2003))
            {
                if (param.Reference >= 0) _editArgs[param.Reference] = id;
                else texts[part] = TextPieces.Reference(id);
                changed = true;
            }
        }
        if (changed) _editText = TextPieces.Join(modes, texts);
    }

    private int OwnMap(Game game, Workspace work) =>
        _mapId != 0 ? _mapId : game.HasMap(work.Settings.MapId) ? work.Settings.MapId : game.Tree.StartMap;

    private void DrawPlace(Game game, Workspace work, CommandDef def, ParamDef param, ref int value, float width)
    {
        bool own = param.Kind == ParamKind.Square;
        int at = param.Index + (own ? 0 : 1), x = _editArgs[at], y = _editArgs[at + 1];
        bool mapOnly = _editCode == Cmd.TeleportTargets && _editArgs[0] != 0;
        var of = (own ? 0 : value, x, y, mapOnly, work.GameVersion);
        if (!_placeLines.TryGetValue(param.Index, out var kept) || kept.Of != of)
            _placeLines[param.Index] = kept = (of, own ? CommandText.Square(x, y) : mapOnly ? _text!.Node(value) : _text!.Place(value, x, y));
        string line = kept.Line;
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        uint field = ImGui.GetID("##place");
        ImGui.SetNextItemWidth(width - ButtonWidth("...") - inner);
        Input("##place", ref line, 512, ImGuiInputTextFlags.ReadOnly);
        bool ask = ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
        ImGui.SameLine(0, inner);
        ask |= ImGui.Button("...");
        if (ask)
        {
            string title = param.Label;
            for (int i = Array.IndexOf(def.Params, param); title.Length == 0 && i >= 0; i--) title = def.Params[i].Label;
            if (own) _places.Ask(field, title, OwnMap(game, work), x, y, tree: _mapId == 0);
            else _places.Ask(field, title, value, x, y, areas: _editCode is Cmd.TeleportTargets or Cmd.EscapeTarget);
        }
        if (!_places.Took(field, out int node, out int toX, out int toY)) return;
        if (!own) value = node;
        (_editArgs[at], _editArgs[at + 1]) = (toX, toY);
    }

    private Texture? Chipset(Game game, Workspace work)
    {
        if (_tilesetStale)
        {
            _tilesetStale = false;
            int chipset = 1, map = OwnMap(game, work);
            try { chipset = (work.MapInMemory?.Invoke(map) ?? game.LoadMap(map)).ChipsetId; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or IndexOutOfRangeException or ArgumentException) { }
            _tileset = game.Database.Chipsets.TryGetValue(chipset, out var found) ? found.File : "";
        }
        return work.Previews.Get(game, "ChipSet", _tileset, keyed: true);
    }

    private static float TileSide => TileSet.Size * TilePicker.Zoom + 2f;

    private static float TileLift => MathF.Floor((TileSide - ImGui.GetFrameHeight()) * 0.5f);

    private void DrawTile(Game game, Workspace work, ParamDef param, ref int value)
    {
        if (Chipset(game, work) is not { } picture)
        {
            ImGui.SetNextItemWidth(NumberWidth);
            if (ImGui.InputInt("##v", ref value, 0, 0)) value = Math.Clamp(value, param.Min, param.Max);
            return;
        }
        bool upper = _editArgs[0] != 0;
        uint field = ImGui.GetID("##tile");
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() - TileLift);
        Vector2 at = GameArt.Box("##tile", new Vector2(TileSide));
        bool ask = ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
        var dl = ImGui.GetWindowDrawList();
        Sampling.Pixel(dl);
        TilePicker.Tile(dl, picture, upper, value, at + Vector2.One, TilePicker.Zoom);
        Sampling.Smooth(dl);
        ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
        ask |= ImGui.Button("Set...");
        if (ask) _tiles.Ask(field, _tileset, upper, value);
        if (_tiles.Took(field, out int picked)) value = picked;
    }

    private static readonly string[] Targets = ["Player", "Boat", "Ship", "Airship", "This event"];
    private readonly Dictionary<int, string> _eventLabels = [];

    private static int RowOf(IReadOnlyList<(int Id, string Name)> events, int id)
    {
        for (int i = 0; i < events.Count; i++)
            if (events[i].Id == id) return i;
        return -1;
    }

    private string EventLabel(IReadOnlyList<(int Id, string Name)>? events, int id)
    {
        if (_eventLabels.TryGetValue(id, out string? label)) return label;
        string name = "";
        if (events != null)
            foreach (var (known, named) in events)
                if (known == id) name = named;
        return _eventLabels[id] = name.Length > 0 ? $"{id:0000}: {name}" : $"EV{id:0000}";
    }

    private void DrawTarget(bool vehicles, ref int value, float width)
    {
        var events = Events?.Invoke();
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        bool special = value is >= 10001 and <= 10005, typed = events == null && !special;
        int first = vehicles ? 0 : 4;
        ImGui.SetNextItemWidth(typed ? width - NumberWidth - inner : width);
        if (events != null)
        {
            int targets = Targets.Length - first, at = RowOf(events, value), own = RowOf(events, Own);
            int current = special ? (value - 10001 >= first ? value - 10001 - first : -1) : at < 0 ? -1 : targets + at;
            int picked = NamePicker.Pick("##v", special ? Targets[value - 10001] : EventLabel(events, value), targets + events.Count,
                                         i => i < targets ? Targets[first + i] : EventLabel(events, events[i - targets].Id), current,
                                         around: at < 0 && own >= 0 ? targets + own : -1);
            if (picked >= 0) value = picked < targets ? 10001 + first + picked : events[picked - targets].Id;
            return;
        }
        if (ImGui.BeginCombo("##v", special ? Targets[value - 10001] : "Event ID"))
        {
            for (int i = first; i < Targets.Length; i++)
                if (ImGui.Selectable(Targets[i], value == 10001 + i)) value = 10001 + i;
            if (ImGui.Selectable("Event ID", !special) && special) value = 1;
            ImGui.EndCombo();
        }
        if (!typed) return;
        ImGui.SameLine(0, inner);
        ImGui.SetNextItemWidth(NumberWidth);
        if (ImGui.InputInt("##event", ref value, 0, 0)) value = Math.Max(1, value);
    }
}
