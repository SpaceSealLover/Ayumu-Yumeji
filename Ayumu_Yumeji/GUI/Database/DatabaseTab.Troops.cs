using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private static readonly Vector2 TroopScreen = new(320f, 160f);
    private const uint TroopDark = 0xC8000000, TroopLight = 0x96FFFFFF, TroopFaint = 0x80FFFFFF;
    private static readonly int TroopFlags2000 = LcfSchema.Flags("TroopPageCondition_Flags").Count(flag => !flag.Only2003),
                                TroopFlags2003 = LcfSchema.Flags("TroopPageCondition_Flags").Count;

    private (long Path, int Number) _troopMember, _troopPage, _troopPageShown;
    private int _troopEnemy = 1;
    private (long Path, int Member, Vector2 Grip, int X, int Y) _troopDrag;
    private (Game? Game, string Name) _troopBackdrop;
    private (Game? Game, int Version, string Name) _troopBackdropOwn;
    private ChunkList? _troopPageCopied;
    private readonly ButtonStrip _troopPageStrip = new();
    private readonly List<string> _troopPageLabels = [];
    private (int Count, int Last) _troopPagesListed;
    private string[] _troopMemberLabels = [];
    private ReadOnlyMemory<byte>? _troopLabelsOf;
    private int _troopLabelsVersion = -1;
    private (float Inner, float Around, float Both) _troopRoom;

    private const int TestMost = 4;
    private static readonly string[] TestWorn = ["weapon_id", "shield_id", "armor_id", "helmet_id", "accessory_id"];
    private static readonly StructDef TestBattlerDef = LcfSchema.Struct("TestBattler");
    private readonly ChunkList[] _testMembers = [[], [], [], []];
    private int _testSize, _testMember, _testTroop;
    private bool _testShowMember;
    private int _testTerrain, _testFormation, _testCondition;
    private static readonly string[] TestFormations = ["Terrain", "Loose", "Tight"];
    private static readonly string[] TestConditions = ["None", "Initiative", "Back attack", "Surround attack", "Pincer attack"];
    private static readonly string[] TestFields = ["battletest_terrain", "battletest_formation", "battletest_condition"];
    private readonly List<int>[] _testItems = [[], [], [], [], []];
    private Func<int, string>[]? _testItemLines;
    private (int Version, int Actor) _testItemsFor = (-1, 0);
    private readonly int[] _testStats = [-1, -1, -1, -1, -1, -1];
    private readonly string[] _testStatsText = ["", "", "", "", "", ""];

    private void DrawTroop(Game game, Database db, ChunkList record, long path)
    {
        var def = LcfSchema.Struct("Troop");
        var troop = _form.On(def, record);
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        bool later = _form.Is2003;
        int at = later ? 2 : 1;
        BeginPage(58f, 324f, 425f);

        var members = troop.Records("members");
        int member = _troopMember.Path == path ? _troopMember.Number : 0;
        if (!members.ContainsKey(member)) member = members.Count > 0 ? members.Keys.First() : 0;

        const float least = 16f;
        float screen = 1.3f, lists = 1f;
        if (_troopRoom.Both > 0f)
        {
            float wide = (_troopRoom.Inner - 2f) / TroopScreen.X, tall = (_troopRoom.Both - MathF.Floor(Em(least)) - _troopRoom.Around - 3f) / TroopScreen.Y;
            screen = _troopRoom.Around + TroopScreen.Y * MathF.Max(1f, MathF.Floor(MathF.Min(wide, tall))) + 3f;
            lists = MathF.Max(1f, _troopRoom.Both - screen);
        }
        if (later) Panel([185f, 129f], [0f, 0f, screen, lists], least);
        else Panel([185f, 129f], [0f, screen, lists], least);
        Box("Name", 0, 0, 2);
        troop.TextBox("name", -(ButtonWidth("Generate name") + inner));
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(work.ReadOnly);
        if (ImGui.Button("Generate name")) troop.Set("name", TroopName(db, members));
        ImGui.EndDisabled();
        EndBox();
        if (later)
        {
            Box("Options", 0, 1, 2);
            troop.Check("auto_alignment", "Auto alignment");
            ImGui.SameLine(0, OptionGap);
            troop.Check("appear_randomly", "Appear randomly");
            EndBox();
        }

        bool was = _form.Touched;
        _form.Touched = false;
        Box("Battle screen", 0, at, 2);
        float within = Inner, room = ImGui.GetContentRegionAvail().Y - ImGui.GetFrameHeightWithSpacing();
        DrawTroopScreen(game, db, members, path, ref member, Rest(Em(5f), 1));
        DrawTroopBackdrop(game, db);
        EndBox();
        float box = ImGui.GetItemRectSize().Y;
        Box("Enemies", 0, at + 1);
        DrawTroopMembers(members, ref member);
        EndBox();
        _troopRoom = (within, box - room, box + ImGui.GetItemRectSize().Y);
        if (_form.Touched) troop.Store("members", members);
        _form.Touched |= was;
        _troopMember = (path, member);

        Box("Terrain", 1, at + 1);
        DrawTroopTerrain(troop, Rest(Em(3f)));
        EndBox();

        Panel([1f], [1f]);
        Box("Battle events", 0, 0);
        DrawTroopPages(troop, TroopMemberLabels(record.Get(def.Field("members")!.Id), members, ShownVersion(db)), path);
        EndBox();
        EndPage();
    }

    private string TroopName(Database db, SortedDictionary<int, ChunkList> members)
    {
        var def = LcfSchema.Struct("TroopMember");
        var counted = new List<(int Enemy, int Count)>();
        foreach (var member in members.Values)
        {
            int enemy = _form.Int(def, member, "enemy_id"), at = counted.FindIndex(c => c.Enemy == enemy);
            if (at < 0) counted.Add((enemy, 1));
            else counted[at] = (enemy, counted[at].Count + 1);
        }
        return string.Join(", ", counted.Select(c => db.Name(DbSections.Enemies, c.Enemy) + (c.Count > 1 ? $" x{c.Count}" : "")));
    }

    private void DrawBackground(ImDrawListPtr dl, Game game, Database db, Vector2 origin, Vector2 screen, float scale)
    {
        dl.AddOutline(origin - Vector2.One, origin + screen * scale + Vector2.One, GameArt.Edge);
        dl.PushClipRect(origin, origin + screen * scale, true);
        if (scale >= 1f) Sampling.Pixel(dl);
        if (work.Previews.Get(game, "Backdrop", TroopBackdrop(game, db)) is not { } back) return;
        Vector2 whole = new(back.Width, back.Height), part = Vector2.Min(whole, screen);
        dl.AddImage(back.Ref, origin, origin + part * scale, Vector2.Zero, part / whole);
    }

    private string TroopBackdrop(Game game, Database db)
    {
        if (ReferenceEquals(_troopBackdrop.Game, game)) return _troopBackdrop.Name;
        if (ReferenceEquals(_troopBackdropOwn.Game, game) && _troopBackdropOwn.Version == db.Version) return _troopBackdropOwn.Name;
        string name = _form.Str(LcfSchema.Struct("System"), db.Single(DbSections.System), "battletest_background");
        if (game.Asset("Backdrop", name) == null)
        {
            name = "";
            var terrain = LcfSchema.Struct("Terrain");
            foreach (var record in db.Table(DbSections.Terrain).Values)
            {
                string own = _form.Str(terrain, record, "background_name");
                if (game.Asset("Backdrop", own) == null) continue;
                name = own;
                break;
            }
        }
        _troopBackdropOwn = (game, db.Version, name);
        return name;
    }

    private Texture? TroopPicture(Game game, Database db, int enemy)
    {
        if (!db.Table(DbSections.Enemies).TryGetValue(enemy, out var record)) return null;
        var def = LcfSchema.Struct("Enemy");
        return work.Previews.Get(game, "Monster", _form.Str(def, record, "battler_name"), keyed: true, _form.Int(def, record, "battler_hue"));
    }

    private void DrawTroopScreen(Game game, Database db, SortedDictionary<int, ChunkList> members, long path, ref int picked, float height)
    {
        var def = LcfSchema.Struct("TroopMember");
        Vector2 size = new(Inner, height), at = GameArt.Box("##screen", size);
        bool hovered = MouseOver(), pressed = MouseActivated(), held = MouseActive();
        float scale = MathF.Min((size.X - 2f) / TroopScreen.X, (size.Y - 2f) / TroopScreen.Y);
        if (scale >= 1f) scale = MathF.Floor(scale);
        if (scale <= 0f) return;
        Vector2 origin = at + (size - TroopScreen * scale) * 0.5f;
        origin = new Vector2(MathF.Round(origin.X), MathF.Round(origin.Y));
        Vector2 pointer = ImGui.GetIO().MousePos, mouse = (pointer - origin) / scale;

        if (_troopDrag.Member > 0 && (_troopDrag.Path != path || !members.ContainsKey(_troopDrag.Member))) _troopDrag = default;
        if (_troopDrag.Member > 0 && held)
        {
            Vector2 to = mouse - _troopDrag.Grip;
            _troopDrag.X = Math.Clamp((int)MathF.Round(to.X), 0, (int)TroopScreen.X);
            _troopDrag.Y = Math.Clamp((int)MathF.Round(to.Y), 0, (int)TroopScreen.Y);
        }
        else if (_troopDrag.Member > 0)
        {
            var moved = _form.On(def, members[_troopDrag.Member]);
            if (moved.Int("x") != _troopDrag.X) moved.Set("x", _troopDrag.X);
            if (moved.Int("y") != _troopDrag.Y) moved.Set("y", _troopDrag.Y);
            _troopDrag = default;
        }

        var dl = ImGui.GetWindowDrawList();
        DrawBackground(dl, game, db, origin, TroopScreen, scale);
        int under = 0;
        Vector2 pickedMin = default, pickedMax = default, underMin = default, underMax = default;
        foreach (var (number, record) in members)
        {
            var member = _form.On(def, record);
            Vector2 middle = number == _troopDrag.Member ? new Vector2(_troopDrag.X, _troopDrag.Y) : new Vector2(member.Int("x"), member.Int("y"));
            var picture = TroopPicture(game, db, member.Int("enemy_id"));
            Vector2 half = picture != null ? new Vector2(picture.Width, picture.Height) * 0.5f : new Vector2(16f);
            Vector2 min = origin + (middle - half) * scale;
            min = new Vector2(MathF.Round(min.X), MathF.Round(min.Y));
            Vector2 max = min + half * (2f * scale);
            if (picture != null) dl.AddImage(picture.Ref, min, max, Vector2.Zero, Vector2.One, member.Int("invisible") != 0 ? TroopFaint : 0xFFFFFFFF);
            else dl.AddOutline(min, max, TroopLight);
            if (number == picked) (pickedMin, pickedMax) = (min, max);
            if (hovered && pointer.X >= min.X && pointer.Y >= min.Y && pointer.X < max.X && pointer.Y < max.Y) (under, underMin, underMax) = (number, min, max);
        }
        if (scale >= 1f) Sampling.Smooth(dl);
        if (pressed && under > 0)
        {
            var taken = _form.On(def, members[under]);
            int x = taken.Int("x"), y = taken.Int("y");
            if (!work.ReadOnly) _troopDrag = (path, under, mouse - new Vector2(x, y), x, y);
            (picked, pickedMin, pickedMax) = (under, underMin, underMax);
        }
        if (under > 0 && under != picked) dl.AddOutline(underMin, underMax, TroopLight);
        if (members.ContainsKey(picked))
        {
            dl.AddOutline(pickedMin - Vector2.One, pickedMax + Vector2.One, TroopDark);
            dl.AddOutline(pickedMin, pickedMax, ImGui.GetColorU32(Theme.AccentActive));
        }
        dl.PopClipRect();
        if (under > 0 || _troopDrag.Member > 0) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
    }

    private void DrawTroopBackdrop(Game game, Database db)
    {
        string name = TroopBackdrop(game, db);
        uint field = ImGui.GetID("##backdrop");
        ImGui.BeginDisabled(work.ReadOnly);
        bool test = ImGui.Button("Battle test...");
        ImGui.EndDisabled();
        if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled) && work.ReadOnly) WrappedTooltip("The game is open read-only.");
        ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
        if (ImGui.Button("Change background...")) _graphics.Ask(field, "Change background", "Backdrop", name, 0, GraphicKind.Whole);
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        TextFitted(Gray, name.Length == 0 ? "(none)" : name);
        if (_graphics.Took(field, out string picked, out _)) _troopBackdrop = (game, picked);
        DrawBattleTest(game, db, test);
    }

    private void DrawBattleTest(Game game, Database db, bool open)
    {
        var systemDef = LcfSchema.Struct("System");
        var system = db.Single(DbSections.System);
        if (open)
        {
            int held = 0;
            foreach (var member in _form.Records(systemDef, system, "battletest_data").Values)
                if (held < TestMost) _testMembers[held++] = Copy(member);
            (_testSize, _testMember, _testShowMember, _testTroop) = (held, 0, true, _picked.GetValueOrDefault(_section.Key));
            (_testTerrain, _testFormation, _testCondition) =
                (_form.Int(systemDef, system, TestFields[0]), _form.Int(systemDef, system, TestFields[1]), _form.Int(systemDef, system, TestFields[2]));
            ImGui.OpenPopup("Battle test");
        }
        if (!BeginDialog("Battle test")) return;
        bool was = _form.Touched;

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Party size");
        ImGui.SameLine();
        int size = _testSize;
        if (ImGui.RadioButton("Not set", size == 0)) size = 0;
        for (int members = 1; members <= TestMost; members++)
        {
            ImGui.SameLine();
            if (ImGui.RadioButton(AnimationNumbers[members], size == members)) size = members;
        }
        if (size != _testSize) SetTestSize(db, size);
        ImGui.SameLine(0, Em(2f));
        bool start = Glyphs.Button("Start test", Glyph.Play);

        if (db.Is2003 && RecordForm.OpenRows("##battlefield"))
        {
            RecordForm.Row("Terrain");
            _form.Pick("##test_terrain", "Terrain", ref _testTerrain, Em(15f), none: true);
            RecordForm.Row("Formation");
            for (int i = 0; i < TestFormations.Length; i++)
            {
                if (i > 0) ImGui.SameLine(0, OptionGap);
                if (ImGui.RadioButton(TestFormations[i], i == _testFormation)) _testFormation = i;
            }
            RecordForm.Row("Condition");
            ImGui.SetNextItemWidth(Em(15f));
            if (ImGui.BeginCombo("##test_condition", _testCondition >= 0 && _testCondition < TestConditions.Length ? TestConditions[_testCondition] : _testCondition.ToString()))
            {
                for (int i = 0; i < TestConditions.Length; i++)
                    if (ImGui.Selectable(TestConditions[i], i == _testCondition)) _testCondition = i;
                ImGui.EndCombo();
            }
            RecordForm.CloseRows();
        }

        if (_testSize > 0)
        {
            ImGui.SeparatorText("Status");
            if (ImGui.BeginTabBar("##members"))
            {
                for (int at = 0; at < _testSize; at++)
                {
                    var flags = _testShowMember && at == _testMember ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
                    if (!ImGui.BeginTabItem(Id("Member ", AnimationNumbers[at + 1]), ref System.Runtime.CompilerServices.Unsafe.NullRef<bool>(), flags)) continue;
                    if (!_testShowMember) _testMember = at;
                    ImGui.EndTabItem();
                }
                ImGui.EndTabBar();
            }
            _testShowMember = false;
            _testMember = Math.Clamp(_testMember, 0, _testSize - 1);
            ImGui.PushID(_testMember);
            DrawTestMember(db, _testMembers[_testMember]);
            ImGui.PopID();
        }

        ImGui.Spacing();
        bool ok = Theme.PrimaryButton("OK", DialogButton);
        ImGui.SameLine();
        bool cancel = ImGui.Button("Cancel", DialogButton) || EscapePressed();
        if (start || ok) StoreBattleTest(game, db, background: start);
        if (ok || cancel) ImGui.CloseCurrentPopup();
        _form.Touched = was;
        ImGui.EndPopup();
        if (!start) return;
        Save();
        if (!db.Dirty) work.BattleTest(_testTroop);
    }

    private void SetTestSize(Database db, int size)
    {
        int actors = Math.Max(1, _form.Count("Actor"));
        for (int at = _testSize; at < size; at++)
        {
            int actor = 1;
            for (int before = 0; before < at; before++)
            {
                if (_form.Int(TestBattlerDef, _testMembers[before], "actor_id") != actor) continue;
                (actor, before) = (actor + 1, -1);
            }
            _testMembers[at] = [];
            ResetTestMember(db, _testMembers[at], Math.Min(actor, actors));
        }
        _testSize = size;
        if (size > 0) (_testMember, _testShowMember) = (Math.Min(_testMember, size - 1), true);
    }

    private void ResetTestMember(Database db, ChunkList record, int actor)
    {
        var actorDef = LcfSchema.Struct("Actor");
        var member = _form.On(TestBattlerDef, record);
        db.Table(DbSections.Actors).TryGetValue(actor, out var of);
        short[] worn = of != null ? _form.Shorts(actorDef, of, "initial_equipment") : [];
        member.Set("actor_id", actor);
        member.Set("level", of != null ? _form.Int(actorDef, of, "initial_level") : 1);
        for (int slot = 0; slot < TestWorn.Length; slot++) member.Set(TestWorn[slot], slot < worn.Length ? worn[slot] : 0);
    }

    // Some files have stray bits above the item number. The game ignores them, so they are masked off here too.
    private int TestItem(ChunkList member, int slot) => _form.Int(TestBattlerDef, member, TestWorn[slot]) & 0xFFFF;

    private List<int>[] TestItems(Database db, int actor, bool dual)
    {
        if (_testItemsFor == (db.Version, actor)) return _testItems;
        _testItemsFor = (db.Version, actor);
        foreach (var list in _testItems) list.Clear();
        var def = LcfSchema.Struct("Item");
        var users = def.Field("actor_set")!;
        foreach (var (id, item) in db.Table(DbSections.Items))
        {
            int kind = _form.Int(def, item, "type");
            if (kind < 1 || kind > TestWorn.Length) continue;
            if (item.Get(users.Id) is { } set && actor >= 1 && actor <= set.Length && set.Span[actor - 1] == 0) continue;
            _testItems[kind - 1].Add(id);
        }
        if (dual)
        {
            _testItems[1].Clear();
            _testItems[1].AddRange(_testItems[0]);
        }
        return _testItems;
    }

    private void DrawTestMember(Database db, ChunkList record)
    {
        var actorDef = LcfSchema.Struct("Actor");
        var member = _form.On(TestBattlerDef, record);
        float inner = ImGui.GetStyle().ItemInnerSpacing.X, list = Em(15f);
        int actor = member.Int("actor_id"), picked = actor;
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Name");
        ImGui.SameLine(0, inner);
        if (_form.Pick("##actor", "Actor", ref picked, list))
        {
            ResetTestMember(db, record, picked);
            actor = picked;
        }
        db.Table(DbSections.Actors).TryGetValue(actor, out var of);
        int first = of != null ? _form.Int(actorDef, of, "initial_level") : 1, top = of != null ? Math.Max(first, _form.Int(actorDef, of, "final_level")) : first;
        ImGui.SameLine();
        ImGui.TextUnformatted("Level");
        ImGui.SameLine(0, inner);
        member.Number("level", first, top, ShortNumberWidth);
        ImGui.SameLine();
        if (ImGui.Button("Reset to default")) ResetTestMember(db, record, actor);

        bool dual = of != null && _form.Int(actorDef, of, "two_weapon") != 0;
        var items = TestItems(db, actor, dual);
        _testItemLines ??= [.. _testItems.Select(ids =>
            (Func<int, string>)(line => line == 0 ? "(none)" : line <= ids.Count ? _form.LineOf("Item", ids[line - 1]) : ""))];
        float label = LabelWidth(Worn);
        if (!ImGui.BeginTable("##member", 2, ImGuiTableFlags.SizingFixedFit)) return;
        ImGui.TableSetupColumn("##worn", ImGuiTableColumnFlags.WidthFixed, label + list);
        ImGui.TableSetupColumn("##stats", ImGuiTableColumnFlags.WidthFixed, Em(11f));
        ImGui.TableNextColumn();
        ImGui.SeparatorText("Equipment");
        for (int slot = 0; slot < TestWorn.Length; slot++)
        {
            FormLabel(slot == 1 && dual ? Worn[0] : Worn[slot], label);
            int item = TestItem(record, slot);
            int current = item <= 0 ? 0 : items[slot].IndexOf(item) is var at and >= 0 ? at + 1 : -1;
            ImGui.SetNextItemWidth(list);
            int to = NamePicker.Pick(Id("##", TestWorn[slot]), item <= 0 ? "(none)" : _form.LineOf("Item", item), items[slot].Count + 1, _testItemLines[slot], current);
            if (to >= 0 && to != current) member.Set(TestWorn[slot], to == 0 ? 0 : items[slot][to - 1]);
        }

        Span<int> stats = stackalloc int[CurveEditor.Names.Length];
        short[] curves = of != null ? _form.Shorts(actorDef, of, "parameters") : [];
        int levels = curves.Length / stats.Length, level = member.Int("level");
        for (int stat = 0; stat < stats.Length; stat++) stats[stat] = levels > 0 ? (ushort)curves[stat * levels + Math.Clamp(level, 1, levels) - 1] : 0;
        var itemDef = LcfSchema.Struct("Item");
        for (int slot = 0; slot < TestWorn.Length; slot++)
        {
            if (!db.Table(DbSections.Items).TryGetValue(TestItem(record, slot), out var worn)) continue;
            stats[2] += _form.Int(itemDef, worn, "atk_points1");
            stats[3] += _form.Int(itemDef, worn, "def_points1");
            stats[4] += _form.Int(itemDef, worn, "spi_points1");
            stats[5] += _form.Int(itemDef, worn, "agi_points1");
        }
        ImGui.TableNextColumn();
        ImGui.SeparatorText("Actor stats");
        if (BeginFacts("##stats"))
        {
            for (int stat = 0; stat < stats.Length; stat++)
            {
                if (_testStats[stat] != stats[stat]) (_testStats[stat], _testStatsText[stat]) = (stats[stat], stats[stat].ToString());
                Fact(CurveEditor.Names[stat], _testStatsText[stat]);
            }
            EndFacts();
        }
        ImGui.EndTable();
    }

    private void StoreBattleTest(Game game, Database db, bool background)
    {
        var def = LcfSchema.Struct("System");
        var system = db.Single(DbSections.System);
        var held = _form.Records(def, system, "battletest_data");
        var party = new SortedDictionary<int, ChunkList>();
        bool same = held.Count == _testSize;
        for (int at = 0; at < _testSize; at++)
        {
            var member = Copy(_testMembers[at]);
            held.TryGetValue(at + 1, out var before);
            foreach (var field in TestBattlerDef.Fields)
            {
                int value = LcfValue.Int(member, field, db.Is2003);
                same &= before != null && LcfValue.Int(before, field, db.Is2003) == value;
                if (value == field.DefaultFor(db.Is2003)) member.Drop(field.Id);
            }
            party[at + 1] = member;
        }
        bool changed = false;
        if (!same)
        {
            _form.StoreRecords(def, system, "battletest_data", party);
            changed = true;
        }
        string shown = TroopBackdrop(game, db);
        if (background && shown.Length > 0 && shown != _form.Str(def, system, "battletest_background"))
        {
            _form.Set(def, system, "battletest_background", shown);
            changed = true;
        }
        if (db.Is2003)
        {
            ReadOnlySpan<int> set = [_testTerrain, _testFormation, _testCondition];
            for (int i = 0; i < TestFields.Length; i++)
            {
                if (_form.Int(def, system, TestFields[i]) == set[i]) continue;
                _form.Set(def, system, TestFields[i], set[i]);
                changed = true;
            }
        }
        if (changed) db.Touch(DbSections.System);
    }

    private void DrawTroopMembers(SortedDictionary<int, ChunkList> members, ref int picked)
    {
        var def = LcfSchema.Struct("TroopMember");
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        _troopEnemy = Math.Clamp(_troopEnemy, 1, Math.Max(1, _form.Count("Enemy")));
        _form.Pick("##add_enemy", "Enemy", ref _troopEnemy, -(ButtonWidth("Add") + inner));
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(work.ReadOnly);
        bool addMember = ImGui.Button("Add");
        ImGui.EndDisabled();
        if (addMember)
        {
            picked = RecordForm.AddRecord(members);
            var added = _form.On(def, members[picked]);
            added.Set("enemy_id", _troopEnemy);
            added.Set("x", (int)TroopScreen.X / 2);
            added.Set("y", (int)TroopScreen.Y / 2);
        }
        bool deleteRow = false;
        if (ImGui.BeginTable("##members", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.ScrollY,
                             new Vector2(0f, Rest(Em(4f), 2))))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Enemy", ImGuiTableColumnFlags.WidthStretch);
            ControlColumn("X", NumberFits(ShortNumberWidth, -PlayerLimits.MostInt, PlayerLimits.MostInt));
            ControlColumn("Y", NumberFits(ShortNumberWidth, -PlayerLimits.MostInt, PlayerLimits.MostInt));
            HeadersRow();
            foreach (var (number, record) in members)
            {
                var member = _form.On(def, record);
                bool dragged = number == _troopDrag.Member;
                ImGui.PushID(number);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                if (RowSelectable("##member", number == picked, framed: true, overlap: true)) picked = number;
                if (DeleteOnItem())
                {
                    picked = number;
                    deleteRow = !work.ReadOnly;
                }
                ImGui.SameLine(0, 0);
                TextFitted(_form.NameOf("Enemy", member.Int("enemy_id")));
                ImGui.TableNextColumn();
                if (dragged) TroopShown("##x", _troopDrag.X);
                else member.Number("x", -PlayerLimits.MostInt, PlayerLimits.MostInt, Fill);
                ImGui.TableNextColumn();
                if (dragged) TroopShown("##y", _troopDrag.Y);
                else member.Number("y", -PlayerLimits.MostInt, PlayerLimits.MostInt, Fill);
                ImGui.PopID();
            }
            EndGrid();
        }
        ImGui.BeginDisabled(!members.ContainsKey(picked) || work.ReadOnly);
        if ((ImGui.Button("Delete") || deleteRow) && RecordForm.RemoveRecord(members, picked))
        {
            picked = Math.Min(picked, members.Count);
            _form.Touched = true;
        }
        ImGui.EndDisabled();
        ImGui.BeginDisabled(members.Count == 0 || work.ReadOnly);
        ImGui.SameLine(0, inner);
        if (ImGui.Button("Clear"))
        {
            members.Clear();
            picked = 0;
            _form.Touched = true;
        }
        ImGui.SameLine(0, inner);
        if (ImGui.Button("Arrange")) TroopArrange(members);
        ImGui.EndDisabled();
        if (members.TryGetValue(picked, out var shown)) _form.On(def, shown).Check("invisible", "Appear midway");
        else
        {
            bool off = false;
            ImGui.BeginDisabled();
            ImGui.Checkbox("Appear midway##invisible", ref off);
            ImGui.EndDisabled();
        }
    }

    private static void TroopShown(string id, int value)
    {
        ImGui.SetNextItemWidth(Fill);
        ImGui.InputInt(id, ref value, 0, 0);
    }

    private void TroopArrange(SortedDictionary<int, ChunkList> members)
    {
        var def = LcfSchema.Struct("TroopMember");
        int at = 0;
        foreach (var record in members.Values)
        {
            at++;
            var member = _form.On(def, record);
            member.Set("x", (int)MathF.Round(TroopScreen.X * at / (members.Count + 1)));
            member.Set("y", (int)(TroopScreen.Y * (members.Count <= 4 ? 0.5f : at % 2 == 1 ? 0.35f : 0.65f)));
        }
    }

    private void DrawTroopTerrain(Bound troop, float height)
    {
        var field = troop.Def.Field("terrain_set")!;
        var set = troop.Record.Get(field.Id) is { } stored ? stored.Span : default;
        int count = _form.Count("Terrain"), change = -1;
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        ImGui.BeginChild("##terrain_set", new Vector2(0f, height), ImGuiChildFlags.Borders);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(ImGui.GetStyle().FramePadding.X, 1f));
        float left = ImGui.GetCursorPosX(), line = ImGui.GetFrameHeightWithSpacing();
        var (columns, rows, width) = RecordForm.Flow(id => _form.NameOf("Terrain", id), count, ImGui.GetFrameHeight() + inner, line);
        foreach (var (i, _) in RecordForm.Flowed(count, columns, rows, left, width, line))
        {
            bool on = i >= set.Length || set[i] != 0;
            ImGui.PushID(i);
            ImGui.BeginDisabled(work.ReadOnly);
            if (ImGui.Checkbox("##on", ref on)) change = i;
            ImGui.EndDisabled();
            ImGui.SameLine(0, inner);
            TextFitted(_form.NameOf("Terrain", i + 1));
            if (ImGui.IsItemClicked() && !work.ReadOnly) change = i;
            ImGui.PopID();
        }
        ImGui.PopStyleVar();
        ImGui.EndChild();
        if (change < 0) return;
        var all = new byte[Math.Max(count, set.Length)];
        Array.Fill(all, (byte)1);
        set.CopyTo(all);
        all[change] = (byte)(all[change] != 0 ? 0 : 1);
        if (field.CountId > 0) troop.Record.SetInt(field.CountId, all.Length);
        troop.Record.Set(field.Id, all);
        _form.Touched = true;
    }

    private string[] TroopMemberLabels(ReadOnlyMemory<byte>? data, SortedDictionary<int, ChunkList> members, int version)
    {
        if (Nullable.Equals(data, _troopLabelsOf) && version == _troopLabelsVersion && _troopMemberLabels.Length == members.Count) return _troopMemberLabels;
        (_troopLabelsOf, _troopLabelsVersion) = (data, version);
        var def = LcfSchema.Struct("TroopMember");
        _troopMemberLabels = new string[members.Count];
        int at = 0;
        foreach (var member in members.Values)
        {
            _troopMemberLabels[at] = $"{at + 1}: {_form.NameOf("Enemy", _form.Int(def, member, "enemy_id"))}";
            at++;
        }
        return _troopMemberLabels;
    }

    private void DrawTroopPages(Bound troop, string[] enemies, long path)
    {
        var style = ImGui.GetStyle();
        var def = LcfSchema.Struct("TroopPage");
        var pages = troop.Records("pages");
        float inner = style.ItemInnerSpacing.X;
        bool was = _form.Touched, changed = false;
        ChunkList? first = pages.Count == 0 ? [] : null;
        int picked = _troopPage.Path == path ? _troopPage.Number : 0, index = 0, last = 1, at = 0;
        if (first != null) picked = 1;
        else
        {
            index = -1;
            foreach (int number in pages.Keys)
            {
                if (index < 0 && (number == picked || !pages.ContainsKey(picked))) (index, picked) = (at, number);
                (last, at) = (number, at + 1);
            }
        }
        if (_troopPagesListed != (Math.Max(1, pages.Count), last))
        {
            _troopPagesListed = (Math.Max(1, pages.Count), last);
            _troopPageLabels.Clear();
            if (first != null) _troopPageLabels.Add("1");
            else
                foreach (int number in pages.Keys) _troopPageLabels.Add(number.ToString());
        }
        if (_troopPageShown != (path, picked))
        {
            _troopPageShown = (path, picked);
            _troopPageStrip.Reveal(index);
        }

        float operations = ButtonWidth("Create new") + ButtonWidth("Copy") + ButtonWidth("Paste") + ButtonWidth("Delete") + inner * 3f;
        float room = Inner - operations - style.ItemSpacing.X, end = ImGui.GetCursorPosX() + room;
        int clicked = _troopPageStrip.Draw("##pages", _troopPageLabels, index, room);
        if (clicked >= 0 && first == null) picked = pages.Keys.ElementAt(clicked);
        ImGui.SameLine(0, 0);
        ImGui.SetCursorPosX(end + style.ItemSpacing.X);
        ImGui.BeginDisabled(work.ReadOnly);
        bool create = ImGui.SmallButton("Create new");
        ImGui.EndDisabled();
        if (create)
        {
            if (first != null) pages[1] = first;
            picked = TroopInsertPage(pages, picked, []);
            changed = true;
        }
        ImGui.SameLine(0, inner);
        if (ImGui.SmallButton("Copy")) _troopPageCopied = TroopPageCopy(pages.GetValueOrDefault(picked) ?? first ?? []);
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(_troopPageCopied == null || work.ReadOnly);
        if (ImGui.SmallButton("Paste"))
        {
            if (first != null) pages[1] = first;
            picked = TroopInsertPage(pages, picked, TroopPageCopy(_troopPageCopied!));
            changed = true;
        }
        ImGui.EndDisabled();
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(pages.Count <= 1 || work.ReadOnly);
        if (ImGui.SmallButton("Delete") && RecordForm.RemoveRecord(pages, picked))
        {
            picked = Math.Min(picked, pages.Count);
            changed = true;
        }
        ImGui.EndDisabled();
        _troopPage = (path, picked);

        if ((pages.GetValueOrDefault(picked) ?? first) is { } page)
        {
            ImGui.PushID(picked);
            var condition = _form.Nested(def, page, "condition");
            _form.Touched = false;
            ColoredText(Gray, "Conditions");
            DrawTroopConditions(_form.On(LcfSchema.Struct("TroopPageCondition"), condition), enemies);
            bool set = _form.Touched;
            if (set) _form.StoreNested(def, page, "condition", condition);
            set |= _form.DrawCommands(def.Field("event_commands")!, page, HashCode.Combine(path, picked), Rest(Em(6f), 1), battle: true);
            ImGui.PopID();
            if (set && pages.Count == 0) pages[1] = page;
            changed |= set;
        }
        if (changed) troop.Store("pages", pages);
        _form.Touched = was || changed;
    }

    private static int TroopInsertPage(SortedDictionary<int, ChunkList> pages, int after, ChunkList page)
    {
        int at = pages.ContainsKey(after) ? after + 1 : pages.Count == 0 ? 1 : pages.Keys.Max() + 1;
        foreach (int later in pages.Keys.Where(number => number >= at).OrderDescending().ToList())
        {
            pages[later + 1] = pages[later];
            pages.Remove(later);
        }
        pages[at] = page;
        return at;
    }

    // Copies every field's bytes. A page sharing them with the original would be read as the same struct and change with it.
    private static ChunkList TroopPageCopy(ChunkList page)
    {
        var copy = new ChunkList();
        foreach (var chunk in page) copy.Add(new Chunk(chunk.Id, chunk.Data.ToArray()));
        return copy;
    }

    private void DrawTroopConditions(Bound condition, string[] enemies)
    {
        if (!RecordForm.OpenRows("##conditions")) return;
        float inner = ImGui.GetStyle().ItemInnerSpacing.X, number = NumberFits(ShortNumberWidth, 0, PlayerLimits.MostInt);
        float said = MathF.Max(TextWidth("is ON"), TextWidth(_form.Is2003 ? "'s turn No." : "'s HP is")), sign = MathF.Max(TextWidth("x+"), TextWidth("% ~"));
        float range = number + inner + sign + inner + number;

        TroopCondition(condition, "Switch##a", 0);
        float from = ImGui.GetCursorPosX(), list = MathF.Max(Em(6f), ImGui.GetContentRegionAvail().X - (inner + said + inner + range + inner + TextWidth("%")));
        float words = from + list + inner, first = words + said + inner;
        condition.Pick("switch_a_id", list);
        TroopText(words, "is ON");
        ImGui.EndDisabled();

        TroopCondition(condition, "Switch##b", 1);
        condition.Pick("switch_b_id", list);
        TroopText(words, "is ON");
        ImGui.EndDisabled();

        TroopCondition(condition, "Variable", 2);
        condition.Pick("variable_id", list);
        TroopText(words, "is");
        ElementSkipTo(first);
        condition.Number("variable_value", -PlayerLimits.MostInt, PlayerLimits.MostInt, range - inner - TextWidth("or more"));
        ImGui.SameLine(0, inner);
        ColoredText(Gray, "or more");
        ImGui.EndDisabled();

        TroopCondition(condition, "Turn No.", 3);
        TroopRange(condition, "turn_a", "turn_b", from, number, sign, "x+", "");
        ImGui.EndDisabled();

        TroopCondition(condition, "Party HP", 4);
        TroopRange(condition, "fatigue_min", "fatigue_max", from, number, sign, "% ~", "%");
        ImGui.EndDisabled();

        TroopCondition(condition, "Enemy", 5);
        condition.Choice("enemy_id", enemies, list);
        TroopText(words, "'s HP is");
        ElementSkipTo(first);
        TroopRange(condition, "enemy_hp_min", "enemy_hp_max", first, number, sign, "% ~", "%");
        ImGui.EndDisabled();

        TroopCondition(condition, "Actor", 6);
        condition.Pick("actor_id", list);
        TroopText(words, "'s HP is");
        ElementSkipTo(first);
        TroopRange(condition, "actor_hp_min", "actor_hp_max", first, number, sign, "% ~", "%");
        ImGui.EndDisabled();

        if (_form.Is2003)
        {
            TroopCondition(condition, "Enemy##turn", 7);
            condition.Choice("turn_enemy_id", enemies, list);
            TroopText(words, "'s turn No.");
            ElementSkipTo(first);
            TroopRange(condition, "turn_enemy_a", "turn_enemy_b", first, number, sign, "x+", "");
            ImGui.EndDisabled();

            TroopCondition(condition, "Actor##turn", 8);
            condition.Pick("turn_actor_id", list);
            TroopText(words, "'s turn No.");
            ElementSkipTo(first);
            TroopRange(condition, "turn_actor_a", "turn_actor_b", first, number, sign, "x+", "");
            ImGui.EndDisabled();

            TroopCondition(condition, "Actor##command", 9);
            condition.Pick("command_actor_id", list);
            TroopText(words, "uses");
            ElementSkipTo(first);
            condition.Pick("command_id", range + inner + TextWidth("%"));
            ImGui.EndDisabled();
        }
        RecordForm.CloseRows();
    }

    private void TroopCondition(Bound condition, string label, int bit)
    {
        var flags = condition.Def.Field("flags")!;
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        bool on = LcfValue.Bit(condition.Record, flags, bit);
        ImGui.BeginDisabled(condition.Locked);
        bool ticked = ImGui.Checkbox(label, ref on);
        ImGui.EndDisabled();
        if (ticked)
        {
            LcfValue.SetBit(condition.Record, flags, bit, on, _form.Is2003 ? TroopFlags2003 : TroopFlags2000);
            _form.Touched = true;
        }
        ImGui.TableNextColumn();
        ImGui.BeginDisabled(!on);
    }

    private static void TroopText(float at, string text)
    {
        ElementSkipTo(at);
        ColoredText(Gray, text);
    }

    private static void TroopRange(Bound condition, string least, string most, float from, float number, float sign, string between, string after)
    {
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        int top = after.Length > 0 ? 100 : PlayerLimits.MostInt;
        condition.Number(least, 0, top, number);
        ImGui.SameLine(0, inner);
        ColoredText(Gray, between);
        ElementSkipTo(from + number + inner + sign + inner);
        condition.Number(most, 0, top, number);
        if (after.Length == 0) return;
        ImGui.SameLine(0, inner);
        ColoredText(Gray, after);
    }
}
