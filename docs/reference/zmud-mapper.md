# The cMUD automapper: behaviour and scripting

This document covers the cMUD 3.x mapper, which is the reference behaviour. cMUD 2's mapper was "a direct port of the zMUD mapper", so zMUD behaviour is included wherever cMUD kept it.

Related documents:

- `../formats/cmud-map-dbm.md`: the storage format (tables, direction codes, coordinates).
- `zscript-commands.md` and `zscript-functions.md`: the per-command and per-function detail.

Sources: the cMUD 3.34 help articles ("Automapper Module", "Configuration", "Manual Mapper configuration", "Overriding the Mapper", "Creating and Editing", "Map Object Properties", "Using Zones", "Speedwalking with the Map", "Improving Room Detection", "Shortcuts and Tricks", "New Mapper", "GMCP Support"), the command and function articles, the cMUD version history, and the sample map and packages. Anything the help does not state is marked **INFERRED** or **UNVERIFIED**.

---

## 1. Architecture (cMUD 3)

| Object | Where it lives | Role |
|---|---|---|
| **Map database** | `*.dbm` SQLite file | Rooms, links, zones, labels, notes, portals |
| **Map object** | package `settings.kind=0` with `<opt><mapdb>file.dbm</mapdb>` | Binds a map database to a session. It holds the per-room script class folders and the speedwalk `#OK` triggers. With **AutoLoad** set, scripts can use the map without a map window open. |
| **Location object** | package `settings.kind=14` | A named marker: current room key, colour, and map object GUID. There can be several per session or map, e.g. one per character, pet or party member. |
| **Tracking location** | chosen in the map window, or with `#TRACK name` | The one location the map window follows, and the one used to send speedwalks when you double-click |
| **Scripting location** | `#LOCATION name` / `#WITHLOC name {...}` | The location that `%room*` functions and mapper commands act on |
| **Map window** | a dockable window | Just a view. Several sessions can share one map through a shared package that holds the map object. |

A location name can be used wherever a room number is expected, with the syntax `:name`, e.g. `#WALK :Party` (help, "New Mapper").

## 2. Modes

- **Map mode**: the mapper creates new rooms and links as you move.
- **Follow mode**: the mapper follows you through existing rooms but does not create any (help, "Creating and Editing").
- **Locked**: `%maplocked(value)` sets or reads it; editing is disabled.
- **Parse mode**, set with `%parsemode(0|1|2)`: `0` Full (name, description and exits all expected), `1` Brief (no description), `2` Look.

## 3. Room detection (how the automapper reads MUD output)

The help, "How the AutoMapper works", describes the default text parser:

1. **Paragraphs**: received lines are grouped into paragraphs. A paragraph ends at a blank line or at a line that looks like the **MUD prompt**. By default a prompt is "a line with several punctuation characters, more numbers than letters, or a simple text string surrounded by brackets". The prompt options can be changed.
2. **Exits first**: each paragraph is searched for exit information. An exit line is a line containing keywords from the **Direction settings** (for example `n|north`), and optionally an exit keyword (default `exit`; `obvious exit` is more specific). Finding exits is "the key to configuring the mapper".
3. **Name and description**: once the exits are found, the configuration locates the room name and description. Each has a paragraph number (0 = most recent paragraph) and a line number within that paragraph (0 = first line).

Configuration options (help, "Manual Mapper configuration"). They are stored by the Configuration Wizard, probably in `*.zfg`:

- **Room Name**:
  - on/off
  - paragraph and line
  - *Parse vNUM* (read the room number from the name line)
  - match at the *beginning* or *end* of the line (the end is usually best, because prompts can precede names)
  - *Name ends with period*
  - *Room Name uses Proper case*
- **Room Description**:
  - on/off
  - paragraph and line
  - *Multiline Description*
