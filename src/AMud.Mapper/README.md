# AMud.Mapper

The aMUD mapper: cMUD 3 `.dbm` maps as the native format, the automapper/location tracker, pathfinding and speedwalks,
undoable map editing, and the script helpers behind cMUD's `%room*`, `%walk`, `#WALK`, `#TELEPORT`... functions.
`AMud.Mapper` has no UI dependency. The Avalonia control lives in `AMud.Mapper.UI` (see the end of this file).

Format references: `docs/formats/cmud-map-dbm.md`, `docs/reference/zmud-mapper.md`, `docs/reference/zscript-*.md`.

| Namespace | Main types |
|---|---|
| `AMud.Mapper.Model` | `MapDatabase` (all tables, indexes, id allocation, change events), `MapRoom`, `MapExit`, `MapZone`, `MapRoomKind`, `MapExitKind`, `MapLabel`, `MapMeta`, `MapNote`, `MapPortal`, `MapStyle`, `MapIcon`, `MapFavorite`, `MapDirectionRow`, `MapVersionInfo`, `MapDir`, `CmudColor`, `MapPreferences` |
| `AMud.Mapper.Storage` | `CmudMapStore` (load / incremental save / save-as / create), `MapBlob`, `MapTextEncoding` |
| `AMud.Mapper.Directions` | `DirectionTable`, `DirectionDefinition`, `Speedwalk` |
| `AMud.Mapper.Pathing` | `PathFinder`, `PathOptions`, `MapPath`, `PathStep` |
| `AMud.Mapper.Tracking` | `RoomTracker`, `RoomObservation`, `ObservedExit`, `RoomTagAccumulator`, `ExitParser`, `IRoomTextCapture`, `ParagraphRoomCapture` |
| `AMud.Mapper.Editing` | `MapEditor` (undo/redo), `IMapEdit` and the edit classes |
| `AMud.Mapper.Services` | `MapService`: implements `AMud.Core.Mapping.IMapService` (rooms with their `Vnum`, `NotifyMove` → bool, `CancelMove(all)`, `ConfirmMove`, `FindPathRooms` for walk highlighting) plus the script helpers |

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
map.OnGmcp(package, json);                            // "Room.Info" (IRE and Aardwolf shapes)
var tags = new RoomTagAccumulator();                  // MXP <RoomName>/<RoomDesc>/<RoomExit>/<RoomNum>, or #TAG
tags.Name(text); tags.Description(text); tags.Exits(text); tags.Vnum(text);
if (tags.Complete() is { } obs) map.OnRoomInfo(obs);  // call Complete() on the prompt
var capture = new ParagraphRoomCapture();             // plain-text MUDs (see "Text capture")
map.Tracker.Attach(capture);
capture.ProcessLine(line.Text, isPrompt);             // skip lines hidden by #NOMAP

