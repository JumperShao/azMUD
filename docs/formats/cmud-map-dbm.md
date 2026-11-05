# cMUD 3 map database (`*.dbm`)

Status: reverse-engineered, mainly from `references/AardMap.dbm`. That file is an Aardwolf map written by cMUD 3.1x in 2009, and it contains data converted from older zMUD-era maps, so it covers both "native" and "converted" rows. 28,882 rooms, 87,011 exits, 258 zones.

Confirming sources:

- The COM type library inside `cMUD.exe` 3.34 (map direction enum, and the room/link object property names).
- The cMUD 3.34 offline help ("Map Object Properties", "Using Zones", "New Mapper", "Room Scripts").
- The cMUD version history.

`references/aardwolf/AardMap.dbm` differs from `references/AardMap.dbm` only in the SQLite file-change counter (byte 28). The two files are the same map.

A second sample, `references/Aardwolf.dbm`, was used to cross-check the findings. It is an Aardwolf map created in May 2011 by a later cMUD 3.x (SQLite 3.7.0), probably with GMCP-driven mapping: 7,875 rooms, 29,346 exits, 170 zones, and no descriptions. Every structural finding below holds in both files. Numbers quoted are from `AardMap.dbm` unless a row says otherwise.

A third sample, the user's own 2021 map (`references/new-cmud/CMUD/Aardwolf/Aardwolf.dbm`, cMUD 3.34, January to April 2021), is the richest: 11,554 rooms with the MUD's real room numbers, 42,825 exits, 211 zones, 67 room kinds and 11 portals, mapped through GMCP by the user's own scripts, with the session package, the map `.ini`, the `.zfg` and the layouts next to it. §15 describes what it adds; the sections below say where it confirms or corrects them.

Labels used: **VERIFIED** = observed consistently in the data and/or documented. **INFERRED** = most consistent reading. **UNVERIFIED** = open question.

Where this file sits in cMUD's history:

- Before cMUD 3.01 (21-Nov-2008), zMUD and cMUD 1.x/2.x maps were Microsoft Jet/ADO databases (`*.mdb`; the `.dbm` name was also used). See §12.
- cMUD 3.01+: "New mapper uses SQLITE 3.x database (*.dbm) instead of Microsoft MDAC/ADO database (*.mdb)" (version history).
- The map file is referenced from the session package by a map object (`settings.kind=0` with `<opt><mapdb>AardMap.dbm</mapdb></opt>`; see `cmud-package-pkg.md` §4.1).

---

## 1. Storage conventions (all tables)

cMUD 3 accesses the map through the ZeosLib database components (help, `#SQLDB`: "CMUD uses the open-source ZeosLib database components"). They impose these conventions:

| Type | On-disk representation | Status |
|---|---|---|
| `BOOLEAN` | TEXT `'Y'` / `'N'` | VERIFIED (`typeof(Tested)='text'`) |
| `TIMESTAMP` | TEXT `'YYYY-MM-DD HH:MM:SS'` (local time) | VERIFIED |
| `BLOB` | Stored as TEXT with NUL bytes escaped as `%0`. Probably ZeosLib's escaping, where `%` becomes `%%`. | VERIFIED for `%0`; `%%` UNVERIFIED |
| Colours | Delphi `TColor` integers, **BGR** (`0x00BBGGRR`). `536870911` = `0x1FFFFFFF` = `clNone`, meaning "no colour / use default". | VERIFIED (e.g. `255` = red, `65535` = yellow, `16711680` = blue, `12632256` = silver) |
| System colours | Negative values `0xFF0000nn` = Windows system colour `nn` (e.g. `-16777196` = COLOR_BTNHIGHLIGHT). Seen in `*.ini`. | VERIFIED (Delphi convention) |
| Text | UTF-8. Multi-line text uses CRLF. | VERIFIED |
| Id allocation | `VersTbl` holds the **next free id** for every table (§10). New rows must use and bump those counters. | VERIFIED (`VersTbl.ObjID=45629` = `max(ObjId)+1`, and likewise for every table) |
| Column order | Differs between cMUD builds. Always address columns **by name**. | VERIFIED (a CMUD 3.34-created map has a different column order) |

Page size in the sample is 8192, encoding UTF-8, `user_version` 0.

---

## 2. Coordinate system

| Property | Value | Evidence |
|---|---|---|
| Units | Abstract map units. The default room box is **120 x 120** (`ZoneTbl.DefSize`/`DefSizeY` = 120, grid increment 120). Adjacent rooms are normally **240** apart: one room plus one empty cell. | VERIFIED: 19,314 of 20,314 north exits in the same zone have ΔY = -240, ΔX = 0 |
| X axis | Increases to the **east** | VERIFIED: east exits have mean ΔX = +229.8, ΔY ≈ 0 |
| Y axis | Increases to the **south** (screen coordinates) | VERIFIED: north exits have ΔY = -240; `DirTbl` north has `Dy=-200` |
| X, Y reference point | Room **centre** (INFERRED: 26,086 rooms sit exactly on the 120 grid, and the rest at ±60 offsets) | INFERRED |
| Z | Integer **level** number. `up` = Z+1, `down` = Z-1. Z values range from about -10 to +10. | VERIFIED: 1,244 of 1,792 same-zone "up" exits have ΔZ=+1 and ΔX=ΔY=0; 1,379 "down" exits have ΔZ=-1 |
| Per-zone space | Every zone has its own coordinate space. Rooms of different zones are never drawn together. Aardwolf's converted zones use one shared, roughly continuous space, but no importer may rely on that. | VERIFIED (help, "Using Zones") |
| Room size | `ObjectTbl.Dx`/`Dy` = explicit room box size. `0` = use the zone's `DefSize`/`DefSizeY`. | INFERRED (all rooms have 0; the zone default is 120) |

Converting to a unit grid: `gx = round(X / 240)`, `gy = round(Y / 240)` (+gy = south), `gz = Z`. Some rooms are placed off-grid (ΔY = -480, -720 and so on for stretched links), so keep the raw coordinates.

---

## 3. Direction codes (`ExitTbl.DirType`, `ExitTbl.DirToType`, `ObjectTbl.LabelDir`, package `kind=8.subkind`)

VERIFIED by three independent sources: the COM enum `cDirN..cDirNone` in cMUD 3.34, `DirTbl` (`DirType = DirId - 1`), and the coordinate deltas measured on 87k exits.

| Code | Direction | DirTbl row (DirId / DirName / DirRef char / RevId / Dx, Dy, Dz) | Measured mean ΔX, ΔY, ΔZ (same-zone exits) |
|---|---|---|---|
| 0 | north | 1 / north / `n` (110) / 5 / 0, -200, 0 | -1, **-227**, 0 (n=20,314) |
| 1 | northeast | 2 / ne / `j` (106) / 6 / 200, -200, 0 | +63, -572, 0 (n=38; Aardwolf has almost no diagonals) |
| 2 | east | 3 / east / `e` (101) / 7 / 200, 0, 0 | **+230**, 0, 0 (n=20,182) |
| 3 | southeast | 4 / se / `l` (108) / 8 / 200, 200, 0 | +624, +19, 0 (n=25) |
| 4 | south | 5 / south / `s` (115) / 1 / 0, 200, 0 | 0, **+231**, 0 (n=20,022) |
| 5 | southwest | 6 / sw / `k` (107) / 2 / -200, 200, 0 | -62, +485, 0 (n=25) |
| 6 | west | 7 / west / `w` (119) / 3 / -200, 0, 0 | **-230**, +1, 0 (n=20,186) |
| 7 | northwest | 8 / nw / `h` (104) / 4 / -200, -200, 0 | -530, -95, 0 (n=29) |
| 8 | up | 9 / up / `u` (117) / 10 / 0, 0, 100 | 0, 0, **+0.78** (mostly ΔZ=+1) |
| 9 | down | 10 / down / `d` (100) / 9 / 0, 0, -100 | 0, 0, **-0.74** (mostly ΔZ=-1) |
| 10 | **other** (non-standard exit; the command is in `ExitTbl.Name`) | (no DirTbl row) | e.g. `enter portal`, `climb tree`, `say help`, `board airship` |
| 11 | **none** (no direction; not drawn; as DirToType: "no reverse / unknown") | (no DirTbl row) | |
| -1 | invalid / unset (7 legacy rows, all with a `Name`) | | treat as "other" |

