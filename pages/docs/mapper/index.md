# The mapper

The mapper draws the MUD as a map while you play. It knows which room you are in, shows where you can go, and walks you there when you ask. It reads and writes cMUD 3 maps (`.dbm` files), so a map you drew in cMUD or zMUD opens as it is, and a map you build in azMUD opens in cMUD.

![The map docked beside the output, with the current room, coloured room types and exits](../images/shots/map.png){ .shot }
*The map docked at the right of the output. The current room has the blue marker.*

## What it does

* **Follows you.** Each time you move, the mapper works out which room you arrived in and moves the marker. See [Following you](following.md).
* **Draws new rooms.** In Map mode it creates rooms and links as you explore. See [Editing the map](editing.md).
* **Walks for you.** Double-click a room and azMUD sends the steps. See [Walking](walking.md).
* **Stores what you know about a room.** Names, descriptions, notes, costs, room types, flags and room scripts. See [Room properties](room-properties.md).
* **Talks to your scripts.** Room functions, events and the `azmud.map` library in Lua. See [Scripting the mapper](scripting.md).

## The map panel

The map is a panel of the session window. By default it is docked at the right of the output.

* **Tools › AutoMapper** (++cmd+shift+m++ on macOS, ++ctrl+shift+m++ elsewhere) opens and closes it. The **Map** button on the main toolbar does the same.
* **Tools › Map › Mapper Window** (++alt+cmd+m++ on macOS) floats it into its own window. You can also use the panel header's **▾** menu: **Float**, or **Dock At** › Top, Right or Bottom. **Tools › Map › Dock at Top** docks it above the output.
* Drag the panel header to dock it anywhere else in the session.
* **Stay on Top** keeps a floating map above azMUD's other windows while you play. It is the pin in the floating window's header, **View › Stay on Top** in the map's menu, or **Tools › Map › Stay on Top**. It does not put the map above other applications.

The panel carries its own menu bar, so the menus are there whether the map is docked, tabbed or floating. On macOS a floating map window shows the same menus in the menu bar at the top of the screen.

Sessions that open the same `.dbm` file share one map: a room one session draws appears at once in the other's view. Each session still has its own current room, walk and undo history.

## The menus

The menus follow cMUD's AutoMapper window.

| Menu | What is in it |
|---|---|
| **File** | New, Open, Save As, Print, the mode (Off, Follow, Map), Exit |
| **Edit** | Move, Move Rooms to Zone, Merge Rooms, Delete, Add Link, Add Room, Find Room, Portals, Link Kinds, Room Types, Room Properties, Map Properties |
| **View** | Toolbars, Grid, Show Panels, Drag to Select Rooms, Zoom In, Zoom Out, Normal Size, Center on Selected Room, Center on Current Room, Spreadsheet View, Room Properties Pane, Stay on Top |
| **Zone** | New Zone, Rename, Delete Zone, Zone Script, Keyboard Creation, Refresh |
| **Actions** | Speedwalk Mode, Recall, Set Current Position, Set Recall Location, Set Start Location, Clear Start Location, Look (Reload Room Info), Find Location on MUD |
| **Config** | New Configuration, Reconfigure, Import Config, Export Config, Save Config, Configuration Settings |
| **Help** | Topics from the mapper reference: Getting Started with the Mapper, Editing the Map, Configuring the Mapper, Using Zones, Speedwalking with the Map |

The map's own keys work while the map has focus. They use ++ctrl++ on every platform, including macOS, so they do not clash with ++cmd++ shortcuts:

| Key | Does |
|---|---|
| ++ctrl+f++ | Find Room |
| ++ctrl+g++ | Merge Rooms |
| ++ctrl+m++ | Move the selection |
| ++ctrl+o++ | Map Properties |
| ++ctrl+p++ | Room Properties |
| ++ctrl+q++ | Centre on the selected room |
| ++ctrl+r++ | Relink the selected link |
| ++ctrl+w++ | Centre on the current room |
| ++ctrl+z++ | Undo (also ++cmd+z++ on macOS; redo is ++ctrl+y++ or ++shift+cmd+z++) |

## The toolbars and panes

The main toolbar has the three mode buttons, search, **Refresh current room**, **Set current location**, **Room properties**, the Fast, Safe and Slow walk modes, **Up zone**, zoom, and **Edit map**. Hover a button for its hint. Below it are:

* the **zone row**: the zone drop-down, the level (**Lvl**) with ▲ and ▼ buttons, and a **⋯** menu (Find Room, Centre on My Location, Keep My Location Centred, Zone Properties, Map Preferences);
* the **Draw** toolbar, shown while you edit the map: the Select, Room and Text tools, undo, redo and delete;
* the **nearby pane** at the left (**View › Show Panels**): **Nearby** (rooms up to six steps away, nearest first; double-click one to walk there), **Zones** and **Favorites**;
* the **status bar**: the tracked location, a hint line, and the direction queue (**Dir:**), with pause, resume and a button that clears the queue and stops the walk.

**View › Toolbars** hides the Main Toolbar, Draw, Tracking, Room Name and Zone bars. Hidden bars are remembered per session.

## Modes

The mapper has three modes, chosen with the three buttons on the toolbar or in **File**.

| Mode | What the mapper does |
|---|---|
| **Off** | Nothing. Moves you make are not followed. |
| **Follow** | Moves the marker as you move through rooms the map already has. It never creates or changes rooms. |
| **Map** | Does what Follow does, and also creates rooms and links when you move into unknown territory. |

**Edit map** is separate. It is the switch that lets you change the map at all. It is a toggle on the toolbar (also **Tools › Map › Map Edit Mode**, and **Edit map** in the map's right-click menus). Switching to Map mode turns it on, and switching to Follow turns it off, but you can set it either way in any mode.

With Edit map off, the map refuses every change: Map mode creates no rooms, the editing commands are greyed out with a hint, and scripts that try to change the map get "The map is locked". There is one exception: scripts can switch portals on and off ([[%portalenable]], [[#PORTAL]], [[#UNPORTAL]]) so that aliases can control portals while you play in Follow mode. [[%maplocked]] tells a script whether the map is locked.

The first time you switch a session to Map mode, or turn on Edit map, azMUD opens the [mapper configuration wizard](setup.md#the-configuration-wizard), once per session, unless the session already has mapper settings of its own. **Cancel** closes it and changes nothing.

## Where to go next

<div class="grid cards" markdown>

-   **[Setting up](setup.md)**

    Room data sources, the configuration wizard, opening, creating and importing maps.

-   **[Following you](following.md)**

    How rooms are recognised, failed moves, and what to do when the mapper loses you.

-   **[Editing the map](editing.md)**

    Create, move, link and delete rooms; zones, levels and labels; undo; automapping.

-   **[Room properties](room-properties.md)**

    Everything you can set on a room, page by page.

-   **[Room types](room-types.md)**

    Name and colour your rooms, and set types from scripts.

-   **[Links, doors and portals](links-doors-portals.md)**

    Link kinds, doors, locked doors, portals and exits with their own commands.

-   **[Walking](walking.md)**

    Speedwalking, the three walk modes, mazes and Pause rooms.

-   **[Scripting the mapper](scripting.md)**

    Room functions, events, `%mapquery` and Lua.

-   **[Map Preferences](preferences.md)**

    Colours, fonts, the grid, doors and speedwalking options.

</div>

For the rest of azMUD, see [Getting started](../getting-started/index.md) and the [scripting overview](../scripting/index.md).
