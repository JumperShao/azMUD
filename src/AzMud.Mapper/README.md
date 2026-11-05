# AzMud.Mapper

The azMUD mapper: cMUD 3 `.dbm` maps as the native format, the automapper/location tracker, pathfinding and speedwalks,
undoable map editing, and the script helpers behind cMUD's `%room*`, `%walk`, `#WALK`, `#TELEPORT`... functions.
`AzMud.Mapper` has no UI dependency. The Avalonia control lives in `AzMud.Mapper.UI` (see the end of this file).

Format references: `docs/formats/cmud-map-dbm.md`, `docs/reference/zmud-mapper.md`, `docs/reference/zscript-*.md`.

| Namespace | Main types |
|---|---|
| `AzMud.Mapper.Model` | `MapDatabase` (all tables, indexes, id allocation, change events), `MapRoom`, `MapExit`, `MapZone`, `MapRoomKind`, `MapExitKind`, `MapLabel`, `MapMeta`, `MapNote`, `MapPortal`, `MapStyle`, `MapIcon`, `MapFavorite`, `MapDirectionRow`, `MapVersionInfo`, `MapDir`, `CmudColor`, `MapPreferences` |
| `AzMud.Mapper.Storage` | `CmudMapStore` (load / incremental save / save-as / create), `MapBlob`, `MapTextEncoding` |
| `AzMud.Mapper.Directions` | `DirectionTable`, `DirectionDefinition`, `Speedwalk` |
| `AzMud.Mapper.Pathing` | `PathFinder`, `PathOptions`, `MapPath`, `PathStep` |
| `AzMud.Mapper.Tracking` | `RoomTracker`, `RoomObservation`, `ObservedExit`, `RoomTagAccumulator`, `ExitParser`, `IRoomTextCapture`, `ParagraphRoomCapture`, `TextCaptureOptions`, `MoveFailureDetector` |
| `AzMud.Mapper.Editing` | `MapEditor` (undo/redo), `IMapEdit` and the edit classes |
| `AzMud.Mapper.Walking` | `MapWalker`, `WalkMode` (Fast / Safe / Slow), `WalkEndReason` |
| `AzMud.Mapper.Services` | `MapperConfigurator` (the configuration wizard's proposal, settings and check); `MapService`: implements `AzMud.Core.Mapping.IMapService` (rooms with their `Vnum`, `NotifyMove` → bool, `CancelMove(all)`, `ConfirmMove`, `FindPathRooms` for walk highlighting, and every optional scripting member: room references, filters, exits/doors/portals, editing, zones, the direction queue, `#TAG`/`#NOMAP`/`#LOOK`/`#FIND`, modes, `#CONFIG`, location markers) plus the script helpers; `MapperSettings` (per-profile mapper settings); `RoomFolders`, `ZoneFolders` (cMUD 3 room and zone scripts) |

## Wiring it into a session

```csharp
var map = MapService.Open(profile.MapFile!);          // also reads <map>.ini (AutoDoor, SaveDoorPath, ConnectStub...)
var start = map.ApplyProfile(profile);                // the profile's settings, see below; returns the first location's room
// ApplyProfile is shorthand for:
map.Directions = DirectionTable.FromMap(map.Database) // DirTbl speedwalk chars
    .With(profile);                                   // Profile.Active<DirectionSetting>() (package kind 8 / #DIR), in priority order
map.SpeedwalkChar = profile.Syntax.SpeedwalkChar;
map.SetLocation("forestseer", 11916);                 // every enabled LocationSetting (package kind 14, ":name" references)
map.Tracker.Mode = MapperMode.Follow;                 // or MapperMode.Map to automap

// For every command actually sent to the MUD (after alias expansion, one command at a time):
bool moved = map.NotifyMove(command);                 // true if it was a movement (queued); other commands are ignored

// Room data from the MUD:
map.OnGmcp(package, json);                            // "Room.Info" (standard names; IRE and Aardwolf shapes), "Room.WrongDir"
map.OnGmcp(package, json, GmcpRoomMapping.Load(profile.Options)); // a profile's own field names
var tags = new RoomTagAccumulator();                  // MXP <RoomName>/<RoomDesc>/<RoomExit>/<RoomNum>, or #TAG
tags.Name(text); tags.Description(text); tags.Exits(text); tags.Vnum(text);
if (tags.Complete() is { } obs) map.OnRoomInfo(obs);  // call Complete() on the prompt
var settings = MapperSettings.Load(profile.Options);  // per-profile capture, failure, walk and colour settings
var capture = new ParagraphRoomCapture(settings.ToTextCaptureOptions(resolveColor)); // plain-text MUDs ("Text capture")
map.Tracker.Attach(capture);                          // #NOMAP lines (map.IgnoreLine) reach it too
capture.ProcessLine(styledLine, isPrompt);            // every displayed line; StyledLine so the name colour is seen
var failures = settings.ToFailureDetector();
failures.Process(line.Text, map.Tracker);             // "You can't go that way": cancels the move like #NODIR
var walker = new MapWalker(map.Tracker, timeProvider, post);   // Fast / Safe / Slow walks (see "Walking")
walker.Start(map.WalkPath("temple")!, WalkMode.Slow, steps => /* send each step and map.NotifyMove it */ { });

// Script commands:
map.CancelMove(all: false);                           // #NODIR / #NODIR 1
map.ConfirmMove();                                    // #OK
map.CompleteTaggedRoom();                             // on the MUD prompt: sends the room data of #TAG to the tracker
map.PathHighlighted += (_, _) => view.PathRoomIds = map.HighlightedRooms;   // #PATHHIGH
map.LockedChanged += (_, _) => view.EditMode = !map.Locked;               // %maplocked = the map view's edit mode
map.CurrentRoomChanged += (_, roomKey) => ...;        // raise onRoomEnter etc.
map.Tracker.RoomCreated += (_, room) => ...;          // onRoomCreate
map.Save();                                           // writes only changed rows

// cMUD 3 room scripts (class folders in the map object):
var rooms = new RoomFolders(profile, session.NotifySettingsChanged); // the session runs OnEnable/OnDisable
rooms.ConvertLegacyScripts(map.Database);             // legacy ObjectTbl.Script "All" sections → room folders
rooms.Reset(map.CurrentRoomId);                       // other rooms' folders off
rooms.Enter(previousRoomId, currentRoomId);           // on every room change: leave (OnDisable), enter (OnEnable)
rooms.Leave(previousRoomId);                          // just the leave half, for a zone change (order below)
rooms.Execute(roomId);                                // Execute Room Script: disable, then enable
var roomScript = RoomFolders.GetOrCreate(profile, map.Database, room); // Room Properties "Room Script" (its OnEnable)
var zones = new ZoneFolders(profile, session.NotifySettingsChanged, map.Database);
zones.ConvertLegacyScripts(map.Database);             // legacy ZoneTbl.Script "All" sections → zone folders
zones.Reset(map.CurrentZone?.Id ?? -1);
zones.OnZoneChanged(previousZoneId, newZoneId);       // on a zone change (see the order below), then raise onZoneEnter
var zoneScript = ZoneFolders.GetOrCreate(profile, map.Database, zone); // Zone menu › Zone Script

// Favourites (FavTbl; every operation one undo step):
var fav = map.Editor.AddFavorite(roomId, "Temple");   // Add To Favorites (AddFavoriteFolder, RenameFavorite, MoveFavorite, RemoveFavorite)
foreach (var (f, depth) in map.Database.FavoriteTree()) { }   // the list as a tree
walker.Start(map.FavoritePath(fav.Id)!, WalkMode.Safe, send); // Walk To Room (null: no current room or no path)
```

**Room scripts** (`RoomFolders`, help "New Mapper", KB 3042): cMUD 3 keeps a room's script in a class folder inside
the map object (a `ClassObjectType.Map` folder of the profile). Entering the room enables the folder, which runs its
OnEnable script and switches on the triggers, aliases and buttons stored in it; leaving disables it (OnDisable). A
disabled map object stops them (cMUD 3.03). How cMUD names a room folder is undocumented (no sample package has one):
azMUD takes the folder's `mapper.room` extension, else its name, as the room key. Older maps keep the script in
`ObjectTbl.Script` (zMUD / cMUD 2, `MapScripts`); as cMUD 3 does, `ConvertLegacyScripts` copies each non-empty `All`
section into the OnEnable script of a new, disabled room folder (the map object is created when missing, named
"<map> Map" as cMUD does) and leaves the column alone. The `Walk` and `Explore` sections are not used.
`RoomFolders.GetOrCreate(profile, map, room)` returns the room's folder, creating it (disabled, named by the room key,
commented with the room name) for the Room Properties "Room Script", which is the folder's OnEnable script.
`GetOrCreateMapObject` returns (or creates) the map object. The caller tells the session the settings changed.