Notes:

- `DirTbl.DirRef` is the ASCII code of the direction's **speedwalk character**. The stock English Directions package uses `h`=nw, `j`=ne, `k`=sw, `l`=se. `RevId` is the `DirId` of the reverse direction. `Dx/Dy/Dz` are unit direction vectors scaled by 200 (±100 for Z). Their exact use in cMUD, possibly as the stub/label offset in percent of the room size, is UNVERIFIED. Use only their signs.
- `ObjectTbl.LabelDir` uses the same codes for where the room's label is drawn. `11` (none) = no label: 28,881 rooms. One room has `0` (label above).
- A third-party converter (github.com/llamabyrg/wot_map_converter) writes 11 for "other" exits. The cMUD COM enum (`cDirOther=10`, `cDirNone=11`) and this map (475 of the 489 exits with a `Name` command have DirType 10; the rest are standard directions with a command override, plus 7 rows with DirType -1; no exit has DirType 11 and a `Name`) show that **10 = other** is what cMUD writes. When reading, treat both 10 and 11 with a non-empty `Name` as "other".

---

## 4. `ObjectTbl`: rooms

```sql
CREATE TABLE ObjectTbl ([ObjId] INTEGER PRIMARY KEY,[Name] VARCHAR(255),[IDName] VARCHAR(255),
 [Hint] VARCHAR(255),[Desc] TEXT,[KindID] INTEGER DEFAULT 0,[IconID] INTEGER DEFAULT -1,
 [RefNum] INTEGER DEFAULT 0,[fKey] INTEGER DEFAULT 0,[X] INTEGER DEFAULT 0,[Y] INTEGER DEFAULT 0,
 [Z] INTEGER DEFAULT 0,[Dx] INTEGER DEFAULT 0,[Dy] INTEGER DEFAULT 0,[ExitX] INTEGER DEFAULT 0,
 [ExitY] INTEGER DEFAULT 0,[ExitZ] INTEGER DEFAULT 0,[Cost] INTEGER DEFAULT 0,
 [Color] INTEGER DEFAULT 536870911,[MetaID] INTEGER DEFAULT -1,[StyleID] INTEGER DEFAULT 0,
 [LabelDir] INTEGER DEFAULT 11,[Enabled] BOOLEAN DEFAULT TRUE,[Script] TEXT,[Param] VARCHAR(80),
 [UserStr] VARCHAR(255),[UserInt] INTEGER DEFAULT 0,[Content] TEXT,[Flags] INTEGER DEFAULT 0,
 [Deleted] BOOLEAN DEFAULT FALSE,[UserID] INTEGER DEFAULT 0,[Modified] TIMESTAMP,
 [DateAdded] TIMESTAMP,[ServerID] INTEGER DEFAULT -1,[ZoneID] INTEGER DEFAULT 1);
```

| Column | Meaning | Status / evidence |
|---|---|---|
| `ObjId` | **Room key**: the absolute, unique room id. Scripts call it the "room key" (`%roomkey`, `#TELEPORT key`), and package location objects store it. | VERIFIED |
| `Name` | Room name (short description) as captured from the MUD | VERIFIED |
| `IDName` | **Short Name** (help, "Other page": "the Short Name is used to display the room label ... It also can be used to identify the room with many script commands and functions"). Also called ShortID. Aardwolf uses it for area-entrance rooms. | VERIFIED |
| `Hint` | Tooltip/hint text (1 real value: `enter well`; 12 whitespace-only) | INFERRED |
| `Desc` | Room description, multi-line CRLF, as captured, often with leading indentation. It may include the exits line (Aardwolf `[Exits: ...]`). | VERIFIED |
| `KindID` | Room kind → `KindTbl` (room type: colour/icon/style). All rows are 0 (`Room`) in `AardMap.dbm`. In the 2021 map it is the GMCP terrain: the user's `onRoomInfo` event runs `%roomkind($RoomKey, %ismember($RoomInfo.terrain, @MapData.RoomKind))`, so kind *n* is the *n*-th terrain name (§15). | VERIFIED |
| `IconID` | → `IconTbl` (`-1` = none) | VERIFIED |
| `RefNum` | **VNUM**: the MUD's room number, or a user-assigned number. The help says it should be unique within a zone. Not globally unique (the same vnum appears in several zones). 30 (zone, vnum) duplicates exist in the sample. In rooms added in 2009 `RefNum = ObjId` (auto-assigned). In the 2021 map every room with flag 1024 (§4.1) holds the MUD's own number, unique across the whole map. | VERIFIED |
| `fKey` | Legacy key. In converted zMUD-era rooms it usually equals `RefNum`. In newer rooms it is 0 or `ObjId`. Probably the old zMUD per-zone room key. Do not rely on it. | UNVERIFIED |
| `X`,`Y`,`Z` | Position (§2) | VERIFIED |
| `Dx`,`Dy` | Room box size override (0 = zone default) | INFERRED |
| `ExitX/Y/Z` | Always 0. Probably the offset of the "other exit" dot. | UNVERIFIED |
| `Cost` | Speedwalk cost to **enter** the room. `0`/`1` = normal. **`2147483647` = "Do Not Enter"** (help: "The Do Not Enter flag causes the walk algorithm to treat the cost as 2 billion"). 9 rooms have it. | VERIFIED |
| `Color` | Room fill colour (TColor BGR; `536870911` = default/none). 500 rooms coloured, e.g. `8421504` gray, `16777088` light cyan, `255` red. | VERIFIED |
| `MetaID` | → `MetaTbl` (extra drawing data). All `-1`. | VERIFIED |
| `StyleID` | → `StyleTbl` (label font/colour). `0` = the "Default" style. `-1` in rooms created by newer code. | VERIFIED |
| `LabelDir` | Label position, direction code (§3). `11` = no label. | VERIFIED |
| `Enabled` | `'Y'`/`'N'`. All `Y`. | VERIFIED |
| `Script` | **Legacy room script** (zMUD / cMUD 2). In cMUD 3 room scripts moved into the session package as a class folder per room inside the map object, run as OnEnable (help, "New Mapper"). Format: see §4.2. | VERIFIED |
| `Param` | Empty in the older samples. A CMUD 3.34 map uses it for room border settings (`LineCol=255\|W=2`); see §14.5. | partly VERIFIED |
| `UserStr`, `UserInt` | User-defined values. `UserInt` is `%roomint` (version history: "Added %roomint function to set/retrieve the UserInt field of a room"). `UserStr` is `%roomflags`: the 2021 map's six values (`ImmortalHomes`, `NoPortal(home)` ×4, `NoPort(run 3n)`) are what the user's `port` alias tests with `%pos("NoPortal", %roomFlags())`. | VERIFIED |
| `Content` | "Contents" page: the room's cross-links to Database module records, as a string list such as `2sa\|6sa`. Empty strings or NULL here. See §14. | VERIFIED |
| `Flags` | Room flag bits (§4.1) | partly INFERRED |
| `Deleted` | Soft-delete flag `'Y'`/`'N'`. All `N`. **Importers must skip `Deleted='Y'` rows.** | INFERRED from the name and index (`IObjectTbl_Deleted`) |
| `UserID` | 0 or -1 (the multi-user mapping owner?). Ignore. | UNVERIFIED |
| `Modified`, `DateAdded` | Timestamps | VERIFIED |
| `ServerID` | `-1` or `0` (the zMapper shared-server sync id?). Ignore. | UNVERIFIED |
| `ZoneID` | → `ZoneTbl.ZoneId`. 2 orphan rooms reference no zone. | VERIFIED |

Example rows:

```
ObjId Name                 RefNum ZoneID X     Y     Z Cost Color     Flags KindID StyleID LabelDir
3156  Traveller's Crescent 142    48     19080 30600 0 1    536870911 0     0      0       11
3157  Traveller's Crescent 143    48     19080 30840 0 1    536870911 0     0      0       11   (240 units south of 3156)
```

