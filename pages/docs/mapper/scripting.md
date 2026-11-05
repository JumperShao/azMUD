# Scripting the mapper

Everything the map panel does has a script equivalent, and scripts can do some things the panel cannot. This page lists the main ones. Every command and function is in the [reference](../reference/index.md), and the language is in the [scripting overview](../scripting/index.md).

Two rules apply throughout:

* **Changing the map needs Edit map on.** Reading never does. A script that tries to change a locked map gets "The map is locked". The exception is portal state: [[%portalenable]], [[#PORTAL]] and [[#UNPORTAL]] work with Edit map off. See [Modes](index.md#modes).
* **A room argument can be several things.** Empty means the current room. A number is the room's key (or its MUD vnum, see [[%roommode]]). `:name` is a location marker. Otherwise it is a short name (the room's ID), then an exact room name. The current zone is searched first.

## Room properties

Each of these reads a property of a room, and with a second argument sets it. The first argument is the room.

| Function | Property |
|---|---|
| [[%roomname]] | Name |
| [[%roomdesc]] | Description |
| [[%roomid]] | Short name (the ID) |
| [[%roomnum]], [[%roomvnum]] | The MUD's room number |
| [[%roomkey]] | The room's key in the map, from a vnum and a zone |
| [[%roomzone]] | Zone |
| [[%roomcol]] | Fill colour |
| [[%roomcost]] | Cost, for paths |
| [[%roomnote]] | Notes |
| [[%roomflags]] | The user string (`UserStr`), where No Portal, No Recall and Maze are stored as words |
| [[%roomint]] | The user number |
| [[%roomload]] | The reload flags: 1 name, 2 description, 4 exits; azMUD adds 8 for MUD Room Number |
| [[%roomcontents]] | Database-module contents |
| [[%roomtype]] | Room type alone. See [Room types](room-types.md) |
| [[%roomkind]] | cMUD's type and flags in one number: the type (1 to 63), +64 Force Entry, +128 Do Not Enter |
| [[%roomforceentry]], [[%roompause]], [[%roomdonotenter]] | The flags, 0 or 1 |
| [[%roomexit]] | The room's exits, as speedwalk characters separated by `\|` |
| [[%roomlink]] | The link in a direction. Set -1 to delete, -2 for an unexplored stub, -3 for a link to itself |
| [[%roomportal]] | A non-standard exit by its command |
| [[%doorname]] | A door's name |

```
#SHOW %roomname()
#CALL %roomcost(, 20)
#CALL %roomflags(, "NoPortal Maze")
#CALL %roompause(temple, 1)
```

Setting a flag from [[%roomflags]] replaces the whole string, so read it first if you only want to add a word. Room Properties adds and removes the words one at a time.

## Moving and walking

| Command or function | Does |
|---|---|
| [[#WALK]] `room [zone]` | Walks to a room. See [Walking](walking.md). |
| [[#RUN]] `room` or `path` | Walks using the MUD's run command |
| [[%walk]] `(room[, zone])` | The speedwalk string to a room, such as `.3n2e(enter portal)w`, without walking |
| [[%pathfrom]] | The path between two rooms |
| [[#STEP]], [[#STOP]], [[#PAUSE]] | Carry on, stop and pause a walk |
| [[%walkactive]] | 1 when the walk is running, 0 when it is paused or stopped. Set it to 1 to resume |
| [[%walkmode]] | The walk mode: 0 Fast, 1 Safe, 2 Slow, or set with `fast`, `safe`, `slow` |
| [[%inwalk]], [[%lastdir]], [[%nextdir]] | The queued moves |
| [[#PATHHIGH]] | Highlights a path on the map |
| [[#TELEPORT]] `room [zone]` | Moves the marker without sending anything |
| [[#MOVE]], [[#MAP]] | Move the marker one room along a link without sending anything. `#MAP` also adds the step to the path being recorded |
| [[#RECALL]] | Moves the marker to the recall location |
| [[#LOCATION]] | Sets a named location marker, which you can walk to with `#WALK :name` |

## Telling the mapper what happened

| Command | Does |
|---|---|
| [[#NODIR]] | Cancels the last queued move. `#NODIR 1` cancels all |
| [[#OK]] | Confirms the oldest queued move |
| [[#TAG]] | Tells the mapper what the current line is (name, desc, exit, vnum, flags, prompt) |
| [[#NOMAP]] | Makes the text capture skip a line |
| [[#LOOK]], [[#FIND]] | Re-read the current room, or find the room, using the look command |
| [[#MAKEROOM]] | Creates a room in a direction |
| [[#MERGE]] | Merges rooms stacked on the current one |
| [[#QUEUE]] | Recomputes the queued moves |
| [[#CONFIG]] (`#CONFIGURE`) | Loads a mapper configuration file |
| [[#ZONE]] | Switches the zone, creating it when needed |
| [[#DOOR]] | Creates a door in a direction |
| [[#ROOMKIND]], [[#UNROOMKIND]] | Add and remove room types |

A trigger that keeps the map in step with a MUD whose failure message is not in the built-in list:

```
#TRIGGER {^You are too tired to go that way} {#NODIR}
```

Messages such as "You cannot go that way" and "The door is closed" are already in the list on **Map Preferences › Configuration › Failed moves**, so they need no trigger. Adding a message to that list works as well as a trigger. See [Failed moves](following.md#failed-moves).

## Counting and searching

* [[%numrooms]] and [[%mapfilter]] count and filter the rooms. `%mapfilter` takes an SQL `WHERE` clause that limits what the other room functions see.
* [[%zonename]], [[%zonenum]] and [[%numzones]] read zones.
* [[%mapquery]] `(where)` returns the keys of the rooms matching an SQL `WHERE` clause, separated by `|`. The clause runs over the map file's room table, with columns such as `Name`, `Desc`, `ZoneID` and `RefNum`, and pending edits are saved first so that it sees them. A map that has no file yet is searched in memory, with `AND`, `OR`, `NOT`, `LIKE`, the comparisons and the columns `Name`, `Desc`, `ZoneID`, `ObjID`, `RefNum`, `IDName` and `Notes`.

```
#FORALL %mapquery("[Name] LIKE '%road%'") {#SHOW %roomname(%i)}
#SHOW %mapquery(%concat("ZoneID=", %zonenum(), " AND Name='The West Road'"))
```

The `%` in `'%road%'` is SQL's wildcard. Inside the quotes it is not read as a function.

## Events

The mapper raises events that your settings can listen for. Their arguments are `%1` and `%2`. A room is given as its key, or its vnum when [[%roommode]] is 0.

| Event | When | `%1` | `%2` |
|---|---|---|---|
| `onRoomEnter` | You enter a room, after the room's own script | The room | |
| `onRoomCreate` | Map mode creates a room | The room | |
| `onZoneEnter` | You enter another zone | The new zone's name | The previous zone's name |
| `onRoomWalk` | A walk passes through a room | The room | |
| `onWalkEnd` | A walk arrives | The destination | |
| `onWalkMaze` | A walk stops at a maze | The destination | |
| `onWalkPause` | A walk pauses in a Pause room | The Pause room | The destination |
| `onWalkResume` | A paused or maze-stopped walk goes on | The destination | |

When a move changes zone, things happen in this order: the room you left switches off its folder, the zone's folders change, `onZoneEnter` is raised, the new room's folder switches on, then `onRoomEnter`. The room scripts and zone scripts are described in [Room properties](room-properties.md#script) and [Editing the map](editing.md#zones-and-levels).

`onWalkMaze`, `onWalkPause` and `onWalkResume` are azMUD's own. There is no built-in `onRoomInfo` event: some cMUD packages define one themselves and raise it from a GMCP trigger, and such packages work in azMUD as they are.

A few ideas:

```
# onRoomEnter: show the room's notes as you enter it
#SHOW %roomnote()

# onWalkMaze: remind yourself to find the way out
#SHOW Stopped at the maze, destination %1

# onWalkPause: wait here for a moment, then go on
#WAIT 3000
#STEP
```

## Lua

Lua scripts get the `azmud.map` library. It works from the session's current map.

```lua
azmud.map.available()  azmud.map.current()        -- is there a map; the current room id or nil
local r = azmud.map.room()                       -- id, vnum, name, description, zone, x, y, z, shortname, notes, exits...
azmud.map.room(1234)   azmud.map.find("temple")
azmud.map.path(1234)   azmud.map.speedwalk(1234)  azmud.map.walk(1234)
azmud.map.pathrooms(1234)                        -- room ids along the path
azmud.map.setroom(1234)                          -- move the marker
azmud.map.getprop(id, key)  azmud.map.setprop(id, key, value)
azmud.map.getprop(id, "type")                    -- the type alone; "kind" is %roomkind with its bits
                                                -- "forceentry", "pause", "donotenter": 1 or 0
azmud.map.kinds()                                -- {[number] = name}
azmud.map.setkind("shop", "red", 64)             -- add a type, or change the one of that name
azmud.map.removekind("shop")
azmud.map.kindprop("shop", "num")                -- name, num, color, desc, rooms
azmud.map.move("n")                              -- tell the mapper a command is sent
azmud.map.cancelmove()  azmud.map.confirmmove()   -- like #NODIR and #OK
azmud.map.directions()                           -- the session's directions
local l = azmud.map.onchange(function(id) end)   -- the current room changed; l.cancel() stops it
```

A room's `exits` is a list of `{dir, command, to, door, locked, hidden}`. As with the commands, changing a room or its types needs Edit map on.
