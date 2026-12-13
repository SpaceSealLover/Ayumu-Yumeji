namespace Ayumu_Yumeji.Lcf;

public static partial class Rtp
{
    private const string Names2000 = """
Backdrop	橋	Bridge
Backdrop	砂漠	Desert
Backdrop	街中	Downtown
Backdrop	ダンジョン1	Dungeon1
Backdrop	ダンジョン2	Dungeon2
Backdrop	ダンジョン3	Dungeon3
Backdrop	ダンジョン4	Dungeon4
Backdrop	ダンジョン5	Dungeon5
Backdrop	森1	Forest1
Backdrop	森2	Forest2
Backdrop	草原	Grassland
Backdrop	山道	MountainPath
Backdrop	毒沼	PoisonSwamp
Backdrop	岩場	RockyArea
Backdrop	廃墟	Ruins
Backdrop	砂浜	SandyBeach
Backdrop	海	Sea
Backdrop	船上	ShipDeck
Backdrop	神殿	Shrine
Backdrop	空	Sky
Backdrop	雪原	Snowfield
Backdrop	宇宙	Space
Backdrop	異空間	StrangeSpace
Backdrop	玉座	Throne
Backdrop	荒地	Wasteland
Battle	矢	Arrow
Battle	斧	Axe
Battle	バリア	Barrier
Battle	吸収	Bite
Battle	打撃	Blow
Battle	ブレス	Breath
Battle	上昇	Buff
Battle	爪	Claw
Battle	暗黒	Dark
Battle	下降	Debuff
Battle	大地	Earth
Battle	爆発	Explosion
Battle	炎1	Fire1
Battle	炎2	Fire2
Battle	神聖	Holy
Battle	冷気	Ice
Battle	その他	Other
Battle	麻痺	Paralysis
Battle	回復	Recovery
Battle	蘇生	Ressurection
Battle	槍	Spear
Battle	剣1	Sword1
Battle	剣2	Sword2
Battle	雷	Thunder
Battle	治療	Treatment
Battle	水	Water
Battle	鞭	Whip
Battle	風	Wind
CharSet	主人公1	Actor1
CharSet	主人公2	Actor2
CharSet	主人公3	Actor3
CharSet	主人公4	Actor4
CharSet	動物	Animal
CharSet	モンスター1	Monster1
CharSet	モンスター2	Monster2
CharSet	オブジェクト1	Object1
CharSet	オブジェクト2	Object2
CharSet	一般1	People1
CharSet	一般2	People2
CharSet	一般3	People3
CharSet	一般4	People4
CharSet	一般5	People5
CharSet	乗り物	Vehicles
ChipSet	ダンジョン	Dungeon
ChipSet	外観	Exterior
ChipSet	内装	Interior
ChipSet	船	Ship
ChipSet	基本	World
FaceSet	主人公1	Actor1
FaceSet	主人公2	Actor2
FaceSet	モンスター	Monster
FaceSet	一般1	People1
FaceSet	一般2	People2
GameOver	ゲームオーバー	Game Over
Monster	天使	Angel
Monster	こうもり	Bat
Monster	ブラックナイト	Black Knight
Monster	ケルベロス	Cerberus
Monster	キマイラ	Chimera
Monster	コカトリス	Cockatorice
Monster	ダークエルフ	Dark Elf
Monster	デーモン	Demon
Monster	魔神	Demon God
Monster	魔王	Demon Lord
Monster	ドラゴンナイト	Dragon Knight
Monster	ドラゴン	DragonA
Monster	龍	DragonB
Monster	使い魔	Familiar
Monster	ガーゴイル	Gargoyle
Monster	ゴースト	Ghost
Monster	大サソリ	Giant Scorpion
Monster	大グモ	Giant Spider
Monster	ゴブリン	Goblin
Monster	ゴーレム	Golem
Monster	グリフォン	Griffon
Monster	ハーピー	Harpy
Monster	ホーネット	Hornet
Monster	ヒュドラ	Hydra
Monster	王	King
Monster	トルーパー	Knight
Monster	コボルト	Kobold
Monster	クラーケン	Kraken
Monster	リッチ	Lich
Monster	リザードマン	Lizardman
Monster	魔術師1	Magician1
Monster	魔術師2	Magician2
Monster	メデューサ	Medusa
Monster	マーマン	Merman
Monster	ミミック	Mimic
Monster	ミノタウロス	Minotaur
Monster	怪魚	Monster Fish
Monster	マミー	Mummy
Monster	忍者	Ninja
Monster	オーク	Orc
Monster	一般人1	People1
Monster	一般人2	People2
Monster	一般人3	People3
Monster	一般人4	People4
Monster	一般人5	People5
Monster	一般人6	People6
Monster	一般人7	People7
Monster	一般人8	People8
Monster	海賊	Pirate
Monster	女王	Queen
Monster	死神	Reaper
Monster	スケルトン	Skeleton
Monster	スライム	Slime
Monster	大蛇	Snake
Monster	兵士	Soldier
Monster	盗賊	Thief
Monster	トレント	Treant
Monster	ヴァンパイア	Vampire
Monster	武者	Warrior
Monster	戦士1	Warrior1
Monster	戦士2	Warrior2
Monster	ワーウルフ	Werewolf
Monster	鬼火	Wisp
Monster	ワイバーン	Wyvern
Monster	ゾンビ	Zombie
Music	怒り	Anger
Music	動物	Animal
Music	戦闘1	Battle1
Music	戦闘2	Battle2
Music	戦闘3	Battle3
Music	J戦闘終了1	BattleEnd1
Music	J戦闘終了2	BattleEnd2
Music	J戦闘終了3	BattleEnd3
Music	J戦闘終了4	BattleEnd4
Music	闇市	BlackMarket
Music	ボス1	Boss1
Music	ボス2	Boss2
Music	ボス3	Boss3
Music	ボス4	Boss4
Music	城1	Castle1
Music	城2	Castle2
Music	城3	Castle3
Music	教会	Church
Music	SE時計	Clock
Music	ピンチ	Crisis
Music	敗北	Defeat
Music	魔王	Devil
Music	ダンジョン1	Dungeon1
Music	ダンジョン2	Dungeon2
Music	ダンジョン3	Dungeon3
Music	ダンジョン4	Dungeon4
Music	ダンジョン5	Dungeon5
Music	SE地震	Earthquake
Music	エンディング1	Ending1
Music	エンディング2	Ending2
Music	エンディング3	Ending3
Music	活気	Energy
Music	妖精1	Fairy1
Music	妖精2	Fairy2
Music	Jファンファーレ1	Fanfare1
Music	Jファンファーレ2	Fanfare2
Music	Jファンファーレ3	Fanfare3
Music	Jファンファーレ4	Fanfare4
Music	Jファンファーレ5	Fanfare5
Music	Jファンファーレ6	Fanfare6
Music	別れ1	Farewell1
Music	別れ2	Farewell2
Music	フィールド1	Field1
Music	フィールド2	Field2
Music	フィールド3	Field3
Music	フィールド4	Field4
Music	Jギャグ1	Gag1
Music	Jギャグ2	Gag2
Music	ゲームオーバー1	Gameover1
Music	ゲームオーバー2	Gameover2
Music	ゲームオーバー3	Gameover3
Music	ゴーストタウン1	GhostTown1
Music	ゴーストタウン2	GhostTown2
Music	勇者1	Hero1
Music	勇者2	Hero2
Music	J宿1	Inn1
Music	J宿2	Inn2
Music	Jアイテム	Items
Music	明るい市場	Marketplace
Music	J謎	Mystery
Music	神秘1	Mystery1
Music	神秘2	Mystery2
Music	神秘3	Mystery3
Music	オープニング1	Opening1
Music	オープニング2	Opening2
Music	オープニング3	Opening3
Music	安らぎ1	Peace1
Music	安らぎ2	Peace2
Music	安らぎ3	Peace3
Music	SE雨	Rain1
Music	SE大雨	Rain2
Music	SE海	Sea
Music	探索	Search
Music	船1	Ship1
Music	船2	Ship2
Music	船3	Ship3
Music	悲しみ	Sorrow
Music	店1	Store1
Music	店2	Store2
Music	店3	Store3
Music	J疑惑	Suspicion
Music	泥棒	Thief
Music	塔1	Tower1
Music	塔2	Tower2
Music	塔3	Tower3
Music	町1	Town1
Music	町2	Town2
Music	町3	Town3
Music	秘宝	Treasure
Music	試練	Trial
Music	乗り物1	Vehicle1
Music	乗り物2	Vehicle2
Music	乗り物3	Vehicle3
Music	勝利	Victory
Music	村1	Village1
Music	村2	Village2
Music	村3	Village3
Panorama	宇宙	Cosmos1
Panorama	夜明け1	Dawn1
Panorama	夜明け2	Dawn2
Panorama	異空間	Dimension Rift
Panorama	夜空1	Night Sky1
Panorama	夜空2	Night Sky2
Panorama	惑星1	Planet1
Panorama	惑星2	Planet2
Panorama	惑星3	Planet3
Panorama	空1	Sky1
Panorama	空2	Sky2
Panorama	夕焼け1	Sunset1
Panorama	夕焼け2	Sunset2
Sound	吸収1	Absorb1
Sound	吸収2	Absorb2
Sound	攻撃1	Attack1
Sound	攻撃2	Attack2
Sound	バリア	Barrier
Sound	壁1	Barrier1
Sound	壁2	Barrier2
Sound	鐘	Bell
Sound	噛む	Bite
Sound	暗闇	Blind
Sound	打撃1	Blow1
Sound	打撃2	Blow2
Sound	打撃3	Blow3
Sound	打撃4	Blow4
Sound	打撃5	Blow5
Sound	打撃6	Blow6
Sound	打撃7	Blow7
Sound	弓1	Bow1
Sound	弓2	Bow2
Sound	ブレス	Breath
Sound	アップ	Buff
Sound	はずれ1	Buzzer1
Sound	はずれ2	Buzzer2
Sound	ブザー1	Buzzer3
Sound	ブザー2	Buzzer4
Sound	キャンセル1	Cancel1
Sound	キャンセル2	Cancel2
Sound	ネコ	Cat
Sound	にわとり	Chicken
Sound	あたり1	Chime1
Sound	あたり2	Chime2
Sound	時計	Clock
Sound	閉める1	Close1
Sound	閉める2	Close2
Sound	消滅1	Collapse1
Sound	消滅2	Collapse2
Sound	戦闘1	Combat1
Sound	戦闘2	Combat2
Sound	混乱	Confusion
Sound	ウシ	Cow
Sound	カーソル1	Cursor1
Sound	カーソル2	Cursor2
Sound	ダメージ1	Damage1
Sound	ダメージ2	Damage2
Sound	暗黒1	Darkness1
Sound	暗黒2	Darkness2
Sound	暗黒3	Darkness3
Sound	暗黒4	Darkness4
Sound	暗黒5	Darkness5
Sound	暗黒6	Darkness6
Sound	ダウン	Debuff
Sound	決定1	Decision1
Sound	決定2	Decision2
Sound	イヌ	Dog
Sound	大地1	Earth1
Sound	大地10	Earth10
Sound	大地2	Earth2
Sound	大地3	Earth3
Sound	大地4	Earth4
Sound	大地5	Earth5
Sound	大地6	Earth6
Sound	大地7	Earth7
Sound	大地8	Earth8
Sound	大地9	Earth9
Sound	地震1	Earthquake1
Sound	地震2	Earthquake2
Sound	巻き付き	Ensnare
Sound	逃走	Escape
Sound	回避1	Evade1
Sound	回避2	Evade2
Sound	爆発1	Explosion1
Sound	爆発2	Explosion2
Sound	爆発3	Explosion3
Sound	爆発4	Explosion4
Sound	爆発5	Explosion5
Sound	爆発6	Explosion6
Sound	爆発7	Explosion7
Sound	落ちる1	Fall1
Sound	落ちる2	Fall2
Sound	炎1	Fire1
Sound	炎2	Fire2
Sound	炎3	Fire3
Sound	炎4	Fire4
Sound	炎5	Fire5
Sound	炎6	Fire6
Sound	炎7	Fire7
Sound	炎8	Fire8
Sound	フラッシュ1	Flash1
Sound	フラッシュ2	Flash2
Sound	フラッシュ3	Flash3
Sound	霧1	Fog1
Sound	霧2	Fog2
Sound	にらみ	Glare
Sound	ガシャン	GlassShatter
Sound	神聖1	Holy1
Sound	神聖2	Holy2
Sound	神聖3	Holy3
Sound	神聖4	Holy4
Sound	神聖5	Holy5
Sound	神聖6	Holy6
Sound	神聖7	Holy7
Sound	神聖8	Holy8
Sound	神聖9	Holy9
Sound	ウマ	Horse
Sound	冷気1	Ice1
Sound	冷気10	Ice10
Sound	冷気11	Ice11
Sound	冷気2	Ice2
Sound	冷気3	Ice3
Sound	冷気4	Ice4
Sound	冷気5	Ice5
Sound	冷気6	Ice6
Sound	冷気7	Ice7
Sound	冷気8	Ice8
Sound	冷気9	Ice9
Sound	アイテム1	Item1
Sound	アイテム2	Item2
Sound	ジャンプ1	Jump1
Sound	ジャンプ2	Jump2
Sound	鍵	Key
Sound	ノック	Knock
Sound	ライオン	Lion
Sound	魔法1	Magic1
Sound	魔法2	Magic2
Sound	モンスター1	Monster1
Sound	モンスター2	Monster2
Sound	移動	Move
Sound	開ける1	Open1
Sound	開ける2	Open2
Sound	しびれ1	Paralyze1
Sound	しびれ2	Paralyze2
Sound	しびれ3	Paralyze3
Sound	毒	Poison
Sound	花粉	Pollen
Sound	雨1	Rain1
Sound	雨2	Rain2
Sound	蘇生1	Raise1
Sound	蘇生2	Raise2
Sound	蘇生3	Raise3
Sound	回復1	Recovery1
Sound	回復2	Recovery2
Sound	回復3	Recovery3
Sound	回復4	Recovery4
Sound	回復5	Recovery5
Sound	回復6	Recovery6
Sound	回復7	Recovery7
Sound	回復8	Recovery8
Sound	おたけび	Roar
Sound	砂けむり	Sandstorm
Sound	海1	Sea1
Sound	海2	Sea2
Sound	ひつじ	Sheep
Sound	ショット1	Shot1
Sound	ショット2	Shot2
Sound	ショット3	Shot3
Sound	沈黙	Silence
Sound	斬る1	Slash1
Sound	斬る10	Slash10
Sound	斬る11	Slash11
Sound	斬る2	Slash2
Sound	斬る3	Slash3
Sound	斬る4	Slash4
Sound	斬る5	Slash5
Sound	斬る6	Slash6
Sound	斬る7	Slash7
Sound	斬る8	Slash8
Sound	斬る9	Slash9
Sound	睡眠	Sleep
Sound	歌	Song
Sound	スイッチ1	Switch1
Sound	スイッチ2	Switch2
Sound	剣1	Sword1
Sound	剣2	Sword2
Sound	剣3	Sword3
Sound	テレポート1	Teleport1
Sound	テレポート2	Teleport2
Sound	雷1	Thunder1
Sound	雷10	Thunder10
Sound	雷2	Thunder2
Sound	雷3	Thunder3
Sound	雷4	Thunder4
Sound	雷5	Thunder5
Sound	雷6	Thunder6
Sound	雷7	Thunder7
Sound	雷8	Thunder8
Sound	雷9	Thunder9
Sound	トラ	Tiger
Sound	水1	Water1
Sound	水2	Water2
Sound	水3	Water3
Sound	水4	Water4
Sound	水5	Water5
Sound	水6	Water6
Sound	音波1	Wave1
Sound	音波2	Wave2
Sound	風1	Wind1
Sound	風10	Wind10
Sound	風11	Wind11
Sound	風2	Wind2
Sound	風3	Wind3
Sound	風4	Wind4
Sound	風5	Wind5
Sound	風6	Wind6
Sound	風7	Wind7
Sound	風8	Wind8
Sound	風9	Wind9
System	システム	System
Title	タイトル1	Title1
Title	タイトル2	Title2
Title	タイトル3	Title3
Title	タイトル4	Title4
""";