### 4.1 Room `Flags` bits

Values present: `0` (19,220), `8` (9,275), `16` (153), `32` (15), `24`, `40`, `56` (213).

| Bit | Observation | Interpretation |
|---|---|---|
| 8 | 9,222 of 9,275 rooms with only bit 8 set have an **empty description** | "Reload description" (help: "The Reload flags ... tell the mapper whether to reload part of the room information the next time the room is entered"). INFERRED |
| 16, 32 | `56` (8+16+32): 199 of 213 rooms have an empty name **and** an empty description | the other two reload flags (name and exits; which bit is which is UNVERIFIED, see below) |
| 1024 | `Aardwolf.dbm` (2011): 7,871 of 7,875 rooms have `1032` = 1024+8. The 2021 map: 11,541 of 11,554 rooms (`1024`, `1032`, `1036`), whose `RefNum`s are all distinct Aardwolf room numbers; the 13 rooms without it have `RefNum = ObjId` (11, auto-numbered), `0` (1) or a stale number (a leftover "Delete Me" room). | **"Real vNum"**: the room number came from the MUD. VERIFIED: Map Preferences › Appearance has "Color rooms without Real vNum" with a colour (`.ini` `ColorvNum`, `RealCol`), and the data splits exactly along the bit. |
| 4 | A map the user saved from cMUD in October 2026 with one room of each flag (`references/custom/Aardwolf.dbm`): its "Force Entry Sample" room has `Flags = 4`. The 2021 map: 413 rooms (`1036` = 1024+8+4), 381 of kind 2 (`field`) and 32 of kind 0: the user's GMCP script set `%roomkind(room, 66)` (`inside`) and `64` (`shop`), which cMUD read as Force Entry + kind 2 and + kind 0. | **"Force entry into this room"** (Room Properties › Other). VERIFIED |
| 512 | The same October 2026 sample: its "Speedwalk Pause Test" room has `Flags = 512`; no other map has it. | **"Pause when speedwalking"** (Room Properties › Other; `%walkactive`: a walk pauses in the room). VERIFIED |
| 2 | `Dune.dbm` only: three rooms (`2`, `10`, `18`), consecutive new rooms created within four seconds (2020-03-07) | Unknown (one of the options below?). UNVERIFIED |
| others | not present | "Force Entry", and "Room Name matches beginning/end of line" overrides (help, "Other page"). Bit positions UNVERIFIED |