**Zone scripts** (`ZoneFolders`, cMUD 3.10: "Removed Zone Script UI from the Map Properties", "Added Zone Script command
to Zone menu to open Settings editor to edit/create scripts for the current zone", "Added onZoneEnter event with %1 as
new zone and %2 as previous zone"): as for rooms, a class folder per zone sits inside the map object. `OnZoneChanged`
disables the old zone's folder (OnDisable) and enables the new one's (OnEnable) through the same `notifyChanged`;
`Reset` disables the others when a map opens; `GetOrCreate(profile, map, zone)` creates a disabled folder named after
the zone. cMUD's naming is undocumented: azMUD marks the folder with a `mapper.zone` extension holding the zone id, and
also accepts (given the map) a folder whose name equals the zone name, unless it is a room folder (`mapper.room`, or a
numeric name). Room folders ignore folders marked `mapper.zone`. `ConvertLegacyScripts` turns non-empty `All` sections
of `ZoneTbl.Script` (the room encoding, including the record form `Explore|All="#T+ ""Insanitaria"""`) into zone
folders. On a move that changes zone the host runs: leave the room (`rooms.Leave(previousRoomId)`: its folder's
OnDisable), leave the zone and enter the new one (`zones.OnZoneChanged(previousZoneId, newZoneId)`), raise
`onZoneEnter` (%1 new zone, %2 previous zone), then enter the room (`rooms.Enter(previousRoomId, currentRoomId)`: its
OnEnable) and raise the room events.

`MapScripts.ParseLegacy` reads the zMUD form (`Event\x1Escript` entries separated by `\x1D`), the record form (every
`|` part `All`, `Walk` or `Explore`, bare or `=value` with CSV quotes) and a bare event name (`All`: no script); other
text is an `All` script.

**Threading:** `MapDatabase` and everything built on it is single-threaded. Call the mapper from the session's script
thread (or the UI thread) and marshal UI updates; `MapDatabase.Changed` and `CurrentRoomChanged` fire synchronously on
the calling thread.

## zScript bindings (`MapService`)

Room arguments go through `ResolveRoom(spec, zone)`: empty = current room, `:loc` = location marker, a number = room
key (`UseRoomKeys = true`, `%roommode 1`, default) or vnum (`%roommode 0`, current zone first), otherwise a short name
(`IDName`, current zone first) then an exact room name. `zone` accepts a name or number; `"-1"` = current zone only.
`FormatRoom(key)` turns a key back into what scripts see (key or vnum per room mode).

| zScript | MapService |
|---|---|
| `%roomname`, `%roomdesc`, `%roomid`, `%roomnum`, `%roomcol`, `%roomcost`, `%roomkind`, `%roomzone`, `%roomnote`, `%roomflags`, `%roomint`, `%roomload`, `%roomcom`, `%roomcontents`, `%roomexit`, `%roommob`, `%roomobj` | `GetRoomProperty(key, prop)` / `SetRoomProperty(key, prop, value)` with prop `name`, `desc`, `shortname`/`id`, `vnum`/`num`, `color` (TColor int, `$RRGGBB`, `#RRGGBB` or a colour name), `cost`, `kind` (reads the kind +128 for Do Not Enter; setting +128 = Do Not Enter, zMUD legacy; `0` also clears it), `zone`, `note`, `roomflags`/`userstr`, `userint`, `load` (`%roomload`: 1 name, 2 desc, 4 exits, 8 real vnum; `MapRoom.LoadBits`), `forceentry` (0/1), `script`/`com`, `contents` (`ObjectTbl.Content` verbatim: Database-module references `<recno><2-letter code>` separated by `\|`; `RoomContents.Parse` reads them for display only; an unchanged NULL stays NULL), `exits`, `mobs`/`objects` (obsolete since zMUD 7, no storage in `.mdb` or `.dbm`: kept in memory for the session). Also `x`, `y`, `z`, `key`, `zonename`, `kindname`, `hint`, `enabled`, `donotenter`, `flags`, `labeldir`. Unknown keys return null. Setters are undoable. |
| `%roomkey(vnum, zone)` | `RoomKey(vnum, zone)` / `IMapService.RoomKeyOfVnum` (vnum regardless of room mode; zone -1/missing = any, 0 = current) |
| `%roommode` | `UseRoomKeys` (also on `IMapService`); room arguments go through `ResolveRoom`, results through `FormatRoom` |
| `%roomexit(room)` / `%roomexit(room, list)` | `RoomExits(key)` → `"n|e|s"` (speedwalk chars) / `SetRoomExits(key, list)` (adds stubs, drops unlisted stubs) |
| `%roomlink(room, dir[, value[, revdir]])` | `RoomLink(key, dir)` → dest (key/vnum), `-2` stub, `-1` none / `SetRoomLink(key, dir, value, revdir)`: `-1` delete, `-2` unknown stub, `-3` link to itself, else a two-way link. `IMapService.GetRoomLink`/`SetRoomLink` take and return keys. |
| `%roomportal(room, name[, value[, zone]])` | `RoomPortal(key, name)` → `"name|dest"` / `SetRoomPortal(key, name, destKey)` (one-way Other exit); `IMapService.GetRoomPortal`/`SetRoomPortal` |
| `%doorname(room, dir)`, `#DOOR dir [name]` | `DoorName(dir, room)`, `SetDoor(dir, name, room)` (`IMapService.DoorName(room, dir)`, `SetDoor(room, dir, name)`). A direction with no link gets a new unexplored stub carrying the door (`#DOOR %lastdir;#NODIR` on "The door is closed"). |
| `%walk(room[, zone])` | `Walk(room, zone)` → `.3n2e(enter portal)w` or null |
| `#WALK room [zone]`, double-click walk | `WalkPath(room, zone)` → `MapPath` (`Commands` to send, `Rooms` to highlight) |
| `%pathfrom([from], tokey)` | `PathFrom(fromKey, toKey)` |
| `%pathcompress`, `%pathexpand`, `%pathreverse` | `PathCompress`, `PathExpand`, `PathReverse` (also `Speedwalk.*`) |
| `%reversedir(dir[, full])` | `ReverseDir(dir, full)` |
| `#LMAP path {…}` | `RoomsAlongPath(path)` (room keys, current room first) |
| `#TELEPORT room [zone] [noclear]` | `Teleport(room, zone, clearQueue)`; `IMapService.SetCurrentRoom(key, clearQueue)` |
| `#MOVE dir`, `#MAP dir [noclear]` | `MoveCurrentRoom(dir, clearQueue)` (`Tracker.Move`: follows an existing link without sending anything; the path recording of `#MAP` belongs to the script engine) |
| `#MAKEROOM [dir [name [desc]]]` | `MakeRoom("cmd|mapdir|returncmd" or dir, name, desc, fromRoom)`; no direction = the oldest queued move, filled with the room text tagged so far |
| `#MERGE` | `MergeRooms(key)` → `Editor.MergeRooms(key, stacked rooms)` (links, notes and inbound links move to the kept room; duplicate stubs and links between the stacked rooms are dropped; one undo step) |
| `#NODIR [1]`, `#OK` | `CancelMove(all)`, `ConfirmMove()` (also on `IMapService`) |
| `#QUEUE [path]` | `RequeueMoves(commands)` → `Tracker.RequeueMoves` (the commands go first, then every queued move is recomputed from the current room) |
| `%lastdir`, `%nextdir`, `%inwalk` | `PendingMoves` (the queued commands, oldest first) |
| `%nextroom` | `NextRoomId` (the room the oldest queued move should reach) |
| `#RECALL` | `RecallRoomId` (`[Startup] RecallRoom`, else `StartRoom`) |
| `#PATHHIGH path [room]` | `HighlightPath(keys)` → `HighlightedRooms` + `PathHighlighted` |
| `%walkmode` | `WalkMode` (`MapSpeed`: 0 fast, 1 safe, 2 slow) |
| `%portal(name[, room])`, `#PORTAL name [room]`, `#UNPORTAL` | `Portal(name)`, `SetPortal(name, key)`, `RemovePortal(name)` (`IMapService.GetPortal`/`SetPortal`/`RemovePortal`) |
| `%portalenabled(name[, value])`, `%portalenable` | `PortalEnabled(name, value)` (returns the previous state) |
| `%numrooms`, `%mapvnum(i)`/`%roomvnum(i)`, `%mapfilter(sql)` | `FilteredRoomCount`, `FilteredRoom(i)` (1-based, by key), `MapFilter` (an SQL WHERE clause over `ObjectTbl`; empty = every room; cached per `Database.Revision`) |
| `%numzones`, `%zonename(num[, name])`, `%zonenum(name)`, `%zonevnum(i)`, `#ZONE name` | `Zones` (`ZoneInfo`, by key), `ZoneName`, `RenameZone`, `ZoneNum`, `ZoneVnum`, `SwitchZone` (creates the zone when needed; in Map mode the current room moves into it, so new rooms are created there) |
| `%mapquery(where)`, `#MAPQUERY` | `MapQuery(where)` / `QueryRooms(where)` → room keys (SQLite over `ObjectTbl`; pending changes are saved first; null for a map without a file) |
| `#TAG kind value` | `TagRoom(kind, value)`: name, desc/descpara, exit/exitpara, vnum, flags, prompt. The tagged room goes to the tracker on a prompt tag, a new name tag, the next `NotifyMove` or `CompleteTaggedRoom()`. Flags become the room's user flags (`%roomflags`) while mapping. |
| `#NOMAP` | `IgnoreLine(text)` → every text capture attached with `Tracker.Attach` drops the line (whether the trigger runs before or after the capture saw it) |
| `#LOOK`, `%look` | `ExpectLook(MapLookMode.Reload)` then the host sends `LookCommand` (`[Options] LookCommand`): the next room text without a queued move reloads the current room's name, description, vnum, flags and exits and clears its reload flags |
| `#FIND` (no arguments) | `ExpectLook(MapLookMode.Find)` then send `LookCommand`: the next room text locates the room (vnum, else a unique name + description, else a unique name) |
| `%parsemode` | `ParseMode` → `TrackerOptions.ParseMode`: 1 brief ignores descriptions, 2 look only takes them from room text without a move |
| `%maplocked` | `Locked` (`IMapService.MapLocked`): locked in Follow mode, unlocked in Map mode, until set; `LockedChanged`. Scripts can still edit a locked map. |
| `#CONFIG name` | `LoadConfiguration(name)`: `name.zfg` (or the given extension) from the map's folder, read as mapper ini keys over the current preferences (`MapPreferences.Parse(text, baseline, configFile: true)`). cMUD's binary `.zfg` (`CmudMapperConfigFile`, docs/formats/cmud-other-files.md §1) is accepted and applies nothing to the map; its prompt pattern is imported by the map menu's Config › Import Config |
| `#LOCATION`, `#UNLOC`, `:name` references | `SetLocation(name, key)`, `RemoveLocation(name)`, `Locations` |

## Behaviour notes

**Directions.** `MapDir` uses cMUD's stored codes: 0 n … 7 nw, 8 up, 9 down, 10 other, 11 none. (AzMud.Core's
`Direction` differs above 9: it has In = 10, Out = 11 and Other = 12, which all map to cMUD's "other"; use
`ToCoreDirection`/`FromCoreDirection`.) Direction settings live in the profile's settings tree as
`DirectionSetting`s, so they can be enabled, disabled and edited like any setting; `DirectionDefinition.FromSetting`
converts one (a setting whose `MapDirection` is null, cMUD "none", becomes `MapDir.None`: recognised for speedwalks
but never moving the map). `DirectionTable.English` is the stock
"English Directions" package: `n s e w u d`, and `h`=nw, `j`=ne, `k`=sw, `l`=se as speedwalk characters.