- **Room Exits**:
  - on/off
  - paragraph and line
  - *Multiline* exits
  - *Exit In Prompt*
  - *Exit In Room Name*
  - *Use Short Exit Name*: match only the shortest name of each direction, which avoids matching direction words inside descriptions
  - *Use entire exit paragraph*
  - *Exit Line Contains Key* (the exit keyword must be present)
  - *Exits After Keyword*: the exits are on the line after the keyword. It cannot be combined with *Exit Line Contains Key*.
- **MUD Prompt**:
  - *Auto Prompt detect*
  - *No Prompt*
  - *Complex Prompt*: the prompt varies. The help says this "should almost always be checked".
  - *Allow string> prompts*: text followed by `>`, `]` or `)`
  - *Number prompt*: the prompt starts with a number
  - *Prompt Char*: a line starting with this character is a prompt
- The **Automatic Configuration Wizard** sends a movement command (default `south`), captures the output and highlights the name, description and exits it detected. There is an offline mode that works on pasted text or a log file.

### 3.1 Overriding detection

- `#TAG kinds [values...]`: tells the mapper what the current line is. The kinds, comma-separated with no spaces, are `name`, `desc`, `exit`, `vnum`, `flags`, `prompt`, `descpara`, `exitpara`. The value arguments are taken literally unless an argument is a single `@var`. Examples:
  - `#TRIGGER {^~[(*)~]} {#TAG name %1}`
  - `#TRIGGER {(*) ~[(*)~] ~#(%d)} {#TAG name,exit,vnum {%1} {%2} {%3}}`
  - `#TRIGGER {^~*} {#TAG prompt}`, with auto-prompt detection turned off

  After adding tag triggers, tag the prompt too and reconfigure the mapper.
- `#NOMAP [pattern]`: the mapper ignores this line. Use it for weather lines and similar text that looks like a prompt.
- `#SUB`/`#SUBSTITUTE`: rewrite a line before the mapper sees it.
- **MXP** and **Simutronics GSL** MUDs supply tagged room data. The wizard must still be run once so that the mapper expects tags.
- **GMCP** (v3, enabled by default): the mapper uses the room name, exits and **vNum** from GMCP (`Room.Info`). "When speedwalking, CMUD uses the vNum data sent by the MUD to ensure your location marker is in the correct room." A plain `look` then updates the location.
- Aardwolf example (`Mapper.pkg`, observed): a trigger on the MUD's `{rname}` tag raises an `onRoomName` event, which runs `#tag name {%stripansi($roomName)}`.

### 3.2 Reload flags and per-room overrides (Room Properties, "Other" page)

- **Reload** name / description / exits: re-read that part of the room the next time you enter it in Map mode. `#LOOK` reloads all three. In scripts, `%roomload(room,bits)` uses 1 = name, 2 = description, 4 = exits. In the database they are `ObjectTbl.Flags` bits 8/16/32.
- **Force Entry**: move into this room without checking the MUD output. Use it for rooms that are hard to recognise.
- **Room-name matching** overrides (beginning / end / both of line) for the speedwalk confirmation trigger of this room only.
- **Do Not Enter**: cost = 2 billion, so pathfinding avoids the room.
- **Cost**: movement cost used by pathfinding.

## 4. The direction queue (keeping the mapper in sync)

- When a movement command is sent, the mapper pushes its direction onto the **Direction Queue**, which is shown in the lower-right of the map window. INFERRED: a movement command is any command that matches a Direction setting's command list, an `Other` link command of the current room, or a portal name. The mapper then waits for a room to be detected in the MUD output. When one is detected, it pops the direction and moves the location: it follows an existing link, or in Map mode creates a new room and link.
- **Failed moves must be removed**, otherwise the next detected room is placed in the wrong direction (help, "Improving Room Detection"):
  - `#TRIGGER {You can't go that direction} {#NODIR}`
  - `#TRIGGER {(%w) is closed} {#DOOR %lastdir() %1;#NODIR}` creates a door and drops the move.
  - `#NODIR 1` clears the whole queue. Double-clicking the queue display clears it. Setting the location by hand also clears it.