`Dune.dbm` (cMUD 3.34) adds data points for 16 and 32. Its 3,342 rooms with `24` (8+16) include no empty name, while 10 of its 32 rooms with `40` (8+32) have one; and rooms with bit 16 have more unexplored stubs (8.3% of the exits of `24` rooms against 3.0% of `8` rooms; in `AardMap.dbm` 4.5% for `16` against 0.2% for `8`). Both point, weakly, to **16 = exits** and **32 = name**. azMUD uses 8 = description, 16 = exits, 32 = name (`RoomFlags.ReloadDescription`/`ReloadExits`/`ReloadName`), 4 = Force Entry and 512 = Pause when speedwalking (both verified; azMUD used 64 for Force Entry before, which no map has). Other bits are kept as they are. "Do Not Enter" is the cost, not a bit (the same sample's Do Not Enter room has `Flags = 0`, `Cost = 2147483647`).

"Do Not Enter" is **not** a flag. It is `Cost = 2147483647` (the version history: "Fixed Do Not Enter ... to set the Cost value"). In zMUD it was bit 128 of the room kind: the `%roomkind` help says "Add 128 to set Do Not Enter flag".

At the script level, `%roomload(vnum,value)` exposes the reload flags as **1 = name, 2 = description, 4 = exit info** (help). The three stored bits 8/16/32 are very probably those values shifted left by 3. If so, a straight shift gives 8 = name, 16 = description, 32 = exits. The data points the other way, because rooms with only bit 8 set have empty descriptions. The exact mapping is therefore **UNVERIFIED**. `%roomflags` is a different thing: a free-form user **string**, probably stored in `UserStr` (UNVERIFIED).

### 4.2 Legacy room/zone `Script` encoding

Two encodings appear:

1. **zMUD-converted form** (12,837 rooms): a sequence of `EventName` + `0x1E` + `script`, entries separated by `0x1D`. Examples:
   - `41 6C 6C 1E` = `All` event, empty script.
   - `All\x1E#nodir\x1DWalk\x1E#nodir` = event `All` → `#nodir`, event `Walk` → `#nodir` (room "Only clan leaders can enter that room.").
   - Zones: `All\x1E\x1DExplore\x1E` (193 zones).
   - `All` = run on any entry, `Walk` = run while speedwalking through, `Explore` = run while mapping. These event names follow the zMUD room-script modes (INFERRED).
2. **String-list/record form** (1 zone): `Explore|All="#T+ ""Insanitaria"""`. This is a cMUD record `key=value|...` with CSV-style doubled quotes. azMUD reads a separator-free value as this form when every `|` part is `All`, `Walk` or `Explore`, bare or with `=value` (so `Explore|All=...` gives `All` = `#T+ "Insanitaria"`), and as a plain `All` script otherwise.
3. **A bare event name**: two `AardMap.dbm` rooms (16252, 16253) have `Script = 'All'`, an `All` entry with no body.

cMUD 3 moves these scripts into the package when it opens the map. An importer should treat non-empty `Script` values (other than bare `All`/`Explore` with empty bodies) as room OnEnable scripts.

---

## 5. `ExitTbl`: exits (links)

```sql
CREATE TABLE ExitTbl ([ExitId] INTEGER PRIMARY KEY,[ExitIdTo] INTEGER DEFAULT -1,
 [FromID] INTEGER DEFAULT -1,[ToID] INTEGER DEFAULT -1,[ExitKindID] INTEGER DEFAULT 0,
 [Name] VARCHAR(80),[Param] VARCHAR(80),[Label] VARCHAR(80),[X0] INTEGER DEFAULT 0,
 [Y0] INTEGER DEFAULT 0,[Z0] INTEGER DEFAULT 0,[X1] INTEGER DEFAULT 0,[Y1] INTEGER DEFAULT 0,
 [Z1] INTEGER DEFAULT 0,[Distance] INTEGER DEFAULT 0,[Script] TEXT,[Color] INTEGER DEFAULT 536870911,
 [MetaID] INTEGER DEFAULT -1,[DrawRev] BOOLEAN DEFAULT FALSE,[DirType] INTEGER DEFAULT 0,
 [DirToType] INTEGER DEFAULT 0,[Tested] BOOLEAN DEFAULT TRUE,[Flags] INTEGER DEFAULT 0,
 [UserID] INTEGER DEFAULT 0,[Modified] TIMESTAMP);
```

**One row per direction per room.** A two-way link is two rows, one owned by each room, and each points at the other through `ExitIdTo`.

| Column | Meaning | Status |
|---|---|---|
| `ExitId` | Exit id | VERIFIED |
| `ExitIdTo` | `ExitId` of the **reverse half** (the exit in `ToID` that leads back to `FromID`). `-1` = one-way. 84,391 exits are paired; 84,270 of those form consistent pairs (A.ExitIdTo=B, B.ExitIdTo=A, endpoints swapped); 17 are inconsistent and 104 point to missing rows. | VERIFIED |
| `FromID`, `ToID` | Source and destination `ObjectTbl.ObjId`. 6 exits reference missing rooms (`ToID=0` etc.). Importers must tolerate this. | VERIFIED |
| `ExitKindID` | → `ExitKindTbl`: `0` normal, `1` door (4,418), `2` locked door (61) | VERIFIED |
| `Name` | **Movement command**. For non-standard exits it holds the command ("Other Com": `enter portal`, `climb tree`, `say help`). The help says a non-empty value "overrides the normal movement command for the room no matter what link direction is selected". Normally empty for standard directions. A standard-direction exit may still carry a `Name`: it is drawn in its direction but traversed with the command. `Aardwolf.dbm` has DirType 0 `enter gate`, DirType 4 `climb rungs`, DirType 8 `enter bucket`. The value may contain several commands separated by `;` (`sleep bed;wake`). | VERIFIED |
| `Param` | **Door name** used by the door command (`door`, `gate`, `pillar`; `nopass` in the 2021 map). It replaces `%2` in `ExitKindTbl.Script` (`%1` is the direction), e.g. `open %2` → `open gate`; if empty, `%2` is the map's default door name (`DefDoor`). | VERIFIED (§6) |
| `Label` | Link label text for "broken" links (help: "Link Label ... turn off the Draw Link option ... a short line stub will be drawn ... and the label"). 1 sample: `Watchman Clan Maze`. | VERIFIED |
| `X0,Y0,Z0,X1,Y1,Z1` | Always 0 except in one row. Probably explicit endpoint offsets. | UNVERIFIED |
| `Distance` | Always 0. Probably an extra speedwalk cost for the link. | UNVERIFIED |
| `Script` | Always NULL/empty. A per-link script. | UNVERIFIED |
| `Color` | Always default. A third-party writer reports that cMUD ignores it and draws the link in the ExitKind colour. | UNVERIFIED |
| `MetaID` | → `MetaTbl` **bend points** of the link. Both halves of a pair share the same MetaID (exits 7033/7034 → Meta 1). `-1` or NULL = straight line. `0` also appears (2,708 rows) and means none. | VERIFIED |
| `DrawRev` | Always `N`. Probably "draw this link from the reverse end". | UNVERIFIED |
| `DirType` | Direction of this exit **leaving `FromID`** (§3). This is where the link is drawn on the source room and, unless `Name` is set, the command that speedwalking sends. | VERIFIED |
| `DirToType` | Direction at which the link **arrives at `ToID`**, i.e. the side of the destination room the line attaches to. For paired exits it equals the partner's `DirType` (only 1 mismatch in 84k). `11` = none (typical for one-way and "other" exits). | VERIFIED |
| `Tested` | `'Y'` = the link was verified by actually walking it. `'N'` = inferred, e.g. created from an exits line or by the auto-linker. Help / version history 3.01: "Added Tested checkbox to Link page ... to help better determine what links are testing and which are not". `ShowTested` in the mapper ini toggles its display. 55,235 Y, 31,776 N. | VERIFIED meaning |
| `Flags` | Link flag bits (§5.2) | partly INFERRED |
| `UserID`, `Modified` | as for rooms | |

### 5.1 Pairing, one-way links, zone links

- **Two-way link**: A→B with `ExitIdTo` = the id of B→A, and B→A with `ExitIdTo` = the id of A→B. The two halves may have different kinds or doors. Help: "doors can be one sided (select Door on one end of the link, but deselect it on the other end)".
- **One-way link**: `ExitIdTo=-1`. `DirToType` is usually `11`. If it is a real direction, it is only used to draw the arrow end at the destination. 2,620 one-way exits.
- **Zone links**: an exit whose `FromID` and `ToID` are in different zones. There is no special table. 1,978 cross-zone exits; 1,616 of them are paired. Help: "By default, zone links are displayed as broken, labeled links, with the name of the destination zone as the link label". Double-clicking one opens the destination zone.
- **Self-loops** (`FromID=ToID`): 1,175. Most are `Tested='N'`, unpaired, `DirToType=11`. These are placeholder or unexplored exits (maze "stays in room" exits, or exit stubs whose destination is unknown). Help: "Deleting a room ... will cause all links to become unattached stubs." Represent them as stubs in the importer. INFERRED. The scripting API has matching sentinels: `%roomlink(vnum,dir,value)` takes `value=-1` to delete a link, `-2` for an "unknown link" (a stub), and `-3` for "a link back to the same room" (help). An importer should expect all three states.

Example pair (rooms 3156 and 3157, 240 apart vertically, with one bend):

```
ExitId ExitIdTo FromID ToID ExitKindID DirType DirToType Tested Flags MetaID
7033   7034     3156   3157 0          4(s)    0(n)      Y      1     1
7034   7033     3157   3156 0          0(n)    4(s)      Y      1     1
```

Example locked door: `18464 ↔ 18465` (rooms 8501/8502), `ExitKindID=2`, `DirType` 0/4.

### 5.2 Exit `Flags` bits

| Flags | Count | Cross-zone | Self-loop | "Far" (\|ΔX\|+\|ΔY\| > 480) |
|---|---|---|---|---|
| 0 | 291 | 116 | 58 | 116 |
| 1 | 85,991 | 1,178 | 1,110 | 2,810 |
| 2 | 17 | 12 | 0 | 15 |
| 3 | 704 | 672 | 5 | 684 |

- **bit0 (1)**: set on 98.8% of exits and cleared mostly on self-loops and far or cross-zone links. It matches the **"Draw Link"** option (default on; turning it off draws a stub plus label). INFERRED.
- **bit1 (2)**: set almost only on cross-zone and far links. In `Aardwolf.dbm`, 1,139 of the 1,149 exits with `Flags=3` cross zones. It probably marks a link drawn as a **stub / zone link** (the COM `cMUDLink` object has an `IsStub` property). INFERRED.
- One-way status is **not** a flag. It is `ExitIdTo=-1`. The COM `Oneway` property is derived.
- Door and locked door are **not** exit flags. They are `ExitKindID` (and `ExitKindTbl.Flags`).

---

## 6. `ExitKindTbl`: link kinds

| ExitKindId | Name | Script | Flags | FillColor | DoorColor | Color |
|---|---|---|---|---|---|---|
| 0 | Normal Exit | | 0 | default | default | default |
| 1 | Door | `open %1` | **1** | 16777215 (white) | default | default |
| 2 | Locked Door | `unlock %1;open %1` | **3** | 0 (black) | default | default |

- `Flags`: bit0 = door, bit1 = locked (INFERRED from the rows: door=1, locked door=1|2).
- `Script`: command(s) sent before traversing a link of this kind while speedwalking. **`%1` = the direction of the door, `%2` = the door name** (the exit's `Param`), and when the exit has no name `%2` is the map's default door name (`.ini` `DefDoor`, `door`). VERIFIED: Map Preferences › Strings and Doors says "The door string is sent to open doors during walking. Use %1 for the direction of the door, and %2 for the door name" and "Default door name if %2 is not defined"; the help: "By default, the open door command just uses the direction of the door ... use the %2 parameter in the Door Command string ... to represent the name of the door". The 2021 map's kinds are `opendoor %1 %2` and `opendoor %1 %2 1`, which call the user's alias `opendoor` with `<arglist>$Direction, $DoorFlags, $IsLocked</arglist>` (6 doors carry the name `nopass`). The Strings and Doors page edits these two scripts (the door and locked-door strings). (azMUD substituted the door name for both before October 2026.)
- `Style`, `Color`, `InnerWidth`, `InnerColor`, `FillColor`, `DoorColor`: line style and colours used to draw links of this kind. The door marker fill is white for doors and black for locked doors. Every sample row has `Style` 0, `InnerWidth` 0 and the other colours `clNone`, so how cMUD draws the others is not known. azMUD (October 2026, `ZoneGeometry`/`MapRenderer`) reads them as follows, INFERRED from the names and from cMUD being written in Delphi: `Color` the line's colour (none: the map's `LineCol`); `Style` a Delphi `TPenStyle` (0 solid, 1 dashes, 2 dots, 3 dash-dot, 4 dash-dot-dot, 5 clear = not drawn, other values solid); `InnerWidth` a narrower line in `InnerColor` (none: the map's background) along the middle of a wider one, a double line such as a road, in pixels at 100% zoom; `FillColor` the door marker's fill and `DoorColor` its border (none: the line colour). Untested links stay dashed with Show untested links. `DrawDef` is not used: azMUD draws a kind's values whatever it says.
- `ParentID` gives a tree of kinds (`-1` = root), `DrawDef` = "use default drawing" (Y/N), and `MetaID`/`IconID`/`Dx` are unused (-1/0).
- Users may add kinds. The third-party converter adds "Zone Boundary Door" and similar.

## 7. `KindTbl`: room kinds (room types)

Only the default row in the 2009 map: `(KindId 0, Name 'Room', Color clNone, IconID -1, StyleID 0, ParentID -1, DrawDef 'Y', Pen 0, Flags 0, Script NULL)`. The 2011 map has 61 kinds and the 2021 map 67: `0 unknown`, then Aardwolf's GMCP terrain names in the order the MUD lists them (`1 city`, `2 field`, `3 forest`, `4 hills`, … `66 inside`), a few with a colour (`city` 52479, `field` 52377, `forest` 6723891, water kinds 16737843), `DrawDef` as the integer 1. A room kind supplies the default colour, icon, style, border pen and drawing for rooms with that `KindID`. cMUD 3 added "room types directly from CMUD" and room border colour and width (version history), probably via `Color`/`Pen`/`Flags` (UNVERIFIED). `%roomkind` reads and sets it. The version history also notes "`%roomkind(,0)` now resets the Do Not Enter flag", so kind 0 is tied to cost.

## 8. `ZoneTbl`: zones (areas)

```sql
CREATE TABLE ZoneTbl ([ZoneId] INTEGER PRIMARY KEY,[Name] VARCHAR(80),[ZoneFile] VARCHAR(80),
 [UserID] INTEGER DEFAULT 0,[Modified] TIMESTAMP,[Script] TEXT,[Desc] TEXT,[X] INTEGER DEFAULT 0,
 [Y] INTEGER DEFAULT 0,[Z] INTEGER DEFAULT 0,[Dx] INTEGER DEFAULT 0,[Dy] INTEGER DEFAULT 0,
 [MinX] ...,[MinY],[MinZ],[MaxX],[MaxY],[MaxZ],[Background] VARCHAR(80),[XScale],[YScale],
 [XOffset],[YOffset],[Divisor] DEFAULT 1,[Multiplier] DEFAULT 1,[DefSize],[DefSizeY],[Res],
 [Color] DEFAULT 536870911,[GridXInc] DEFAULT 120,[GridYInc] DEFAULT 120,[GridXOff],[GridYOff],
 [GridCol],[Flags],[Parent] INTEGER DEFAULT -1);
```

| Column | Meaning | Status |
|---|---|---|
| `ZoneId`, `Name` | Zone id and display name | VERIFIED |
| `ZoneFile` | Original zMUD per-zone map file name (`chessboard.map`). Empty for zones created later. Informational only. | VERIFIED values |
| `Script` | Legacy zone script (§4.2) | VERIFIED |
| `Desc` | Zone description | |
| `X`,`Y`,`Z` | The third-party writer reports "last viewed position; CMUD rewrites it as you use the map". The values here (`-5100,-360` in 133 zones) look like view or scroll positions, not geometry. | UNVERIFIED |
| `Dx` | 300..2400 in steps of 100/200; `Dy`=0. Unknown (a saved zoom?). | UNVERIFIED |
| `MinX..MaxZ` | Cached **bounding box** of rooms and labels, with a margin of one 120 cell. `MinZ=-10` appears where labels sit at Z=-10. Recompute it rather than trust it. | VERIFIED (compared with room extents) |
| `XOffset`,`YOffset` | Often close to `MinX`/`MinY`. Probably a saved scroll origin. | UNVERIFIED |
| `XScale`,`YScale`,`Multiplier`,`Divisor`,`Res` | Two populations: 64 zones with `XScale=YScale=1, Multiplier=100, Res=0` (created 2004 to 2006), and 194 with `0,0,1,2`. A zoom setting (percent) and grid resolution. They do not affect stored coordinates, which already share the 240 grid in both populations. | UNVERIFIED |
| `DefSize`,`DefSizeY` | Default room box size (120) | VERIFIED |
| `GridXInc`,`GridYInc`,`GridXOff`,`GridYOff`,`GridCol` | Background grid spacing, offset and colour | VERIFIED by name |
| `Background` | Background image file (empty) | |
| `Color` | Zone background colour | |
| `Flags` | 0 | UNVERIFIED |
| `Parent` | **Zone tree**: parent `ZoneId`, `-1` = top level (help: "drag and drop zones into other zone in this list to make a collapsible tree"). All -1 here. | VERIFIED meaning |

## 9. Labels, drawings and bends: `DrawTbl`, `MetaTbl`, `StyleTbl`, `IconTbl`

### DrawTbl: text labels and drawn objects on the map (301 rows)

`(DrawId, X, Y, Z, Dx, Dy, Name, Hint, MetaID, StyleID, ZoneID, Flags, UserID, Modified)`

- `Name` = label text (e.g. `Adam Warren - 2002`, `Outer Space`, `auto transfer to maze`).
- `X,Y` = position (top-left, INFERRED), `Z` = level, `ZoneID` = zone.
- `Dx,Dy` = box size (0 = auto-size to text; 62 rows have explicit sizes such as 1307x170).
- `StyleID` → `StyleTbl` (font). `MetaID` → `MetaTbl` for shapes (all -1 here, so every row is a text label).
- `Z=-10` holds 103 labels (all the "Adam Warren - 2002" credits). Either these are on level -10 or -10 means "shown on all levels" (UNVERIFIED).

### MetaTbl: extra geometry, used for link bend points (9 rows)

`(MetaId, X,Y,Z,Dx,Dy, Label, DrawData BLOB, HasData, Ref, UID1, UID2, IconID, ZoneID, Color, Flags, ParentID, UserID, Modified)`

`DrawData` is stored as TEXT with `%0` = NUL (ZeosLib escaping). Decoded, it is little-endian int32s: `[a][b] (X,Y)*`.

- Meta 1 raw `%0%0%0%0%0%0%0%0 87 4A %0%0 C8 77 %0%0` → `0, 0, (19079, 30664)`. That is one bend point between rooms (19080,30600) and (19080,30840). Most rows are this shape: one point. The points lie between the two rooms in 5 of the 6 referenced rows.
- Meta 9 (unreferenced) → `0, 32, (120520,119100), (120515,119105), (120500,119105)`.
- The meaning of header ints `a`/`b` is UNVERIFIED (`b` = 0 for one point, 32 for three points). Read points as pairs until the end of the data.
- `HasData='Y'`. All other columns are defaults.

### StyleTbl: text styles

1 row: `(0, 'Default', ParentID -1, 'MS Sans Serif', 8, FontStyle 0, Color 12632256 (silver), Color2 clNone, Flags 0)`. `FontStyle` is probably a Delphi `TFontStyles` bitset: 1 bold, 2 italic, 4 underline, 8 strikeout (INFERRED). cMUD 3 `#STYLE` creates user styles, stored here or in the package (UNVERIFIED).

### IconTbl

Empty. `(IconId, Bitmap BLOB, Filename, UID1, UID2, UserID, Modified)` holds room icon images.

## 10. `NoteTbl`, `FavTbl`, `PortalTbl`, `VersTbl`, `DirTbl`

- **NoteTbl** (226): `(NoteId, ObjID → room, Note TEXT (CRLF multi-line), Category 0, Flags 0, UserID, Deleted 'N', Modified)`. This is the room **Notes** field. Aardwolf users stored mob names in it (`Palor Toff\r\nShi'gach`). Several notes per room are possible (`INoteTbl_ObjID`, `Category`). Skip `Deleted='Y'`.
- **FavTbl** (2): `(FavId, Name, KindID, ParentID → FavId (folder tree, -1 root), ObjID → room)`. Favourite rooms (help: "Add To Favorites", displayed as a tree), e.g. `(2, 'jolly farmer', 0, -1, 40231)`. Every sample row has `KindID=0` and a room; in `Discworld.dbm` a favourite room is also the parent of three others (§14.4). Folder rows presumably have `ObjID=-1` (UNVERIFIED: no sample has one). azMUD writes folders with `ObjID=-1` and `KindID=-1` (the column default) and recognises them by `ObjID` alone.
- **PortalTbl** (0 rows in the 2009 map, 11 in 2021): `(PortalId, ToID → room, Cost, ZoneID, Name = command, Flags, Enable 'Y'/'N', Modified)`. **Portals** are commands usable from **any** room, such as `recall`, that lead to a fixed room. The speedwalk algorithm considers them (`#PORTAL`, `%portal`, `%portalenabled`). `ZoneID` is probably the zone restriction, with -1 = global (UNVERIFIED). The 2021 rows are Aardwolf portal commands: `(3, 801, 1, -1, 'port aylor', 0, 'Y')`, `port amulet`, `port thalos`, `port South Seas`, …, all with `Cost 1`, `ZoneID -1`, `Flags 0`; ids start at 2 and `VersTbl.PortalID` is 13.
  - **`Flags`: azMUD's portal type (azMUD's extension).** cMUD documents no meaning for `PortalTbl.Flags`, and every sample row has 0. azMUD keeps a portal's **type** there, for its No Portal / No Recall rooms: bit **`0x10000` = Recall** (Aardwolf's `recall`, `home`: not used from No Recall rooms) and bit **`0x20000` = Portal** (a portal item: not used from No Portal rooms), the latter written only for a portal whose command would otherwise make it a recall. With neither bit (every map cMUD wrote, and portals edited in cMUD), a portal whose command is exactly `recall` or `home` (ignoring case and surrounding spaces) is a Recall and any other a Portal. Other bits are kept as found. `Cost` (cMUD's) is the path cost of using it, at least 1: a dear recall gets a high one.
  - **No Portal / No Recall rooms** are words in `ObjectTbl.UserStr` (`%roomflags`, §4), not a column or flag bit, so cMUD and the player's scripts see them as before: `NoPortal` / `NoRecall` in any case, alone or with a bracketed part (`NoPortal(home)`, `NoPortal(ERROR)`, the 2021 map's `NoPort(run 3n)`), separated from other words by spaces, commas or semicolons (`NoPortalX` is not one). azMUD writes the bare word, space-separated, and keeps the rest of the string (`ImmortalHomes NoPortal`).
