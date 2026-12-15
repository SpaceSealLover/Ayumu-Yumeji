namespace Ayumu_Yumeji.Lcf;

public static partial class LcfSchema
{
    private const string Data = """
#Actor
1|name|T|||||||Name
2|title|T|||||||Title
=Graphic
3|character_name|T|CharSet||||||Character set
4|character_index|I||0|||||Place on the set
5|transparent|B||0|||||Translucent
15|face_name|T|FaceSet||||||Face set
16|face_index|I||0|||||Place on the set
=Levels
7|initial_level|I||1|||||Starting level
8|final_level|I||50|99||||Highest level
41|exp_base|I||30|300||||EXP curve, base
42|exp_inflation|I||30|300||||EXP curve, growth
43|exp_correction|I||0|||||EXP curve, correction
=Battle
9|critical_hit|B||1|||||Lands critical hits
10|critical_hit_chance|I||30|||||Critical hit, one in
21|two_weapon|B||0|||||Two weapons
22|lock_equipment|B||0|||||Equipment fixed
23|auto_battle|B||0|||||Fights by itself
24|super_guard|B||0|||||Strong defense
56|unarmed_animation|R|Animation|1|||||Animation when unarmed
57|class_id|R|Class|0|||1||Class
59|battle_x|I||220|||1||Place in battle, X
60|battle_y|I||120|||1||Place in battle, Y
62|battler_animation|R|BattlerAnimation|1|||1||Battler animation
80|battle_commands|V|Int32||||1|BattleCommand|Battle commands
66|rename_skill|B||0|||||Skills go by another name
67|skill_name|T|||||||Name for skills
=Statistics by level
31|parameters|P|||||||Statistics
=Starting equipment
51|initial_equipment|Q|||||||Equipment
=Skills learned
63|skills|A|Learning||||||Skills
=Resistance to states
72|state_ranks|V|UInt8|||71||State|States
=Resistance to elements
74|attribute_ranks|V|UInt8|||73||Attribute|Elements
=EasyRPG Player
201|easyrpg_actorai|I||-1|||||Auto battle
202|easyrpg_prevent_critical|B||0|||||Prevent critical hits
203|easyrpg_raise_evasion|B||0|||||Physical evasion up
204|easyrpg_immune_to_attribute_downshifts|B||0|||||Immune to element down
205|easyrpg_ignore_evasion|B||0|||||Barehand ignores evasion
206|easyrpg_unarmed_hit|I||-1|||||Barehand accuracy
208|easyrpg_unarmed_state_set|M||||207||State|Barehand states
209|easyrpg_unarmed_state_chance|I||0|||||Barehand state chance
211|easyrpg_unarmed_attribute_set|M||||210||Attribute|Barehand elements
212|easyrpg_dual_attack|B||0|||||Barehand double attack
213|easyrpg_attack_all|B||0|||||Barehand hits all enemies
#Class
1|name|T|||||||Name
21|two_weapon|B||0|||||Two weapons
22|lock_equipment|B||0|||||Equipment fixed
23|auto_battle|B||0|||||Fights by itself
24|super_guard|B||0|||||Strong defense
41|exp_base|I||300|||||EXP curve, base
42|exp_inflation|I||300|||||EXP curve, growth
43|exp_correction|I||0|||||EXP curve, correction
62|battler_animation|R|Animation|0|||||Battler animation
80|battle_commands|V|Int32|||||BattleCommand|Battle commands
=Statistics by level
31|parameters|P|||||||Statistics
=Skills learned
63|skills|A|Learning||||||Skills
=Resistance to states
72|state_ranks|V|UInt8|||71||State|States
=Resistance to elements
74|attribute_ranks|V|UInt8|||73||Attribute|Elements
#Learning
1|level|I||1|||||Level
2|skill_id|R|Skill|1|||||Skill
#Skill
1|name|T|||||||Name
2|description|T|||||||Description
8|type|E|Skill_Type|0|||||Kind
12|scope|E|Skill_Scope|0|||||Target
9|sp_type|E|Skill_SpType|0|||1||MP cost is
11|sp_cost|I||0|||||MP cost
10|sp_percent|I||0|||1||MP cost, percent
18|occasion_field|B||1|||||Usable on the map
19|occasion_battle|B||0|||||Usable in battle
=Messages
3|using_message1|T|||||||When used, line 1
4|using_message2|T|||||||When used, line 2
7|failure_message|I||0|||||When it fails, message number
=Effect
14|animation_id|R|Animation|1|||||Animation
16|sound_effect|S|Sound||||||Sound
13|switch_id|R|Switch|1|||||Turns on switch
21|physical_rate|I||0|||||Attack influence
22|magical_rate|I||3|||||Intelligence influence
23|variance|I||4|||||Variance
24|power|I||0|||||Base damage
25|hit|I||100|||||Success rate, percent
31|affect_hp|B||0|||||Changes HP
32|affect_sp|B||0|||||Changes MP
33|affect_attack|B||0|||||Changes attack
34|affect_defense|B||0|||||Changes defense
35|affect_spirit|B||0|||||Changes intelligence
36|affect_agility|B||0|||||Changes agility
37|absorb_damage|B||0|||||Absorbs the damage
38|ignore_defense|B||0|||||Ignores defense
45|affect_attr_defence|B||0|||||Changes resistance to elements
20|reverse_state_effect|B||0|||1||Removes the states instead
=States inflicted
42|state_effects|M||||41||State|States
=Elements
44|attribute_effects|M||||43||Attribute|Elements
=Battler animation
49|battler_animation|R|Actor|-1|||1||Animation of actor
50|battler_animation_data|A|BattlerAnimationItemSkill||||1||By actor
=EasyRPG Player
201|easyrpg_battle2k3_message|T|||||1||Message when used in battle
202|easyrpg_ignore_reflect|B||0|||1||Ignores reflect
203|easyrpg_state_hit|I||-1|||||State accuracy
204|easyrpg_attribute_hit|I||-1|||||Element accuracy
205|easyrpg_ignore_restrict_skill|B||0|||||Ignores the physical restriction
206|easyrpg_ignore_restrict_magic|B||0|||||Ignores the magical restriction
207|easyrpg_enable_stat_absorbing|B||0|||||Absorbs statistics
208|easyrpg_affected_by_evade_all_physical_attacks|B||0|||1||Affected by evade all attacks
209|easyrpg_critical_hit_chance|I||0|||||Critical rate
210|easyrpg_affected_by_row_modifiers|B||0|||1||Affected by row
211|easyrpg_hp_type|E|Skill_SpType|0|||1||HP cost is
212|easyrpg_hp_percent|I||0|||1||HP cost, percent
213|easyrpg_hp_cost|I||0|||||HP cost
#Item
1|name|T|||||||Name
2|description|T|||||||Description
3|type|E|Item_Type|0|||||Kind
5|price|I||0|||||Price
6|uses|I||1|||||Uses, 0 for no limit
=Weapon, armor, and accessory
11|atk_points1|I||0|||||Attack
12|def_points1|I||0|||||Defense
13|spi_points1|I||0|||||Intelligence
14|agi_points1|I||0|||||Agility
15|two_handed|B||0|||||Takes both hands
16|sp_cost|I||0|||||MP cost
17|hit|I||90|||||Hit rate, percent
18|critical_hit|I||0|||||Critical hit bonus, percent
20|animation_id|R|Animation|1|||||Animation
21|preemptive|B||0|||||Strikes first
22|dual_attack|B||0|||||Attacks twice
23|attack_all|B||0|||||Hits every enemy
24|ignore_evasion|B||0|||||Ignores evasion
25|prevent_critical|B||0|||||Prevents critical hits
26|raise_evasion|B||0|||||Raises evasion
27|half_sp_cost|B||0|||||Halves MP cost
28|no_terrain_damage|B||0|||||No damage from terrain
29|cursed|B||0|||1||Cursed
69|weapon_animation|R|Actor|-1|||1||Animation of actor
70|animation_data|A|BattlerAnimationItemSkill||||1||Battler animation by actor
75|ranged_trajectory|E|Item_Trajectory|0|||||Ranged weapon flies
76|ranged_target|E|Item_Target|0|||||Ranged weapon aims at
=Medicine
31|entire_party|B||0|||||Affects the whole party
32|recover_hp_rate|I||0|||||HP recovered, percent
33|recover_hp|I||0|||||HP recovered
34|recover_sp_rate|I||0|||||MP recovered, percent
35|recover_sp|I||0|||||MP recovered
37|occasion_field1|B||0|||||Usable on the map only
38|ko_only|B||0|||||Only on the fallen
=Seed
41|max_hp_points|I||0|||||Max HP
42|max_sp_points|I||0|||||Max MP
43|atk_points2|I||0|||||Attack
44|def_points2|I||0|||||Defense
45|spi_points2|I||0|||||Intelligence
46|agi_points2|I||0|||||Agility
=Book, special item, and switch
51|using_message|I||0|||||Message when used
53|skill_id|R|Skill|1|||||Skill
71|use_skill|B||0|||1||Uses the skill
55|switch_id|R|Switch|1|||||Turns on switch
57|occasion_field2|B||1|||||Usable on the map
58|occasion_battle|B||0|||||Usable in battle
=Who can use it
62|actor_set|M||||61||Actor|Actors
73|class_set|M||||72|1|Class|Classes
=States
64|state_set|M||||63||State|States
67|state_chance|I||0|||||Chance, percent
68|reverse_state_effect|B||0|||||Removes the states instead
=Elements
66|attribute_set|M||||65||Attribute|Elements
=EasyRPG Player
201|easyrpg_using_message|T|||||||Message when used in battle
202|easyrpg_max_count|I||-1|||||Most that can be carried
#Enemy
1|name|T|||||||Name
2|battler_name|T|Monster||||||Picture
3|battler_hue|I||0|||||Hue
10|transparent|B||0|||||Translucent
28|levitate|B||0|||||Flies
=Statistics
4|max_hp|I||10|||||Max HP
5|max_sp|I||10|||||Max MP
6|attack|I||10|||||Attack
7|defense|I||10|||||Defense
8|spirit|I||10|||||Intelligence
9|agility|I||10|||||Agility
21|critical_hit|B||0|||||Lands critical hits
22|critical_hit_chance|I||30|||||Critical hit, one in
26|miss|B||0|||||Attacks often miss
=Reward
11|exp|I||0|||||EXP
12|gold|I||0|||||Money
13|drop_id|R|Item|0|||||Item dropped
14|drop_prob|I||100|||||Drop chance, percent
=Actions
42|actions|A|EnemyAction||||||Actions
=Resistance to states
32|state_ranks|V|UInt8|||31||State|States
=Resistance to elements
34|attribute_ranks|V|UInt8|||33||Attribute|Elements
=EasyRPG Player
201|easyrpg_enemyai|I||-1|||||Behavior
202|easyrpg_prevent_critical|B||0|||||Prevent critical hits
203|easyrpg_raise_evasion|B||0|||||Physical evasion up
204|easyrpg_immune_to_attribute_downshifts|B||0|||||Immune to element down
205|easyrpg_ignore_evasion|B||0|||||Attacks ignore evasion
206|easyrpg_hit|I||-1|||||Attack accuracy
208|easyrpg_state_set|M||||207||State|Attack states
209|easyrpg_state_chance|I||0|||||Attack state chance
211|easyrpg_attribute_set|M||||210||Attribute|Attack elements
212|easyrpg_super_guard|B||0|||||Mighty guard
213|easyrpg_attack_all|B||0|||||Attacks the whole party
=Maniac Patch
15|maniac_unarmed_animation|R|Animation|1|||||Attack animation
#EnemyAction
1|kind|E|EnemyAction_Kind|0|||||Kind
2|basic|E|EnemyAction_Basic|1|||||Basic action
3|skill_id|R|Skill|1|||||Skill
4|enemy_id|R|Enemy|1|||||Turns into
13|rating|I||50|||||Priority
=When
5|condition_type|E|EnemyAction_ConditionType|0|||||Condition
6|condition_param1|I||0|||||From
7|condition_param2|I||0|||||To
8|switch_id|R|Switch|1|||||Switch
=After it
9|switch_on|B||0|||||Turns a switch on
10|switch_on_id|R|Switch|1|||||Switch turned on
11|switch_off|B||0|||||Turns a switch off
12|switch_off_id|R|Switch|1|||||Switch turned off
#Troop
1|name|T|||||||Name
3|auto_alignment|B||0|||1||Lines enemies up
6|appear_randomly|B||0|||1||Appears at random
=Members
2|members|A|TroopMember||||||Enemies
=Terrain it appears on
5|terrain_set|M||||4||Terrain|Terrain
=Battle events
11|pages|A|TroopPage||||||Pages
#TroopMember
1|enemy_id|R|Enemy|1|||||Enemy
2|x|I||0|||||X
3|y|I||0|||||Y
4|invisible|B||0|||||Hidden at the start
#TroopPage
=Runs when
2|condition|S|TroopPageCondition||||||Conditions
=Commands
12|event_commands|C||||11|||Commands
#TroopPageCondition
1|flags|F|TroopPageCondition_Flags||||||Conditions in use
2|switch_a_id|R|Switch|1|||||Switch
3|switch_b_id|R|Switch|1|||||Second switch
4|variable_id|R|Variable|1|||||Variable
5|variable_value|I||0|||||Variable is at least
6|turn_a|I||0|||||Turn, multiple of
7|turn_b|I||0|||||Turn, plus
8|fatigue_min|I||0|||||Fatigue from, percent
9|fatigue_max|I||100|||||Fatigue to, percent
10|enemy_id|I||0|||||Enemy, place in troop
11|enemy_hp_min|I||0|||||Enemy HP from, percent
12|enemy_hp_max|I||100|||||Enemy HP to, percent
13|actor_id|R|Actor|1|||||Actor
14|actor_hp_min|I||0|||||Actor HP from, percent
15|actor_hp_max|I||100|||||Actor HP to, percent
16|turn_enemy_id|I||0|||1||Enemy turn, place in troop
17|turn_enemy_a|I||0|||1||Enemy turn, multiple of
18|turn_enemy_b|I||0|||1||Enemy turn, plus
19|turn_actor_id|R|Actor|1|||1||Actor turn, actor
20|turn_actor_a|I||0|||1||Actor turn, multiple of
21|turn_actor_b|I||0|||1||Actor turn, plus
22|command_actor_id|R|Actor|1|||1||Command used by actor
23|command_id|R|BattleCommand|1|||1||Command used
#Attribute
1|name|T|||||||Name
2|type|E|Attribute_Type|0|||||Kind
=Damage by rank, percent
11|a_rate|I||300|||||A
12|b_rate|I||200|||||B
13|c_rate|I||100|||||C
14|d_rate|I||50|||||D
15|e_rate|I||0|||||E
#State
1|name|T|||||||Name
2|type|E|State_Persistence|0|||||After battle
3|color|I||6|||||Colour
4|priority|I||50|||||Priority
5|restriction|E|State_Restriction|0|||||Restriction
=Chance by rank, percent
11|a_rate|I||100|||||A
12|b_rate|I||80|||||B
13|c_rate|I||60|||||C
14|d_rate|I||30|||||D
15|e_rate|I||0|||||E
=Recovery
21|hold_turn|I||0|||||Lasts at least, turns
22|auto_release_prob|I||0|||||Chance to end each turn, percent
23|release_by_damage|I||0|||||Chance to end when hit, percent
=Effect
30|affect_type|E|State_AffectType|0|||1||Statistics are
31|affect_attack|B||0|||||Changes attack
32|affect_defense|B||0|||||Changes defense
33|affect_spirit|B||0|||||Changes intelligence
34|affect_agility|B||0|||||Changes agility
35|reduce_hit_ratio|I||100|||||Hit rate, percent
36|avoid_attacks|B||0|||1||Evades attacks
37|reflect_magic|B||0|||1||Reflects magic
38|cursed|B||0|||1||Equipment cannot be taken off
39|battler_animation_id|R|Animation|100|||1||Battler pose
41|restrict_skill|B||0|||||Blocks skills by attack influence
42|restrict_skill_level|I||0|||||Attack influence of at least
43|restrict_magic|B||0|||||Blocks skills by intelligence influence
44|restrict_magic_level|I||0|||||Intelligence influence of at least
=HP and MP over time
45|hp_change_type|E|State_ChangeType|0|||||HP
61|hp_change_max|I||0|||||HP in battle, percent of max
62|hp_change_val|I||0|||||HP in battle, points
63|hp_change_map_steps|I||0|||||HP on the map, every steps
64|hp_change_map_val|I||0|||||HP on the map, points
46|sp_change_type|E|State_ChangeType|0|||||MP
65|sp_change_max|I||0|||||MP in battle, percent of max
66|sp_change_val|I||0|||||MP in battle, points
67|sp_change_map_steps|I||0|||||MP on the map, every steps
68|sp_change_map_val|I||0|||||MP on the map, points
=Messages
51|message_actor|T|||||||When an actor gets it
52|message_enemy|T|||||||When an enemy gets it
53|message_already|T|||||||When already in it
54|message_affected|T|||||||While in it
55|message_recovery|T|||||||When it ends
=EasyRPG Player
201|easyrpg_immune_states|M||||200||State|States removed when inflicted
#Animation
1|name|T|||||||Name
2|animation_name|T|Battle||||||Picture
3|large|B||0|||||Large cells
9|scope|E|Animation_Scope|0|||||Covers
10|position|E|Animation_Position|2|||||Height
=Sound and flash
6|timings|A|AnimationTiming||||||Timings
=Frames
12|frames|A|AnimationFrame||||||Frames
#AnimationTiming
1|frame|I||0|||||Frame
2|se|S|Sound||||||Sound
3|flash_scope|E|AnimationTiming_FlashScope|0|||||Flash
4|flash_red|I||31|||||Red
5|flash_green|I||31|||||Green
6|flash_blue|I||31|||||Blue
7|flash_power|I||31|||||Strength
8|screen_shake|E|AnimationTiming_ScreenShake|0|||||Shake
#AnimationFrame
1|cells|A|AnimationCellData||||||Cells
#AnimationCellData
1|valid|B||1|||||Shown
2|cell_id|I||0|||||Cell
3|x|I||0|||||X
4|y|I||0|||||Y
5|zoom|I||100|||||Size %
6|tone_red|I||100|||||Red %
7|tone_green|I||100|||||Green %
8|tone_blue|I||100|||||Blue %
9|tone_gray|I||100|||||Saturation %
10|transparency|I||0|||||Transparency %
#Terrain
1|name|T|||||||Name
2|damage|I||0|||||Damage
3|encounter_rate|I||100|||||Encounter rate, percent
4|background_name|T|Backdrop||||||Battle background
5|boat_pass|B||0|||||Boat can pass
6|ship_pass|B||0|||||Ship can pass
7|airship_pass|B||1|||||Airship can pass
9|airship_land|B||1|||||Airship can land
11|bush_depth|E|Terrain_BushDepth|0|||||Hides characters
15|footstep|S|Sound||||1||Footstep sound
16|on_damage_se|B||0|||1||Sound only when damaged
=Battle background, RPG Maker 2003
17|background_type|E|Terrain_BGAssociation|0|||1||Background is
21|background_a_name|T|Frame||||1||Back picture
22|background_a_scrollh|B||0|||1||Back scrolls sideways
24|background_a_scrollh_speed|I||0|||1||Sideways speed
23|background_a_scrollv|B||0|||1||Back scrolls up and down
25|background_a_scrollv_speed|I||0|||1||Up and down speed
30|background_b|B||0|||1||Front picture in use
31|background_b_name|T|Frame||||1||Front picture
32|background_b_scrollh|B||0|||1||Front scrolls sideways
34|background_b_scrollh_speed|I||0|||1||Sideways speed
33|background_b_scrollv|B||0|||1||Front scrolls up and down
35|background_b_scrollv_speed|I||0|||1||Up and down speed
=Special battles, RPG Maker 2003
40|special_flags|F|Terrain_Flags||||1||Kinds allowed
41|special_back_party|I||15|||1||Back attack on the party, percent
42|special_back_enemies|I||10|||1||Back attack on the enemies, percent
43|special_lateral_party|I||10|||1||Party surrounded, percent
44|special_lateral_enemies|I||5|||1||Enemies surrounded, percent
45|grid_location|I||0|||1||Grid
46|grid_top_y|I||120|||1||Grid top
47|grid_elongation|I||392|||1||Grid length
48|grid_inclination|I||16000|||1||Grid slope
=EasyRPG Player
200|easyrpg_damage_in_percent|B||0|||||Damage in percent
201|easyrpg_damage_can_kill|B||0|||||Damage can kill
#Chipset
1|name|T|||||||Name
2|chipset_name|T|ChipSet||||||Picture
11|animation_type|E|Chipset_AnimType|0|||||Water animation
12|animation_speed|B||0|||||Water animates fast
3|terrain_data|V|Int16||||||Terrain of each tile
4|passable_data_lower|V|UInt8||||||Passability, lower layer
5|passable_data_upper|V|UInt8||||||Passability, upper layer
#CommonEvent
1|name|T|||||||Name
11|trigger|E|CommonEvent_Trigger|5|||||Starts
12|switch_flag|B||0|||||Only while a switch is on
13|switch_id|R|Switch|1|||||Switch
22|event_commands|C||||21|||Commands
#Switch
1|name|T|||||||Name
#Variable
1|name|T|||||||Name
#Sound
1|name|T|Sound|(OFF)|||||File
3|volume|I||100|||||Volume
4|tempo|I||100|||||Tempo
5|balance|I||50|||||Balance
#Music
1|name|T|Music|(OFF)|||||File
2|fadein|I||0|||||Fade in, ms
3|volume|I||100|||||Volume
4|tempo|I||100|||||Tempo
5|balance|I||50|||||Balance
#TestBattler
1|actor_id|R|Actor|1|||||Actor
2|level|I||1|||||Level
11|weapon_id|R|Item|0|||||Weapon
12|shield_id|R|Item|0|||||Shield
13|armor_id|R|Item|0|||||Armor
14|helmet_id|R|Item|0|||||Helmet
15|accessory_id|R|Item|0|||||Accessory
#System
=Pictures
17|title_name|T|Title||||||Title screen
18|gameover_name|T|GameOver||||||Game over screen
19|system_name|T|System||||||System graphic
20|system2_name|T|System2||||1||Second system graphic
71|message_stretch|E|System_Stretch|0|||||Window background
72|font_id|E|System_Font|0|||||Font
111|show_title|B||1|||1||Shows the title screen
99|show_frame|B||0|||1||Shows a frame
100|frame_name|T|Frame||||1||Frame
101|invert_animations|B||0|||1||Mirrors animations in back attacks
=Vehicles
11|boat_name|T|CharSet||||||Boat character set
14|boat_index|I||0|||||Boat place on the set
12|ship_name|T|CharSet||||||Ship character set
15|ship_index|I||0|||||Ship place on the set
13|airship_name|T|CharSet||||||Airship character set
16|airship_index|I||0|||||Airship place on the set
=Starting party
22|party|V|Int16|[1]||21||Actor|Actors
=Menu
27|menu_commands|V|Int16|[1]||26|1||Commands
97|equipment_setting|E|System_EquipmentSetting|0|||1||Equipment follows
=Music
31|title_music|S|Music||||||Title
32|battle_music|S|Music||||||Battle
33|battle_end_music|S|Music||||||Victory
34|inn_music|S|Music||||||Inn
35|boat_music|S|Music||||||Boat
36|ship_music|S|Music||||||Ship
37|airship_music|S|Music||||||Airship
38|gameover_music|S|Music||||||Game over
=Sounds
41|cursor_se|S|Sound||||||Cursor
42|decision_se|S|Sound||||||Choose
43|cancel_se|S|Sound||||||Cancel
44|buzzer_se|S|Sound||||||Refused
45|battle_se|S|Sound||||||Battle starts
46|escape_se|S|Sound||||||Escape
47|enemy_attack_se|S|Sound||||||Enemy attacks
48|enemy_damaged_se|S|Sound||||||Enemy hit
49|actor_damaged_se|S|Sound||||||Actor hit
50|dodge_se|S|Sound||||||Dodge
51|enemy_death_se|S|Sound||||||Enemy falls
52|item_se|S|Sound||||||Item used
=Screen changes
61|transition_out|E|System_FadeOut|0|||||Leaving a map
62|transition_in|E|System_FadeIn|0|||||Entering a map
63|battle_start_fadeout|E|System_FadeOut|0|||||Battle starts, out
64|battle_start_fadein|E|System_FadeIn|0|||||Battle starts, in
65|battle_end_fadeout|E|System_FadeOut|0|||||Battle ends, out
66|battle_end_fadein|E|System_FadeIn|0|||||Battle ends, in
=Battle test
84|battletest_background|T|Backdrop||||||Background
85|battletest_data|A|TestBattler||||||Party
94|battletest_terrain|R|Terrain|0|||||Terrain
95|battletest_formation|E|System_BattleFormation|0|||||Formation
96|battletest_condition|E|System_BattleCondition|0|||||Condition
98|battletest_alt_terrain|R|Terrain|-1|||1||Second terrain
=Kept by the editor
10|ldb_id|I||0|||||Database number
91|save_count|I||0|||||Times saved
81|selected_condition|I||0|||||State last shown
82|selected_hero|R|Actor|0|||||Actor last shown
=EasyRPG Player
200|easyrpg_alternative_exp|I||0|||||EXP formula
201|easyrpg_battle_options|V|Int16|[0,1,2]|||||Battle options
202|easyrpg_max_actor_hp|I||-1|||||Actor maximum HP
203|easyrpg_max_enemy_hp|I||-1|||||Enemy maximum HP
211|easyrpg_max_actor_sp|I||-1|||||Actor maximum MP
212|easyrpg_max_enemy_sp|I||-1|||||Enemy maximum MP
204|easyrpg_max_damage|I||-1|||||Maximum damage
205|easyrpg_max_exp|I||-1|||||Maximum EXP
206|easyrpg_max_level|I||-1|||||Maximum level
213|easyrpg_max_stat_base_value|I||-1|||||Maximum base statistic
214|easyrpg_max_stat_battle_value|I||-1|||||Maximum battle statistic
208|easyrpg_max_item_count|I||-1|||||Most items carried
207|easyrpg_max_savefiles|I||15|||||Save slots
209|easyrpg_variable_min_value|I||0|||||Variable minimum
210|easyrpg_variable_max_value|I||0|||||Variable maximum
218|easyrpg_default_actorai|I||-1|||||Actors' auto battle
219|easyrpg_default_enemyai|I||-1|||||Enemies' behavior
215|easyrpg_use_rpg2k_battle_system|B||0|||1||RPG Maker 2000 battle system
216|easyrpg_battle_use_rpg2ke_strings|B||0|||1||RPG Maker 2000 battle messages
217|easyrpg_use_rpg2k_battle_commands|B||0|||1||RPG Maker 2000 battle commands
#Terms
=Battle
1|encounter|T|||||||Encounter
2|special_combat|T|||||||Special combat
3|escape_success|T|||||||Escape success
4|escape_failure|T|||||||Escape failure
5|victory|T|||||||Victory
6|defeat|T|||||||Defeat
7|exp_received|T|||||||EXP received
8|gold_recieved_a|T|||||||Gold recieved a
9|gold_recieved_b|T|||||||Gold recieved b
10|item_recieved|T|||||||Item recieved
11|attacking|T|||||||Attacking
12|enemy_critical|T|||||||Enemy critical
13|actor_critical|T|||||||Actor critical
14|defending|T|||||||Defending
15|observing|T|||||||Observing
16|focus|T|||||||Focus
17|autodestruction|T|||||||Autodestruction
18|enemy_escape|T|||||||Enemy escape
19|enemy_transform|T|||||||Enemy transform
20|enemy_damaged|T|||||||Enemy damaged
21|enemy_undamaged|T|||||||Enemy undamaged
22|actor_damaged|T|||||||Actor damaged
23|actor_undamaged|T|||||||Actor undamaged
24|skill_failure_a|T|||||||Skill failure a
25|skill_failure_b|T|||||||Skill failure b
26|skill_failure_c|T|||||||Skill failure c
27|dodge|T|||||||Dodge
28|use_item|T|||||||Use item
29|hp_recovery|T|||||||HP recovery
30|parameter_increase|T|||||||Parameter increase
31|parameter_decrease|T|||||||Parameter decrease
32|enemy_hp_absorbed|T|||||||Enemy HP absorbed
33|actor_hp_absorbed|T|||||||Actor HP absorbed
34|resistance_increase|T|||||||Resistance increase
35|resistance_decrease|T|||||||Resistance decrease
36|level_up|T|||||||Level up
37|skill_learned|T|||||||Skill learned
38|battle_start|T|||||1||Battle start
39|miss|T|||||1||Miss
101|battle_fight|T|||||||Battle fight
102|battle_auto|T|||||||Battle auto
103|battle_escape|T|||||||Battle escape
104|command_attack|T|||||||Command attack
105|command_defend|T|||||||Command defend
106|command_item|T|||||||Command item
107|command_skill|T|||||||Command skill
=Shop
41|shop_greeting1|T|||||||Shop greeting1
42|shop_regreeting1|T|||||||Shop regreeting1
43|shop_buy1|T|||||||Shop buy1
44|shop_sell1|T|||||||Shop sell1
45|shop_leave1|T|||||||Shop leave1
46|shop_buy_select1|T|||||||Shop buy select1
47|shop_buy_number1|T|||||||Shop buy number1
48|shop_purchased1|T|||||||Shop purchased1
49|shop_sell_select1|T|||||||Shop sell select1
50|shop_sell_number1|T|||||||Shop sell number1
51|shop_sold1|T|||||||Shop sold1
54|shop_greeting2|T|||||||Shop greeting2
55|shop_regreeting2|T|||||||Shop regreeting2
56|shop_buy2|T|||||||Shop buy2
57|shop_sell2|T|||||||Shop sell2
58|shop_leave2|T|||||||Shop leave2
59|shop_buy_select2|T|||||||Shop buy select2
60|shop_buy_number2|T|||||||Shop buy number2
61|shop_purchased2|T|||||||Shop purchased2
62|shop_sell_select2|T|||||||Shop sell select2
63|shop_sell_number2|T|||||||Shop sell number2
64|shop_sold2|T|||||||Shop sold2
67|shop_greeting3|T|||||||Shop greeting3
68|shop_regreeting3|T|||||||Shop regreeting3
69|shop_buy3|T|||||||Shop buy3
70|shop_sell3|T|||||||Shop sell3
71|shop_leave3|T|||||||Shop leave3
72|shop_buy_select3|T|||||||Shop buy select3
73|shop_buy_number3|T|||||||Shop buy number3
74|shop_purchased3|T|||||||Shop purchased3
75|shop_sell_select3|T|||||||Shop sell select3
76|shop_sell_number3|T|||||||Shop sell number3
77|shop_sold3|T|||||||Shop sold3
=Inn
80|inn_a_greeting_1|T|||||||Inn a greeting 1
81|inn_a_greeting_2|T|||||||Inn a greeting 2
82|inn_a_greeting_3|T|||||||Inn a greeting 3
83|inn_a_accept|T|||||||Inn a accept
84|inn_a_cancel|T|||||||Inn a cancel
85|inn_b_greeting_1|T|||||||Inn b greeting 1
86|inn_b_greeting_2|T|||||||Inn b greeting 2
87|inn_b_greeting_3|T|||||||Inn b greeting 3
88|inn_b_accept|T|||||||Inn b accept
89|inn_b_cancel|T|||||||Inn b cancel
=Menu
108|menu_equipment|T|||||||Menu equipment
110|menu_save|T|||||||Menu save
112|menu_quit|T|||||||Menu quit
118|status|T|||||1||Status
119|row|T|||||1||Row
120|order|T|||||1||Order
121|wait_on|T|||||1||Wait on
122|wait_off|T|||||1||Wait off
=Statistics
92|possessed_items|T|||||||Possessed items
93|equipped_items|T|||||||Equipped items
95|gold|T|||||||Gold
123|level|T|||||||Level
124|health_points|T|||||||Health points
125|spirit_points|T|||||||Intelligence points
126|normal_status|T|||||||Normal status
127|exp_short|T|||||||EXP short
128|lvl_short|T|||||||Level short
129|hp_short|T|||||||HP short
130|sp_short|T|||||||MP short
131|sp_cost|T|||||||MP cost
132|attack|T|||||||Attack
133|defense|T|||||||Defense
134|spirit|T|||||||Intelligence
135|agility|T|||||||Agility
136|weapon|T|||||||Weapon
137|shield|T|||||||Shield
138|armor|T|||||||Armor
139|helmet|T|||||||Helmet
140|accessory|T|||||||Accessory
=Files
114|new_game|T|||||||New game
115|load_game|T|||||||Load game
117|exit_game|T|||||||Exit game
146|save_game_message|T|||||||Save game message
147|load_game_message|T|||||||Load game message
148|file|T|||||||File
151|exit_game_message|T|||||||Exit game message
152|yes|T|||||||Yes
153|no|T|||||||No
=EasyRPG Player
200|easyrpg_item_number_separator|T|||||||Item number separator
201|easyrpg_skill_cost_separator|T|||||||Skill cost separator
202|easyrpg_equipment_arrow|T|||||||Equipment arrow
203|easyrpg_status_scene_name|T|||||1||Status screen, name
204|easyrpg_status_scene_class|T|||||1||Status screen, class
205|easyrpg_status_scene_title|T|||||1||Status screen, nickname
206|easyrpg_status_scene_condition|T|||||1||Status screen, condition
207|easyrpg_status_scene_front|T|||||1||Status screen, front
208|easyrpg_status_scene_back|T|||||1||Status screen, back
209|easyrpg_order_scene_confirm|T|||||1||Order screen, confirm
210|easyrpg_order_scene_redo|T|||||1||Order screen, redo
211|easyrpg_battle2k3_double_attack|T|||||1||Double attack message
212|easyrpg_battle2k3_defend|T|||||1||Defend message
213|easyrpg_battle2k3_observe|T|||||1||Observe message
214|easyrpg_battle2k3_charge|T|||||1||Charge message
215|easyrpg_battle2k3_selfdestruct|T|||||1||Self-destruct message
216|easyrpg_battle2k3_escape|T|||||1||Escape message
217|easyrpg_battle2k3_special_combat_back|T|||||1||Back attack and pincer attack message
218|easyrpg_battle2k3_skill|T|||||1||Skill message
219|easyrpg_battle2k3_item|T|||||1||Item message
=Maniac Patch
161|maniac_item_received_a|T|||||||Item obtained, part 1
162|maniac_level_up_a|T|||||||Level up, part 1
163|maniac_level_up_b|T|||||||Level up, part 3
164|maniac_level_up_c|T|||||||Level up, part 4
165|maniac_exp_received_a|T|||||||Experience earned, part 1
166|maniac_skill_learned_a|T|||||||New skill learned, part 1
#BattleCommands
7|battle_type|E|BattleCommands_BattleType|0|||||Battle layout
2|placement|E|BattleCommands_Placement|0|||||Places the party
6|row|E|BattleCommands_RowShown|0|||||Starting row
20|window_size|E|BattleCommands_WindowSize|0|||||Window size
24|transparency|E|BattleCommands_Transparency|0|||||Windows
10|commands|A|BattleCommand||||||Commands
=When the party falls
15|death_handler|B||0|||1||Runs a common event
16|death_event|R|CommonEvent|1|||||Common event
25|death_teleport|B||0|||||Teleports the party
26|death_teleport_id|R|Map|1|||||Map
27|death_teleport_x|I||0|||||X
28|death_teleport_y|I||0|||||Y
29|death_teleport_face|E|BattleCommands_Facing|0|||||Facing
=Not used
4|death_handler_unused|B||0|||1||Unused flag
9|unused_display_normal_parameters|B||1|||||Unused flag
=EasyRPG Player
200|easyrpg_default_atb_mode|E|SaveSystem_AtbMode|0|||1||ATB mode
201|easyrpg_enable_battle_row_command|B||1|||1||Row command
202|easyrpg_sequential_order|B||0|||1||Take turns in order
203|easyrpg_disable_row_feature|B||0|||1||Disable rows
204|easyrpg_fixed_actor_facing_direction|I||0|||1||Actor facing
205|easyrpg_fixed_enemy_facing_direction|I||0|||1||Enemy facing
#BattleCommand
1|name|T|||||||Name
2|type|E|BattleCommand_Type|0|||||Kind
#BattlerAnimation
1|name|T|||||1||Name
2|speed|E|BattlerAnimation_Speed|20|||1||Speed
=Poses
10|poses|A|BattlerAnimationPose||||1||Poses
=Weapons
11|weapons|A|BattlerAnimationWeapon||||1||Weapons
#BattlerAnimationPose
1|name|T|||||1||Name
2|battler_name|T|BattleCharSet||||1||Picture
3|battler_index|I||0|||1||Place on the picture
4|animation_type|E|BattlerAnimationPose_AnimType|0|||1||Drawn from
5|battle_animation_id|R|Animation|1|||1||Animation
#BattlerAnimationWeapon
1|name|T|||||1||Name
2|weapon_name|T|BattleWeapon||||1||Picture
3|weapon_index|I||0|||1||Place on the picture
#BattlerAnimationItemSkill
3|type|E|BattlerAnimationItemSkill_AnimType|0|||1||Drawn from
4|weapon_animation_id|R|BattlerAnimationWeapon|0|||1||Weapon
5|movement|E|BattlerAnimationItemSkill_Movement|0|||1||Movement
6|after_image|E|BattlerAnimationItemSkill_Afterimage|0|||1||Afterimage
7|attacks|I||0|||1||Attacks
8|ranged|B||0|||1||Ranged
9|ranged_animation_id|R|BattlerAnimationWeapon|0|||1||Ranged weapon
12|ranged_speed|E|BattlerAnimationItemSkill_Speed|0|||1||Ranged speed
13|battle_animation_id|R|Animation|1|||1||Animation
14|pose|R|BattlerAnimationPose|3|||1||Pose
2|unknown02|I||0|||1||Unknown
#StringVariable
1|name|T|||||||Name
%Skill_Type
0|Normal
1|Teleport
2|Escape
3|Switch
4|Skill group
%Skill_Scope
0|Enemy
1|Enemies
2|Self
3|Ally
4|Party
%Skill_SpType
0|Cost
1|Percent
%Item_Type
0|Normal
1|Weapon
2|Shield
3|Armor
4|Helmet
5|Accessory
6|Medicine
7|Book
8|Material
9|Special
10|Switch
%Item_Trajectory
0|Straight
1|Return
%Item_Target
0|Single
1|Center
2|Simultaneous
3|Sequential
%EnemyAction_Kind
0|Basic
1|Skill
2|Transformation
%EnemyAction_Basic
0|Attack
1|Double attack
2|Defense
3|Observe
4|Charge
5|Self-destruct
6|Escape
7|Nothing
%EnemyAction_ConditionType
0|Always
1|Switch
2|Turn
3|Actors alive
4|HP
5|MP
6|Party level
7|Party fatigue
%Attribute_Type
0|Physical
1|Magical
%State_Persistence
0|Ends
1|Stays
%State_Restriction
0|Normal
1|Cannot act
2|Attacks enemies
3|Attacks allies
%State_AffectType
0|Half
1|Double
2|Nothing
%State_ChangeType
0|Lost
1|Gained
2|Nothing
%Animation_Scope
0|Target
1|Screen
%Animation_Position
0|Up
1|Middle
2|Down
%AnimationTiming_FlashScope
0|Nothing
1|Target
2|Screen
%AnimationTiming_ScreenShake
0|Nothing
1|Target
2|Screen
%Terrain_BushDepth
0|Normal
1|A third
2|Half
3|Wholly
%Terrain_BGAssociation
0|Background
1|Frame
%Chipset_AnimType
0|1-2-3-2
1|1-2-3
%CommonEvent_Trigger
3|By itself
4|Beside the map
5|When called
6|Battle start
7|Parallel process in battle
%System_Stretch
0|Stretch
1|Tiled
2|Neither
%System_Font
0|Gothic
1|Mincho
%System_EquipmentSetting
0|Actor
1|Class
%System_FadeOut
0|Default
1|Fade out
2|Remove blocks
3|Wipe downward
4|Wipe upward
5|Venetian blinds
6|Vertical blinds
7|Horizontal blinds
8|Receding square
9|Expanding square
10|Screen moves up
11|Screen moves down
12|Screen moves left
13|Screen moves right
14|Vertical div
15|Horizontal div
16|Quadrasection
17|Zoom in
18|Mosaic
19|Waver screen
20|Instantaneous
21|None
%System_FadeIn
0|Default
1|Fade in
2|Reconstitute blocks
3|Unwipe downward
4|Unwipe upward
5|Venetian blinds
6|Vertical blinds
7|Horizontal blinds
8|Receding square
9|Expanding square
10|Screen moves down
11|Screen moves up
12|Screen moves right
13|Screen moves left
14|Vertical unify
15|Horizontal unify
16|Unify quadrants
17|Zoom out
18|Mosaic
19|Waver screen
20|Instantaneous
21|None
%System_BattleFormation
0|Terrain
1|Loose
2|Tight
%System_BattleCondition
0|None
1|Initiative
2|Back
3|Surround
4|Pincers
%BattleCommands_BattleType
0|Traditional
1|Alternative
2|Gauge
%BattleCommands_Placement
0|Manual
1|By itself
%BattleCommands_RowShown
0|Front
1|Back
%BattleCommands_WindowSize
0|Large
1|Small
%BattleCommands_Transparency
0|Opaque
1|Transparent
%BattleCommands_Facing
0|Retain
1|Up
2|Right
3|Down
4|Left
%SaveSystem_AtbMode
0|Active
1|Wait
%BattleCommand_Type
0|Attack
1|Skill
2|Skill group
3|Defense
4|Item
5|Escape
6|Special
%BattlerAnimation_Speed
20|Slow
14|Medium
8|Fast
%BattlerAnimationPose_AnimType
0|Character
1|Battle
%BattlerAnimationItemSkill_AnimType
0|Weapon
1|Battle
%BattlerAnimationItemSkill_Movement
0|None
1|Step
2|Jump
3|Move
%BattlerAnimationItemSkill_Afterimage
0|None
1|Add
%BattlerAnimationItemSkill_Speed
0|Fast
1|Medium
2|Slow
&TroopPageCondition_Flags
Switch a|
Switch b|
Variable|
Turn|
Fatigue|
Enemy HP|
Actor HP|
Turn enemy|1
Turn actor|1
Command actor|1
&Terrain_Flags
Back party|1
Back enemies|1
Lateral party|1
Lateral enemies|1
""";
}
