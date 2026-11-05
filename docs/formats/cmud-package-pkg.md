# cMUD package files (`*.pkg`)

Status: reverse-engineered from real files. Every claim below is labelled with how it was established:

- **VERIFIED**: observed consistently across every sample, or confirmed by the official cMUD 3.34 help or COM type library.
- **INFERRED**: the most consistent reading of limited samples. It is probably right, but check it against more files.
- **UNVERIFIED**: a guess or an open question.

Sources used:

- Sample packages: `references/Packages/*.pkg`, `references/aardwolf/*.pkg`, plus the three stock packages shipped inside `cmudpro334_setup.exe` ("English Directions", "English Keypad", "Clickable URLs").
- The offline help database from the cMUD 3.34 installer (798 articles).
- The COM type library embedded in `cMUD.exe` 3.34, which gives the enum values for setting kinds, trigger state types, button types and map directions.
- The cMUD version history on zuggsoft.com.
- Real XML fragments posted on the Zuggsoft forums.

Tools: `sqlite3` (any SQLite 3 client). Every sample from cMUD 3.09 onward is a normal SQLite 3 database.

---

## 1. File-level facts

| Fact | Value | Evidence |
|---|---|---|
| Container | SQLite 3 database, UTF-8. Page size is 1024 or 8192 (both appear in the samples). | VERIFIED (`pragma encoding`, `pragma page_size`) |
| One package per file | yes | VERIFIED (help: "Each *.PKG file contains ONE package") |
| Tables | `settings`, `config`, `desc`, `views` (plus indexes) | VERIFIED |
| Row model | **one row = one setting** (alias, trigger, class, variable, and so on) | VERIFIED. See §1.1 |
| Text encoding of scripts | Stored verbatim as multi-line text with CRLF (`\r\n`) line ends, including `//` comments and indentation | VERIFIED |
| Empty vs NULL | Integer columns sometimes hold `''` (empty TEXT) instead of NULL or 0. Treat `''` as "unset / default". | VERIFIED (`typeof(priority)` is `text` for many rows) |
| Booleans in `settings` | Integer `-1` = true, `0` = false (the Delphi `True` = -1 convention) | VERIFIED (`enabled` column) |

### 1.1 "Many settings per row" is not the case

The hypothesis was that one `settings` row packs several settings as a blob or XML per class. No sample supports it. Every alias, trigger, variable, event, macro, direction and class folder is its own row. A class folder is itself a row (`kind=1`), and its children point to it through `parent`. The only XML is in the small `options` column (`<opt>...</opt>`), which holds a few extra properties of that one setting (argument list, window size, and so on). `desc.desc` also holds XML (package metadata). No large blobs exist. The largest `val` in any sample is a 1212-character alias script.

`Mapper.pkg` is 183 KB but holds only 27 settings. Its size comes from 161 SQLite free-list pages: old, deleted copies of the same rows, as shown by `sqlite3 Mapper.pkg .recover`.

Multi-state trigger sub-states are extra `kind=5` rows whose `parent` is the first state (the trigger) and whose `owner` is the trigger's class. VERIFIED from the user's 2021 package, the first sample with multi-state triggers (§4.5, §10).

### 1.2 Legacy SQLite 2 packages (future)

- `Packages/Aardwolf_bak.pkg`, `Packages/default_bak.pkg` and `Packages/pkgcache.db` are **SQLite 2.x** files. Detect them from the first 48 bytes: `** This file contains an SQLite 2.1 database **` followed by a NUL. SQLite 3 files start with `SQLite format 3\0`.
- History (cMUD version-history page): cMUD 1.x and 2.x wrote packages with SQLite 2.8. v2.31 and v2.32 (Jul 2008) moved the help, command DB and package-library cache to SQLite 3. **v3.09 (17-Jul-2009): "Converted all databases from SQLite v2.8 to SQLite v3.3. Old packages are automatically converted to new format. Old v2 packages saved in backup files."** That is why the v2 samples are called `*_bak.pkg`. Forum thread: https://www.zuggsoft.com/forums/viewtopic.php?t=30974 (Zugg, June 2008: "The *.PKG files are in SQLite 2.8 format").
- Checked with a locally built SQLite 2.8.17: the v2 files have exactly the same four tables, columns and indexes as the v3 packages, and the row encoding follows the same conventions. An importer can therefore reuse the logic below once it can read SQLite 2. Reading SQLite 2 is out of scope for now.

---

## 2. Schema

```sql
CREATE TABLE settings ([id] INTEGER PRIMARY KEY, [kind] INTEGER, [subkind] INTEGER,
  [valkind] INTEGER, [parent] INTEGER, [owner] INTEGER, [pkgid] INTEGER, [enabled] INTEGER,
  [priority] INTEGER, [flag] INTEGER, [opt] INTEGER, [state] INTEGER, [userint] INTEGER,
  [name] TEXT, [idname] VARCHAR(64), [val] TEXT, [userval] TEXT, [comment] TEXT, [options] TEXT);
CREATE TABLE config ([pid] INTEGER PRIMARY KEY, [id] INTEGER, [parent] INTEGER,
  [valint] INTEGER, [valstr] TEXT);
CREATE TABLE desc ([id] INTEGER PRIMARY KEY, [pkgid] INTEGER, [flags] INTEGER,
  [name] VARCHAR(255), [version] VARCHAR(64), [desc] TEXT);
CREATE TABLE views ([id] INTEGER PRIMARY KEY, [curid] INTEGER, [root] INTEGER,
  [hint] VARCHAR(255), [caption] VARCHAR(255), [filter] VARCHAR(255), [kindfilter] VARCHAR(255),
  [filterfield] INTEGER, [flags] INTEGER, [pkgview] INTEGER, [pkg] INTEGER);
-- indexes (identical in the SQLite 2 and SQLite 3 files)
CREATE INDEX settingname  ON settings (kind, idname, parent);
CREATE INDEX settingclass ON settings (parent);
CREATE INDEX settingpkg   ON settings (pkgid);
CREATE INDEX settingid    ON settings (idname);
CREATE INDEX configid     ON config (id, parent);
```