- **VersTbl** (1 row): `VersNum=42` is the schema version. All other columns (`IconID, MetaID, DrawID, KindID, FavID, ZoneID, ObjID, ExitKindID, NoteID, StyleID, ExitID, PortalID, DirID`) are **next-id counters** for their tables (VERIFIED: each equals `max(id)+1`).
- **DirTbl** (10): see §3.

---

## 11. Import recipe and queries

1. Load `DirTbl`, `ExitKindTbl`, `KindTbl`, `StyleTbl`, and `ZoneTbl` (tree via `Parent`).
2. Load rooms `WHERE Deleted <> 'Y'`. Key them by `ObjId`, and keep `RefNum` (vnum), `IDName` (short name) and `ZoneID`.
3. Load exits and resolve `FromID`/`ToID`. Drop or flag exits whose rooms are missing.
4. Build links: pair by `ExitIdTo` when it is mutual, otherwise treat the exit as one-way. Where the pairing is broken, fall back to matching the reverse direction between the same two rooms.
5. Movement command for an exit: if `Name` is non-empty, use `Name`. Otherwise use the direction command, `DirTbl.DirName` or the package direction settings.
6. Door handling: if `ExitKindID` is a door kind, prefix the move with the kind's `Script`, replacing `%1` with the direction and `%2` with `Param` (or with the `.ini`'s `DefDoor` if `Param` is empty).
7. Cost: room `Cost` (2147483647 = never enter); `Distance` is probably an extra link cost.
8. Notes from `NoteTbl`, favourites from `FavTbl`, labels from `DrawTbl`, bends from `MetaTbl`.

