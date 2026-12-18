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

## Collaboration

The Collaboration tab lets several people change one game at the same time and merges their work, even when they changed the same map. RPG Maker keeps the whole database in one file and each map in a file of its own, so copying someone's files over the game undoes what anyone else changed in them. Ayumu Yumeji merges the single changes inside those files instead.

1. Everyone picks a folder on the tab and turns on collaboration mode, which saves their changes to that folder, called a patch, and leaves the game as it was
2. They send the patch to whoever puts the game together
3. That person picks it in the tab's Merge box, gets a list of everything it changes, and chooses a version only where both sides changed the same thing
4. The merged game goes out again, and everyone starts a new patch from it

What else it does:

- A patch holds only the files that differ from the game's, so it can also be pasted over the game and played without Ayumu Yumeji
- Each contributor can have their own range of switches and variables, which merges keep to, and the tab warns you when you use numbers outside yours
- Patches made in other ways and whole copies of the game can be merged too, so not everyone has to use Ayumu Yumeji; with the original game picked as the Base game, the tab can tell which side changed what
- If the game already uses the number of a new map, switch, variable, item, actor or common event, the new one gets a free number and everything in the patch that uses it is changed to match
- Compares both versions of a map, with added events in green, removed ones in red, moved ones joined to where they were, changed tiles outlined, and each event's pages and commands side by side
- Each change on a map can be accepted or rejected on its own, and the map is shown as it will be after the merge
- If both sides changed an event, you can keep one version, combine both changes, pick page by page, or keep both as separate events
- On a map with hundreds of changes, the list can show only what is still to choose, one side's changes, what you rejected before, changes with warnings, or accepted ones, and what it shows can be accepted or rejected at once
- Until you merge, every choice can be undone
- Warns about what a merge would break, such as an event that calls one that is gone
- Merging a newer version of a patch brings only what has changed since, and what you rejected stays out unless it has changed too
- Maps can also be imported from another copy of the game as new maps, with the files they need
- The files a merge replaces are kept as backups
- If you call it a delta instead of a patch, so can the app: turn off "Say Patch instead of Delta" in Settings -> Interface

<img src="docs/collaboration-mode.png" width="49%" alt="Collaboration mode turned on for Yume 2kki, with the changes saved so far and the number ranges of three contributors"> <img src="docs/collaboration-merge.png" width="49%" alt="The changes in another contributor's patch for Yume 2kki, with two maps that both sides changed">

![Both versions of the Nexus in Yume 2kki compared before a merge, with added, removed, moved and changed events marked on the map and one event's commands side by side](docs/collaboration-nexus.png)

<img src="docs/collaboration-tiles.png" width="49%" alt="Changed tiles marked on a map in Yume 2kki, with both versions of that spot below"> <img src="docs/collaboration-combine.png" width="49%" alt="An event that one side moved and the other side changed, with both changes combined">

## Experimental new features

These can be turned on or off in Settings -> Experimental. All of them are on by default except the Effects tab.

- Collaboration tab: described under [Collaboration](#collaboration)
- Problems tab: checks for broken teleports, doors with no way back, missing files, and unused switches and variables
- Effects tab: finds the game's effects, shows where each is given and checked, changes their names and graphics, and makes new ones
- Yume 2kki tab: shows a save's progress the way the game counts it, what is missing and where, and unlocks or locks it
- Add a dream start: template for quickly starting a new YNFG; a Game tab button that adds a bedroom, a dream room, a nexus and a first world
- Commands as TKcode: an "As TKcode" button above every command list for reading and editing commands as TkoolBridge's TKcode
- Load savegame with changes: a play mode that plays a copy of a save with some switches, variables and the party's position changed
- Rare events and chasers: makes an event rare or a chaser from the Editor's right-click menu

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