### 2.1 `settings` columns

| Column | Meaning | Status |
|---|---|---|
| `id` | Setting id, unique within the file. Children reference it. Ids are small and allocated sequentially. | VERIFIED |
| `kind` | Setting type. See §3. | VERIFIED |
| `subkind` | Per-kind sub-type: trigger state type, variable type, macro key code, direction code, location colour. See §4. | VERIFIED per kind |
| `valkind` | The script language: 0 = zScript, 1 = Lua. The XML export has a `language="Lua"` attribute. | VERIFIED (2021: the four `valkind=1` functions are Lua, `zs.numparam`, `require("luasql.mysql")`) |
| `parent` | `id` of the containing class folder, module or window. `1048575` (`0xFFFFF`) = none; only package-root objects (`kind=0`) use it. `0` = the first root object, usually the session window or package module. | VERIFIED |
| `owner` | Equal to `parent` in every row except trigger sub-states, whose `parent` is the trigger and `owner` the trigger's class. | VERIFIED (2021: 13 states) |
| `pkgid` | `id` of the top-level `kind=0` object (module or window) that contains the setting. For a top-level object it is its own `id`. Settings under root object `0` have `pkgid=0`. | INFERRED (aardwolf.pkg: windows 8 to 16 have `pkgid` = own id) |
| `enabled` | `-1` enabled, `0` disabled | VERIFIED |
| `priority` | Execution and sort order. Lower runs first (help: "smaller priority numbers are executed first"). cMUD spaces values in steps of 10, typically `10*id`. `''` or NULL for folders. | VERIFIED |
| `flag` | `128` on the first root object (`id 0`) of every package and on all rows of the stock "English Directions" and "English Keypad" packages. `0`, `''` or NULL elsewhere. Meaning unknown. | UNVERIFIED |
| `opt` | **Per-kind option bitfield** (trigger options, macro options, class options, window options, and so on). For `kind=8` directions it holds the reverse direction character. See §4. | VERIFIED as the options carrier; individual bits see §4 |
| `state` | 0, except on trigger sub-states, where it equals the state's `priority` (13 of 13 in 2021). | VERIFIED values; meaning UNVERIFIED |
| `userint` | Kind-specific integer. Directions: the ASCII code of the reverse direction character (same as `opt`). Otherwise 0, `''` or NULL. | VERIFIED for kind 8 |
| `name` | Primary text: alias name, variable name, trigger **pattern**, macro key name, event name, class name, direction character, window or module caption, location name. | VERIFIED |
| `idname` | Lookup key used by the index and by commands such as `#T+ id`. Triggers: the trigger **ID** if one is set, otherwise a copy of the pattern. Everything else: a copy of `name`. | VERIFIED |
| `val` | Primary value: the script text for aliases, triggers, macros, events and functions; the variable value; the direction command list; a location's room id; a class's enable script (probably, see §4.2). | VERIFIED for the kinds seen |
| `userval` | Secondary value. `kind=0`: the object's GUID (`{...}`), also used in `.xly` layouts and `dockuid`. `kind=14`: GUID of the map object. `kind=3`: the **JSON form** of a record or list variable (§4.4). | VERIFIED for kinds 0, 3 and 14 |
| `comment` | The Notes field | VERIFIED |
| `options` | XML fragment `<opt>...</opt>` with extra named properties. See §2.2. | VERIFIED |

### 2.2 `options` XML (`<opt>` fragment)

The value is a single `<opt>` element containing child elements. Tag names are case-insensitive in practice: the samples contain both `<host>` and `<Host>`, and `<height>` and `<Height>`. Tags seen:

| Kind | Tag | Meaning |
|---|---|---|
| 0 (window/module) | `host`, `Port` | Network connection override. `*` = use the main session connection (INFERRED from the help "Window network connections"). |
| 0 | `width`, `height` | Window size in pixels |
| 0 | `dockuid`, `dockalign` | GUID of the window this one is docked into, and a dock alignment code (`3` seen; code meanings UNVERIFIED) |
| 0 (map object) | `mapdb` | Map database file name, relative to the session directory, e.g. `AardMap.dbm` |
| 2 (alias), 12 (event), and probably 3 (function variable) and 13 | `arglist` | Named-argument list exactly as typed, e.g. `$channel, $text`. The help says the `$` is optional, and one sample has `roomKey` without it. |
| 5 (trigger) | `TrigColor` | Line colour for the "Line Color" option (empty when unused) |
| 5 | `mru` / `MRU` | Package-editor test strings (a list of recently used test lines). Not needed at runtime. |

Parse `options` with a lenient XML parser. Wrap it in a root element if needed, and ignore unknown tags.

### 2.3 `config` table: per-object preferences