// Script commands:
map.CancelMove(all: false);                           // #NODIR / #NODIR 1
map.ConfirmMove();                                    // #OK
map.CurrentRoomChanged += (_, roomKey) => ...;        // raise onRoomEnter etc.
map.Tracker.RoomCreated += (_, room) => ...;          // onRoomCreate
map.Save();                                           // writes only changed rows
```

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
| `%roomname`, `%roomdesc`, `%roomid`, `%roomnum`, `%roomcol`, `%roomcost`, `%roomkind`, `%roomzone`, `%roomnote`, `%roomflags`, `%roomint`, `%roomload`, `%roomcom`, `%roomcontents`, `%roomexit` | `GetRoomProperty(key, prop)` / `SetRoomProperty(key, prop, value)` with prop `name`, `desc`, `shortname`/`id`, `vnum`/`num`, `color` (TColor int, `$RRGGBB`, `#RRGGBB` or a colour name), `cost`, `kind` (+128 = Do Not Enter, zMUD legacy; `0` also clears it), `zone`, `note`, `roomflags`/`userstr`, `userint`, `load` (1 name, 2 desc, 4 exits, 8 real vnum), `script`/`com`, `contents`, `exits`. Also `x`, `y`, `z`, `key`, `zonename`, `kindname`, `hint`, `enabled`, `donotenter`, `flags`, `labeldir`. Unknown keys return null. Setters are undoable. |
| `%roomkey(vnum, zone)` | `RoomKey(vnum, zone)` (vnum regardless of room mode; zone -1/missing = any, 0 = current) |
| `%roommode` | `UseRoomKeys` |
| `%roomexit(room)` / `%roomexit(room, list)` | `RoomExits(key)` → `"n|e|s"` (speedwalk chars) / `SetRoomExits(key, list)` (adds stubs, drops unlisted stubs) |
| `%roomlink(room, dir[, value[, revdir]])` | `RoomLink(key, dir)` → dest (key/vnum), `-2` stub, `-1` none / `SetRoomLink(key, dir, value, revdir)`: `-1` delete, `-2` unknown stub, `-3` link to itself, else a two-way link |
| `%roomportal(room, name[, value])` | `RoomPortal(key, name)` → `"name|dest"` / `SetRoomPortal(key, name, destKey)` (one-way Other exit) |
| `%doorname(dir)`, `#DOOR dir [name]` | `DoorName(dir)`, `SetDoor(dir, name)` |
| `%walk(room[, zone])` | `Walk(room, zone)` → `.3n2e(enter portal)w` or null |
| `#WALK room [zone]`, double-click walk | `WalkPath(room, zone)` → `MapPath` (`Commands` to send, `Rooms` to highlight) |
| `%pathfrom([from], tokey)` | `PathFrom(fromKey, toKey)` |
| `%pathcompress`, `%pathexpand`, `%pathreverse` | `PathCompress`, `PathExpand`, `PathReverse` (also `Speedwalk.*`) |
| `%reversedir(dir[, full])` | `ReverseDir(dir, full)` |
| `#LMAP path {…}` | `RoomsAlongPath(path)` (room keys, current room first) |
| `#TELEPORT room [zone] [noclear]` | `Teleport(room, zone, clearQueue)` |
| `#MOVE dir` | `Move(dir)` |
| `#MAP dir` | `Move(dir)` plus the recorded path (path recording belongs to the script engine) |
| `#MAKEROOM dir [name] [desc]` | `MakeRoom("cmd|mapdir|returncmd" or dir, name, desc)` |
| `#NODIR [1]`, `#OK` | `CancelMove(all)`, `ConfirmMove()` (also on `IMapService`) |
| `%lastdir`, `%nextroom`, `%inwalk`-style queue state | `Tracker.NextPendingMove`, `Tracker.Queue`, `Tracker.PredictedRoomId` |
| `%portal(name[, room])`, `#PORTAL name [room]`, `#UNPORTAL` | `Portal(name)`, `SetPortal(name, key)`, `Editor.RemovePortal(name)` |
| `%portalenabled(name[, value])` | `PortalEnabled(name, value)` (returns the previous state) |
| `%numrooms`, `%numzones` | `NumRooms`, `NumZones` |
| `%zonename(num[, name])`, `%zonenum(name)`, `%zonevnum(i)`, `#ZONE name` | `ZoneName`, `SetZoneName`, `ZoneNum`, `ZoneVnum`, `SwitchZone` |
| `%mapquery(where)`, `#MAPQUERY` | `MapQuery(where)` → room keys (SQLite over `ObjectTbl`; pending changes are saved first) |
| `#LOCATION`, `:name` references | `SetLocation(name, key)`, `Locations` |

`%roomvnum`/`%mapvnum`/`%mapfilter` (index-based access over a filter) are not implemented yet: iterate
`Database.Rooms`/`MapQuery` instead.

## Behaviour notes

**Directions.** `MapDir` uses cMUD's stored codes: 0 n … 7 nw, 8 up, 9 down, 10 other, 11 none. (AMud.Core's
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

**Pathfinding** (Dijkstra; about 5–10 ms per query on the 28.9k-room sample):
- Entering a room costs its `Cost` (0 counts as 1). Do Not Enter (`Cost = 2147483647`) costs 2 billion, so it is only
  used when nothing else works. `PathOptions.DoNotEnterImpassable` makes it impassable except as the destination.
- A link's `Distance` adds to its cost. One-way links go forward only. Stubs and self-loops are never followed.
  Disabled rooms (`Enabled = 'N'`) are never entered.
- Door links (`ExitKindTbl.Flags` bit 0) first send the kind's script (`open %1`, `unlock %1;open %1`). `%1` is the
  link's door name (`Param`), otherwise the direction's long name ("open north", per the cMUD help).
  `PathOptions.SendDoorCommands` corresponds to cMUD `AutoDoor` (on) and `DoorCommandsInSpeedwalk` to `SaveDoorPath`
  (off). `AvoidLockedDoors` is optional.
- Portals (`PortalTbl`, enabled) can be used from any room, at a cost of `max(1, Cost)` plus the destination's entry
  cost. A portal whose `ZoneID > 0` is only offered from rooms in that zone (INFERRED). `RestrictToZone` gives
  `%walk(x,-1)`.

**Tracking** (`RoomTracker`):
- `NotifyMove` queues a move for a direction command (any command in the direction list), an exit command of the
  predicted room (`ExitTbl.Name`), a portal command, or the map-dir syntax `>cmd` / `>cmd>dir`. Each queued move predicts
  its destination from the previous one.
- `OnRoomInfo` pops the oldest move and identifies the room in this order:
  1. By **vnum** (`RefNum`; `IDName` equal to the vnum text as a fallback). Duplicate vnums are resolved by the expected
     room, then a zone whose name equals the observation's zone, then a neighbour of the previous room, then the
     previous room's zone.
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
  flag 1024 ("real vnum", INFERRED from the 2011 GMCP-mapped sample). An automapping step is one undo step.
- `SetCurrentRoom` (teleport) clears the queue. `CancelMove()` removes the **last** queued move, as `#NODIR` does.