**Speedwalk strings** (what `%walk` returns): a leading `.`, runs of direction characters with counts (`3n`, max 999 per
run), and non-direction commands in parentheses: `.3n2e(enter portal)w`. A group may hold several commands:
`(unlock door;open door)`. Exit commands with several parts (`sleep bed;wake`) stay in one group. Parsing accepts
counts, `(...)`/`{...}` groups and unknown letters (sent as-is, like zMUD).

**Pathfinding** (A* with landmark bounds; on the 28.9k-room sample about 0.13 ms per query, under 1 ms for nine in ten,
from the first query on; Dijkstra took 3.5 ms, 7.7 ms for nine in ten):
- Entering a room costs its `Cost` (0 counts as 1). Do Not Enter (`Cost = 2147483647`) costs 2 billion, so it is only
  used when nothing else works. `PathOptions.DoNotEnterImpassable` makes it impassable except as the destination.
- A link's `Distance` adds to its cost. One-way links go forward only. Stubs and self-loops are never followed.
  Disabled rooms (`Enabled = 'N'`) are never entered.
- Door links (`ExitKindTbl.Flags` bit 0) first send the kind's script (`open %1`, `unlock %1;open %1`). As cMUD's Map
  Preferences say, `%1` is the short direction ("open n", as cMUD 3.34 sends it) and `%2` the link's door name (`Param`), or the
  map's default door name when it has none (`DefDoor`, `PathOptions.DefaultDoorName`, `door`). The user's 2021 map uses
  `opendoor %1 %2`, an alias taking `$Direction, $DoorFlags`.
  `PathOptions.SendDoorCommands` is azMUD's `OpenDoors` (on; cMUD always opens doors, and its `AutoDoor` is Auto Door
  creation, `TrackerOptions.AutoDoorCreation`) and `DoorCommandsInSpeedwalk` to `SaveDoorPath`
  (off). `AvoidLockedDoors` is optional.