    private const string Names2003 = """
Backdrop	闘技場	Arena
Backdrop	銭湯	Bathhouse
Backdrop	砂浜	Beach
Backdrop	橋	Bridge
Backdrop	玉座	Castle
Backdrop	砂漠	Desert
Backdrop	ダンジョン１	Dungeon1
Backdrop	ダンジョン２	Dungeon2
Backdrop	ダンジョン３	Dungeon3
Backdrop	ダンジョン４	Dungeon4
Backdrop	ダンジョン５	Dungeon5
Backdrop	ダンジョン６	Dungeon6
Backdrop	森１	Forest1
Backdrop	森２	Forest2
Backdrop	草原	Grassland
Backdrop	お墓	Graveyard
Backdrop	洋館	Mansion
Backdrop	山道	Mountain Road
Backdrop	旧市街	Old Town
Backdrop	路上	Road
Backdrop	岩場	Rocky Road
Backdrop	廃墟	Ruins1
Backdrop	遺跡	Ruins2
Backdrop	海	Sea
Backdrop	船上	Ship
Backdrop	空	Sky
Backdrop	雪原	Snow Field
Backdrop	異空間	Space
Backdrop	毒沼	Swamp
Backdrop	お寺	Temple1
Backdrop	神殿	Temple2
Backdrop	街中	Town
Backdrop	宇宙	Universe
Backdrop	荒地	Wasteland
Battle	2003吸収	2003 Absorb
Battle	2003斧	2003 Axe
Battle	2003バリア	2003 Barrier
Battle	2003打撃	2003 Blow
Battle	2003弓	2003 Bow
Battle	2003ブレス	2003 Breath
Battle	2003爪	2003 Claw
Battle	2003冷気	2003 Cold
Battle	2003治療	2003 Cure
Battle	2003暗黒	2003 Dark
Battle	2003大地	2003 Earth
Battle	2003爆発	2003 Explosion
Battle	2003炎	2003 Fire
Battle	2003神聖	2003 Holy
Battle	2003光柱	2003 Light Pillar
Battle	2003その他1	2003 Other1
Battle	2003その他2	2003 Other2
Battle	2003麻痺	2003 Paralysis
Battle	2003回復	2003 Recovery
Battle	2003蘇生	2003 Revive
Battle	2003槍	2003 Spear
Battle	2003剣	2003 Sword
Battle	2003雷	2003 Thunder
Battle	2003水	2003 Water
Battle	2003鞭	2003 Whip
Battle	2003風	2003 Wind
Battle	矢	Arrow
Battle	斧	Axe
Battle	バリア	Barrier
Battle	吸収	Bite
Battle	打撃	Blow
Battle	ブレス	Breath
Battle	上昇	Buff
Battle	爪	Claw
Battle	暗黒	Dark
Battle	下降	Debuff
Battle	大地	Earth
Battle	爆発	Explosion
Battle	炎1	Fire1
Battle	炎2	Fire2
Battle	神聖	Holy
Battle	冷気	Ice
Battle	その他	Other
Battle	麻痺	Paralysis
Battle	回復	Recovery
Battle	蘇生	Ressurection
Battle	槍	Spear
Battle	剣1	Sword1
Battle	剣2	Sword2
Battle	雷	Thunder
Battle	治療	Treatment
Battle	水	Water
Battle	鞭	Whip
Battle	風	Wind
BattleCharSet	鎧武者a	Armored Warror A
BattleCharSet	鎧武者b	Armored Warror B
BattleCharSet	中華男a	Chinese Man A
BattleCharSet	中華男b	Chinese Man B
BattleCharSet	中華女a	Chinese Woman A
BattleCharSet	中華女b	Chinese Woman B
BattleCharSet	盗賊女a	Female Bandit A
BattleCharSet	盗賊女b	Female Bandit B
BattleCharSet	エルフ女a	Female Elf A
BattleCharSet	エルフ女b	Female Elf B
BattleCharSet	格闘家女a	Female Fighter A
BattleCharSet	格闘家女b	Female Fighter B
BattleCharSet	勇者女a	Female Hero A
BattleCharSet	勇者女b	Female Hero B
BattleCharSet	魔術師女a	Female Mage A
BattleCharSet	魔術師女b	Female Mage B
BattleCharSet	僧侶女a	Female Monk A
BattleCharSet	僧侶女b	Female Monk B
BattleCharSet	忍者女a	Female Ninja A
BattleCharSet	忍者女b	Female Ninja B
BattleCharSet	海賊女a	Female Pirate A
BattleCharSet	海賊女b	Female Pirate B
BattleCharSet	戦士女a	Female Warrior A
BattleCharSet	戦士女b	Female Warrior B
BattleCharSet	盗賊男a	Male Bandit A
BattleCharSet	盗賊男b	Male Bandit B
BattleCharSet	エルフ男a	Male Elf A
BattleCharSet	エルフ男b	Male Elf B
BattleCharSet	格闘家男a	Male Fighter A
BattleCharSet	格闘家男b	Male Fighter B
BattleCharSet	勇者男a	Male Hero A
BattleCharSet	勇者男b	Male Hero B
BattleCharSet	魔術師男a	Male Mage A
BattleCharSet	魔術師男b	Male Mage B
BattleCharSet	僧侶男a	Male Monk A
BattleCharSet	僧侶男b	Male Monk B
BattleCharSet	忍者男a	Male Ninja A
BattleCharSet	忍者男b	Male Ninja B
BattleCharSet	海賊男a	Male Pirate A
BattleCharSet	海賊男b	Male Pirate B
BattleCharSet	戦士男a	Male Warrior A
BattleCharSet	戦士男b	Male Warrior B
BattleCharSet	男性１a	Man1 A
BattleCharSet	男性１b	Man1 B
BattleCharSet	男性２a	Man2 A
BattleCharSet	男性２b	Man2 B
BattleCharSet	男性３a	Man3 A
BattleCharSet	男性３b	Man3 B
BattleCharSet	男性４a	Man4 A
BattleCharSet	男性４b	Man4 B
BattleCharSet	男性５a	Man5 A
BattleCharSet	男性５b	Man5 B
BattleCharSet	侍a	Samurai A
BattleCharSet	侍b	Samurai B
BattleCharSet	女性１a	Woman1 A
BattleCharSet	女性１b	Woman1 B
BattleCharSet	女性２a	Woman2 A
BattleCharSet	女性２b	Woman2 B
BattleCharSet	女性３a	Woman3 A
BattleCharSet	女性３b	Woman3 B
BattleCharSet	女性４a	Woman4 A
BattleCharSet	女性４b	Woman4 B
BattleCharSet	女性５a	Woman5 A
BattleCharSet	女性５b	Woman5 B
BattleWeapon	武器	Weapon
CharSet	主人公1	Actor1
CharSet	主人公2	Actor2
CharSet	主人公3	Actor3
CharSet	主人公4	Actor4
CharSet	動物	Animal
CharSet	モンスター1	Monster1
CharSet	モンスター2	Monster2
CharSet	オブジェクト1	Object1
CharSet	オブジェクト2	Object2
CharSet	一般1	People1
CharSet	一般2	People2
CharSet	一般3	People3
CharSet	一般4	People4
CharSet	一般5	People5
CharSet	乗り物	Vehicles
ChipSet	ダンジョン	Dungeon
ChipSet	外観	Exterior
ChipSet	内装	Interior
ChipSet	船	Ship
ChipSet	基本	World
FaceSet	主人公1	Actor1
FaceSet	主人公2	Actor2
FaceSet	モンスター	Monster
FaceSet	一般1	People1
FaceSet	一般2	People2
GameOver	ゲームオーバー	Game Over
Monster	アーリマン	Ahriman
Monster	アリゲーター	Alligator
Monster	アナコンダ	Anaconda
Monster	アスラ	Asura
Monster	バハムート	Bahamut
Monster	バジリスク	Basilisk
Monster	バット	Bat
Monster	ベヒーモス	Behemoth
Monster	バーサーカー	Berserker
Monster	ビッグフット	Big Foot
Monster	白虎	Byakko
Monster	ケットシー	Cait Sith
Monster	カーバンクル	Carbuncle
Monster	カーミラ	Carmilla
Monster	カトブレパス	Catoblepas
Monster	ケンタウロス	Centaur
Monster	センチピード	Centipede
Monster	ケルベロス	Cerberus
Monster	キメラ	Chimera
Monster	コカトリス	Cockatorice
Monster	クラブ	Crab
Monster	クロウラー	Crawler
Monster	サイクロプス	Cyclops
Monster	ダークエルフ	Dark Elf
Monster	ダークナイト	Dark Knight
Monster	デーモン	Demon
Monster	ドラゴン	Dragon
Monster	ドラゴンナイト	Dragon Knight
Monster	エルフ	Elf
Monster	フェンリル	Fenrir
Monster	ガーゴイル	Gargoyle
Monster	ガルーダ	Garuda
Monster	ゲイザー	Gazer
Monster	玄武	Genbu
Monster	ゴースト	Ghost
Monster	グール	Ghoul
Monster	ジャイアント	Giant
Monster	ゴブリン	Goblin
Monster	ゴーレム	Golem
Monster	ゴーゴン	Gorgon
Monster	グレル	Grell
Monster	グリフォン	Griffon
Monster	ハーピー	Harpy
Monster	ホーネット	Hornet
Monster	馬	Horse
Monster	ヒュドラ	Hydra
Monster	イフリート	Ifreet
Monster	インプ	Imp
Monster	ジャック・オー・ランタン	Jack-O-Lantern
Monster	カッパ	Kappa
Monster	麒麟	Kirin
Monster	コボルト	Kobold
Monster	クラーケン	Kraken
Monster	九尾の狐	Kyuubi
Monster	ラクシュミ	Lakshmi
Monster	ラミア	Lamia
Monster	リヴァイアサン	Leviathan
Monster	リッチ	Lich
Monster	リリス	Lilith
Monster	リザード	Lizard
Monster	リザードマン	Lizardman
Monster	マンモス	Mammoth
Monster	マンティコア	Manticore
Monster	マンティス	Mantis
Monster	メデューサ	Medusa
Monster	ミドガルズオルム	Midgardsormr
Monster	ミミック	Mimic
Monster	ミノタウロス	Minotaur
Monster	ミイラ男	Mummy
Monster	ネクロマンサー	Necromancer
Monster	ネペンテス	Nepenthes
Monster	オクトパス	Octopus
Monster	オーディン	Odin
Monster	オーガ	Ogre
Monster	鬼	Oni
Monster	オーク	Orc
Monster	ウロボロス	Ouroboros
Monster	パラサイト	Parasite
Monster	フェニックス	Phoenix
Monster	ケツアルクアトル	Quetzalcoatl
Monster	レモラ	Remora
Monster	龍	Ryuu
Monster	サハギン	Sahagin
Monster	サラマンダー	Salamander
Monster	サタナエル	Satan
Monster	スコーピオン	Scorpion
Monster	スキュラ	Scylla
Monster	セラフィム	Seraphim
Monster	シャドウ	Shadow
Monster	シャーク	Shark
Monster	セイレーン	Siren
Monster	スケルトン	Skeleton
Monster	スライム	Slime
Monster	スネーク	Snake
Monster	ソーサラー	Sorcerer
Monster	スペクター	Spectre
Monster	スフィンクス	Sphinx
Monster	スピリッツ	Spirit
Monster	朱雀	Suzaku
Monster	シルフ	Sylph
Monster	タランチュラ	Tarantula
Monster	ティアマット	Tiamat
Monster	タイタン	Titan
Monster	トード	Toad
Monster	トレント	Treant
Monster	トロール	Troll
Monster	アンデッドナイト	Undead Knight
Monster	ユニコーン	Unicorn
Monster	ヴァンパイア	Vampire
Monster	ワーウルフ	Werewolf
Monster	ワイト	Wight
Monster	ワーム	Worm
Monster	レイス	Wraith
Monster	ワイバーン	Wyvern
Monster	ゾンビ	Zombie
Music	2003冒険者たち	2003Adventurers
Music	2003古城	2003Ancient City
Music	2003邪神との戦い	2003Battle with an Evil God
Music	2003戦いの幕開け	2003Beginning of a War
Music	2003カジノ三昧	2003Casino Indulgence
Music	2003大聖堂	2003Cathedral
Music	2003教会	2003Church
Music	2003街の賑わい	2003City Bustle
Music	2003コロシアム	2003Colosseum
Music	2003忍び寄る闇	2003Creeping Darkness
Music	2003サイバーシティ	2003Cyber City
Music	2003暗黒の祭壇	2003DarkAltar
Music	2003記憶の彼方に	2003Deep Memory
Music	2003無人の館	2003Deserted Mansion
Music	2003夢幻の森	2003Dream Forest
Music	2003一獲千金の夢	2003Dream of Striking It Rich
Music	2003夢見心地	2003Dreaminess
Music	2003帝国～エンパイア	2003Empire
Music	2003遺跡探索	2003Exploring Ruins
Music	2003妖精の森	2003Fairy Forest
Music	2003極東の地	2003Far Eastern Land
Music	2003決戦の地	2003Final Battleground
Music	2003大混戦	2003Free For All
Music	2003いやしの泉	2003Healing Spring
Music	2003勇者の凱旋	2003Hero's Return
Music	2003氷のラビリンス	2003Ice Labyrinth
Music	2003悠久の時の流れに	2003In the Eternal Flow of Time
Music	2003小さな兵隊のマーチ	2003Little Army's March
Music	2003孤独な旅立ち	2003Lonesome Journey
Music	2003機械要塞	2003Machine Fortress
Music	2003マキシマム・バトル	2003Maximum Battle
Music	2003異次元回廊	2003Otherworldly Corridor
Music	2003王宮のパーティー	2003Palace Party
Music	2003パニック	2003Panic
Music	2003繰り返される戦い	2003Repeated Wars
Music	2003静寂	2003Silence
Music	2003スノータウン	2003Snow Town
Music	2003悲しみ	2003Sorrow
Music	2003穏やかな風	2003Steady Breeze
Music	2003地下迷宮	2003Subterranean Maze
Music	2003日だまりの村	2003SunnyVillage
Music	2003街の酒場	2003Tavern
Music	2003緊迫	2003Tension
Music	2003山あいの村	2003Village in the Valley
Music	2003未開の集落	2003Village of Savages
Music	2003祝福ワルツ	2003Waltz of Blessings
Music	2003大空への翼	2003Wings to the Sky
Music	2003幼少の記憶	2003Young Memories
Music	動物	Animal
Music	戦闘1	Battle 1
Music	戦闘2	Battle 2
Music	戦闘3	Battle 3
Music	闇市	Black Market
Music	ボス1	Boss 1
Music	ボス2	Boss 2
Music	ボス3	Boss 3
Music	ボス4	Boss 4
Music	城1	Castle 1
Music	城2	Castle 2
Music	城3	Castle 3
Music	教会	Church
Music	敗北	Defeat
Music	魔王	Demon Lord
Music	ダンジョン1	Dungeon 1
Music	ダンジョン2	Dungeon 2
Music	ダンジョン3	Dungeon 3
Music	ダンジョン4	Dungeon 4
Music	ダンジョン5	Dungeon 5
Music	エンディング1	Ending 1
Music	エンディング2	Ending 2
Music	エンディング3	Ending 3
Music	探索	Exploration
Music	妖精1	Fairy 1
Music	妖精2	Fairy 2
Music	フィールド1	Field 1
Music	フィールド2	Field 2
Music	フィールド3	Field 3
Music	フィールド4	Field 4
Music	ゲームオーバー1	Game Over 1
Music	ゲームオーバー2	Game Over 2
Music	ゲームオーバー3	Game Over 3
Music	ゴーストタウン1	Ghost Town 1
Music	ゴーストタウン2	Ghost Town 2
Music	勇者1	Hero 1
Music	勇者2	Hero 2
Music	ピンチ	In a Pinch
Music	J2003ホルン	J2003Horn
Music	J疑惑	JDoubt
Music	J戦闘終了1	JEnd of Battle 1
Music	J戦闘終了2	JEnd of Battle 2
Music	J戦闘終了3	JEnd of Battle 3
Music	J戦闘終了4	JEnd of Battle 4
Music	Jファンファーレ1	JFanfare 1
Music	Jファンファーレ2	JFanfare 2
Music	Jファンファーレ3	JFanfare 3
Music	Jファンファーレ4	JFanfare 4
Music	Jファンファーレ5	JFanfare 5
Music	Jファンファーレ6	JFanfare 6
Music	J宿1	JInn 1
Music	J宿2	JInn 2
Music	Jアイテム	JItem
Music	Jギャグ1	JJoke 1
Music	Jギャグ2	JJoke 2
Music	J謎	JMystery
Music	活気	Liveliness
Music	明るい市場	Lively Market
Music	神秘1	Mystery 1
Music	神秘2	Mystery 2
Music	神秘3	Mystery 3
Music	オープニング1	Opening 1
Music	オープニング2	Opening 2
Music	オープニング3	Opening 3
Music	別れ1	Parting 1
Music	別れ2	Parting 2
Music	安らぎ1	Repose 1
Music	安らぎ2	Repose 2
Music	安らぎ3	Repose 3
Music	SE2003アラーム	SE2003Alarm
Music	SE2003鳥	SE2003Bird
Music	SE2003雑踏	SE2003Bustle
Music	SE2003ジャングル	SE2003Jungle
Music	SE2003風	SE2003Wind
Music	SE時計	SEClock
Music	秘宝	Secret Treasure
Music	SE大雨	SEDownpour
Music	SE地震	SEEarthquake
Music	SE雨	SERain
Music	SE海	SESea
Music	船1	Ship 1
Music	船2	Ship 2
Music	船3	Ship 3
Music	店1	Shop 1
Music	店2	Shop 2
Music	店3	Shop 3
Music	悲しみ	Sorrow
Music	泥棒	Thief
Music	塔1	Tower 1
Music	塔2	Tower 2
Music	塔3	Tower 3
Music	町1	Town 1
Music	町2	Town 2
Music	町3	Town 3
Music	試練	Trial
Music	乗り物1	Vehicle 1
Music	乗り物2	Vehicle 2
Music	乗り物3	Vehicle 3
Music	勝利	Victory
Music	村1	Village 1
Music	村2	Village 2
Music	村3	Village 3
Music	怒り	Wrath
Panorama	宇宙	Cosmos1
Panorama	夜明け1	Dawn1
Panorama	夜明け2	Dawn2
Panorama	異空間	Dimension Rift
Panorama	夜空1	Night Sky1
Panorama	夜空2	Night Sky2
Panorama	惑星1	Planet1
Panorama	惑星2	Planet2
Panorama	惑星3	Planet3
Panorama	空1	Sky1
Panorama	空2	Sky2
Panorama	夕焼け1	Sunset1
Panorama	夕焼け2	Sunset2
Sound	吸収1	Absorb1
Sound	吸収2	Absorb2
Sound	攻撃1	Attack1
Sound	攻撃2	Attack2
Sound	バリア	Barrier
Sound	壁1	Barrier1
Sound	壁2	Barrier2
Sound	鐘	Bell
Sound	噛む	Bite
Sound	暗闇	Blind
Sound	打撃1	Blow1
Sound	打撃2	Blow2
Sound	打撃3	Blow3
Sound	打撃4	Blow4
Sound	打撃5	Blow5
Sound	打撃6	Blow6
Sound	打撃7	Blow7
Sound	弓1	Bow1
Sound	弓2	Bow2
Sound	ブレス	Breath
Sound	アップ	Buff
Sound	はずれ1	Buzzer1
Sound	はずれ2	Buzzer2
Sound	ブザー1	Buzzer3
Sound	ブザー2	Buzzer4
Sound	キャンセル1	Cancel1
Sound	キャンセル2	Cancel2
Sound	ネコ	Cat
Sound	にわとり	Chicken
Sound	あたり1	Chime1
Sound	あたり2	Chime2
Sound	時計	Clock
Sound	閉める1	Close1
Sound	閉める2	Close2
Sound	消滅1	Collapse1
Sound	消滅2	Collapse2
Sound	戦闘1	Combat1
Sound	戦闘2	Combat2
Sound	混乱	Confusion
Sound	ウシ	Cow
Sound	カーソル1	Cursor1
Sound	カーソル2	Cursor2
Sound	ダメージ1	Damage1
Sound	ダメージ2	Damage2
Sound	暗黒1	Darkness1
Sound	暗黒2	Darkness2
Sound	暗黒3	Darkness3
Sound	暗黒4	Darkness4
Sound	暗黒5	Darkness5
Sound	暗黒6	Darkness6
Sound	ダウン	Debuff
Sound	決定1	Decision1
Sound	決定2	Decision2
Sound	イヌ	Dog
Sound	大地1	Earth1
Sound	大地10	Earth10
Sound	大地2	Earth2
Sound	大地3	Earth3
Sound	大地4	Earth4
Sound	大地5	Earth5
Sound	大地6	Earth6
Sound	大地7	Earth7
Sound	大地8	Earth8
Sound	大地9	Earth9
Sound	地震1	Earthquake1
Sound	地震2	Earthquake2
Sound	巻き付き	Ensnare
Sound	逃走	Escape
Sound	回避1	Evade1
Sound	回避2	Evade2
Sound	爆発1	Explosion1
Sound	爆発2	Explosion2
Sound	爆発3	Explosion3
Sound	爆発4	Explosion4
Sound	爆発5	Explosion5
Sound	爆発6	Explosion6
Sound	爆発7	Explosion7
Sound	落ちる1	Fall1
Sound	落ちる2	Fall2
Sound	炎1	Fire1
Sound	炎2	Fire2
Sound	炎3	Fire3
Sound	炎4	Fire4
Sound	炎5	Fire5
Sound	炎6	Fire6
Sound	炎7	Fire7
Sound	炎8	Fire8
Sound	フラッシュ1	Flash1
Sound	フラッシュ2	Flash2
Sound	フラッシュ3	Flash3
Sound	霧1	Fog1
Sound	霧2	Fog2
Sound	にらみ	Glare
Sound	ガシャン	GlassShatter
Sound	神聖1	Holy1
Sound	神聖2	Holy2
Sound	神聖3	Holy3
Sound	神聖4	Holy4
Sound	神聖5	Holy5
Sound	神聖6	Holy6
Sound	神聖7	Holy7
Sound	神聖8	Holy8
Sound	神聖9	Holy9
Sound	ウマ	Horse
Sound	冷気1	Ice1
Sound	冷気10	Ice10
Sound	冷気11	Ice11
Sound	冷気2	Ice2
Sound	冷気3	Ice3
Sound	冷気4	Ice4
Sound	冷気5	Ice5
Sound	冷気6	Ice6
Sound	冷気7	Ice7
Sound	冷気8	Ice8
Sound	冷気9	Ice9
Sound	アイテム1	Item1
Sound	アイテム2	Item2
Sound	ジャンプ1	Jump1
Sound	ジャンプ2	Jump2
Sound	鍵	Key
Sound	ノック	Knock
Sound	ライオン	Lion
Sound	魔法1	Magic1
Sound	魔法2	Magic2
Sound	モンスター1	Monster1
Sound	モンスター2	Monster2
Sound	移動	Move
Sound	開ける1	Open1
Sound	開ける2	Open2
Sound	しびれ1	Paralyze1
Sound	しびれ2	Paralyze2
Sound	しびれ3	Paralyze3
Sound	毒	Poison
Sound	花粉	Pollen
Sound	雨1	Rain1
Sound	雨2	Rain2
Sound	蘇生1	Raise1
Sound	蘇生2	Raise2
Sound	蘇生3	Raise3
Sound	回復1	Recovery1
Sound	回復2	Recovery2
Sound	回復3	Recovery3
Sound	回復4	Recovery4
Sound	回復5	Recovery5
Sound	回復6	Recovery6
Sound	回復7	Recovery7
Sound	回復8	Recovery8
Sound	おたけび	Roar
Sound	砂けむり	Sandstorm
Sound	海1	Sea1
Sound	海2	Sea2
Sound	ひつじ	Sheep
Sound	ショット1	Shot1
Sound	ショット2	Shot2
Sound	ショット3	Shot3
Sound	沈黙	Silence
Sound	斬る1	Slash1
Sound	斬る10	Slash10
Sound	斬る11	Slash11
Sound	斬る2	Slash2
Sound	斬る3	Slash3
Sound	斬る4	Slash4
Sound	斬る5	Slash5
Sound	斬る6	Slash6
Sound	斬る7	Slash7
Sound	斬る8	Slash8
Sound	斬る9	Slash9
Sound	睡眠	Sleep
Sound	歌	Song
Sound	スイッチ1	Switch1
Sound	スイッチ2	Switch2
Sound	剣1	Sword1
Sound	剣2	Sword2
Sound	剣3	Sword3
Sound	テレポート1	Teleport1
Sound	テレポート2	Teleport2
Sound	雷1	Thunder1
Sound	雷10	Thunder10
Sound	雷2	Thunder2
Sound	雷3	Thunder3
Sound	雷4	Thunder4
Sound	雷5	Thunder5
Sound	雷6	Thunder6
Sound	雷7	Thunder7
Sound	雷8	Thunder8
Sound	雷9	Thunder9
Sound	トラ	Tiger
Sound	水1	Water1
Sound	水2	Water2
Sound	水3	Water3
Sound	水4	Water4
Sound	水5	Water5
Sound	水6	Water6
Sound	音波1	Wave1
Sound	音波2	Wave2
Sound	風1	Wind1
Sound	風10	Wind10
Sound	風11	Wind11
Sound	風2	Wind2
Sound	風3	Wind3
Sound	風4	Wind4
Sound	風5	Wind5
Sound	風6	Wind6
Sound	風7	Wind7
Sound	風8	Wind8
Sound	風9	Wind9
System	システム	System
System	システムA	SystemA
System	システムB	SystemB
System	システムC	SystemC
System2	システム２A	System2A
System2	システム２B	System2B
System2	システム２C	System2C
Title	タイトル1	Title1
Title	タイトル2	Title2
Title	タイトル3	Title3
Title	タイトル4	Title4
""";
}