**Text capture.** `ParagraphRoomCapture` follows cMUD's parser. Lines are grouped into paragraphs, which end at a prompt
or a blank line. A paragraph with an exit line (`TextCaptureOptions.ExitLine`, which matches `[Exits: …]`,
`Obvious exits: …`) is a room. By default the name is the paragraph's first line; set `NameLine` to a regex to choose
another line, and `VnumInName` to parse a vnum from it. The description is the lines between the name and the exit
line. Prompts are detected from `isPrompt` (GA/EOR), the `Prompt` regex, or cMUD's heuristic (more digits than
letters, `[text]`, `<text>`, punctuation-heavy lines). Rooms are only reported while a move is queued. Implement
`IRoomTextCapture` to plug in a MUD-specific parser.

**Editing** (`MapEditor`): `AddRoom`, `DeleteRoom`, `MoveRooms`/`MoveRoomTo`, `MoveRoomsToZone`, `LinkRooms`,
`AddStub`, `AddExit`, `Unlink`, `MakeOneWay`, `SetDoor`, `SetProperty(record, nameof(Prop), value)`, `SetRoomColor`,
`SetRoomKind`, `SetRoomNote`/`AddNote`, `AddZone`, `AddLabel`/`DeleteLabel` and `SetPortal`/`RemovePortal` are all
undoable. `Group("name")` merges several operations into one undo step. `DeleteRoom` behaves like cMUD: links from
other rooms become unattached stubs (self-loop, no reverse, arrival none, untested).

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
  escaped TEXT. `MapMeta.Points` gives the bend points.
- **Ids** come from the `VersTbl` counters, which are bumped on allocation: next id = `max(counter, max(id)+1)`.
  `Modified` is refreshed on rewritten rows, and `DateAdded` is set on new rooms. The cached zone bounds (`MinX..MaxZ`)
  are recomputed for zones whose rooms or labels changed.
- New rooms follow cMUD: `RefNum = fKey = ObjId` when there is no MUD vnum, with `StyleID -1`, `UserID -1` and
  `ServerID 0`. New zones get `DefSize 120` and `Multiplier 100`.
- `CmudMapStore.CreateFile`/`MapDatabase.CreateNew` + `SaveAs` write the cMUD 3.34 DDL and indexes, taken verbatim from
  the 2011 map, plus the seed rows cMUD puts in a new map: 10 `DirTbl` rows, the three link kinds, room kind 0, style 0,
  and `VersTbl` (VersNum 42). No zone is created until the first `AddZone`/`CreateZone`.
- `SaveAs` copies the source file first, so every table survives, and then applies the changes.
- Soft-deleted rooms (`Deleted='Y'`) are loaded, so they round-trip, but they are hidden from lookups, paths and
  rendering.

## AMud.Mapper.UI

- `MapViewModel` is the bindable view state. It holds `Database`, `ZoneId`/`ShowZone`, `Level`/`LevelUp`/`LevelDown`,
  `Scale` (pixels per map unit; 0.1 draws 12-pixel rooms), `Center`, `CurrentRoomId` (with `FollowCurrentRoom`, it
  switches zone and level and centres), selection, `HoverRoomId`, `PathRoomIds` (walk highlight), `Settings`,
  `ZoomAt`/`PanBy`/`ZoomToFit`/`CenterOnRoom` and hit testing. `Attach(tracker)` follows a tracker.
- `MapView` is the control that draws the view model. It handles drag to pan, wheel/pinch/trackpad zoom, PageUp/PageDown
  for levels, Home to centre, and hover tooltips. Its events are `RoomClicked`, `WalkToRequested` (double-click),
  `MapContextRequested` (right-click, with the room or empty map position), `ZoneLinkActivated` and `RoomDragged` (when
  `AllowRoomDrag` is set; the event carries a grid-snapped position to apply through `MapEditor.MoveRoomTo`).
- `MapRenderSettings.FromPreferences(MapPreferences.ForMap(path))` uses the user's cMUD colours and options.
- `ZoneGeometry` precomputes a zone's geometry per level, and `MapRenderer` draws only the visible items.
  `MapImageExporter.RenderZoneToPng` renders a zone without a window, through a `RenderTargetBitmap`.
- Drawing follows cMUD:
  - Rooms are boxes at their centre coordinates, `DefSize` wide, filled with room colour, then kind colour, then
    `RoomCol`.
  - Links run between room edges, with MetaTbl bends. Two-way pairs are drawn once. One-way links get an arrowhead.
  - Doors are square markers: white for doors, black for locked doors.
  - Up/down exits are triangles. Other exits are a solid dot at the lower right. Self-loops are small circles.
  - Unexplored, broken, cross-level and zone links are drawn as stubs. A zone-link stub carries the destination zone
    name, and overlapping labels are skipped.
  - DrawTbl labels use their StyleTbl font and colour. Room labels (`LabelDir`) use the short name.
  - Do Not Enter rooms get a red cross, and the level below is shaded (`FillBelow`). The current room gets the blue
    location marker.
