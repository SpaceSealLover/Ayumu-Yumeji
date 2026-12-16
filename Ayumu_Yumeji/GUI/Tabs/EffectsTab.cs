using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class EffectsTab(Workspace work) : ITab
{
    public string Title => "Effects";
    public bool Available => work.Settings.Experiment("effects");

    private List<Effect> _effects = [];
    private (Game? Game, int Version) _foundFor;
    private int _picked;
    private float _listWidth;
    private readonly RecordForm _form = new(work);
    private readonly GraphicPicker _graphics = new();
    private const uint GraphicField = 1;
    private string _newName = "", _newGraphic = "";
    private int _newIndex;
    private bool _openNew;

    public void Draw()
    {
        if (work.Game is not { } game)
        {
            ColoredText(Gray, "Open a game on the Game tab first.");
            return;
        }
        var db = game.Database;
        if (!ImGui.GetIO().WantTextInput && db.Refresh()) work.GameChanged();
        if (_foundFor != (game, db.Version))
        {
            _foundFor = (game, db.Version);
            _effects = Effects.Find(db);
        }
        _form.Bind(game);

        ImGui.BeginDisabled(work.ReadOnly);
        if (Glyphs.Button("New effect...", Glyph.Add)) (_newName, _newGraphic, _newIndex, _openNew) = ("", "", 0, true);
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            WrappedTooltip(work.ReadOnly ? "The game is open read-only." : "Makes a Switch item that changes the actor's graphic when used, and changes it back when used again.");
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ColoredText(Gray, _effects.Count == 0 ? "No effects found." : Words.Counted(_effects.Count, "effect"));
        if (HelpHovered()) WrappedTooltip("Effects are the Switch items whose switch starts a common event that changes an actor's graphic, or calls a common event that does.");
        bool asking = DrawNew(game);
        if (_effects.Count == 0) return;

        int shown = Math.Max(0, _effects.FindIndex(e => e.Items[0] == _picked));
        float avail = ImGui.GetContentRegionAvail().X;
        if (_listWidth <= 0f) _listWidth = Math.Clamp(avail * 0.17f, Em(12f), Em(19f));
        _listWidth = Math.Clamp(_listWidth, Em(8f), MathF.Max(Em(8f), avail - Em(20f)));
        ImGui.BeginChild("##effect_list", new Vector2(_listWidth, 0));
        for (int i = 0; i < _effects.Count; i++)
        {
            int item = _effects[i].Items[0];
            ImGui.PushID(item);
            if (ImGui.Selectable("##effect", i == shown)) _picked = item;
            ImGui.SameLine(0, 0);
            TextFitted($"{item:0000}: {work.Term(db.ItemName(item))}");
            ImGui.PopID();
        }
        ImGui.EndChild();
        ImGui.SameLine();
        _listWidth += Splitter("##effect_split", new Vector2(6f, ImGui.GetContentRegionAvail().Y), sideBySide: true, wholeLine: true);
        ImGui.SameLine();
        ImGui.BeginChild("##effect_detail", Vector2.Zero);
        DrawEffect(game, db, _effects[shown]);
        if (!asking) _graphics.Draw(game, work);
        ImGui.EndChild();
    }

    private void DrawEffect(Game game, Database db, Effect effect)
    {
        var def = LcfSchema.Struct("Item");
        var items = db.Table(DbSections.Items);
        if (!items.TryGetValue(effect.Items[0], out var record)) return;
        var item = _form.On(def, record);
        float label = LabelWidth("Description", "Common event");
        _form.Touched = false;
        FormLabel("Name", label);
        item.TextBox("name");
        FormLabel("Description", label);
        item.TextBox("description");
        if (_form.Touched)
        {
            foreach (int twin in effect.Items[1..])
                if (items.TryGetValue(twin, out var other))
                {
                    _form.Set(def, other, "name", item.Str("name"));
                    _form.Set(def, other, "description", item.Str("description"));
                }
            db.Touch(DbSections.Items);
        }
        FormLabel(effect.Items.Length > 1 ? "Items" : "Item", label);
        ImGui.TextUnformatted(string.Join(", ", effect.Items.Select(id => id.ToString("0000"))));
        FormLabel("Switch", label);
        ImGui.TextUnformatted(work.Label(effect.Switch, db.SwitchName(effect.Switch)));
        FormLabel("Common event", label);
        CommonEventLink(db, effect.CommonEvent, "Starts when the item turns its switch on. Click to open it on the Database tab.");
        if (effect.Looks != effect.CommonEvent)
        {
            FormLabel("Graphic", label);
            CommonEventLink(db, effect.Looks, "Changes the actor's graphic for this effect and others. Click to open it on the Database tab.");
        }
        else DrawLooks(game, db, effect.CommonEvent);

        var uses = effect.Items.SelectMany(id => work.Index?.Items.GetValueOrDefault(id) ?? []).ToList();
        Places("Given in", uses.FindAll(u => u.Kind == UseKind.Write && u.Op == 0));
        Places("Checked in", uses.FindAll(u => u.Kind is UseKind.Read or UseKind.PageCondition));
    }

    private void CommonEventLink(Database db, int id, string help)
    {
        ImGui.PushID(id);
        if (ImGui.Selectable("##common_event")) work.Open(new CommandPlace(0, id, 0, 0));
        if (HelpHovered()) WrappedTooltip(help);
        ImGui.SameLine(0, 0);
        TextFitted(work.Label(id, db.CommonEventName(id)));
        ImGui.PopID();
    }

    private void DrawLooks(Game game, Database db, int common)
    {
        if (!db.CommonEvents.TryGetValue(common, out var ce)) return;
        var commands = ce.Commands;
        bool any = false;
        Vector2 size = new(Em(3f), Em(4f));
        for (int line = 0; line < commands.Length; line++)
        {
            var c = commands[line];
            if (c.Code != Cmd.HeroSprite || Effects.IsOwnLook(db, c)) continue;
            if (!any) ImGui.SeparatorText("Graphics");
            any = true;
            string name = c.Text(db.Encoding);
            int place = c.Arg(1);
            ImGui.PushID(line);
            Vector2 at = GameArt.Box("##look", size);
            bool ask = !work.ReadOnly && ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
            if (work.Previews.Get(game, "CharSet", name) is { } sheet) GameArt.Walking(ImGui.GetWindowDrawList(), sheet, place, at, size, ImGui.GetTime());
            ImGui.SameLine();
            ImGui.BeginGroup();
            ImGui.BeginDisabled(work.ReadOnly);
            ask |= ImGui.Button("Set...");
            ImGui.EndDisabled();
            TextFitted(Gray, name.Length == 0 ? "(none)" : $"{name}, number {place + 1}");
            ImGui.EndGroup();
            ImGui.PopID();
            uint field = GraphicField + 1 + (uint)line;
            if (ask) _graphics.Ask(field, "Graphic", "CharSet", name, place, GraphicKind.Character);
            if (_graphics.Took(field, out string picked, out int index) && (picked != name || index != place)) SetLook(db, common, line, picked, index);
        }
    }

    private void SetLook(Database db, int common, int line, string graphic, int place)
    {
        if (work.ReadOnly || !db.Table(DbSections.CommonEvents).TryGetValue(common, out var record) || !db.CommonEvents.TryGetValue(common, out var ce)) return;
        var commands = (EventCommand[])ce.Commands.Clone();
        var old = commands[line];
        commands[line] = new EventCommand(old.Code, old.Indent, db.Encoding.GetBytes(graphic), [old.Arg(0), place, old.Arg(2)]);
        LcfValue.SetCommands(record, LcfSchema.Struct("CommonEvent").Field("event_commands")!, commands);
        db.Touch(DbSections.CommonEvents);
    }

    private void Places(string heading, List<Use> uses)
    {
        ImGui.SeparatorText($"{heading} ({uses.Count})");
        if (work.Text == null) return;
        ImGui.PushID(heading);
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(uses.Count);
        while (clipper.Step())
            for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                ImGui.PushID(i);
                if (ImGui.Selectable("##place")) work.Open(uses[i].At);
                ImGui.SameLine(0, 0);
                TextFitted(work.Place(uses[i].At));
                ImGui.PopID();
            }
        clipper.End();
        clipper.Destroy();
        ImGui.PopID();
    }

    private bool DrawNew(Game game)
    {
        if (_openNew)
        {
            _openNew = false;
            ImGui.OpenPopup("New effect");
        }
        if (!BeginDialog("New effect")) return false;
        float label = LabelWidth("Name", "Graphic");
        string shown = (_newGraphic.Length == 0 ? "(none)" : $"{_newGraphic}, number {_newIndex + 1}") + "...";
        FormLabel("Name", label);
        ImGui.SetNextItemWidth(MathF.Max(Em(16f), ButtonWidth(shown)));
        if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
        InputHint("##effect_name", "", ref _newName, 64);
        FormLabel("Graphic", label);
        if (ImGui.Button(shown + "##effect_graphic"))
            _graphics.Ask(GraphicField, "Graphic", "CharSet", _newGraphic, _newIndex, GraphicKind.Character);
        _graphics.Draw(game, work);
        if (_graphics.Took(GraphicField, out string graphic, out int index)) (_newGraphic, _newIndex) = (graphic, index);
        ImGui.Spacing();
        bool ready = _newName.Trim().Length > 0 && _newGraphic.Length > 0;
        ImGui.BeginDisabled(!ready);
        if (Theme.PrimaryButton("OK", DialogButton) || ready && EnterInBox())
        {
            _picked = Effects.Make(game.Database, work.Index, _newName.Trim(), _newGraphic, _newIndex, work.Data.OwnRange(), out bool outside);
            if (outside) work.Log.LogWarning($"Your number range is full, so {_newName.Trim()} uses numbers outside it.");
            work.GameChanged();
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndDisabled();
        if (!ready && HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled)) WrappedTooltip("Needs a name and a graphic.");
        ImGui.SameLine();
        CancelButton();
        ImGui.EndPopup();
        return true;
    }
}