- **Dark rooms and other rooms with no description**: `#TRIGGER {It is pitch black} {#OK}` confirms the move without a room description.
- `%lastdir()`: the current direction at the top of the queue. `%nextdir`: the next speedwalk direction. `#QUEUE [path]`: prepend a path and recompute the rest of the queue after a teleport. For example, in a room script: `#TELEPORT 100 noclear;#QUEUE`.
- **Non-standard exits while mapping**: prefix the command with the MapDir char. `>enter` creates a room linked by an `Other` exit named `enter` and places it in a vacant spot. `>enter>e` places it to the east. Once the link exists, typing plain `enter` follows it.
- `#MOVE dir`: move the marker one step on the map without sending anything. `#MAP dir`: the same, and also append the step to the path being recorded, e.g. `#TRIGGER {%w leaves (%w)} {#MAP %1}` to follow a leader. `#TELEPORT room [zone] [noclear]`: set the location with no MUD movement. `#RECALL`: teleport to the configured start ("recall") room. `#FIND`: send look and locate the matching room by its description. `#LOOK`: send look and reload the current room.

## 5. Room creation and matching (Map mode)

- The default spacing is one room per two grid cells (240 units) in the queued direction. Up and down change the level (Z ± 1). "By default, CMUD assumes the distance between rooms is the same." Rooms are never moved automatically. When the new position is already occupied, the new room is *stacked* at that spot, drawn with a slight offset, and the user can drag it away or **Merge** it (`#MERGE`, which merges the stacked rooms at the current location).
- Revisit detection: "CMUD uses the room information from the MUD to determine if you have visited a room before." If a link in the queued direction already exists, it is followed; the name, and if configured the description, confirm the move. INFERRED: with no link, the mapper creates a new room rather than searching the map. Duplicates are resolved by the user through Merge.
- **Auto-linking options** (the `[Options]` section of `*.ini`, INFERRED from key names):
  - `AlwaysConnect`, `AutoConnect`: link to an adjacent existing room.
  - `ConnectStub`: attach to an existing unexplored stub.
  - `AutoDiag`: diagonal links.
  - `AutoDoor`: open doors automatically while walking.
- **Links** are created two-way by default: the forward link, and the reverse along the reverse direction. One-way links are made in the link properties, or with `%roomlink(room,dir,value)`, which also accepts `-1` delete, `-2` unknown (stub) and `-3` loop back to the same room. `%roomportal(room, exitname, dest[, zone])` makes an Other-exit link, and the version history says it is one-way.
- `#MAKEROOM dir [name] [desc]`: force creation of a room. `dir` can be a list `"cmd|mapdir|returncmd"`, e.g. `#MAKE "enter|e|exit" {Closet} {...}`.
- `#DOOR dir [name]`: mark a door on the link in `dir`, optionally naming it.
- **Room scripts** (legacy, and v3 room folders): run on entry, before the room text arrives, so that triggers in the room script can act on it. Settings created in a room script belong to a temporary class and are removed on exit. In v3 each scripted room is a class folder inside the map object, enabled on entry (OnEnable) and disabled on exit (OnDisable).
- **Events**: `onRoomCreate`, `onRoomEnter`, `onRoomWalk` (while speedwalking through a room), `onWalkEnd`.

## 6. Speedwalking with the map

- **Pathfinding**: double-clicking a room, `#WALK room [zone]`, `%walk(room[,zone])`, `%pathfrom([fromvnum],tokey)` and `#PATHHIGH path [room]` (highlight only) all compute "the shortest speedwalk path". The cost model below is INFERRED from the help and schema; cMUD's actual algorithm is not documented:
  - Weighted shortest path (Dijkstra) over links.
  - Entering a room costs `ObjectTbl.Cost`, with 0 treated as 1 (UNVERIFIED). `Cost = 2147483647` (Do Not Enter) is never used unless it is the destination (UNVERIFIED).
  - Links follow `FromID → ToID`; one-way links go only forward. `ExitTbl.Distance` may add cost (UNVERIFIED).
  - **Portals** (`PortalTbl`, `#PORTAL name [room]`) are edges from every room to the portal room, with the portal's cost. `%portalenabled` can switch them off. Example: `#PORTAL "cast recall"` = "Sets the current room to be the location of the cast recall portal".
  - The path runs across zones through zone links. `zone = -1` restricts `#WALK`/`%walk` to the current zone.
