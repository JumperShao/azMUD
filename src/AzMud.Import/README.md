# AzMud.Import

Settings import, export and persistence for azMUD. The top goal is **fidelity**: a user's existing cMUD package must
import losslessly and export back to cMUD unchanged.

Format references: `docs/formats/cmud-package-pkg.md`, `docs/formats/cmud-other-files.md`,
`docs/reference/zscript-language.md`, `docs/reference/zscript-commands.md`.

## Entry point

```csharp
SettingsImportResult r = SettingsImporter.Import(path);   // file or cMUD session folder
Profile profile = r.Profile;                              // Core model: every setting azMUD understands
CmudProfileData data = r.Data;                            // original package rows etc. for lossless export (also: profile.GetCmudData())
IReadOnlyList<ImportWarning> warnings = r.Warnings;
IReadOnlyList<DirectionSetting> dirs = r.Directions;      // shorthand for profile.All<DirectionSetting>()
```

`SettingsImporter.DetectFormat(path)` recognises, by header first, then content, then extension:

| Format | Detection | Reader |
|---|---|---|
| cMUD 3.x package `.pkg` | `SQLite format 3\0` header | `CmudPackageReader` |
| cMUD 1.x/2.x package (SQLite 2) | `** This file contains an SQLite 2` header | throws `UnsupportedLegacyPackageException` ("created by an early cMUD beta; open and re-save it in cMUD 3.x") |
| cMUD XML (`<cmud>` or bare setting elements) | content, `.xml` | `CmudXmlReader` |
| zMUD/cMUD text script (`#ALIAS`...) | content, `.txt`/`.zsc`/`.cmd`/`.set` | `ZScriptTextReader` (with `CmudImportOptions.ZMudSource`, converted from zMUD syntax) |
| azMUD native JSON | `"format": "azmud-profile"`, `.json` | `NativeProfileSerializer` |
| cMUD session folder | directory containing a `.pkg` | `CmudSessionImporter` |
| mapper `.ini` | `.ini` | options only |
| zMUD binary `.MUD` settings | binary content (`ZMudSettingsFile.LooksLikeMud`) | `ZMudSettingsReader` (converted from zMUD, with a Compatibility Report) |

Fatal problems throw `SettingsImportException` (or a subclass). Everything else is an `ImportWarning` with a severity
(`Info` = relies on an inferred/unverified encoding, `Warning` = not exactly representable, `Error` = skipped) and a stable
code from `ImportWarningCodes`.

## Where cMUD data goes

Everything azMUD understands is modelled in the Core `Profile` (`AzMud.Core.Model`):