```sql
-- rooms with zone
SELECT o.ObjId, o.RefNum AS vnum, o.Name, z.Name AS zone, o.X, o.Y, o.Z
FROM ObjectTbl o LEFT JOIN ZoneTbl z ON z.ZoneId = o.ZoneID WHERE o.Deleted <> 'Y';

-- exits with direction names and door info
SELECT e.ExitId, e.FromID, e.ToID,
  CASE e.DirType WHEN 10 THEN 'other:'||e.Name WHEN 11 THEN 'none'
       ELSE (SELECT DirName FROM DirTbl WHERE DirId = e.DirType+1) END AS dir,
  e.ExitIdTo = -1 AS oneway, k.Name AS kind, e.Param AS door
FROM ExitTbl e LEFT JOIN ExitKindTbl k ON k.ExitKindId = e.ExitKindID;

-- check pair consistency
SELECT count(*) FROM ExitTbl a JOIN ExitTbl b ON b.ExitId = a.ExitIdTo
WHERE b.ExitIdTo = a.ExitId AND a.FromID = b.ToID AND a.ToID = b.FromID;

-- verify direction geometry
SELECT e.DirType, avg(t.X-f.X), avg(t.Y-f.Y), avg(t.Z-f.Z), count(*)
FROM ExitTbl e JOIN ObjectTbl f ON f.ObjId=e.FromID JOIN ObjectTbl t ON t.ObjId=e.ToID
WHERE f.ZoneID = t.ZoneID GROUP BY 1;
```

---

## 12. Older map formats (future)

- **zMUD and cMUD 1.x/2.x maps**: Microsoft Jet (Access) databases opened through ADO/MDAC, file extension `*.mdb`. The cMUD 2 mapper was "a direct port of the zMUD mapper" (help, "New Mapper"). cMUD 3 converts them automatically when it first opens them. A stand-alone "Map Conversion program" converts between the two formats (version history 3.01 to 3.12: "Fixed problem with not converting old *.MDB ADO/MDAC map files"). zMUD's mapper stored its configuration in `*.zfg` files (see `cmud-other-files.md`). The table layout of the `.mdb` is not documented here. The SQLite schema above keeps the same concepts: rooms with `Name/Desc/RefNum/Cost/Color/KindID`, per-direction links, zones, notes and portals. `ZoneTbl.ZoneFile` (`*.map`) points back to even older per-zone zMUD map files. **Future work**: document the `.mdb` schema from a real zMUD map (readable with mdbtools).

## 13. Corrections found while implementing the mapper

These were confirmed against both sample maps while building `AzMud.Mapper`. Where they disagree with the sections above, they take precedence.