`(pid PK, id = preference number, parent = settings.id of the owning window or module, valint, valstr)`.
One row per preference that differs from the default. `pid` is just a row id. The row `id=1, parent=0, valint=3` is present in every file and is probably a file or format version (INFERRED).

Values observed (the preference ID to name table is not documented, so meanings are INFERRED from the values):

| id | parent | value | Likely meaning |
|---|---|---|---|
| 1 | 0 | 3 | config or file version |
| 19, 25 | 0 | 1 | unknown booleans |
| 28 | 0 | 78 | unknown |
| 51 | 0 | `cmudicon` | session icon |
| 141 to 155 | 0 | `b g c r m y w D B G C R M Y W` | Aardwolf colour-code letters mapped to the 15 ANSI colours (MUD colour-code translation) |
| 164 | 0 | `@F` | colour-code prefix (Aardwolf uses `@`) |
| 168 | 0 | 1 | enable colour-code translation |
| 290, 291 | window id | 434, 162 | window geometry |
| 294 | 0 | `AardMap.dbm` | map database file |
| 295 | 0 | 1 | map-related flag |
| 333, 334 | window id | 0 | per-window booleans (command line / status bar shown?) |
| 341 | 0 | 1 | unknown |
| 350 / 376 | 0 / window id | `fore:clSilver,back:clBlack,size:17,font:Courier` / `fore:#80A0A0,back:#203040,font:Tahoma` | window font and colour spec. Colours are Delphi colour names (`clSilver`) or `#RRGGBB`. |
| 392 | 0 | '' | unknown |
| 397 | 0 | `forestseer` | character name |
| 420 | 0 | GUID | unknown object reference |

Recommendation: import `config` as an opaque key-value store keyed by `(parent, id)`, and map only what you understand: the font/colour spec, the character name and the map file. The `%pref(name)` function uses names, not these numbers; see `docs/reference/zscript-functions.md`.

### 2.4 `desc` table: package metadata

One row: `(id=0, pkgid=0, flags=0, name, version, desc)`. `name` is the package name, and `version` is a free-text version such as `1.0` (often empty). `desc` is XML text:

```xml
<desc>Defines standard English directions.</desc><minvers>300</minvers><maxvers>399</maxvers>
```

`minvers`/`maxvers` is the cMUD version range ×100 that the package targets. `200..299` means a package last saved by, or created for, cMUD 2.x; `300..399` means cMUD 3.x. VERIFIED.

### 2.5 `views` table

Saved Package Editor views (filters, captions). Empty in every sample. It can be ignored.

---

## 3. `kind`: setting type codes

Codes 0 to 11 come from the `cobj*` enum in cMUD's COM type library (VERIFIED from `cMUD.exe` 3.34). Codes 12, 13 and 14 are VERIFIED from the samples plus the help.

