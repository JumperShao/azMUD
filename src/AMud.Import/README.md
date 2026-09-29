# AMud.Import

Settings import, export and persistence for aMUD. The top goal is **fidelity**: a user's existing cMUD package must
import losslessly and export back to cMUD unchanged.

Format references: `docs/formats/cmud-package-pkg.md`, `docs/formats/cmud-other-files.md`,
`docs/reference/zscript-language.md`, `docs/reference/zscript-commands.md`.

## Entry point

```csharp
SettingsImportResult r = SettingsImporter.Import(path);   // file or cMUD session folder
Profile profile = r.Profile;                              // Core model
CmudProfileData data = r.Data;                            // everything Core cannot hold (also: profile.GetCmudData())
IReadOnlyList<ImportWarning> warnings = r.Warnings;
IReadOnlyList<DirectionDefinition> dirs = r.Directions;   // for the mapper / speedwalker
```

`SettingsImporter.DetectFormat(path)` recognises, by header first, then content, then extension:

| Format | Detection | Reader |
|---|---|---|
| cMUD 3.x package `.pkg` | `SQLite format 3\0` header | `CmudPackageReader` |
| cMUD 1.x/2.x package (SQLite 2) | `** This file contains an SQLite 2` header | throws `UnsupportedLegacyPackageException` ("created by an early cMUD beta; open and re-save it in cMUD 3.x") |
| cMUD XML (`<cmud>` or bare setting elements) | content, `.xml` | `CmudXmlReader` |
| zMUD/cMUD text script (`#ALIAS`...) | content, `.txt`/`.zsc`/`.cmd`/`.set` | `ZScriptTextReader` |
| aMUD native JSON | `"format": "amud-profile"`, `.json` | `NativeProfileSerializer` |
| cMUD session folder | directory containing a `.pkg` | `CmudSessionImporter` |
| mapper `.ini` | `.ini` | options only |
| zMUD binary `.mud` | binary content | throws `UnsupportedFormatException` (convert it in cMUD first) |

Fatal problems throw `SettingsImportException` (or a subclass). Everything else is an `ImportWarning` with a severity
(`Info` = relies on an inferred/unverified encoding, `Warning` = not exactly representable, `Error` = skipped) and a stable
code from `ImportWarningCodes`.

## Where cMUD data goes

The Core model (`AMud.Core.Model`) is frozen, so anything it cannot represent is kept in **`CmudProfileData`**, attached
to the `Profile` instance (`profile.GetCmudData()`, a `ConditionalWeakTable`), persisted by the native store and used by
the exporters:

- `Items[settingId]` → `SettingExtras`: the original pkg row (`PackageRow`, every column exactly, including the
  NULL / `''` / `0` distinction), plus typed cMUD-only properties: `ArgList`, trigger `StateType`/`Param`/`LineColor`/
  `Verbatim`/`TriggerOnTrigger`/`NotSaved`, `MacroOptions`, `ClassOptions`, `VariableType` (Array/COM/literal vs expanded),
  `Json`, `Sorted`, `AutoAppend`, `ButtonType`, `ObjectType`/`Guid` for windows and modules, per-state extras
  (`Conditions`), and `Properties` for unmodelled XML attributes/children and extra command arguments.
- `Package` (desc table), `Config` (config table, verbatim), `Views`.
- `Directions` (`DirectionDefinition`: speedwalk char, reverse char, `MapDirection`, command list, parent class id),
  `Locations` (`LocationObject`, map markers), `Unsupported` (`PreservedSetting`: menu items, tab words, functions,
  unknown kinds, kept verbatim for export).

Package tree mapping: the package's **primary window** (first top-level window) becomes `Profile.Root`
(`CmudImportOptions.FlattenPrimaryWindow`). Every other top-level object (modules, child windows, the map object) becomes a
top-level `ClassFolder` with `ClassFlags.Module` and `SettingExtras.ObjectType`. Class paths like `Mapper/Data` therefore
resolve with `ResolveClass`. Siblings are ordered by `priority`, then `id`, as cMUD does.

Scripts are converted CRLF → LF on import (`NormalizeLineEndings`) and back to CRLF on export.