- **Emitted commands**: each link produces its movement text. That is the link's `Name` (Other command) if one is set; otherwise the direction's speedwalk character or command (`%walk` returns a speedwalk string such as `3n2e`, with non-standard commands in parentheses). Door links first emit the exit kind's script with `%1` = the door's direction and `%2` = the door name (`open %1`, `unlock %1;open %1`; Map Preferences › Strings and Doors: "Use %1 for the direction of the door, and %2 for the door name"), `%2` falling back to the default door name (`DefDoor`). The Aardwolf `rrun` alias post-processes `%walk` output: `.` → `ru `, `(` → `;`, `)` → `;ru ` (observed). This shows the `%walk` format: runs of directions, with non-directional commands in `(...)`.
- **Walk modes** (`%walkmode`: 0 Fast, 1 Safe, 2 Slow; `[Options] MapSpeed`):
  - *Fast*: all steps are sent at once and the marker jumps to the destination.
  - *Safe*: all steps are sent. The marker moves one room at a time, as each step is **confirmed**.
  - *Slow* (recommended): one step is sent, the mapper waits for confirmation, then sends the next. The next step goes out when the MUD prompt arrives, or immediately with `#OK 1`. It can be interrupted with `#PAUSE`, `#STOP` and `#STEP`, and a slow-walk timeout aborts it.
- **Confirmation**: the mapper creates an `#OK` trigger for each location object, stored in the map object and enabled only while walking. It matches the next room's **name**, or the first line of its description if "Match Room description during speedwalk" is set. Rooms can opt out ("Send #OK on speedwalk"). User `#OK` triggers from the Slow Walking preferences also confirm steps. `%walkconfirm`, `%walkactive` and `%inwalk` report state. `%destroom` gives the destination and `%walkroom` the room currently running a walk script.
- **Recorded paths** (not map-based): `#MARK`, move around, then `#PATH name`. Replay with `.name` and reverse with `..name` / `#RETRACE`. `#SLOW path` walks a path in slow mode. See `zscript-language.md` §12.

## 7. Room identifiers in scripts

The help, "Room Numbers", defines three identifiers:

| Term | Meaning | Storage |
|---|---|---|
| **Room Key** | Unique database id, fixed when the room is created | `ObjectTbl.ObjId` |
| **Virtual room number (vnum)** | User or MUD room number. It "Must be unique within the current zone", and rooms in different zones may share it. | `ObjectTbl.RefNum` |
| **Room index** | 1..`%numrooms` within the current `%mapfilter` | computed |
| **Short name / ID** | Label text, usable in place of a vnum by most commands. The current zone is searched first. | `ObjectTbl.IDName` |
| **Location reference** | `:locname` | package `kind=14` |

- `%roommode(0|1)`: map functions take **vnums** (0) or **room keys** (1). The help recommends `%roommode` plus `%mapfilter` for serious scripting, because vnums need not be unique.
- `%roomkey(vnum[,zone])` → key. `%roomvnum(index)`/`%mapvnum(index)` → vnum. `%roomnum(room[,newvnum])`.
- `%mapfilter(expr)`: restricts `%numrooms` and index-based access to rooms matching a filter expression, e.g. `ZoneID = 12`. AND and OR cannot be mixed in one filter.
- `%mapquery(where)`: runs an SQL WHERE clause over the room table and returns a string list of **room keys**, e.g. `%mapquery("[Name] LIKE '%road%'")`. In cMUD 3 this is SQLite SQL over `ObjectTbl` columns (`Name`, `Desc`, `ZoneID`, `RefNum`, ...). `#MAPQUERY where` displays the results. An importer targeting another store should translate these queries to its own schema, or keep a SQLite-compatible view.
- Room property functions, each able to read or set the value (see `zscript-functions.md`): `%roomname`, `%roomdesc`, `%roomid` (short name), `%roomnum`, `%roomzone`, `%roomcol`, `%roomcost`, `%roomkind` (+128 = Do Not Enter, a zMUD legacy), `%roomload`, `%roomflags` (a free user **string**), `%roomnote`, `%roomcontents`, `%roomexit` (string list of speedwalk characters), `%roomlink`, `%roomportal`, `%roomcom` (room command/script), `%roomobj`, `%roommob`. Exits: `%doorname(dir)`, `%reversedir(dir[,full])`. Zones: `%numzones`, `%zonename(num[,name])`, `%zonenum(name)`, `%zonevnum(num)`, and the `#ZONE` command.
- `#DESCRIBE [room] [zone]` prints a room. `#LMAP path {commands}` loops over the rooms along a path. `%numrooms` gives the count.