| kind | Type | Notes |
|---|---|---|
| 0 | **Module / Window / Map object** (`cobjBlank` in the COM enum) | Package-root containers. A package's root must contain only modules and windows (help, "Terminology"). The map object is a `kind=0` row with `<mapdb>` in `options`. See §4.1. |
| 1 | Class folder | §4.2 |
| 2 | Alias | §4.3 |
| 3 | Variable | §4.4 |
| 4 | Path (speedwalk) | `name` = path name, `val` = the speedwalk string or commands. VERIFIED (2021: 82 paths such as `Forest of Li'Dnesh` = `rrun %roomkey(27994) `) |
| 5 | Trigger (all trigger types, including alarms, #ONINPUT, expression triggers and so on) | §4.5 |
| 6 | Macro (key binding) | §4.6 |
| 7 | Button (push, toggle, multi-state, gauge, separator, menu) | No sample. See §4.8 |
| 8 | Direction | §4.7 |
| 9 | Menu item | `name` = caption, `val` = script (2021: one, `Add Mob`) |
| 10 | Tab-completion word | No sample |
| 11 | Status-bar item | No sample |
| 12 | Event handler | §4.9 |
| 13 | Function (`#FUNCTION`): `name`, `val` = script, `<arglist>` without `$` (`Input, Color`), `valkind` 1 for Lua | VERIFIED (2021: 36 functions) |
| 14 | Location object (map position marker) | §4.10 |

Class hierarchy: `parent` forms a tree. Root objects (`kind=0`) have `parent=1048575`. Their children have `parent` = the root's `id`, and so on down to any depth of `kind=1` folders. Sort siblings by `priority`, then `id`. Class paths as used in scripts (`Mapper/Data/mapData`, `//Mapper/Data/mapData`) are built from the `name`s along this chain. A leading `//` name is the package (or module/window) name; see `docs/reference/zscript-language.md`.

Example: `Mapper.pkg`

```
id 0  kind 0 "Mapper"        parent 1048575   (module)
id 1  kind 1 "Data"          parent 0
id 2  kind 3 "mapData"       parent 1  subkind 5 (record var)  val "exits=ESW|lastSearch=...|pageNo=1|..."
id 3  kind 1 "Events"        parent 0
id 4  kind 12 "onPrompt"     parent 3  options <opt><arglist>$tnl, $tells, ...</arglist></opt>
id 5  kind 1 "Aliases"       parent 0
id 6  kind 2 "lr"            parent 5  priority 60  val "#if (%numparam > 0) {\r\n ..."
id 7  kind 1 "Macros"        parent 0
id 8  kind 6 "F1"            parent 7  subkind 112  opt 2  val "rrun %item(%db(@//Mapper/Data/mapData, roomList), 1)"
id 20 kind 1 "Triggers"      parent 0
id 24 kind 5 "$"             parent 20 subkind 3 (Command Input)  idname "nextPage"  enabled 0  opt 139  val "pr"
```

---

## 4. Per-kind encoding

### 4.1 kind 0: module, window, map object

| Column | Use |
|---|---|
| `name`/`idname` | Caption, e.g. `Aardwolf`, `Ftalk`, `AardMap Map` |
| `parent`/`owner` | `1048575` (top level) |
| `userval` | Object GUID. Referenced by `dockuid`, by `.xly` layout keys, and by location objects (`kind=14`). |
| `val` | Normally empty. Combat.pkg's module has a script here, which is probably a "startup" or OnEnable script (UNVERIFIED). |
| `opt` | Option bits. Values seen: `320` (the stock and library modules: English Directions, Keypad, Channels, Mapper, ...), `256` (the "Default Settings" module in default.pkg), `512` / `0` (main session window), `0` (child and docked windows), `2305` = 0x901 (map object). Bit meanings are UNVERIFIED. Visibility (local / global / external, as described in the help "Modules") and module-vs-window almost certainly live here. |
| `options` | `<host>`, `<Port>`, `<width>`, `<height>`, `<dockuid>`, `<dockalign>`, `<mapdb>` |

Distinguishing module, window and map object: `<mapdb>` present → map object. Otherwise, if the row has a geometry or dock option, or it is the session's first root row → window. Otherwise → module. This is a heuristic (INFERRED); `opt` bits probably encode it exactly.

### 4.2 kind 1: class folder

| Column | Use |
|---|---|
| `name` | Folder name, unique among siblings |
| `enabled` | -1/0 |
| `opt` | Class options. `#CLASS name {options}` (used by the old Import/Export) lists them as `enable` (enable at connect), `disable` (disable at connect), `remove` (do not load inherited settings in this class), `hidden`, `menu` (sub-menu class) and `setdef` (default class while executing). The editor calls them "Enable class when connecting", "Disable class when connecting", "Set as Default when executing" and "Sub menu class". The stock English Directions/Keypad folders have `opt=1`; user folders have 0 or `''`. INFERRED: bit0 (1) = `enable`, if the bits follow the order of the `#CLASS` option list. The other bits are UNVERIFIED. |
| `val`/`userval` | cMUD 3.01 added "an Enable and Disable script to Class folders" (OnEnable/OnDisable) and a "Keyword" field (version history). These probably live in `val`/`userval`/`options`. No sample. UNVERIFIED. |
| `comment` | Notes |

cMUD 3 room scripts: "Each room containing a script is converted to a Class folder within the new Map object". The room's old script becomes that folder's OnEnable script (help, "New Mapper").

### 4.3 kind 2: alias

| Column | Use |
|---|---|
| `name`/`idname` | Alias name, the first word typed |
| `val` | Script |
| `options` | `<arglist>` = named parameters (`$target, $amount`) |
| `opt` | Alias options. "Auto append" (zMUD-compatible argument appending) is the only option documented. Always `0` or `''` in the samples. UNVERIFIED which bit it uses. Importers from zMUD should set auto-append. |

### 4.4 kind 3: variable

| Column | Use |
|---|---|
| `name` | Variable name |
| `val` | Current value (text form) |
| `subkind` | **Variable type** (VERIFIED `5` = record/database variable, matching the help's order). Full order from the help, "Editing Variables": `0` AutoType, `1` Integer, `2` String (expanded), `3` String (literal), `4` String list, `5` Database record, `6` Array (COM), `7` Float, `8` COM object. Only `5` appears in the samples; the rest follow the documented order. |
| `userval` | The **JSON form** of the value, for record (and list) variables: `{"ExplorableRooms":32902,"Home":5,"RoomKind":["city","field",…]}` (VERIFIED: all 31 record variables of the 2021 package, whose `val` holds the same data as a string list). Empty for other types. azMUD keeps it (`cmud.json`) and drops it when the value is edited, so cMUD does not load a stale JSON form. |
| `opt` | bit 0 = **Use Default** (INFERRED: set on the three variables of the 2021 package that are reset on load: `myTunes` with a `<defval>`, `dbtemp`, `MobDataTemp`; on no other) |
| `options` | `<arglist>` for "inline functions" created by `#VARFUNC` (help: "Params: named arguments for user-defined functions"); `<defval>` = the **default value** (VERIFIED: `MovementData` `<defval>InSpeedwalk=0\|LastRoom=Unknown</defval>`, `RoomWalkData`, `myTunes` `<defval>0</defval>`) |

Value encodings:

- String list: items joined with `|`. An item that contains `|` or other special characters is wrapped in `"..."`, e.g. `clantalk="Personal|Clan"` inside a record.
- Database record (table): `key=value|key=value|...`. Values may be double-quoted.
- Example, `Channels.pkg` `channelData`: `newbie=Helper|clantalk="Personal|Clan"|helper=Helper|gclan=C...`
- Example, `Mapper.pkg` `mapData`: `exits=ESW|lastSearch=[Name] like '%anthrox%'|pageNo=1|roomNa...`
- cMUD 3 also supports nested lists and tables in JSON. The XML export writes a `<json>` element next to `<value>`. The help says the package stores both forms when "Output compatible string lists" is on. The package keeps the JSON form in `userval` (VERIFIED, 2021).

### 4.5 kind 5: trigger

| Column | Use |
|---|---|
| `name` | **Pattern** (zScript pattern, or a regex if the regex bit is set) |
| `idname` | Trigger ID (e.g. `RaiseSpellOff`), or the pattern again if no ID was given |
| `val` | Script |
| `subkind` | **Trigger (state) type**. VERIFIED enum from the COM type library, `cTrigStateType`, with `3` confirmed by samples. See the table below. |
| `priority` | Order |
| `enabled` | -1/0 |
| `opt` | **Trigger option bitfield**. See below. |
| `state` | Current state (0) |
| `options` | `<TrigColor>` (line colour), `<mru>` (test lines). The `param` value for Within Lines, Skip, Wait and similar types is not seen in the samples; it is probably in `userint` or `options` (UNVERIFIED). |

`subkind` values (trigger state types):

| value | Type (help name) | `#TRIGGER`/`#COND` option keyword |
|---|---|---|
| 0 | Pattern | (default) |
| 1 | Expression | `Exp` (help: `#TRIGGER (expr) {...}`) |
| 2 | Alarm | (`#ALARM`) |
| 3 | Command Input | (`#ONINPUT`). VERIFIED: Lasertag `^([neswud])([a-z])$` → `shoot %1 %2`, and Mapper `$` → `pr` |
| 4 | Skip Lines | `Skip` |
| 5 | Wait | `Wait` |
| 6 | Loop Pattern | `LoopPat` |
| 7 | Loop Lines | `LoopLines` |
| 8 | Loop Expression | `LoopExp` |
| 9 | Duration | `Dur` |
| 10 | Manual | `Manual` |
| 11 | Within Lines | `Within` |
| 12 | MXP | (`#MXPTRIG`) |
| 13 | RegEx (the "regex" type from the zMUD-era COM enum) | `#REGEX` |
| 14 | ReParse | `reparse` |
| 15, 16 | Probably Telnet and one of GSL/MCP (in the help's type list but not in the COM enum). UNVERIFIED | |
| 17 | **GMCP**: the pattern is the GMCP package name. VERIFIED (2021: `room*` → `#tag name %gmcp.room.info.name`…, `comm.channel*` → `#window %gmcp.comm.channel.chan …`) | `gmcp` |

Trigger `opt` bits. Samples:

| opt | binary | Trigger |
|---|---|---|
| 137 | 1000 1001 | user trigger `glaze over`, ordinary pattern |
| 139 | 1000 1011 | Command Input trigger, pattern `$` |
| 158 | 1001 1110 | auto-login triggers `What be thy name, adventurer? ` and `Password: `, which fire on a prompt (no newline) |
| 193 | 1100 0001 | Clickable URLs regex triggers (`#SUB`) |
| 201 | 1100 1001 | Eventhandler regex triggers |
| 203 | 1100 1011 | Lasertag regex Command Input trigger |
| 233 | 1110 1001 | Eventhandler regex triggers whose pattern starts `^%e` (ANSI) |

Resulting bit assignments:

| bit (value) | Meaning | Status |
|---|---|---|
| 6 (64) | Regular expression | VERIFIED: set on exactly the regex patterns |
| 5 (32) | ANSI trigger ("color" option; the pattern contains `%e` escape codes) | VERIFIED: set on exactly the `%e` patterns |
| 7 (128) | Set on every sample. Probably a default-on option: "Trigger on Trigger" (default on) or "enabled at startup". | INFERRED |
| 0 (1) | Set on every trigger except the prompt-only auto-login triggers. Probably "Trigger on Newline" (default on; `nocr` clears it). | INFERRED |
| 1 (2) | Set on the auto-login (prompt) triggers and on both Command Input triggers. Probably "Trigger on Prompt". | INFERRED |
| 3 (8) | Set on everything except the Clickable URLs `#SUB` triggers. Candidates: Trigger-on-Trigger, case sensitivity. | UNVERIFIED |
| 2 (4), 4 (16) | Set only on the auto-login triggers. Candidates: case sensitive, verbatim (the pattern contains a literal `?`). | UNVERIFIED |
| 8+ | Stop further processing, Repeat within line, Verbatim, Case, Line colour, Disable on startup, Temp, Not saved | UNVERIFIED: no sample |

The complete list of options that must fit into these bits is in the help ("Editing Triggers" and `#TRIGGER`). The UI names map to `#TRIGGER` option keywords and to XML attributes as follows:

| UI option | `#TRIGGER` keyword | XML attribute |
|---|---|---|
| Case Sensitive | `case` | `case="true"` |
| ANSI Trigger | `color` | (unknown) |
| Verbatim | `verbatim` | (unknown) |
| Trigger on Trigger | `notrig` clears it | (unknown) |
| Stop further processing | `stop` | (unknown) |
| Repeat within line | (no keyword) | `repeat="true"` |
| Regular Expression | `regex` | `regex="true"` |
| Trigger on Newline | `nocr` clears it | `newline="false"` |
| Trigger on Prompt | `prompt` | `prompt="true"` |
| Line Color | `line=color` | (unknown) |
| Disabled | `disable` | `enabled="false"` |
| Temporary | (no keyword) | `temp="true"` |
| Not saved | (no keyword) | `saved="false"` |

The Lua trigger object (help, "Lua > Triggers") exposes the same flags under their internal names: `waitcr` (newline), `bothcr` ("prompt trigger ... left over from zMUD"), `isregex`, `isexp`, `iscommand` (#ONINPUT), `isalarm`, `verbatim`, `iscolor` (ANSI), `exclusive` (stop further processing), `trigcolor` (line colour), `curcond` (current state number) and `condkind` (current state type).

Recommendation for importers: implement regex (64), ANSI (32), newline (1) and prompt (2) as given. For the rest, keep the raw `opt` value and expose a diagnostic when a bit other than 0, 1, 3, 5, 6 or 7 is set. More sample packages with known options would settle the remaining bits. The fastest way to get them is to create triggers with known options in cMUD 3.34 and diff the `opt` values.

**Multi-state triggers** (`#COND`): the XML export nests states as child `<trigger>` elements (§6 in `cmud-other-files.md`). In the pkg each extra state is a `kind=5` row with `parent` = the first state's `id`, `owner` = the trigger's class, `subkind` = the state type, `userint` = its parameter, `priority` and `state` = the trigger's priority + the state number (at creation), and `idname` = the state's own ID (`onPupComplete`, `mainPromptTriggerLine2`, `exploredWorldExplored`) or its pattern. VERIFIED: 13 states in 7 triggers of the 2021 package, e.g. trigger 193 (`onQRequest`, priority 3360, class 188) with six Pattern states 194..199 (priorities 3361..3366, `userint` 1, 6, 1, 1, 2, 1), and trigger 279 with a Within Lines state 280 (`subkind` 11, `userint` 8).

### 4.6 kind 6: macro (key binding)

| Column | Use |
|---|---|
| `name`/`idname` | Key name as cMUD displays it: `F1`, `KEY5` (keypad 5), `ADD`, `SUB`, `CTRL-KEY8`, `CTRL-ALT-F1` |
| `subkind` | Key code, or 0: cMUD 3.34 session packages store 0 for every macro (2021: all 27, `F1`, `CTRL-UP`, `SHIFT-CTRL-DOWN` …), so the key is the `name`. In the older samples it is VERIFIED that it equals the Windows virtual-key code for unmodified keys: `97`..`105` = VK_NUMPAD1..9 (`KEY1`..`KEY9`), `107` = VK_ADD (`ADD`), `109` = VK_SUBTRACT (`SUB`), `112`..`123` = VK_F1..F12. With modifiers it is probably a Delphi `TShortCut`: VK + `0x2000` Shift + `0x4000` Ctrl + `0x8000` Alt (INFERRED from Delphi convention). You can always reconstruct the key from `name`. |
| `val` | Script |
| `opt` | Macro options: Send to MUD, Append to command line, Daisy Chain (help, "Editing Macros"). Samples: `2` for F-keys running aliases and for `KEY5` `look`; `3` for the keypad direction macros. The help says cMUD's default keypad macros use Daisy Chain, so bit0 (1) is probably **Daisy Chain** (INFERRED). bit1 (2) is set on all samples, meaning unknown (UNVERIFIED). |

### 4.7 kind 8: direction

The stock "English Directions" package shows the whole encoding:

| id | name | subkind | opt / userint | val |
|---|---|---|---|---|
| 2 | `n` | 0 | 115 (`s`) | `n\|north` |
| 3 | `s` | 4 | 110 (`n`) | `s\|south` |
| 4 | `w` | 6 | 101 (`e`) | `w\|west` |
| 5 | `e` | 2 | 119 (`w`) | `e\|east` |
| 6 | `u` | 8 | 100 (`d`) | `u\|up` |
| 7 | `d` | 9 | 117 (`u`) | `d\|down` |
| 9 | `h` | 7 | 108 (`l`) | `nw\|northwest` |
| 10 | `j` | 1 | 107 (`k`) | `ne\|northeast` |
| 11 | `k` | 5 | 106 (`j`) | `sw\|southwest` |
| 12 | `l` | 3 | 104 (`h`) | `se\|southeast` |

- `name` = the **single speedwalk character** (help, "Directions"). The stock diagonals are `h`=nw, `j`=ne, `k`=sw, `l`=se.
- `subkind` = **mapper direction code**, the same enum as the map's `ExitTbl.DirType`: 0 n, 1 ne, 2 e, 3 se, 4 s, 5 sw, 6 w, 7 nw, 8 u, 9 d, 10 other, 11 none. VERIFIED against the COM `cMapDirType` enum.
- `userint` = ASCII code of the **reverse direction character** (0 if none). The stock package repeats it in `opt`; cMUD 3.34 session packages leave `opt` 0 (2021: `n` `userint 115`, `opt 0`). Read `opt`, else `userint`; azMUD writes back whichever form the row had.
- `val` = string list of the MUD commands for this direction. The first item is what speedwalking sends (INFERRED); every item is recognised by the mapper as a movement in this direction (INFERRED).

### 4.8 kind 7: button (no sample)

Button type enum (COM `cButtonType`, VERIFIED): `0` Push, `1` Toggle, `2` Multi-state, `3` Gauge, `4` Separator, `5` Menu. It is probably stored in `subkind` (UNVERIFIED, by analogy with the other kinds). The XML attributes seen in forum exports show the property set to expect: `type`, `variable`, `autosize`, `width`, `height`, `toolbar`, `margin`, `inset`, `toolstyle`, `color`, `gaugelowcol`, `gaugebackcol`, `priority`, and child elements `<caption>`, `<value>`. In the pkg these are probably in `options` XML.

### 4.9 kind 12: event handler

| Column | Use |
|---|---|
| `name`/`idname` | Event name: a predefined event (`onConnect`, `onLoad`, ...) or any user name raised with `#RAISEEVENT`. Several handlers can share a name. |
| `val` | Script |
| `options` | `<arglist>` named arguments |
| `priority` | Order among handlers |

### 4.10 kind 14: location object (map marker)

`aardwolf.pkg` id 17: `kind=14, subkind=16711680, name='forestseer', val='11916', userval='{AC2BB904-...}'`.

- `name` = location name (a character name here). Scripts reference it as `:forestseer` in place of a room number (`#WALK :Party`; help, "New Mapper").
- `subkind` = marker colour as a Delphi `TColor` (BGR). `16711680` = `0xFF0000` = `clBlue`, which is the documented default colour ("By default the marker has a blue color").
- `val` = current room: `ObjectTbl.ObjId` in the map database. `11916` = "A wooden Bridge".
- `userval` = GUID of the map object (`kind=0` row with `<mapdb>`). This is how a location selects its map database.

---

## 5. Reading algorithm (importer outline)

1. Open the file with SQLite 3. If the header says SQLite 2, report it as unsupported for now (§1.2).
2. `SELECT * FROM settings ORDER BY parent, priority, id`. Coerce `''` to NULL in the integer columns.
3. Build the tree: rows with `parent=1048575` are roots. Attach the others by `parent`.
4. Decode each row by `kind` (§4). Keep `opt`, `flag`, `valkind`, `state`, `userint` and `options` as raw data on the imported object, so that information you do not model yet is not lost.
5. Read `desc` for the package name and version, and `config` as opaque preferences.

Useful queries:

```sql
-- all triggers with their folder path, one level up
SELECT t.id, c.name AS folder, t.name AS pattern, t.idname AS id_name, t.subkind AS type,
       t.opt, t.enabled, t.priority, t.val AS script
FROM settings t LEFT JOIN settings c ON c.id = t.parent
WHERE t.kind = 5 ORDER BY t.priority;

-- decode the verified trigger bits
SELECT name, opt, (opt & 64)>0 AS regex, (opt & 32)>0 AS ansi,
       (opt & 1)>0 AS newline_inferred, (opt & 2)>0 AS prompt_inferred
FROM settings WHERE kind = 5;

-- variables with type
SELECT name, CASE subkind WHEN 0 THEN 'auto' WHEN 1 THEN 'int' WHEN 2 THEN 'str-expanded'
  WHEN 3 THEN 'str-literal' WHEN 4 THEN 'list' WHEN 5 THEN 'record' WHEN 6 THEN 'array'
  WHEN 7 THEN 'float' WHEN 8 THEN 'com' END AS vtype, val FROM settings WHERE kind = 3;
```

---

## 6. `pkgcache.db` / package library cache

This is the local cache of the online "Shared Package Library". It is not needed for importing scripts.

- `references/Packages/pkgcache.db` (2006) is **SQLite 2** (§1.2). The cMUD 3.34 installer ships an empty SQLite 3 version (after v2.32, "Upgraded Package Library database to SQLite 3").
- Schema (both versions; the SQLite 3 one adds `minvers`, `maxvers`, and `config(id, vers, lastupdate)`):

```sql
CREATE TABLE packages (id INTEGER PRIMARY KEY, pkgid INTEGER, category INTEGER, author INTEGER,
  mud INTEGER, name VARCHAR(255), desc TEXT, totalcount INTEGER, totalpoints INTEGER,
  dateadded INTEGER, datemodified INTEGER, version VARCHAR(32), [minvers INTEGER, maxvers INTEGER,]
  installedversion VARCHAR(32), installedpath VARCHAR(255), state INTEGER, whatsnew TEXT);
CREATE TABLE authors (id INTEGER PRIMARY KEY, userid INTEGER, name VARCHAR(255), datemodified INTEGER);
CREATE TABLE categories (id INTEGER PRIMARY KEY, catid INTEGER, name VARCHAR(255), datemodified INTEGER);
CREATE TABLE muds (id INTEGER PRIMARY KEY, mudid INTEGER, name VARCHAR(255), datemodified INTEGER);
CREATE TABLE comments (id INTEGER PRIMARY KEY, pkgid INTEGER, author INTEGER, commentid INTEGER,
  rating INTEGER, subject VARCHAR(255), comment TEXT, datemodified INTEGER);
```

- Dates are Unix epoch seconds, e.g. `1149206940`. `pkgid`/`userid`/`catid`/`mudid` are server-side ids. `installedpath`/`installedversion` record local installs. `authors`/`categories`/`muds` row 0 is `<All>`.
- Sample content: 1 package ("Sample Scripts", category Tutorials, MUD "Realms of Despair"), 30 authors, 0 comments.

---

## 7. Other files shipped in the installer that share this schema

`cmudpro334_setup.exe` is an NSIS installer that uses raw deflate, and it can be unpacked. It contains:

- Three stock packages in SQLite 3 with the schema above: English Directions, English Keypad and Clickable URLs.
- An empty package-library cache.
- The help database, with table `articles`.
- The **command syntax DB**, with tables `commands` and `params`. Every command and function is listed with its minimum abbreviation and argument kinds. Used by `docs/reference/zscript-commands.md` and `docs/reference/zscript-functions.md`.


## 8. Corrections found while implementing the importer

- **The format-version `config` row is `pid=1, id=0, parent=NULL, valint=3`,** not `id=1` as §2.3 says. This matches all samples.
- **Encodings the importer chose without confirming them.** All samples round-trip with these choices. Test packages made in cMUD 3.34 are needed to confirm them.
  - `valkind` 1 is read as Lua.
  - Macro option bits: 1 = daisy chain, 2 = send, 4 = append.
  - Class option bits above bit 0 follow the `#CLASS` keyword order.
  - Multi-state trigger conditions were written as kind-5 rows with `owner` pointing at the first state. The 2021 package showed cMUD's layout (`parent` = the first state, `owner` = the class, §4.5); since October 2026 azMUD writes that, and still reads the old form.

## 9. azMUD model mapping

Every kind is now a first-class setting in azMUD's Core model (`AzMud.Core.Model`); the importer keeps the original rows only
to write packages back byte for byte. The full column mapping is in `src/AzMud.Import/README.md` ("Where cMUD data goes").
Choices that go beyond the evidence above:

- **Kind 0/1 `val`** is read as the object's or class's OnEnable script (`ClassFolder.OnEnableScript`); `Combat.pkg`'s
  module has a script there (§4.1). No column is known for the OnDisable script (§4.2), so it is not written to packages.
- **Kind 0 object type** maps to `ClassFolder.ObjectType` (`Window`, `Module`, `Map`) using the heuristic of §4.1.
- **Class `opt`** maps all six `#CLASS` options to `ClassFlags` in keyword order (bit 0 inferred, the rest guesses).
- **Trigger `subkind`** maps to `Trigger.TriggerType` / `TriggerCondition.ConditionType` one to one (RegEx 13 is a Pattern
  with a regex pattern; Command Input 3 also sets the OnInput flag). GMCP is 17 (§4.5); Telnet has no known code and is
  written as Pattern with a warning. `userint` is the state parameter (`Trigger.Param`), `<TrigColor>` the line colour.
- **Variable `subkind`** maps one to one to `VariableType` (2 = `ExpandedString`, 3 = `String`, 6 = `Array`,
  8 = `ComObject`). azMUD's own `Expression` type is written as 2.
- **Direction `subkind`** 0..9 equal AzMud.Core's `Direction`; 10 (other) is `Direction.Other`, and 11 (none) is a
  direction setting whose `MapDirection` is null. Core's `In`/`Out` are written as 10.
- **Location `subkind`** (a BGR `TColor`) is converted to an RGB colour; `val` is the room key.
- **Kinds 9, 10 and 13** (menu item, tab word, function) are read as `MenuItem` (`name` = caption, `idname` = id),
  `TabWord` (`name`, `val`) and `FunctionSetting` (`name`, `val`, `<arglist>`). The 2021 package confirms menu items
  and functions (§10); no sample has a tab word.
- **Buttons**: `subkind` is the button type; `options` tags other than the known ones are kept as `button.<tag>`
  extensions and written back as tags.
- **`config`** 51 (session icon), 141-155/164/168 (MUD colour codes: the 15 code letters in DOS colour order 1..15, the
  prefix, enabled) are mapped to `Profile.SessionIcon` and `Profile.ColorCodes`. The prefix Aardwolf stores is `@F`; azMUD
  uses its first character as the code escape.

## 10. The 2021 session package (`references/new-cmud/CMUD/Aardwolf/Aardwolf.pkg`)

The user's own Aardwolf package, cMUD 3.34, 809 rows (`<minvers>300</minvers><maxvers>399</maxvers>`): 68 objects
(50 modules such as `Mapper`, `Portal`, `Quest`, `Spellup`, the map object, the session window and 16 channel windows), 100 classes, 47 aliases, 53
variables, 82 paths, 286 trigger rows (269 triggers, 13 extra states, 4 alarms), 27 macros, 6 directions, 1 menu item,
102 events, 36 functions and 1 location; the `config` table has 77 rows (per-window preferences, `parent` = the window).
`Aardwolf-works.pkg` and `Aardwolf-darkside.pkg` are the same package saved on two other machines three months earlier.

It is the first sample with multi-state triggers, GMCP triggers, record variables with a JSON form, Use Default
variables, Lua functions, paths, functions and a menu item, and it corrected four guesses of the importer (§4.4, §4.5,
§4.6, §4.7). azMUD imports it, and the shared packages of the same folder, with no warnings, and writes all of them back
with identical `settings`, `config`, `desc` and `views` tables (`SamplePackageTests`; the fixes of October 2026: the
states' parent/owner and IDs, trigger type 17, the variables' JSON form, default value and Use Default, and the
directions' `opt`). `Aardwolf_2021_session_package_multi_state_gmcp_and_json_variables` spot-checks it.

How the user's mapper works (useful for the mapper): GMCP triggers tag the room (`#tag name`, `#tag exit`), the
`onRoomInfo` event sets the room kind from the GMCP terrain (`%roomkind($RoomKey, %ismember($RoomInfo.terrain,
@MapData.RoomKind))`), a `{rdesc}`…`{/rdesc}` trigger pair updates descriptions in Map mode, and the `port` alias reads
`%roomflags` (the map's `UserStr`) to refuse portals in `NoPortal` rooms. Door links call the alias
`opendoor $Direction, $DoorFlags, $IsLocked` through the map's door scripts (cmud-map-dbm.md §6).