## Package export

`CmudPackageWriter.Write(profile, path)` writes SQLite 3 with the exact cMUD schema (verbatim `CREATE` statements, page size
1024), to a temp file that is renamed into place. Each row starts from the original row when there is one; each
model-derived column keeps the original cell when it still decodes to the model value, and unknown bits and columns are
copied unchanged. Original ids are kept, and new settings get fresh ids. **All 14 SQLite 3 sample packages are written back
with byte-identical `settings`, `config`, `desc` and `views` contents**, both directly and via the native JSON format.

`CmudXmlWriter.Write(profile)` exports cMUD XML (for cMUD's File/Import or paste).

## Native persistence

`NativeProfileSerializer` and `ProfileStore` (`AMud.Import.Native`):

- JSON through System.Text.Json source generation (AOT-safe). Output is indented and deterministic, with relaxed escaping.
  The settings tree is nested with a `type` discriminator. Defaults are omitted. Multi-line scripts are written as
  arrays of lines, so a diff shows one line per script line.
- `"format": "amud-profile", "formatVersion": 1`. `ProfileMigrations` upgrades older documents, and newer versions are
  refused.
- cMUD rows are stored as **residuals**: only the columns that differ from what the writer would synthesize from the model
  (usually just `id` and a few `''`/unknown-bit cells).
- Hand editing is tolerated: comments, trailing commas and any property order are accepted.
- `ProfileStore(dir)`: `Save(profile)` writes one `<name>.amud.json` per profile, atomically (temp file, flush, rename).
  It also has `Load`, `List`, `Exists` and `Delete`.

## Text scripts

`ZScriptTextReader` is a lightweight definitions extractor, **not an interpreter**. The tokenizer handles braces,
parentheses, quotes, the `~` escape, `;` and newlines. It recognises #ALIAS, #TRIGGER/#ACTION, #TEMP, #REGEX, #ONINPUT,
#MXPTRIG, #CONDITION, #VARIABLE/#NEWVAR, #VARFUNC, #CLASS, #MODULE, #KEY and `<KEY>=cmd`, #ALARM, #EVENT, #BUTTON, #GAUGE,
#STATUS, #PATH, #DIRECTION, #FUNCTION, #MENU and #TAB, with cMUD minimum abbreviations, class arguments, option lists
(`prompt|nocr|case|verbatim|notrig|color|disable|stop|regex|pri=N|param=N|line=c|<type>`) and named parameters
`name($a,$b)`. Other statements are counted and skipped.

## Session folders

`CmudSessionImporter.ImportFolder(dir)` reads `<folder>.pkg` (otherwise the largest non-`_bak` SQLite 3 package), resolves
the map (`config` 294 / `<mapdb>` / the only `.dbm`) to a full path, and loads `<pkg>.ini` and `<map>.ini` into
`Profile.Options` (`cmud.sessionIni.*`, `cmud.mapIni.*`). It also records the description, icon, layout and toolbar files.
cMUD keeps host/port in its global session list, not in the folder. They are taken from the primary window's
`<host>/<Port>` when set, otherwise from a `sessions.db` in the folder or a parent folder (heuristic). If neither exists,
a `missing-connection` warning is raised.

## Unverified encodings (see the format docs)

- Trigger `opt` bits: regex (64) and ANSI (32) are verified; newline (1) and prompt (2) are inferred. Case, repeat, stop,
  temp and verbatim have no known bit. They are kept raw on round trip, and new settings with them get a
  `not-representable` warning.
- Multi-state trigger states have no sample. They are read as kind-5 rows whose `owner` (or `parent`) is the first state,
  and written with `parent` = class and `owner` = trigger and `userint` = param.
- `valkind` 1 is read as Lua. Macro `opt` bit 0 is daisy chain and bit 1 is send (inferred), and bit 2 is append (a guess).
  Class `opt` bits beyond bit 0 follow the `#CLASS` keyword order (a guess). Button, status, function, menu and tab-word
  columns are unverified, and their raw rows are kept.
- Kind-0 object type: `<mapdb>` means a map object, `opt & 256` means a module, anything else is a window.