- **Text encoding is Windows-1252, not UTF-8.** Every non-ASCII byte in both samples is cp1252 (`Aur\xE9lie's Bedroom`, `Academy\xB4s`). Read UTF-8 when the bytes are valid UTF-8 and cp1252 otherwise. Write cp1252. Reading through a SQLite driver's normal UTF-8 string path silently corrupts these rows, so read raw bytes.
- **Booleans are not always `'Y'`/`'N'`.** In the 2011 map (`Aardwolf.dbm`), `KindTbl.DrawDef` and `ExitKindTbl.DrawDef` hold integers. Keep whichever convention each column already uses on disk.
- **Room `Flags` bit 1024** is set on 7,871 of the 2011 map's 7,875 rooms, all created in the GMCP era. It is taken to mean "real vnum loaded from the MUD". This is inferred and unverified.
- **Unexplored stubs** are stored as untested self-loops: `ToID = FromID`, no reverse half (`ExitIdTo = -1`), and no arrival direction. There are 1,809 of them in the 2011 map.
- **`%walk` output format** is `.3n2e(enter portal)w`: a leading `.`, runs of direction characters with counts, and other commands in parentheses. The Aardwolf `rrun` alias in `Mapper.pkg` confirms it. (Core's `IMapService.GetSpeedwalk` doc comment had this wrong.)
- **`MetaTbl.DrawData` header and point order.** The second header int is the byte length of the whole blob (`8 + 8n`): the 2011 map (`Aardwolf.dbm`, 9 exits with bends) has 16 for one point, 24 for two and 32 for three, and AardMap's unreferenced Meta 9 has 32 for three. Only the one-point rows converted from zMUD-era maps (AardMap Meta 1–7, 10) have 0. The 2011 map's three one-way links with two or three bends list their points from `FromID` towards `ToID`. The pairs there share one row (both halves carry its `MetaID`) and have one point each, so the order for a pair is not observable; azMUD writes it from the `FromID` of the lower `ExitId`. The bends sit on a 60-unit raster (half the 120 grid).
- **`Direction.In`/`Out`:** cMUD has no codes for these. DirType 10 means "other" and 11 means "none". azMUD maps "other" exits named in/enter/out/leave onto In/Out.
- **Door scripts** (October 2026, from the 2021 map and Map Preferences): `%1` is the door's direction and `%2` its name (§6); azMUD had both as the name.
- **Flag 1024 is "real vNum"** (§4.1), and `UserStr` is `%roomflags` (§4): both VERIFIED with the 2021 map.

## 14. Room contents: objects and mobs

**Short answer.** No cMUD or zMUD map has a table for room objects or mobs, and there is no evidence that cMUD ever creates one on demand. Room contents are one column, `ObjectTbl.Content`, which holds references to records in the separate Database module. The object and mob **counts** (`%roomobj`, `%roommob`) have no storage in any `.mdb` or `.dbm` map. They came from the zMUD 4.x-6.x binary per-zone map files, and zMUD 7 made the functions no-ops.

### 14.1 Evidence

Five maps from five eras, written by four different programs, all contain the same 14 tables and nothing else: no extra tables, views, triggers or `sqlite_sequence`. Each has 34 indexes.

| Map | Written by | Rooms | Tables | `Content` non-empty |
|---|---|---|---|---|
| zMUD 7.21 `Sample\Sample.mdb` (Jet 4, from the official `zmud721.exe` installer) | zMUD 7.x | 96 | the same 14 (read from the Jet table definitions) | **1** (`2sa\|6sa`) |
| `references/AardMap.dbm` | cMUD 3.1x, 2009 | 28,882 | 14 | 0 |
| `references/Aardwolf.dbm` | cMUD 3.x, 2011 | 7,875 | 14 | 0 |
| `references/downloads/discworld/Discworld.dbm` | cMUD 3.x, zMUD-converted (rooms dated 2004 to 2016) | 53,572 | 14 | 0 |
| `references/downloads/dune/Dune.dbm` | CMUD 3.34, 2019-2020 (different index names: `OName`, `ExitFrom`, ...) | 28,557 | 14 | 0 |

Other evidence:

- **`VersTbl`** has a next-id counter for every table in the base schema (`IconID, MetaID, DrawID, KindID, FavID, ZoneID, ObjID, ExitKindID, NoteID, StyleID, ExitID, PortalID, DirID`) and for no other table. The same row exists in the zMUD 7.21 `.mdb`. Any cMUD-managed on-demand table would need a counter here. (`VersNum=42` in every sample.)
- **The cMUD 3.34 COM type library** (`cMUDRoom`, in `cMUD.exe`) lists the room properties `Desc, vNum, Script, Cost, Color, LabelDir, Contents, X, Y, Z, Dx, Dy, ZoneID, KindID, MetaID, IconID, UserStr, UserInt, StyleID, IDName`. It has `Contents` but no object-count or mob-count property.
- **zMUD 6 help** ("Editing your Map", zuggsoft.com/zmud/help6/Editing_.htm): "The number of mobs in the room and the number of objects in the room are left for compatibility with the old v4.x mapper and currently have no function in the new mapper. However, the values are saved…". zMUD 6 still used the binary per-zone `*.map`/`*.zzz` files. zMUD 7.0 converted those to `*.mdb`.
- **zMUD 7 help** (zuggsoft.com/zmud/help7/roomobj.htm and roommob.htm): "Return or set the number of objects [mobs] in the room to i. If vNum is omitted, the current room is used. **THIS FUNCTION IS OBSOLETE AND NO LONGER DOES ANYTHING.**"
- **cMUD 3.34**: `%roomobj`/`%roommob` exist only as entries in the function table ("Retrieve/change number of objects in a room on the map"). The help has no article for either. What cMUD 3.34 actually returns is UNVERIFIED; given the above, probably 0 or empty, with writes discarded.
- **Forums** (forums.zuggsoft.com): t=37705 (2012, "[3.34 BUG] CMUD map link with object database for rooms") and t=39465 (2019): users could not get records into the cMUD 3.34 Room Contents tab. Rahab: "There isn't any way to have an external database interact with the mapper the way the old internal database does with the room contents field." p=134559 (2008, zMUD 7.21): `%roomcontents(room,list)` only set the value "when I have both the map window and the database window open".
- The Armadillo-protected `cMUD.exe` (sections `.text1/.adata/.data1/.pdata`, linker bytes `SR`) could not be unpacked, so no `CREATE TABLE` strings were checked. The absence of on-demand tables therefore rests on the data and documentation above, not on the code.

### 14.2 The Contents cross-link (`ObjectTbl.Content`, `%roomcontents`)

```sql
-- part of the base ObjectTbl in every cMUD .dbm
[Content] TEXT
-- zMUD 7 .mdb: Content MEMO, in the same position (between UserInt and Flags)
```

- **Value format** (VERIFIED: help and the zMUD sample map): a string list of Database-module record references separated by `|`. Each reference is `<record number><two-character database code>`. Help, `%roomcontents`: "The _stringlist_ is a list of record numbers that reference the database module. For example: 1eq\|3mo gives a contents of record 1 from the eq database, and record 3 from the mo database (object 1, mob 3)". The zMUD sample room "Darkhaven Square" (ObjId 5, vnum 4) has `Content = '2sa|6sa'`: records 2 and 6 of `sample.db`, whose code is `sa`.
- **Record specifier** (help, "Accessing Database Records" / "Database Names"): the record number with the optional two-character database name appended. The code is the first two characters of the database's file name (`equip.db` → `eq`). With no code, the current database is meant. `%db(rec,Num)` returns this form (`20eq`).
- **Where the records live**: not in the map. A Database module database is two files in the session directory: a definition file `*.dbd` (fields) and a data file `*.db` (records). The zMUD 7.21 installer ships `Sample\DB\sample.dbd` and `sample.db` ("Equipment", 177 records) plus the templates `eq.dbt`, `mob.dbt`, `char.dbt` and `templates.dbd`. This is the legacy flat format, not SQLite. Rahab (2012): "more like a limited spreadsheet".
- **Reverse link** (help, "The Database and the Mapper"): records point back at the map through a field of type **Zone** and a field of type **Room** ("There should only be one zone and room field per record"). Both are stored as numbers. The database's Set Object Location, Find Object Location and Walk to Object actions use them. The two directions are **independent**: in the zMUD sample, records 2 and 6 have `Zone=-1`, `Room=0`, even though room 5 lists them. Whether the Room field holds the vnum or the room key is UNVERIFIED (sample values `5` and `14` exist as both).
- **UI**: Room Properties has a Contents page ("This page crosslinks rooms to the Database module"). The Database window has Actions → "Add to Room" (forum t=39465). It is reported broken in cMUD 3.34.
- **Other fields**: a Database field of type **Record** ("pointers to other database records", for example the Mob that carries an Object) uses the same `<num><code>` specifier (VERIFIED in `sample.db`: `Mob` values `33`, `35`).

### 14.3 zMUD `.mdb` equivalent

zMUD 7.x maps are Jet 4.0 (Access 2000) databases with **the same 14 tables and the same columns** as the cMUD `.dbm`. The types are Jet types: TEXT(n), MEMO, LONG, BOOL, DATETIME, OLE. Column list of the zMUD 7.21 sample's `ObjectTbl`, in order:

`ObjId, Name, IDName, Hint, Desc, KindID, IconID, RefNum, fKey, X, Y, Z, Dx, Dy, ExitX, ExitY, ExitZ, Cost, Color, MetaID, StyleID, LabelDir, Enabled, Script, Param, UserStr, UserInt, Content, Flags, Deleted, UserID, Modified, DateAdded, ZoneID, ServerId`

There is no object-count or mob-count column here either. The counts existed only in the pre-7.0 binary `*.map` zone files (format not documented; UNVERIFIED whether zMUD 7's `.map` → `.mdb` conversion kept them anywhere). A 2010 MUSHclient converter (gammon.com.au forum, subject 10621) reads a zMUD `.mdb` through ODBC with `ZoneTbl`, `ObjectTbl` and `ExitTbl` and puts the area at column 32. That points to an older zMUD 7 column order with fewer trailing columns (UNVERIFIED). Read columns by name. `references/downloads/zmud721/jet4cols.py` dumps Jet 4 table definitions without mdbtools.

### 14.4 Other on-demand tables or columns (question c)

None found. The features that might have suggested them all use base tables:

| Feature | Storage |
|---|---|
| Room notes (`%roomnote`) | `NoteTbl` (base; several notes per room possible) |
| Favourites | `FavTbl` (base). In `Discworld.dbm` a favourite row can also be a folder: rows with `ParentID=2` sit under row 2 `[Ankh-Morpork]`, which itself points at room 10684. |
| User values | `ObjectTbl.UserStr` / `UserInt` (`%roomint`); `%roomflags` is probably `UserStr` (UNVERIFIED) |
| Room contents | `ObjectTbl.Content` |
| Room scripts | cMUD 3: the session package (`ObjectTbl.Script` is legacy) |
| Database module | external `*.dbd` + `*.db` files |
| Portals, icons, kinds, styles | `PortalTbl`, `IconTbl`, `KindTbl`, `StyleTbl` (base, often empty) |

The ObjectTbl column **order** and the index **names** differ between cMUD builds (§1). The table set does not.

### 14.5 Side finding: `ObjectTbl.Param` in CMUD 3.34

`Dune.dbm` has 121 rooms with `Param` values such as `LineCol=0|W=3`, `LineCol=16711935|W=2` and `W=2`. This is a `key=value|...` record holding the room **border colour** (TColor) and **border width**. It matches the v3 feature "room border colour and width" (§7). The key names are VERIFIED from data. The UI mapping is INFERRED.

### 14.6 How azMUD should implement this

1. **`%roomcontents` and the Contents page**: read and write `ObjectTbl.Content` directly. The column is in the base schema, so nothing needs creating. Store the string list verbatim, `|`-separated, and do not validate or reorder it. For display, parse each item as `^(\d+)([A-Za-z]{2})?$`. If azMUD gains a Database module, resolve items against it, taking an empty code to mean the current database. Otherwise show the raw references. Do not write `''` over NULL unless the value actually changed.
2. **`%roomobj` / `%roommob`**: **do not create map tables.** cMUD compatibility means there is nothing on disk: zMUD 7 made these no-ops and neither format has a column. azMUD's current behaviour (kept in memory for the session) is a harmless superset. The alternative is to match zMUD 7 exactly: return 0 and ignore writes. Update the coverage note: the reason is "obsolete since zMUD 7; no storage in .mdb or .dbm", not "zMUD maps only".
3. **If persistence is wanted anyway (azMUD extension, not cMUD-compatible)**: create an azMUD-private table lazily, on the first write only, and never touch `VersTbl`:
   ```sql
   CREATE TABLE IF NOT EXISTS [azMUD_RoomCounts] ([ObjID] INTEGER PRIMARY KEY, [Mobs] INTEGER DEFAULT 0, [Objs] INTEGER DEFAULT 0);
   ```
   cMUD addresses tables by name, so it should ignore an extra table. That is UNVERIFIED, and so is whether cMUD's compact or convert keeps it. Delete the row when its room is deleted.
4. Keep the reverse link (a record's Zone/Room fields) in the Database-module data, not in the map. The two directions are not kept in sync (§14.2).

## 15. The 2021 map (`references/new-cmud/CMUD/Aardwolf/Aardwolf.dbm`)

The user's own map, written by cMUD 3.34 between 23 January and 29 April 2021 while mapping Aardwolf through GMCP with
the session package next to it (`Aardwolf.pkg`, cmud-package-pkg.md §10). azMUD loads it in about 0.6 s (the best of
three, `ReferenceMapTests.Aardwolf_2021_loads_fast_with_expected_counts_and_invariants`), saves an edited copy
without losing anything, and follows the MUD on it by room number.

**Schema.** The same 14 tables, with the Dune-style (CMUD 3.34) index names (`OName`, `ExitFrom`, `ObjRef`, …; one,
`DrawZone`, is declared on `ZoneTbl([ZoneID])`, i.e. `ZoneId`), `ServerID` before `ZoneID` at the end of `ObjectTbl`,
and column defaults spelt `False`/`True`. Page size 1024, UTF-8, `user_version` 0, `VersNum` 42. Booleans: `Deleted`,
`Enabled`, `Tested`, `DrawRev` are `'Y'`/`'N'` text; `KindTbl.DrawDef` and `ExitKindTbl.DrawDef` are the integer 1 (as
in the 2011 map). `VersTbl` counters = `max(id) + 1` everywhere (`ObjID` 11937, `ExitID` 44748, `ZoneID` 212, `KindID`
67, `PortalID` 13), and 1 for the empty tables.

| Table | Rows | Notes |
|---|---:|---|
| `ObjectTbl` | 11,554 | Flags: `1032` 11,105, `1036` 413, `1024` 23, `8` 11, `56` 1, `0` 1. `RefNum` 0..55237, unique except one leftover pair. `Desc` NULL in 7,219 rooms, text in 4,334. `KindID` = the GMCP terrain (§7). `StyleID` -1 (3 rooms 0), `LabelDir` 11, `Color` clNone, `Cost` 0, `Param`/`Content`/`Script`/`Hint`/`IDName` empty, `UserInt` 0, 6 `UserStr` (`%roomflags`). `fKey = ObjId` (11,551), `UserID` -1, `ServerID` 0. Z from -6 to +4. |
| `ExitTbl` | 42,825 | Flags `1` 42,414, `3` 403, `0` 7, `2` 1. Kinds: 42,520 normal, 291 doors, 14 locked doors; door names (`Param`) only `nopass` (6). 40,398 consistent pairs, 2,394 one-way, 2,074 self-loop stubs (2,046 untested), 30 `ExitIdTo` pointing at missing rows, 23 exits from room 0 (which does not exist). `MetaID` -1, or 0 (461, none). 22 "other" exits (DirType 10): 8 with a command (`climb ladder`, `wade in`, `wait`…), 14 unnamed ones in a fog maze. `Distance`, `Label`, `Script`, `Color`, `X0..Z1` unused. |
| `ZoneTbl` | 211 | No `ZoneFile`, script, description or parent; `XScale`/`YScale` 1, `Multiplier` 100, `Divisor` 1, `DefSize` 120; `Dx` 200..2000 (the saved zoom, §8). |
| `KindTbl` | 67 | `0 unknown` + 66 Aardwolf terrain names (§7). |
| `ExitKindTbl` | 3 | `opendoor %1 %2`, `opendoor %1 %2 1` (§6). |
| `PortalTbl` | 11 | `port <place>` commands (§10). |
| `StyleTbl` | 1 | `Default`, Arial 10, colour 0 (black). |
| `DirTbl` | 10 | As §3. |
| `DrawTbl`, `MetaTbl`, `NoteTbl`, `FavTbl`, `IconTbl` | 0 | No labels, bends, notes, favourites or icons. |

**Geometry.** Rooms are 240 apart (92% of same-zone north exits are exactly 240 up), but most sit half a cell off the
120 grid in X: `X mod 120` is ±60 in 11,057 rooms and 0 in 497, while `Y mod 120` is 0 in 9,522. Keep raw coordinates.

The file is the user's working map: on 1 October 2026 an azMUD session on Aardwolf added two exits (ids 44748 and 44749,
from room 5993) and updated that room, giving it room 803's real vnum 26151 through a Look reload while the marker was in the wrong room (azMUD's reload no longer copies a vnum another room holds as its real one). The numbers above are cMUD's rows (ids below `VersTbl`'s April 2021 counters),
and the reference tests count them that way.

**What it settles.** Flag 1024 = real vNum (§4.1); `UserStr` = `%roomflags` (§4); the door script's `%1`/`%2` (§6);
`KindTbl` used for terrain (§7); `PortalTbl`'s layout (§10). Still open: room flag 4 (§4.1).