| cMUD | Core |
|---|---|
| kind 0 window / module / map object | `ClassFolder` with `ObjectType` `Window`/`Module`/`Map`, `Guid` (`userval`), `OnEnableScript` (`val`) |
| kind 1 class | `ClassFolder`: `Flags` = all six `#CLASS` options (`opt` bits in keyword order), `OnEnableScript` (`val`, UNVERIFIED) |
| kind 2 alias | `Alias`: `Parameters` (`<arglist>`), `AutoAppend`, `ParseArguments` (no known pkg bit; XML/Lua only) |
| kind 3 variable | `Variable`: `Type` (all nine cMUD types, exactly: `subkind`), `DefaultValue` (`<defval>`; `userval` in the older guessed layout), `UseDefault` (`opt` bit 0), `Parameters` (`<arglist>`, #VARFUNC), `Sorted` (XML), the JSON form (`userval`, cMUD 3.34; or `<json>`) in `Extensions["cmud.json"]`, dropped on write when the value was edited |
| kind 4 path | `PathSetting` |
| kind 5 trigger | `Trigger`: `TriggerType` (`subkind`, every type; 17 = GMCP), `Param` (`userint`), `LineColor` (`<TrigColor>`), `Flags` (newline/prompt/ANSI/regex bits; `Verbatim`, `NoTriggerOnTrigger`, case, repeat, stop, temp from XML/text), states as `Conditions` (rows whose `parent` is the trigger; `TriggerCondition.Name` = the state's `idname` ID); alarm-type rows are `Alarm` settings |
| kind 6 macro | `Macro`: `Options` (`opt` bits 1 daisy chain, 2 send, 4 append) |
| kind 7 button | `Button` (`Type` = `subkind`, `Variable`, `ToolTip`, `OffCaption`/`OffScript`) or `Gauge` (`LowExpression`); other options tags / XML attributes in `Extensions["button.*"]`/`["gauge.*"]` |
| kind 8 direction | `DirectionSetting` in its class (`name` char, `opt`/`userint` reverse char (cMUD 3.34 leaves `opt` 0; kept so), `subkind` map direction: 0-9 as Core, 10 → `Direction.Other`, 11 → null, `val` commands) |
| kind 9 menu item | `MenuItem` (`name` caption, `idname` id, `val` script) - no sample, UNVERIFIED |
| kind 10 tab word | `TabWord` (`name` word, `val` value) - no sample, UNVERIFIED |
| kind 11 status item | `StatusBarItem` |
| kind 12 event | `EventSetting`: `EventName` (`name`), `Name` = the optional id (`idname` when it differs), `Parameters` |
| kind 13 function | `FunctionSetting` (`Parameters` from `<arglist>`, script, language) - UNVERIFIED code |
| kind 14 location | `LocationSetting` (`RoomId` from `val`, `Color` from the TColor `subkind`, `MapGuid` from `userval`) |
| XML `saved="false"` | `SettingItem.Transient` |
| unknown XML attributes / children | `Extensions["xml:@attr"]` / `Extensions["xml:child"]` (written back to XML) |
| config 51, 141-155/164/168, 294, 397 | `Profile.SessionIcon`, `Profile.ColorCodes`, `Profile.MapFile`, `Profile.Character` |

**`CmudProfileData`** (attached to the `Profile` instance with `profile.GetCmudData()`, a `ConditionalWeakTable`,
persisted by the native store and used by the exporters) now keeps only what is needed to write a package back byte
for byte:

- `Items[settingId]` → `SettingExtras`: the original pkg row (`PackageRow`, every column exactly, including the
  NULL / `''` / `0` distinction and bits azMUD does not know), and the rows of each trigger state (`Conditions`).
- `Package` (desc table), `Config` (config table, verbatim; the known entries are also mapped to the profile), `Views`.
- `Unsupported` (`PreservedSetting`): rows of unknown kind codes and unknown XML elements, kept verbatim for export.

Package tree mapping: the package's **primary window** (first top-level window) becomes `Profile.Root`
(`CmudImportOptions.FlattenPrimaryWindow`), with `Root.ObjectType = Window` and its GUID. Every other top-level object
(modules, child windows, the map object) becomes a top-level `ClassFolder` with its `ObjectType`. Class paths like
`Mapper/Data` therefore resolve with `ResolveClass`. Siblings are ordered by `priority`, then `id`, as cMUD does; the
root's own settings come before the other top-level objects.

Scripts are converted CRLF → LF on import (`NormalizeLineEndings`) and back to CRLF on export.

## Package export

`CmudPackageWriter.Write(profile, path)` writes SQLite 3 with the exact cMUD schema (verbatim `CREATE` statements, page size
1024), to a temp file that is renamed into place. Each row starts from the original row when there is one; each
model-derived column keeps the original cell when it still decodes to the model value, and unknown bits and columns are
copied unchanged. Original ids are kept, and new settings get fresh ids. **All 31 SQLite 3 sample packages (the 14 older
ones and the 17 of the user's 2021 cMUD folder, `references/new-cmud/CMUD/`) are written back with byte-identical
`settings`, `config`, `desc` and `views` contents**, both directly and via the native JSON format.

Settings marked `Transient` ("not saved") are skipped, with everything inside a transient class. Values without a known
encoding (a class's OnDisable script, Verbatim and other trigger options without a known bit, the Telnet trigger type,
azMUD's Expression variable type) are reported as `not-representable` warnings.

`CmudXmlWriter.Write(profile)` exports cMUD XML (for cMUD's File/Import or paste). Transient settings are exported with
`saved="false"`; directions, menu items, class scripts and locations use azMUD's unverified element layout (`<dir>`,
`<menu>`, `<onenable>`, `<location>`).

## Native persistence

`NativeProfileSerializer` and `ProfileStore` (`AzMud.Import.Native`):

- JSON through System.Text.Json source generation (AOT-safe). Output is indented and deterministic, with relaxed escaping.
  The settings tree is nested with a `type` discriminator. Defaults are omitted. Multi-line scripts are written as
  arrays of lines, so a diff shows one line per script line.
- `"format": "azmud-profile", "formatVersion": 2`. `ProfileMigrations` upgrades older documents, and newer versions are
  refused. Version 1 kept cMUD properties in per-setting `cmud` objects, modules as a `Module` class flag, parameters in
  setting names and directions/locations in `cmud.directions`/`cmud.locations`; the 1 → 2 step moves all of them into the
  model.
- Every setting kind has a `type` (`class`, `alias`, `trigger`, `variable`, `alarm`, `macro`, `button`, `event`, `path`,
  `gauge`, `status`, `function`, `menu`, `tab`, `direction`, `location`), and every setting may have `extensions`.
- `Transient` settings are never written. The password is written only when `Profile.SavePassword` is set (TODO: keep
  it in the macOS Keychain instead); connection options (`useTls`, `allowInvalidCertificates`), `sessionIcon` and
  `colorCodes` are saved.
- cMUD rows are stored as **residuals**: only the columns that differ from what the writer would synthesize from the model
  (usually just `id` and a few `''`/unknown-bit cells). With nearly everything modelled, residuals are small.
- Hand editing is tolerated: comments, trailing commas and any property order are accepted.
- `ProfileStore(dir)`: `Save(profile)` writes one `<name>.azmud.json` per profile, atomically (temp file, flush, rename).
  It also has `Load`, `List`, `Exists` and `Delete`.

## Text scripts

`ZScriptTextReader` is a lightweight definitions extractor, **not an interpreter**. The tokenizer handles braces,
parentheses, quotes, the `~` escape, `;` and newlines. It recognises #ALIAS, #TRIGGER/#ACTION, #TEMP, #REGEX, #ONINPUT,
#MXPTRIG, #CONDITION, #VARIABLE/#NEWVAR, #VARFUNC, #CLASS, #MODULE, #KEY and `<KEY>=cmd`, #ALARM, #EVENT, #BUTTON, #GAUGE,
#STATUS, #PATH, #DIRECTION, #FUNCTION, #MENU, #TAB and #TEMPVAR (a transient variable), with cMUD minimum abbreviations,
class arguments, option lists (`prompt|nocr|case|verbatim|notrig|color|disable|stop|regex|pri=N|param=N|line=c|<type>`)
and named parameters `name($a,$b)` (stored in `Parameters`). #VARFUNC creates an expanded-string variable with
parameters; #FUNCTION a `FunctionSetting`. Other statements are counted and skipped.

### zMUD source (`CmudImportOptions.ZMudSource`)

cMUD cannot read zMUD text exports at all (help, "Importing zMUD files", KB 2843); it converts `.MUD` files and then
runs its Compatibility Report (KB 2786). azMUD's text reader offers the same for zMUD text exports:
`SettingsImporter.Import(path, new CmudImportOptions { ZMudSource = true })` or
`ZScriptTextReader.Read(text, path, name, zmudSource: true)`. Without the option a text file is read as cMUD, unchanged.

- Definitions: every alias gets Auto Append (KB 2681). The special aliases `atconnect`, `atdisconnect`, `atexit`,
  `onroomenter`, `onroomcreate` and `onwalkend` become the matching events (KB 2736). `#FUNC` is zMUD's inline function,
  so it is imported as #VARFUNC (KB 2994). zMUD's class specifiers are swapped: `./x` is the root and `/x` the current
  class (KB 2626). `#VAR x [expr]` stores `(expr)` (KB 2623).
- Scripts (aliases, triggers and their states, events, alarms, keys, buttons, menus) go through `ZMudScriptConverter`,
  a text rewriter that keeps everything else byte for byte. It changes single `|`/`&` in expressions to `||`/`&&`
  (KB 2625; `{a|b}` lists, quotes and `&Field` are left alone), `[expr]` arguments of #VAR/#ADD/#MATH to `(expr)`,
  `<@var>` to a `$var` local assigned before the statement and `<%1>` to `%1` (KB 2623), `@var = value` to `var =
  value` (KB 3003), `@./x`/`@/x` references (KB 2626), nested `#FUNC` to `#VARFUNC`, and `#GAG` in an #ONINPUT script to
  `#NOINPUT` (KB 2739).
- Reported, not changed: `%%1`/`@@var`, other `<...>` and `[...]` expressions, #GALIAS/#GVAR, #MENU with a menu path,
  #T+/#T- of a class the file does not define, #VAR with a bare expression, lines that are only a parameter
  (`{%i}`), #PRIORITY and %lastcom.
- The result has a `CompatibilityReport` (`Issues`: Converted, Warning, Info, with the setting and the line; `ToText()` is
  the text the App shows or saves). Every issue is also an `ImportWarning` (`zmud-converted` Info, `zmud-compat`
  Warning, `zmud-note` Info). The report does not syntax-check the scripts (AzMud.Import has no zScript parser).
- **Detection** (`ZMudSourceDetector.Detect(text)`, `DetectFile(path)`: null for anything but a text export): the text is
  read as a zMUD source and the conversions only zMUD syntax needs are counted (`@var = value`, `[expr]`, `<@var>`,
  `%%1`, single `|`/`&`, the special aliases, #GALIAS/#GVAR, #MENU with a menu path). Constructs both clients accept
  (Auto Append, class paths, `#FUNCTION`, `#GAG` in #ONINPUT, a bare #VAR expression) are not evidence. The App's
  File › Import uses it to propose the conversion (`IsLikely`, with the first sentences of the findings as `Evidence`).
- **One script** (`ZMudSourceDetector.DetectScript(script, inputTrigger)`): the same conversions run over one setting's
  script without changing it, and the zMUD-only constructs found are the `Evidence` (the full messages);
  `SpecialAliasEvent(name)` names the cMUD event that replaced a zMUD special alias (`atconnect` → `onConnect`). The
  App's Tools › Check Scripts (the package-wide Compatibility Report) uses both, beside its own zScript parse of each
  script.

### zMUD settings files (`.MUD`)

`ZMudSettingsFile.Read(path)` decodes a zMUD binary settings file (docs/formats/zmud-mud-file.md; both layouts seen in
the files shipped with zMUD 7.21): classes, macros, aliases, variables, paths, triggers, directions, buttons and the
status line. `ZMudSettingsReader.ReadFile(path)` (what `SettingsImporter.Import` uses for `SettingsFormat.ZMudSettings`)
converts them as cMUD does when it converts a `.MUD`: `|` class paths nest, aliases get Auto Append, the special aliases
become events, scripts go through `ZMudScriptConverter`, `[expr]` values become `(expr)`, macros get zMUD key names,
type-2 triggers become alarms, and the result has a Compatibility Report. Option bytes with values no sample has are
reported as `unverified-bits` Info warnings; the child windows, colours, speed menu, tab completion and preferences at
the end of the file are not read (an Info warning says so). Detection is by content (`ZMudSettingsFile.LooksLikeMud`),
so the extension does not matter; a binary `.mud` that is not one of the known layouts throws `UnsupportedFormatException`.

## Session folders

`CmudSessionImporter.ImportFolder(dir)` reads `<folder>.pkg` (otherwise the largest non-`_bak` SQLite 3 package), resolves
the map (`config` 294 / `<mapdb>` / the only `.dbm`) to a full path, and loads `<pkg>.ini` and `<map>.ini` into
`Profile.Options` (`cmud.sessionIni.*`, `cmud.mapIni.*`). It also records the description, icon, layout and toolbar files.
cMUD keeps host/port in its global session list, not in the folder. They are taken from the primary window's
`<host>/<Port>` when set, otherwise from a `sessions.db` in the folder or a parent folder, which also supplies the
character name and password when it has them. If neither exists, a `missing-connection` warning is raised.

`CmudSessionsDb.Read(path)` reads that list (also used by the app's Import cMUD Sessions): cMUD 3.x's `chardb` (one row
per session; `Filename` = the package) joined with `hosts` through `hostid` when the session's own `Host` is empty, as
cMUD 3.34 stores it (docs/formats/cmud-other-files.md §8), and the session folder found next to `sessions.db` when the
recorded Windows folder does not exist (a data folder copied to another machine). Files without `chardb` are read with
the older heuristic (every table with a host column).

## Unverified encodings (see the format docs)

- Trigger `opt` bits: regex (64) and ANSI (32) are verified; newline (1) and prompt (2) are inferred. Case, repeat, stop,
  temp and verbatim have no known bit. They are kept raw on round trip, and new settings with them get a
  `not-representable` warning.
- Multi-state trigger states are VERIFIED (the 2021 package): `parent` = the trigger, `owner` = its class, `userint` =
  param, `idname` = the state's ID; new states get `priority` = `state` = the trigger's priority + the state number. The
  layout azMUD guessed before (`owner` = the trigger) is still read, and written back in cMUD's.
- `valkind` 1 is Lua (VERIFIED, 2021). Macro `opt` bit 0 is daisy chain and bit 1 is send (inferred), and bit 2 is append (a guess).
  Class `opt` bits beyond bit 0 follow the `#CLASS` keyword order (a guess). Variable `opt` bit 0 = Use Default is
  inferred. Button, status, menu and tab-word columns are unverified, and their raw rows are kept (functions and paths
  are confirmed by the 2021 package).
- Kind 0/1 `val` is read as the object's/class's OnEnable script (Combat.pkg's module has a script there); no column is
  known for the OnDisable script.
- Button options tags other than `offcaption`, `offcommand`, `variable`, `hint`, `gaugemax`, `gaugelow` and `color` are
  read into `button.<tag>` extensions (`gaugelowcol`/`gaugebackcol` → `gauge.lowColor`/`gauge.backColor`) and written back
  as tags.
- Gauge buttons in cMUD's XML keep the value in `<expr>` and the click command in `<value>` (the forum exports in
  `references/extracted/forum-xml`); the reader takes `<expr>` as `ValueExpression` and `<value>` as the
  `gauge.command` extension (`gauge.xmlExpr` marks the form, so the writer writes it back the same way). azMUD's own XML
  (the value in `<value>`) reads as before. A text #BUTTON gauge's On-command is `gauge.command` too.
- Kind-0 object type: `<mapdb>` means a map object, `opt & 256` means a module, anything else is a window.
- Menu items: `name` = caption, `idname` = id, `options` `<submenu>` = the sub-menu class (the last is azMUD's guess).
