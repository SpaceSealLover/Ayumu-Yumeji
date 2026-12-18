# Ayumu Yumeji

An alternate editor for RPG Maker 2000 and 2003 games with various extra adjustments and QoL features mainly focused on making the creation of Yume Nikki fangames and other similar games more pleasant.

## New features

- Game: opening a game in a read-only view, opening an EasyRPG Editor project, EasyRPG Player's game settings (engine, patches, screen size)
- Editor: a preview of the map a door or teleport leads to, game-style view for events, Conditions tab from where you can edit values, switches etc. that will immediately appear in said game-style view and door previews
- Event commands: every Maniac Patch and EasyRPG Player command, Maniac Patch expressions written as text, and a mark on any command the game's RPG_RT.exe or EasyRPG Player settings won't run
- Database: "Used in" lists that show where a record is used, the settings only EasyRPG Player uses, the Maniac Patch's string variables, undo and redo
- Search: looks for text in every map, common event and battle event, in messages, comments, names and event names
- Save: opens a save file to edit the party, actors and items; switches and variables are edited on the Database tab while the save is open
- Translation: support for creating localizations in the form of the .po files EasyRPG Player reads its translations from, with page breaks so a long message can continue in a second box, and a warning when a line is too long for the box
- Playtesting in EasyRPG Player from the start, from any map tile, or as a battle test, with random encounters turned off or the party's levels and equipment changed

<img src="docs/maps.png" width="49%" alt="A door on map 262 in Yume 2kki and a preview of the Zalgo world it leads to"> <img src="docs/off-maps.png" width="49%" alt="A door in OFF and a preview of the two maps it can lead to, with the switch that decides">

## Explorer

A view of all the maps and their links/connections styled like the Yume 2kki Explorer

- Finds routes between two maps and shows which switches and items each step needs
- Links and routes can follow the Conditions tab's values or the open save, and right-clicking a map, route or link sets or undoes the values that open it
- Random doors show as chance links ("Chance, 1 in 3"), which the Conditions tab's values never close
- Maps can be laid out by links, in levels, by distance or branches from the Start/Center, or by the map tree or folders
- Can toggle showing only the ticked routes, only one map's connections in and out, or only the kinds of link ticked under Links
- Maps can be marked as debug rooms, which routes leave out, and bookmarked or given notes
- Compares two versions of a game and exports the maps and links as SVG, PNG, JSON or GraphML

<img src="docs/explorer-routes.png" width="49%" alt="Six routes from the Nexus to the Zalgo world in Yume 2kki, with the steps of each one listed on the right"> <img src="docs/flow-explorer-routes.png" width="49%" alt="Three routes from the Entrance to map 220 in .flow">

![The 3941 maps of Yume 2kki laid out in levels from the Nexus](docs/explorer-levels.png)

<img src="docs/off-levels.png" width="49%" alt="The maps of OFF laid out in levels from the world map"> <img src="docs/off-folders.png" width="49%" alt="The maps of OFF laid out by the folders of the map tree">

![The Nexus in Yume 2kki with every map it leads to or is reached from](docs/explorer-connections.png)

## Experimental new features

These can be turned on or off in Settings -> Experimental.

- Problems tab: checks for broken teleports, doors with no way back, missing files, and unused switches and variables
- Effects tab: finds the game's effects, shows where each is given and checked, changes their names and graphics, and makes new ones
- Contributions tab: saves your changes to a delta folder you can paste over the game, merges other people's delta folders and patches with clashing numbers moved, compares another copy of the game, and keeps track of each contributor's number ranges, giving new and moved switches and variables numbers from them
  - Merging inside a map: shows both versions of a map with every added, removed, moved and changed event and tile marked and the event commands side by side, so each change can be accepted or rejected on its own
- Yume 2kki tab: shows a save's progress the way the game counts it, what is missing and where, and unlocks or locks it
- Add a dream start: template for quickly starting a new YNFG; a Game tab button that adds a bedroom, a dream room, a nexus and a first world
- Commands as TKcode: an "As TKcode" button above every command list for reading and editing commands as TkoolBridge's TKcode
- Load savegame with changes: a play mode that plays a copy of a save with some switches, variables and the party's position changed
- Rare events and chasers: makes an event rare or a chaser from the Editor's right-click menu

![Both versions of the Nexus in Yume 2kki compared before a merge, with added, removed, moved and changed events marked on the map and one event's commands side by side](docs/contributions-nexus.png)

<img src="docs/contributions-merge.png" width="49%" alt="The changes in another contributor's delta folder for Yume 2kki, with two maps that both sides changed"> <img src="docs/contributions-tiles.png" width="49%" alt="Changed tiles marked on a map in Yume 2kki, with both versions of that spot below">

## Download

[Ayumu_Yumeji_latest.7z](../../releases/tag/latest) is built from the latest commit. Unpack it anywhere and run Ayumu_Yumeji.exe. It runs on 64-bit Windows 10 and 11 and needs nothing else installed.

## Building

You need the .NET 11 SDK.

```
dotnet build Ayumu_Yumeji.sln -c Release
```

## Credits

- [EasyRPG](https://easyrpg.org/): [liblcf](https://github.com/EasyRPG/liblcf) for how the RPG Maker files are laid out, [EasyRPG Player](https://easyrpg.org/player/) for playtesting, and [EasyRPG Editor](https://easyrpg.org/editor/), whose project files it opens and makes.
- The Maniac Patch by BingShan and [jetrotal's command reference](https://jetrotal.github.io/CSA/), for how the Maniac Patch's commands are laid out.
- [TkoolBridge](http://suppy.bob.buttobi.net/tool/tb.html) by すっぴぃ, whose TKcode the "As TKcode" view reads and writes.
- [Yume 2kki Explorer](https://explorer.yume.wiki/) ([source](https://github.com/Flashfyre/Yume-2kki-Explorer)), which the Explorer is modelled on.
- The screenshots show [Yume 2kki](https://wikiwiki.jp/yumenikki-g3/), [.flow](https://lolrust.site/game/dotflow/) and [OFF](http://gaarabis.free.fr/?catid=1).

## License

Ayumu Yumeji is free software under the [GNU General Public License version 3](LICENSE).