## 8. Zones

- A zone is a separate map, with its own coordinate space, levels and bounds. Zones can nest in the zone tree panel (`ZoneTbl.Parent`).
- Rooms are moved into a zone with "Move Rooms to Zone". A new zone is created there if needed, and the moved rooms stay linked to the old zone.
- **Zone links** are ordinary links between rooms in different zones. They are drawn as broken, labelled stubs whose label is the destination zone name; turning off Draw Link removes the label. Double-clicking one opens the destination zone. When you make a link across zones, both ends are created; mark it one-way by hand if needed.
- **Favorites** (`FavTbl`): named rooms, arranged in a tree, that you can walk to from anywhere.

## 9. Link drawing properties (Link Properties dialog)

- Each **end** of a link has a draw direction (the 8 compass directions, up, down, Other, or none) and a door flag. Doors can be one-sided. A locked door is visual only: "The locked door is only displayed visually and has no other function".
- **Other Com**: the movement command. It overrides the direction for traversal, so "the way a link is drawn and the movement command used to cross the link are two different values".
- An Other-direction link with no draw direction is drawn as a small solid circle at the lower right of the room.
- **Draw Link** off plus a **Link Label** = a "broken" link: a short stub at each end, with the label next to it. This is used for long-distance links and for zone links.
- **Bends**: right-click the link and choose Add Bend. Bends can be dragged, snapping to the grid if Snap is on, and a link can have any number of them (`MetaTbl`).
- **Tested**: whether the link has actually been walked.

## 10. Mapper preferences and configuration files

See `../formats/cmud-other-files.md` §1–2: `*.ini` `[Options]`/`[Startup]`/`[Colors]` and `*.zfg`. The important options for an implementer are:

- `LookCommand` (`%look`)
- `DefDoor` (the default door name)
- `SendDoorDir`
- `AutoDoor`
- `PromptStepSafe`, `PromptStepSlow` and `BlankPrompt`: whether a prompt or a blank line counts as a speedwalk step confirmation
- `MaxSteps`: "Maximum steps in Safe mode", how many steps a Safe walk sends before waiting (0 = all)
- `ConnectStub`, `AutoConnect` and `AutoDiag`: auto-linking
- `StartRoom` and `RecallRoom`

## 11. zMUD differences (compatibility)

- zMUD and cMUD 2 stored maps in `*.mdb` (Jet/ADO). cMUD 3 converts them automatically (`cmud-map-dbm.md` §12).
- zMUD room scripts lived in the map database: `ObjectTbl.Script` with the `All`, `Walk` and `Explore` sections. cMUD 3 moves them to package class folders.
- zMUD's `%roomkind` +128 Do-Not-Enter bit became the cost value in cMUD 3.
- zMUD's `%roomvum` is a typo in the zMUD manual for `%roomvnum`. The external `zMapper` editor (`%zmap`) is legacy: it cannot read cMUD 3 `.dbm` files without the Map Conversion program.
- The rest of the scripting surface (`#NODIR`, `#OK`, `#TAG`, `#NOMAP`, `#TELEPORT`, `#WALK`, `#MOVE`, `#MAP`, `%walk`, `%roomlink` and so on) is the same in both.
