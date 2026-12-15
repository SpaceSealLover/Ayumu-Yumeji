using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private readonly record struct Term(string Key, string Name, string? Hint = null, bool Maniac = false);

    private sealed record TermsBox(string Title, Term[][] Lines);

    private sealed record TermsPanel(float Width, TermsBox[] Boxes);

    private static readonly Term NoTerm = new("", "");

    private static readonly string[] TermsTabs = ["Battle 1", "Battle 2", "Shops", "Shop C and inns", "Stats and menus", "EasyRPG Player", "Maniac Patch"];
    private static readonly string[] TermsPageKeys = ["terms 1", "terms 2", "terms 3", "terms 4", "terms 5", "terms 6", "terms 7"];

    private static Term TermsEasy(string key, string name) => new(key, name, UsualHint);

    private static Term TermsManiac(string key, string name) => new(key, name, Maniac: true);

    private static readonly TermsBox TermsMenus = new("Menus",
    [
        [TermsEasy("easyrpg_item_number_separator", "Item number separator")],
        [TermsEasy("easyrpg_skill_cost_separator", "Skill cost separator")],
        [TermsEasy("easyrpg_equipment_arrow", "Equipment arrow")],
    ]);

    private static TermsBox TermsShop(string letter, string number) => new(Id("Shop message (type ", letter, ")"),
    [
        [new("shop_greeting" + number, "Choose action")],
        [new("shop_regreeting" + number, "Choose action (after first time)")],
        [new("shop_buy" + number, "Buy"), new("shop_sell" + number, "Sell"), new("shop_leave" + number, "Cancel")],
        [new("shop_buy_select" + number, "Purchasing item")],
        [new("shop_buy_number" + number, "Number of purchased items")],
        [new("shop_purchased" + number, "Purchase completed")],
        [new("shop_sell_select" + number, "Selling item")],
        [new("shop_sell_number" + number, "Number of sold items")],
        [new("shop_sold" + number, "Transaction completed")],
    ]);

    private static TermsBox TermsInn(string letter, string key) => new(Id("Inn message (type ", letter, ")"),
    [
        [new(Id("inn_", key, "_greeting_1"), "Inn choice [%V = value, %U = unit]")],
        [new(Id("inn_", key, "_greeting_3"), "")],
        [new(Id("inn_", key, "_accept"), "Stay"), new(Id("inn_", key, "_cancel"), "Leave")],
    ]);

    private static readonly TermsPanel[][] TermsPages =
    [
        [
            new(361f,
            [
                new("Battle messages 1",
                [
                    [new("encounter", "Enemy appeared [%S = enemy name]")],
                    [new("special_combat", "Preemptive attack")],
                    [new("escape_success", "Escaped successfully")],
                    [new("escape_failure", "Failed to escape")],
                    [new("victory", "Battle won")],
                    [new("defeat", "Battle lost")],
                    [new("exp_received", "Experience earned [%V = value, %U = unit]")],
                    [new("gold_recieved_a", "Money obtained [%V = value, %U = unit]")],
                    [new("item_recieved", "Item obtained [%S = item name]")],
                ]),
            ]),
            new(361f,
            [
                new("Battle messages 2",
                [
                    [new("attacking", "Normal attack [%S = attacker name]")],
                    [new("enemy_critical", "Critical hit on actor [%S = attacker, %O = target]")],
                    [new("actor_critical", "Critical hit on enemy [%S = attacker, %O = target]")],
                    [new("defending", "Defending [%S = actor/enemy name]")],
                    [new("observing", "Waiting [%S = enemy name]")],
                    [new("focus", "Charging [%S = enemy name]")],
                    [new("autodestruction", "Self-destructing [%S = enemy name]")],
                    [new("enemy_escape", "Enemy escape [%S = enemy name]")],
                    [new("enemy_transform", "Enemy transform [%S = old name, %O = new name]")],
                ]),
            ]),
        ],
        [
            new(361f,
            [
                new("Battle messages 3",
                [
                    [new("enemy_damaged", "Enemy hurt [%S = enemy, %V = value, %U = unit]")],
                    [new("enemy_undamaged", "Enemy not hurt (0 damage) [%S = enemy name]")],
                    [new("actor_damaged", "Actor hurt [%S = actor, %V = value, %U = unit]")],
                    [new("actor_undamaged", "Actor not hurt (0 damage) [%S = actor name]")],
                    [new("skill_failure_a", "Special skill A failed [%S = attacker, %O = target]")],
                    [new("skill_failure_b", "Special skill B failed [%S = attacker, %O = target]")],
                    [new("skill_failure_c", "Special skill C failed [%S = attacker, %O = target]")],
                    [new("dodge", "Physical attack missed [%S = attacker, %O = target]")],
                    [new("use_item", "Item used [%S = actor name, %O = item name]")],
                ]),
            ]),
            new(395f,
            [
                new("Battle messages 4",
                [
                    [new("hp_recovery", "HP/MP recovery [%S = target, %V = value, %U = stat]")],
                    [new("parameter_increase", "Stat increased [%S = target, %V = value, %U = stat]")],
                    [new("parameter_decrease", "Stat decreased [%S = target, %V = value, %U = stat]")],
                    [new("enemy_hp_absorbed", "HP/MP absorb. from enemy [%S = att., %O = trg., %V, %U]")],
                    [new("actor_hp_absorbed", "HP/MP absorb. from actor [%S = att., %O = trg., %V, %U]")],
                    [new("resistance_increase", "Element up [%S = target, %O = element]")],
                    [new("resistance_decrease", "Element down [%S = target, %O = element]")],
                    [new("level_up", "Level up [%S = actor name, %V = new level, %U = unit]")],
                    [new("skill_learned", "New skill learned [%S = actor name, %O = skill name]")],
                ]),
            ]),
        ],
        [new(361f, [TermsShop("A", "1")]), new(361f, [TermsShop("B", "2")])],
        [
            new(361f, [TermsShop("C", "3")]),
            new(361f, [TermsInn("A", "a"), TermsInn("B", "b")]),
        ],
        [
            new(416f,
            [
                new("Stats and equipment",
                [
                    [new("level", "Level"), new("lvl_short", "Level (abbr.)"), new("normal_status", "Normal")],
                    [new("health_points", "HP"), new("hp_short", "HP (abbr.)"), new("exp_short", "Experience (abbr.)")],
                    [new("spirit_points", "MP"), new("sp_short", "MP (abbr.)"), new("sp_cost", "MP cost")],
                    [new("attack", "Attack"), new("weapon", "Weapon"), new("accessory", "Accessory")],
                    [new("defense", "Defense"), new("shield", "Shield"), NoTerm],
                    [new("spirit", "Mind"), new("armor", "Body"), NoTerm],
                    [new("agility", "Agility"), new("helmet", "Head"), NoTerm],
                ]),
                new("Shop parameters", [[new("possessed_items", "Possession"), new("equipped_items", "Equipped"), new("gold", "Currency")]]),
            ]),
            new(540f,
            [
                new("Battle commands",
                [
                    [new("battle_fight", "Fight"), new("command_attack", "Attack"), new("menu_equipment", "Equipment"), new("new_game", "New game")],
                    [new("battle_auto", "Autobattle"), new("command_defend", "Defend"), new("menu_save", "Save"), new("load_game", "Continue")],
                    [new("battle_escape", "Escape"), new("command_item", "Items"), new("menu_quit", "End game"), new("exit_game", "Shutdown")],
                    [NoTerm, new("command_skill", "Skills"), NoTerm, NoTerm],
                ]),
                new("Save/load/end",
                [
                    [new("save_game_message", "Choose file to save")],
                    [new("load_game_message", "Choose file to load")],
                    [new("exit_game_message", "End game confirmation")],
                    [new("file", "Choose save file"), new("yes", "Yes"), new("no", "No")],
                ]),
            ]),
        ],
        [new(361f, [TermsMenus])],
        [
            new(361f,
            [
                new("Message parts",
                [
                    [TermsManiac("maniac_item_received_a", "Item obtained, part 1")],
                    [TermsManiac("maniac_exp_received_a", "Experience earned, part 1")],
                    [TermsManiac("maniac_level_up_a", "Level up, part 1")],
                    [TermsManiac("maniac_level_up_b", "Level up, part 3")],
                    [TermsManiac("maniac_level_up_c", "Level up, part 4")],
                    [TermsManiac("maniac_skill_learned_a", "New skill learned, part 1")],
                ]),
            ]),
        ],
    ];

    private static TermsBox TermsShop2003(string letter, string number, bool first) => new(Id("Shop message: type ", letter),
    [
        [new("shop_greeting" + number, "Choose action")],
        [new("shop_regreeting" + number, "Choose action (after first time)")],
        [new("shop_buy" + number, "Buy"), new("shop_sell" + number, "Sell"), new("shop_leave" + number, "Cancel")],
        [new("shop_buy_select" + number, first ? "Purchasing item" : "Buying item")],
        [new("shop_buy_number" + number, first ? "Number of items to purchase" : "Number of items to buy")],
        [new("shop_purchased" + number, first ? "Purchase completed" : "Finish buying")],
        [new("shop_sell_select" + number, first ? "Selling item" : "Choose item to sell")],
        [new("shop_sell_number" + number, first ? "Number of items to sell" : "Choose how much to sell")],
        [new("shop_sold" + number, first ? "Sale completed" : "Finished selling")],
    ]);

    private static TermsBox TermsInn2003(string letter, string key) => new(Id("Inn message type ", letter),
    [
        [new(Id("inn_", key, "_greeting_1"), "Inn choice, part 1")],
        [new(Id("inn_", key, "_greeting_2"), "Inn choice, part 2")],
        [new(Id("inn_", key, "_greeting_3"), "Inn choice, part 3")],
        [new(Id("inn_", key, "_accept"), "Stay"), new(Id("inn_", key, "_cancel"), "Leave")],
    ]);

    private static readonly TermsPanel[][] TermsPages2003 = MakeTermsPages2003();

    private static TermsPanel[][] MakeTermsPages2003()
    {
        TermsPanel[][] pages = [.. TermsPages];
        pages[0] =
        [
            new(361f,
            [
                new("Battle messages 1",
                [
                    [new("battle_start", "Battle start")],
                    [new("special_combat", "Chance for preemptive attack")],
                    [new("miss", "Attack failed")],
                    [new("escape_failure", "Failed to escape")],
                    [new("victory", "Victory")],
                    [new("defeat", "Annihilated")],
                    [new("exp_received", "Experience earned")],
                    [new("gold_recieved_a", "Money obtained, part 1")],
                    [new("gold_recieved_b", "Money obtained, part 2")],
                    [new("item_recieved", "Obtain item")],
                ]),
            ]),
        ];
        pages[1] =
        [
            new(361f,
            [
                new("Battle messages 4",
                [
                    [new("level_up", "Level up")],
                    [new("skill_learned", "Learning a new skill")],
                ]),
            ]),
        ];
        pages[2] = [new(361f, [TermsShop2003("A", "1", true)]), new(361f, [TermsShop2003("B", "2", false)])];
        pages[3] =
        [
            new(361f, [TermsShop2003("C", "3", false)]),
            new(361f,
            [
                TermsInn2003("A", "a"),
                TermsInn2003("B", "b"),
                new("Shop parameters", [[new("possessed_items", "Possession"), new("equipped_items", "Equipped count"), new("gold", "Currency")]]),
            ]),
        ];
        var stats = pages[4][0].Boxes[0];
        pages[4] =
        [
            new(416f, [stats with { Title = "Stats and equipment vocab" }]),
            new(540f,
            [
                new("Event command",
                [
                    [new("battle_fight", "Fight"), new("battle_auto", "Autobattle"), new("battle_escape", "Escape"), new("command_skill", "Skills")],
                    [new("menu_equipment", "Equipment"), new("menu_save", "Save"), new("menu_quit", "End game"), new("status", "Status")],
                    [new("row", "Change row"), new("order", "Change order"), new("wait_on", "Wait ON"), new("new_game", "New game")],
                    [new("load_game", "Continue"), new("exit_game", "Shutdown"), new("command_item", "Items"), new("wait_off", "Wait OFF")],
                ]),
                pages[4][1].Boxes[1] with { Title = "Save/load/end game" },
            ]),
        ];
        pages[5] =
        [
            new(361f,
            [
                TermsMenus,
                new("Status screen",
                [
                    [TermsEasy("easyrpg_status_scene_name", "Name"), TermsEasy("easyrpg_status_scene_class", "Class")],
                    [TermsEasy("easyrpg_status_scene_title", "Nickname"), TermsEasy("easyrpg_status_scene_condition", "Condition")],
                    [TermsEasy("easyrpg_status_scene_front", "Front"), TermsEasy("easyrpg_status_scene_back", "Back")],
                ]),
                new("Order screen", [[TermsEasy("easyrpg_order_scene_confirm", "Confirm"), TermsEasy("easyrpg_order_scene_redo", "Redo")]]),
            ]),
            new(361f,
            [
                new("Battle messages",
                [
                    [TermsEasy("easyrpg_battle2k3_double_attack", "Double attack"), TermsEasy("easyrpg_battle2k3_defend", "Defend")],
                    [TermsEasy("easyrpg_battle2k3_observe", "Observe"), TermsEasy("easyrpg_battle2k3_charge", "Charge")],
                    [TermsEasy("easyrpg_battle2k3_selfdestruct", "Self-destruct"), TermsEasy("easyrpg_battle2k3_escape", "Escape")],
                    [TermsEasy("easyrpg_battle2k3_special_combat_back", "Back attack and pincer attack")],
                    [TermsEasy("easyrpg_battle2k3_skill", "Skill"), TermsEasy("easyrpg_battle2k3_item", "Item")],
                ]),
            ]),
        ];
        return pages;
    }

    private readonly float[] _termsWidths = new float[MostPanels];

    private void DrawTerms(ChunkList record)
    {
        var def = LcfSchema.Struct("Terms");
        var terms = _form.On(def, record);
        if (!ImGui.BeginTabBar("##terms_pages")) return;
        for (int tab = 0; tab < TermsTabs.Length; tab++)
        {
            if (!ImGui.BeginTabItem(TermsTabs[tab])) continue;
            _page = TermsPageKeys[tab];
            var panels = (_form.Is2003 ? TermsPages2003 : TermsPages)[tab];
            for (int i = 0; i < panels.Length; i++) _termsWidths[i] = panels[i].Width;
            BeginPage(60f, _termsWidths.AsSpan(0, panels.Length));
            foreach (var panel in panels) DrawTermsPanel(terms, panel);
            EndPage();
            ImGui.EndTabItem();
        }
        ImGui.EndTabBar();
    }

    private void DrawTermsPanel(Bound terms, TermsPanel panel)
    {
        var boxes = panel.Boxes;
        Span<float> fit = stackalloc float[boxes.Length];
        fit.Clear();
        Panel([1f], fit);
        for (int i = 0; i < boxes.Length; i++)
        {
            Box(boxes[i].Title, 0, i);
            DrawTermsLines(terms, boxes[i].Lines);
            EndBox();
        }
    }

    private void DrawTermsLines(Bound terms, Term[][] lines)
    {
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.Length == 1)
            {
                DrawTerm(terms, line[0]);
                continue;
            }
            ImGui.PushID(i);
            ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(ImGui.GetStyle().CellPadding.X, 0f));
            if (ImGui.BeginTable("##line", line.Length, ImGuiTableFlags.SizingStretchSame))
            {
                foreach (var term in line)
                {
                    ImGui.TableNextColumn();
                    DrawTerm(terms, term);
                }
                ImGui.EndTable();
            }
            ImGui.PopStyleVar();
            ImGui.PopID();
        }
    }

    private void DrawTerm(Bound terms, Term term)
    {
        if (term.Key.Length == 0) return;
        string? note = term.Maniac ? work.Game!.Runtime.Uses(RuntimeSupport.ManiacTerms) : null;
        if (term.Name.Length > 0)
        {
            Vector2 at = ImGui.GetCursorScreenPos();
            ImGui.Dummy(new Vector2(TextWidth(term.Name), ImGui.GetTextLineHeight()));
            ImGui.GetWindowDrawList().AddText(at, ImGui.GetColorU32(note == null ? Gray : Theme.Beyond), term.Name);
        }
        BeginNote(note);
        terms.TextBox(term.Key, Fill, term.Hint);
        EndNote(note);
    }
}