- A direction typed (or sent by a script) towards a door link opens the door first, as in cMUD (October 2026, seen in
  cMUD 3.34 on the user's Aardwolf map: `n` from a room whose north link is a Door): `MapService.DoorCommandsFor` gives
  the step's door commands (`PathFinder.MakeStep`, the same as a walk), and the zScript engine runs them as commands, so
  an alias door script works, before it sends the move. With `DoorCommandOnly` the door commands replace the move.
- Portals (`PortalTbl`, enabled) can be used from any room, at a cost of `max(1, Cost)` plus the destination's entry
  cost. A portal whose `ZoneID > 0` is only offered from rooms in that zone (INFERRED). `RestrictToZone` gives
  `%walk(x,-1)`. Give a dear portal a high cost: Aardwolf's `recall` costs half your moves, so a cost of, say, 30–50
  keeps it for long trips, while `home` (a free teleport) and portal items (`port <key>`) cost 1.
- **No Portal / No Recall** (azMUD): each portal is a **Portal** (a portal item) or a **Recall** (`recall`, `home`;
  `MapPortal.PortalType`: azMUD's bit `0x10000` in `PortalTbl.Flags`, or `0x20000` for a Portal whose command would make
  it a recall; with neither bit, as in every map cMUD wrote, the commands `recall` and `home` are recalls and every
  other command a portal). A Portal is not used from a **No Portal** room, a Recall not from a **No Recall** room. The
  room flags are words in the room's user string (`UserStr`, `%roomflags`; `RoomTravelFlags`): `NoPortal` / `NoRecall`,
  in any case, optionally with a bracketed part (`NoPortal(home)`, the older `NoPort(run 3n)`, `NoRecall(ERROR)`),
  separated by spaces, commas or semicolons; `NoPortalX` is not one. Setting a flag appends the word and keeps the rest
  of the string; clearing it removes every form of the word. From a blocked room the path may walk to a room that allows
  the portal first, when that is cheapest.
- **Maze** (azMUD): a room marked `Maze` (a word in `UserStr`, as above; Room Properties, the room menu's Edit ▸ Maze)
  is part of a maze, whose exits a walk cannot trust. Entering one costs `PathFinder.MazeCost` (a million) more, so paths
  go round a maze when there is any other way, but through it rather than through a Do Not Enter room. A walk whose path
  crosses one (`MapService.PlanWalk`: the map's walks, `#WALK` and `#RUN`) is cut short: by default it goes into the
  maze's first room and stops before the first step out of a Maze room; with `StopBeforeMaze` (Map Preferences ›
  Speedwalking › Walks stop at a maze › Before entering it, for a maze entered by a one-way exit) it stops in the room
  before. It raises `onWalkMaze` (the destination) instead of `onWalkEnd`, says so, and waits (`MapService.WaitOutMaze`):
  once the current room has been a Maze room and then is not, the walk to the destination goes on from there, in the
  same mode (after the move has been handled, never inside the tracker's event). A new walk, `#STOP` or the queue's
  clear button forget it; a destination inside the maze ends the walk there. Maps that mark mazes the older way (maze
  rooms' exits as an Other `maze` command run by the player's own alias and triggers) work as before.
- **Pause when speedwalking** (cMUD's room flag, `ObjectTbl.Flags` bit 512, verified from a map the user saved in
  cMUD; Force Entry is bit 4): a walk that reaches such a room (not its destination) pauses there: `onWalkPause` (the
  room, the destination), `%walkactive` 0, the map's queue shows it paused, and `#STEP`, Resume or `%walkactive(1)` go on
  (`onWalkResume`). `MapService.PlanWalk` cuts the walk at whichever comes first, a maze or a Pause room;
  `WaitForStep`/`ResumeWaitingWalk` hold the rest (`#STEP` also goes on with a walk waiting at a maze).
- Of equally cheap paths, the one with the fewest steps (a portal rather than a walk of the same cost); of paths of the
  same cost and steps, whichever the search reaches first, which need not be the one the earlier plain Dijkstra search
  took (the cost is always the same).
- How: `PathGraph` is the map as int nodes and adjacency arrays (entry costs folded into the link weights; the portals
  of each zone and type, and the global ones of each type, behind a hub node that every room allowed to use them links
  to: a No Portal room has no link to the Portal hubs, a No Recall room none to the Recall hubs, so the search itself
  tests nothing and the landmark costs, computed over the same links, stay lower bounds). `PathLandmarks` holds the costs from and to 16 landmark
  rooms spread over the larger strongly connected parts of the map; `d(L,t) − d(L,v)` and `d(v,L) − d(t,L)` bound the
  cost still to go across zones (room coordinates are per zone, so no geometric bound works), and prove some rooms
  cannot reach the target at all. The bounds are consistent, so the search is exact (`PathFinderEquivalenceTests`
  compares it with a plain Dijkstra search on random maps with every option). `PathFinder.Prepare` builds both when a
  map is opened (`MapService.Open`, the App's shared maps: about 0.25 s and 11 MB on the sample) and compiles the search.
  After edits the graph is made from the previous one (`MapDatabase` notes the graph changes since): only the links of
  the rooms an edit touched are read again, and the landmark values are repaired along them (about 5 ms on the sample,
  rather than a 30–50 ms rebuild; a changed `UserStr` is a graph change, as it may set or clear No Portal / No Recall / Maze);
  portal (a portal's type too) and link-kind edits, moved links and many removed rooms rebuild it.

**Tracking** (`RoomTracker`):
- `NotifyMove` queues a move for a direction command (any command in the direction list), an exit command of the
  predicted room (`ExitTbl.Name`), a portal command, or the map-dir syntax `>cmd` / `>cmd>dir`. Each queued move predicts
  its destination from the previous one.
- `OnRoomInfo` pops the oldest move and identifies the room in this order:
  1. By **vnum** (`RefNum`; `IDName` equal to the vnum text as a fallback). A room whose vnum came from the MUD (flag
     1024, "real vnum") is trusted. Any other room's number may be a zMUD-era per-zone number (cMUD's `RefNum` is only
     unique within a zone; old maps number each zone's rooms 1, 2, 3…, and the 2009 Aardwolf map has no MUD vnums at
     all), so it counts only when the room's name matches the observation's, and never in place of the room of the link
     being followed when that room's name matches (GMCP's destination vnums, which come
     without names, never match such rooms). Duplicate vnums are resolved by the expected room, then a zone whose name
     equals the observation's zone, then a neighbour of the previous room, then the previous room's zone.
  2. By the **link being followed**, checked against the room name (and the description when `MatchDescription` is
     set). If the name does not match, another link in the same direction with a matching room is tried. Failing that,
     the map is trusted and the result reports `NameMismatch`.
  3. With **no queued move** (for example `look`): the current room is kept if the name matches. Otherwise the tracker
     relocates when exactly one room has the same name and description.
- **Map mode** (automapping): a new room is placed one step from the previous room in the move direction, at spacing
  `2 × DefSize` (240 by default; up/down change Z by 1). A non-standard exit uses the first free neighbouring cell. An
  occupied cell stacks the room, as cMUD does. With `ConnectStub` (on by default), an existing room at that cell with the
  same name and no link back is linked instead of creating a duplicate. Links are two-way unless the MUD's exit list
  omits the reverse direction. Unexplored stubs of the previous room are reused. Observed exits become stubs; GMCP
  destination vnums that point at known rooms are linked directly. Rooms created from MUD vnums get `RefNum` = vnum and
  flag 1024 ("real vNum": VERIFIED by Map Preferences' "Color rooms without Real vNum" and the user's 2021 map). An
  automapping step is one undo step.
- `SetCurrentRoom` (teleport) clears the queue unless `clearQueue` is false. `CancelMove()` removes the **last** queued
  move, as `#NODIR` does. `DequeueMove()` removes the oldest (`#MAKEROOM` without arguments). `RequeueMoves` recomputes
  the queue (`#QUEUE`).
- `PendingLook` (`#LOOK`/`#FIND`) makes the next room text that arrives without a queued move reload the current room or
  locate the room; `Options.ParseMode` drops descriptions (brief), or keeps them only from look output (look).
- `ModeChanged` fires when `Mode` changes (`MapService.Locked` follows it).
- **Reload flags** (Room Properties › Other, `%roomload`; `MapRoom.ReloadName`/`ReloadDescription`/`ReloadExits`, stored
  bits 32/8/16, INFERRED, see docs §4.1): in Map mode, entering the room loads that part from the room data (the name,
  the description; exits: the listed exits the room lacks are added and unexplored stubs it no longer lists are removed,
  real links stay) and clears the flag, so it reloads once. A flag stays set while that part is missing from the room
  data (no description in brief mode, `#OK`). Follow mode never changes the room. `#LOOK` reloads everything and
  clears all three.
- **Force Entry** (`MapRoom.ForceEntry`, stored as bit 64, azMUD's choice): when the oldest queued move follows a known
  link or portal into such a room, the move is confirmed as soon as it is queued (from `NotifyMove`, or after the moves
  before it are confirmed), without waiting for room data ("forces the mapper to move you to this room without checking
  the MUD output first"). Room text that then arrives without a queued move is taken as that room's, even when the name
  does not match (a vnum still relocates). A stub has no known destination, so a move along one still waits.

**Text capture.** `ParagraphRoomCapture` follows cMUD's parser and its configuration pages ("Manual Mapper
configuration"). Lines are grouped into paragraphs, which end at a prompt or a blank line. A paragraph with an exit line
(`TextCaptureOptions.ExitLine`, cMUD's exit keyword; the default matches `[Exits: …]`, `Obvious exits: …`) is a room.
The room name is, in order of preference, the line matching `NameLine` (a regex, group 1 = name), the first line whose
first visible character has `NameColor` (the bold-yellow room names of many Diku MUDs; feed `ProcessLine(StyledLine)` so
colours are seen), or line `NameLineIndex` of the paragraph (cMUD's line number, 0 = first). `NameAfterPrompt` (cMUD
"match at end of line") drops a prompt printed in front of the name; `NameEndsWithPeriod` and `NameProperCase` reject
other lines; `CaptureName = false` is for MUDs without room names. `VnumInName` parses a vnum from the name line
("Parse vNUM"). The description is the lines between the name and the exit line (`ExitsBeforeDescription` for MUDs that
list exits first). Prompts are detected from `isPrompt` (GA/EOR), `PromptChar`, the `Prompt` regex, or cMUD's heuristic
(more digits than letters, `[text]`, `<text>`, punctuation-heavy lines); `IsPromptLine` exposes the test. Attached
through `Tracker.Attach`, rooms are only reported while a move is queued (or a `#LOOK`/`#FIND` is pending) unless
`IsExpectingRoom` says otherwise. `IgnoreLine(text)` (`#NOMAP`, forwarded by `Tracker.IgnoreLine`) removes the line if it
was the last one captured, otherwise skips it when it arrives. `LastNameColor` is the colour of the last room name found
(for "use the last room's colour"). Blank lines around the description are left out. Implement `IRoomTextCapture` to
plug in a MUD-specific parser.

**The configuration wizard.** `MapperConfigurator` is the logic of cMUD's Auto Configuration (the App's Config › New
Configuration and Reconfigure) over lines of text (`ConfigLine`: the text, the colour of its first visible character,
whether it came as a GA prompt). `Propose` marks each line `Name`, `Description`, `Exits`, `Prompt` or `None`: with the
current settings when they find a room (Reconfigure), else the exit keyword (the current pattern, the standard one, the
word "exit" with a direction, or a line of directions only, `LooksLikeExitLine`), the prompt (GA, else prompt-like after
the exits), the name (the line in a colour no other line of the room has, else the first line of the block before the
exits) and the description (between them, or after the exits when a one-line block precedes them). `Derive` turns a
marking into `MapperSettings` over a baseline (`WithDefaultTextCapture` for a new configuration): `NameColor` (named by
the caller's palette) or `NameLine` counted as the capture's paragraph counts, `VnumPattern` for `[1234]`/`(1234)` after
the name, `ExitPattern` (`ExitPatternFor`: kept, the standard one, or built from the text around the directions),
`ExitsBeforeDescription`, `BlankLineEndsParagraph` off for a blank line inside the room, `PromptPattern`
(`PromptPatternFor`) for a prompt the heuristic misses, and a prompt setting that would match a room line undone.
`Check` runs `ParagraphRoomCapture` over the lines and compares what it finds at the marked exit line with the marking.

**Failed moves.** cMUD users write `#TRIGGER {You can't go that direction} {#NODIR}`; `MoveFailureDetector` builds it in:
a line matching one of its patterns (case-insensitive regexes; invalid ones are matched literally) while moves are queued
cancels the last queued move, as `#NODIR` does. The defaults cover the common codebases ("Alas, you cannot go that
way", "You can't go that direction", "There is no exit in that direction", "The door is closed"). `RoomTracker`
raises `MovesCancelled` with the removed moves.

**Walking** (`AzMud.Mapper.Walking.MapWalker`), cMUD's three speedwalk modes ("Speedwalking with the Map", `%walkmode`,
`MapSpeed`):
- **Fast**: every step is sent at once and the marker jumps to the destination. The MUD's output is ignored: the room
  data of the walk's steps is skipped (`RoomTracker.IgnoreRoomInfo`) until the next move, so a locked door, an
  aggressive mob or a lag spike desyncs the map, as the user describes cMUD's Fast mode. Fast is the whole mapper's
  mode, not only the walks': with it (`MapSpeed` 0, `TrackerOptions.FastMoves`), every movement command in Follow mode
  moves the marker along the map's link as it is sent and nothing is queued, and room output (text, GMCP, MXP) is not
  used to confirm, correct or relocate it; `#FIND`/`#LOOK` still read the room, and Map mode still follows the room
  output. This is how the user ran cMUD, which is why old maps without the MUD's vnums tracked well there.
- **Safe** (the default): the steps are sent in bursts of `SafeBurst`, the next burst once the MUD has confirmed the
  last room of the previous one; the tracker moves the marker only as each room is confirmed. The burst is cMUD's
  "Maximum steps in Safe mode", the map `.ini`'s `MaxSteps` (`MapPreferences.MaxSteps`; 0 sends every step at once),
  unless the session sets its own (Map Preferences › Speedwalking, `walk.burst`, `MapperSettings.SafeWalkBurst`).
  A single cancelled move (failure message, `#NODIR`) ends the walk as *Failed* (the map stops updating); a cleared
  queue (teleport, `#NODIR 1`) stops it.
- **Slow**: one step (with its door commands) is sent, and the next only when the tracker confirms the room (room data
  or `#OK`). A failed step pauses the walk and `Resume` sends it again (cMUD `#STOP`/`#STEP`); `Pause` is `#PAUSE`.
  A step not confirmed within `SlowTimeout` pauses the walk and drops the queued move, or, with `TimeoutAbortsWalk` off,
  is confirmed (`#OK`), as cMUD's Slow Walking preferences describe.
The host sends the steps (`Start(path, mode, send)`) and reports them to the tracker; `RoomReached` is `onRoomWalk`,
`Ended` (reason `Arrived`) is `onWalkEnd`. `MapPath.CommandsFor(step)` and `MapPath.ToSpeedwalk(steps, …)` format parts of
a path.

**GMCP room data** (`AzMud.Mapper.Tracking.GmcpRoomMapping`): which message carries the room (`Room.Info`) and, for
each field (num, name, zone, terrain, description, exits, flags, x, y), the paths tried in order. The defaults are the
standard names with the common variants: `num|vnum|id`, `name`, `area|zone`, `environment|terrain`, `desc|description`,
`exits` (an object of direction → room number, or an array of directions), no flags (cMUD 3.27 stopped using
`details`), and `coord.x|coords.x|coords#1` / `coord.y|coords.y|coords#2` (`#n` is the n-th comma-separated part of a
string: IRE's `"coords": "45,5,4,3"`). Keys match case-insensitively. A negative room number (Aardwolf's -1) is no
vnum, and `MaxNum` (`azmud.gmcp.room.maxnum`, e.g. IRE's `0x70000000`) drops larger ones. A profile can change any of it
(`azmud.gmcp.room.*` options, `Load`/`Save`) for a MUD with other names, without code. `RoomObservation.FromGmcpRoomInfo`
uses the default mapping. The standard `Room.WrongDir` cancels the pending move, like a failure message.

**Settings** (`AzMud.Mapper.Services.MapperSettings`): a profile's mapper settings, stored in its options as
`azmud.mapper.*` keys (`Load`/`Save`): the room capture method (`Auto`: GMCP, else MXP tags, else text; or `Gmcp`, `Mxp`,
`Text`, `Scripts` for `#TAG` only), the text-capture options above (`ToTextCaptureOptions(resolveColor)` turns a colour
name such as `bold yellow` into RGB with the session's palette), the failure patterns (`ToFailureDetector`), the walk mode
(null = the map's `MapSpeed`), the slow-walk timeout and whether it aborts, and `UseCmudColors`. `ToConfigText` and
`FromConfigText(text, baseline)` are the map menu's Config › Export and Import: an INI `[Mapper]` section with the keys
without their `azmud.mapper.` prefix and one `failure=` line per message (prefixed keys are read in any section; keys that
are missing keep the baseline's values). cMUD's own export format is not documented, so this one is azMUD's.

**Map preferences** (`MapPreferences`, the map's `<map>.ini`) are written back too: `IniValues()` gives every modelled key
as cMUD writes it, `ChangesFrom(original)` the ones an edit changed, and `SaveChanges(iniPath, original)` writes only those
into the file (`UpdateIni`: an existing key is replaced in place, a new one goes at the end of its section, a missing
section is added; unknown keys, comments and order stay), so a map whose `.ini` never set a colour keeps following the
theme. `MapService.SavePreferences(updated)` writes them next to the `.dbm` and applies them. Besides the keys above,
`Snap` (Snap to Grid), `DragSelect` (Drag to Select rooms) and `[Startup] DoStart` are read; `StartRoomId` is the start
location (`StartRoom` with `DoStart`), where a session opening the map starts.

**Editing** (`MapEditor`): `AddRoom`, `DeleteRoom`, `MergeRooms`, `MoveRooms`/`MoveRoomTo`, `MoveRoomsToZone`, `LinkRooms`, `MakeTwoWay`, `MoveObjects` (rooms and labels together),
`MoveObjectsToLevel` (rooms and labels to another Z, optionally shifted), `AddStub`, `AddExit`, `Unlink`, `MakeOneWay`,
`SetDoor`, `SetBends`/`AddBend`/`MoveBend`/`RemoveBend`/`StraightenLink`, `MoveLinkEnd`,
`SetProperty(record, nameof(Prop), value)`, `SetRoomColor`, `SetRoomKind`, `SetRoomNote`/`AddNote`, `AddZone`,
`DeleteZone` (its rooms as `DeleteRoom` deletes them, its labels; child zones move up to its parent, portals restricted to
it become usable everywhere),
`AddLabel`/`DeleteLabel`, `SetPortal`/`RemovePortal` and the favourites (`AddFavorite(roomId, name, parentId = -1)`,
`AddFavoriteFolder(name, parentId = -1)`, `RenameFavorite`, `MoveFavorite(favId, parentId)`, which refuses moving a
row below itself, and `RemoveFavorite(favId, withChildren = false)`) are all undoable. `Group("name")` merges several operations into one undo step. `DeleteRoom` behaves like cMUD: links from
other rooms become unattached stubs (self-loop, no reverse, arrival none, untested); its notes and favourites go too.
`MergeRooms` moves them to the kept room. `SetProperty` (a `PropertyEdit`)
finds the property in `MapRecordProperties`, a table of getter/setter delegates for every public settable property of
every record type, so undo works without reflection in the trimmed app. A test compares the table with the record
types, so a new record property must be added there.

- **Bends** are stored as cMUD stores them: one `MetaTbl` row per link, whose id is the `MetaID` of both halves of a
  two-way link, with `HasData = 'Y'` and `DrawData` = int32 `0`, int32 byte length of the blob (`8 + 8n`), then the
  points as int32 X,Y pairs, written as ZeosLib-escaped TEXT (`MapMeta.EncodePoints`; the header is what the 2011 sample
  map has, the 2009 map's converted one-point rows have `0, 0` and still load). The points run from the `FromID` of the
  half that owns the row, the lower id of a pair (the 2011 map's one-way links with several bends run from their
  `FromID`). `MapExit.Bends` returns them in order from that exit's `FromID`, and the bend methods take indexes in that
  order, from either half. `StraightenLink` (or removing the last bend) sets `MetaID = -1` on both halves and deletes
  the row; `MakeOneWay` and `Unlink(bothHalves: false)` keep the bends on the remaining half, `Unlink` deletes the row.
- `MoveLinkEnd(exitId, atRoom, toRoom, side)` moves the end of a link at one room to another room (dragging a link's end
  in the map): kind, door, command, tested flag and bends stay; the reverse half of a two-way link moves with it
  (`FromID`/`DirType` or `ToID`/`DirToType`), so the pair stays consistent; the end attaches on `side`, or keeps its side
  when null; an unexplored stub of the new room on that side is removed, the zone-link flag follows the rooms' zones, and
  moving onto the room at the other end is refused.

## The map's `.ini` and `.zfg`

`MapPreferences` reads every key of the map's `.ini` (docs/formats/cmud-other-files.md §2 pairs each with its Map
Preferences label) and writes back only the keys an edit changed, keeping unknown ones. Besides the display, door and
connection options, azMUD uses `MaxSteps` (the Safe burst, above), `DoubleSpeed` (double-click walks,
`MapViewModel.WalkOnDoubleClick`), `DefDoor` (`%2` of door scripts, `PathOptions.DefaultDoorName`), `SendDoorDir` (the
door command in place of the move, `PathOptions.DoorCommandOnly`), `AutoConnect`/`AutoDiag` and azMUD's own
`AutoConnectKeypad` (Auto Connect: `RoomTracker.AutoConnect` links a room made in Map mode to its grid neighbours, the
four or eight compass ones, when neither has a link that way; with `ConnectStub` only to a neighbour with a stub back;
by default only for Keyboard Creation's rooms; never in Follow mode), `ShowOutput` (the App shows the room when moving
on the map offline), `RoomHint` (`RoomHintTemplate.Format`: `<name>`, `<id>`, `<vnum>`, `<x>`, `<y>`, `\n` and a caller's
@var/%func expansion; the map view's `MapViewModel.RoomHint`) and `LookCommand`/`MapSpeed`/`ParseMode`. Since October
2026 also: `PromptStepSafe`/`PromptStepSlow` (`MapWalker.WaitForPromptSafe`/`WaitForPromptSlow`: after a confirmed step
the next one goes on the prompt the host reports with `MapWalker.OnPrompt`, or after the Slow walking timeout without
one; Fast walks never wait), `BlankPrompt` (the App counts a blank line as that prompt), `WarnWalk` with azMUD's own
`WarnWalkSteps` (the App asks before a longer walk), `WalkRefresh` (`MapViewModel.HoldFollow` during Safe and Slow walks
when off), `ShowPath`, `ColorvNum`/`RealCol` (`MapRenderSettings.ColorRoomsWithoutRealVnum`: rooms without
`RoomFlags.RealVnum` are filled with `RealCol`) and `FontStyle` (bold and italic, `MapRenderSettings.FontBold`/`FontItalic`).
`DrawPaused` is read and kept; `TrackWindow` is the App's (a map panel on a shared map follows the active session). `MapService.PreferencesChanged` is raised whenever the preferences are
applied, so views redraw.

A walk's steps are confirmed as cMUD's Automatic step confirmation says (`TrackerOptions.StepConfirmation`, the
session's `MapperSettings.StepConfirmation`, key `walk.confirm`): while `RoomTracker.Speedwalking` (set by `MapWalker`
for Safe and Slow walks) and in Follow mode, `Name` recognises the step's room by its name (and vnum), `Description` by
the first line of its description (the name when either has none), and `None` ignores the MUD's rooms until `#OK`. As
with names, a room whose first line differs is still taken for the step (the map is trusted, `NameMismatch` reports it).

Links are drawn in their `ExitKindTbl` kind's look (`LinkVisual.Color`, `Style`, `InnerWidth`, `InnerColor`, and the door
marker's `Border` from `DoorColor`); the readings are INFERRED (docs/formats/cmud-map-dbm.md §6).

`CmudMapperConfigFile` reads cMUD's binary mapper configuration (`.zfg`): the version byte, seven int32 paragraph/line
numbers, the exit keyword and the prompt trigger pattern (uint16-length strings) and the PERL flag of the 2021
(version 214) layout, reporting blank files (the 2009 ones) and unknown layouts instead of guessing.

The reference tests (`ReferenceMapTests`, `CmudConfigFileTests`) load the user's 2021 map
(`testData/new-cmud/CMUD/Aardwolf/Aardwolf.dbm`, a snapshot of 12 October 2026: 11,553 rooms, 42,820 exits, 211 zones, 12
portals; cMUD left 11,554, 42,825 and 11; docs/formats/cmud-map-dbm.md §15) in about 0.6 s, check its invariants, follow
the MUD on it by GMCP room number, save an edited copy, and read its `.ini` and `.zfg`. `TestMaps.Reference` finds
`testData/` (the static, git-ignored snapshot of `references/`) in the checkout or, from a git worktree, in the main
checkout above it.

## Storage fidelity

- Columns are addressed **by name**, since column order differs between cMUD builds. Every known column is a typed
  property. Unknown columns are kept in `MapRecord.ExtraColumns` and written back. Tables this version does not know
  are left untouched: saves only `UPDATE`/`INSERT`/`DELETE` changed rows, in one transaction.
- **Text encoding:** cMUD 3 is a non-Unicode Delphi application. Every non-ASCII byte in both sample maps is
  **Windows-1252** (`Aur\xE9lie`), not UTF-8 as the format doc assumes. Values are decoded as UTF-8 when valid and as
  cp1252 otherwise. They are written as cp1252 (`MapTextEncoding.Ansi`, the default), or as UTF-8 for characters
  cp1252 cannot represent. The bytes are stored with TEXT storage class.
- **Booleans** keep each column's on-disk convention. `'Y'`/`'N'` is the default. The 2011 sample stores `KindTbl` and
  `ExitKindTbl.DrawDef` as integers, and those stay integers. **NULL** values stay NULL when a row is rewritten and the
  value did not change.
- **Blobs** (`MetaTbl.DrawData`, `IconTbl.Bitmap`) are decoded from ZeosLib's `%0` escaping and written back as
  escaped TEXT. `MapMeta.Points` gives the bend points, `MapExit.Bends` the bends of a link in its direction, and new
  bends are written in cMUD 3's layout (see *Editing*).
- **Ids** come from the `VersTbl` counters, which are bumped on allocation: next id = `max(counter, max(id)+1)`.
  `Modified` is refreshed on rewritten rows, and `DateAdded` is set on new rooms. The cached zone bounds (`MinX..MaxZ`)
  are recomputed for zones whose rooms or labels changed.
- **Favourites** (`FavTbl`): a row names a room (`ObjID`, `KindID 0`) or, with `ObjID -1`, is a folder (INFERRED: no
  sample has one; azMUD writes `KindID -1`, the column default, and recognises folders by `ObjID` alone). `ParentID` makes
  the tree, and a favourite room can hold others (`Discworld.dbm`). `MapDatabase.FavoriteTree()` lists them depth first,
  siblings by id; a missing parent or a parent loop puts a row at the top level. `FavoriteChildren(parentId)`,
  `FavoriteFor(roomId)` and `FavoritesFor(roomId)` look them up. Removing a favourite moves its children up to its
  parent (nothing else is lost; cMUD's behaviour is unknown) unless `withChildren` removes the branch.
- New rooms follow cMUD: `RefNum = fKey = ObjId` when there is no MUD vnum, with `StyleID -1`, `UserID -1` and
  `ServerID 0`. New zones get `DefSize 120` and `Multiplier 100`.
- `CmudMapStore.CreateFile`/`MapDatabase.CreateNew` + `SaveAs` write the cMUD 3.34 DDL and indexes, taken verbatim from
  the 2011 map, plus the seed rows cMUD puts in a new map: 10 `DirTbl` rows, the three link kinds, room kind 0, style 0,
  and `VersTbl` (VersNum 42). No zone is created until the first `AddZone`/`CreateZone`.
- `SaveAs` copies the source file first, so every table survives, and then applies the changes.
- Soft-deleted rooms (`Deleted='Y'`) are loaded, so they round-trip, but they are hidden from lookups, paths and
  rendering.

## AzMud.Mapper.UI

- `MapViewModel` is the bindable view state. It holds `Database`, `ZoneId`/`ShowZone`, `ZonePath` (the zone and its
  parents, for a breadcrumb), `Level`/`LevelUp`/`LevelDown`, `Scale` (pixels per map unit; 0.1 draws 12-pixel rooms),
  `Center`, `CurrentRoomId` (with `FollowCurrentRoom`, it switches zone and level and centres), the selection (rooms,
  links and labels), `HoverRoomId`, `PathRoomIds` (walk highlight), `Settings`,
  `ZoomAt`/`PanBy`/`ZoomToFit`/`ZoomToZone` (zone overview: every level fits)/`CenterOnRoom` and hit testing (rooms, room
  edges with their direction, links, labels). `Attach(tracker)` follows a tracker. `Locations` are the `#LOCATION`
  markers to draw (`MapLocationMarker(Name, RoomId, Color)`, `MapLocationMarker.FromRgb` for a Location setting's
  colour, default blue); `LocationsAt(roomId)` lists those on a room (for a tooltip).
- **Editing** (`MapViewModel.Editing.cs`): with an `Editor` (the map service's `MapEditor`, so scripts and the UI share
  one undo stack) and `EditMode` on, the view model edits the displayed zone, every operation one undo step:
  `CreateRoomAt` (snapped to the zone grid), `DragRoom` (the whole selection, rooms and labels, moves with a selected
  room; snapped), `MoveBy`, `LinkRooms`/`LinkRoomsAt` (directions from the edges under the drag's ends),
  `SetOneWay`/`SetTwoWay`, `SetDoor(DoorKind.None/Door/Locked)` and `SetDoorName` on both halves, `DeleteLink`,
  `AddLabel`/`SetLabelText` (empty deletes)/`MoveLabelTo`, `DeleteSelection`, `SetRoomColor`/`SetRoomKind` on several
  rooms, `MoveRoomsToZone`, `MoveToLevel` (rooms and labels to another level, which the view then shows),
  `AddBendAt` (in the segment nearest the point), `MoveBend`, `RemoveBend`, `StraightenLink`, `MoveLinkEndTo` (an end of
  the link onto a room: on the edge under the point, or keeping its side when dropped inside), `Undo`/`Redo`. Bends snap
  to half the zone grid (`SnapBend`: room centres and the grid lines between them, where every bend of the 2011 sample
  map sits). `SelectedBend` is the selected bend (Delete removes it instead of the selection), `HoverExitId` the link
  under the mouse, and `HitTestBend`/`HitTestLinkEnd` find the handles; `LinkVisualOf` is the drawn link of an exit,
  whose `Points[1..^1]` are exactly `Exit.Bends`. `Tool` is cMUD's drawing tool: `Select`, `AddRoom`, `AddLabel`.
  `Interaction` is the drag preview the renderer draws (moved rooms and labels, a link being drawn or reshaped, a
  selection box). `SnapToGrid` (the map's `Snap`, on by default) off makes `Snap`/`SnapBend` round to whole map units
  instead, and `DragSelect` (the map's `DragSelect`, on by default) off makes a drag on empty space in edit mode scroll the
  map instead of drawing a selection box.
- `MapView` is the control that draws the view model. It handles drag to pan, wheel/pinch/trackpad zoom, PageUp/PageDown
  for levels, Home to centre, hover tooltips, Cmd+Z / Shift+Cmd+Z (Ctrl+Z / Ctrl+Y) for undo and redo, and Escape. In
  edit mode, as in cMUD's map mode: drag a room to move it (or the selection; always a move, as in cMUD), drag a link stub
  to another room to link them (azMUD's own: Alt-drag from a room's edge, the outer band of the box, top = north, corners
  = diagonals, links in that direction where there is no stub), drag labels, drag on empty space for a
  rubber-band selection (Shift adds), click empty grid with the Room tool to add a room (or double-click with the Select
  tool), click with the Text tool to add a label, double-click a room or label to edit it, Delete to delete the
  selection. A selected link shows its handles (bends as circles, ends as squares; the hovered link shows its bends):
  double-click a link to add a bend (cMUD's Add Bend), drag a bend to move it (snapped), click one and press Delete to
  remove it, and drag an end onto another room to reconnect that end (dropped on empty space, nothing changes). Its events are `RoomClicked`, `WalkToRequested` (double-click outside edit mode), `RoomEditRequested` and
  `LabelEditRequested` (edit mode), `MapContextRequested` (right-click, with the room, link or label under the pointer
  and the map position, and `BendIndex` for a bend handle), `ZoneLinkActivated` and `RoomDragged`.
- **Colours** (`MapTheme`, `MapRenderSettings.FromPreferences(prefs, theme, useCmudColors)`): with a theme, the
  background, grid, labels, links, room borders, default room fill and level shadows follow the app theme
  (`MapTheme.Light`/`Dark`, or `FromResources` reading the App's `Map*Brush` resources). cMUD's colours win when the
  user chooses them (`useCmudColors`), when the map's `.ini` sets a background colour (the whole scheme is then the
  user's), for any other `.ini` colour that differs from cMUD's default, for zones with their own background colour
  (`ForZone`), and for label styles other than the map's default style 0. Without a theme, cMUD's colours are used.
- `ZoneGeometry` precomputes a zone's geometry per level, and `MapRenderer` draws only the visible items. When much of a
  large level (300+ rooms) is on screen it draws rooms and links from cached paths (one per colour, in map units, built
  once per geometry) under the view transform, batches arrowheads and door markers per frame, and skips link and room
  labels smaller than 6 pixels. `MapImageExporter.RenderZoneToPng` renders a zone without a window, through a
  `RenderTargetBitmap`: `RenderZoneToPng(db, zoneId, level, path, …, locations)`, or `RenderZoneToPng(view, path, scale,
  maxSize)` for what a map view shows (its zone, level, settings and theme colours, current room and location markers;
  not the selection, hover, path or edit handles): the whole level at the view's zoom (or `scale`), reduced to fit
  `maxSize` (4000) pixels.
- Performance (`tests/AzMud.Mapper.Tests/MapPerformanceTests`, headless Skia, 1200×900, drawing plus rasterising, on the
  largest zone of the 28.9k-room AardMap sample: 3,297 rooms, 6,671 links; means over 60–120 frames, p95 in brackets):
  panning the zone overview 8.6 ms (12.4; it was 33.4 ms before batching), panning at 100% 3.6 ms (9.5), at 300% 3.9 ms
  (7.4), a continuous zoom from the overview to 300% and back 13.6 ms (26.7), edit mode with a 20-room drag preview
  7.3 ms (10.1). The zone's geometry builds in about 35 ms (after each edit).
- Drawing follows cMUD:
  - Rooms are boxes at their centre coordinates, `DefSize` wide, filled with room colour, then kind colour, then
    `RoomCol`.
  - Links run between room edges, with MetaTbl bends (`MapExit.Bends` of the drawn half). Two-way pairs are drawn once
    (by the lower exit id). One-way links get an arrowhead.
  - Doors are square markers: white for doors, black for locked doors.
  - Up/down exits are triangles (in the room-border ink). Other exits are a solid dot at the lower right. Self-loops are
    small circles.
  - Unexplored, broken, cross-level and zone links are drawn as stubs. A zone-link stub carries the destination zone
    name, and overlapping labels are skipped.
  - DrawTbl labels use their StyleTbl font and colour. Room labels (`LabelDir`) use the short name.
  - Do Not Enter rooms get a red cross, and the level below is shaded (`FillBelow`). The current room gets the blue
    location marker (a thick outline and a dot), drawn last. Every other location marker on the level is a ring with a
    dot in its colour, centred on its room; several on one room, or one on the current room, become small rings in
    the room's corners (then in a row to its right). The grid is drawn when the map's ShowGrid is on (in edit mode too), selected links and labels are outlined, and selected links
    show their bend and end handles (in the selection colour; the selected bend filled).
