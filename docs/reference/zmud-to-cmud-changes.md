# zMUD → cMUD behaviour changes, and what azMUD does

cMUD was not an upgrade of zMUD. It was a rewrite with a stricter script parser. Zuggsoft chose to "fix things rather
than trying to emulate zMUD bugs", so some zMUD scripts stopped working. azMUD takes cMUD 3.34 as its reference. This page lists every
change the cMUD manual documents, says which behaviour azMUD follows today (checked in the source in September 2026),
and marks where azMUD still behaves like zMUD or where a compatibility setting is needed. The deviations found were
fixed in September 2026; the summary below records what changed.

**Sources.** The online knowledge base section
[Changes for zMUD users](https://forums.zuggsoft.com/modules/mx_kb/kb.php?page=3&mode=doc&k=2622) (k=2622) and its 28
articles, whose text matches the cMUD 3.34 offline help (`references/extracted/cmud-help/cmud_changes_*.txt`,
`cmud_zmud*.txt`, `cmud_autoappend.txt`, `cmud_compiler.txt`). Other articles supplied the notes on the mapper, packages and
sound: "New Mapper" (k=3042), "Packages" (k=2640), `#PLAY`, `#ALIAS`, `#FUNCTION`, "Introduction to Classes" and
"Compatibility Report" (k=2786). KB ids are in brackets.

**Verdict column**

- **cMUD**: azMUD behaves as cMUD does.
- **zMUD**: azMUD still behaves as zMUD did. This is a deviation.
- **Both**: azMUD does what cMUD does and also accepts the old zMUD form (a superset).
- **Neither**: azMUD's behaviour matches neither client.
- **N/A**: does not apply to azMUD.

Paths are relative to the repository root.

## Summary: where azMUD deviated, and the fixes

| # | Change | azMUD before | Fixed (September 2026) |
|---|---|---|---|
| 1 | `#GAG` in an `#ONINPUT` trigger [2739] | **zMUD**: `#GAG` set `LineContext.Gagged`, and `ClientSession.SendLine` dropped the command. | **Fixed (cMUD)**. `#GAG` only hides the echo: the command is still sent. `#NOINPUT` sets the new `LineContext.NoInput`, which stops the send (`SendLine` in `src/AzMud.Client/ClientSession.cs`). Tests: `Gag_in_an_input_trigger_hides_the_echo_but_sends_the_command` (Client), `ZMudChangesTests` (ZScript). |
| 2 | `#PRIORITY` and incoming text during scripts [2627] | **Neither**: a script that ran longer than `YieldInterval` (50 ms) yielded through `IClientHost.Schedule`, and data received meanwhile ran before the script continued. | **Fixed (cMUD)**. From its first time-slice yield until it ends or reaches a real wait, a script holds the host's incoming data (`IClientHost.HoldIncomingData`). `ClientSession` queues network data, prompt timeouts and disconnects behind the hold (`ClientSession.Hold.cs`) and processes them in order afterwards. The UI stays responsive and ESC still aborts. `#WAIT`, `#WAITFOR`, `#WAITSIGNAL`, `#WAITTHREAD`, a busy `#SECTION` and dialogs release the hold, as the help's "Threads" topic [2892] lists. `#PRIORITY` still runs its block. Tests: `ScriptHoldTests` (Client, with the real zScript engine), `IncomingHoldTests` (ZScript). |
| 3 | Lines must start with a command [2992] | **zMUD**: `{%i}` in `#FORALL @list {%i}` is sent to the MUD. | **Kept** (the help calls cMUD's behaviour a bug to be fixed). The zMUD-source import reports such lines. |
| 4 | `@VarName = value` [3003] | **Both**: accepted, with a parser warning nobody sees. | **Kept** at run time. The zMUD-source import converts it to `VarName = value`. |
| 5 | Tab completion keys [2859] | **Neither**: Tab completed from screen words only; Shift-Tab cycled backwards; `#TAB` words were never used. | **Fixed (cMUD)**. Tab completes from the `#TAB` words first, then the output's words. Shift-Tab uses the output only and cycles forwards. A whole tab word expands to its Value (also on the second Tab: `z` → `Zugg` → `tell zugg`). A command line that is just an alias name expands to the alias's script, unless a tab word has that name (help, "Tab Completion" [2787]). See `CommandInputViewModel.Complete` and `TabCompletionTests`. |
| 6 | zMUD `.MUD` and text imports [2843, 2681] | **Neither**: zMUD text exports were read with cMUD semantics. | **Fixed** for text exports: a zMUD-source mode (`CmudImportOptions.ZMudSource`, `ZScriptTextReader.Read(..., zmudSource: true)`) converts what can be converted and produces a Compatibility Report (see #8). Plain imports are unchanged. Since October 2026 `.MUD` files are read too (`ZMudSettingsReader`, format in `docs/formats/zmud-mud-file.md`), always with the conversion and the report. |
| 7 | Room scripts (zMUD and cMUD 2 → cMUD 3) [3042] | **zMUD**: the legacy `All` room-script column ran on room entry. | **Fixed (cMUD 3)**. A room's class folder inside the map object is enabled on entry (OnEnable) and disabled on exit (OnDisable), so the settings inside it are active only in that room. When a map is opened, legacy scripts are copied into new room folders, as cMUD 3 does for older maps; the map's column is kept. `SessionMapper.ExecuteRoomScript` is Execute Room Script (disable, then enable). See `RoomFolders` in `src/AzMud.Mapper/Services/RoomFolders.cs`. |
| 8 | Compatibility Report [2786, 2843] | **Missing**. | **Partial**. A zMUD-source import produces a `CompatibilityReport`: its entries are also `ImportWarning`s (`zmud-converted`, `zmud-compat`, `zmud-note`), and File › Import shows `ToText()` in a window with Copy and Save… whenever it has entries, as cMUD runs the report after converting zMUD settings. File › Import offers the conversion for every text export, by default when `ZMudSourceDetector` finds zMUD syntax. There is no report for existing packages from a Tools menu yet, and no syntax check of every script. |
| 9 | The `zMUDCompat` preference | **Partial**: `ZScriptOptions.ZMudLogicalOperators` existed, but nothing set it. | **Fixed**. `%pref(zMUDCompat)` reads and sets a per-profile setting (`Profile.Options["pref.zMUDCompat"]`, `ZScriptEngine.ZMudCompatOption`). The engine reads it whenever it parses a script. Off by default (cMUD behaviour); on means zMUD's single `\|`/`&` are OR/AND. What cMUD's own option switched is not documented (UNVERIFIED). |

Everything else below follows cMUD.

## 1. Script syntax and parsing

| Change [KB] | zMUD | cMUD | azMUD today | Verdict |
|---|---|---|---|---|
| Compiled scripts [2636] | Every script was re-parsed each time it ran | Compiled to byte code, cached, recompiled after an edit; no way to switch the compiler off; `#EXEC`/`%exec` compile at run time | The parsed syntax tree is cached per script text and special characters (`ZScriptEngine.GetScript`), so an edit gets a new parse. `#EXEC`/`%exec` parse at run time. There is no "Compiled Code" tab | **cMUD** (the tab is missing, gap §3) |
| `[expr]` immediate evaluation removed [2623] | `#VAR hp [@maxhp/2]` evaluated at once | Not supported. Drop the brackets or use `(...)` | `[` and `]` are ordinary text in the parser and templates. `%expand(text,-1)` still evaluates zMUD `[...]` and `<...>` on request (`UiFunctionTests`) | **cMUD** |
| `<text>` immediate expansion removed [2623] | `#ALIAS @spell {cast <@spell>}` | Not supported. Use a local: `$spell = "heal";#ALIAS $spell {cast $spell}`. `<` needs no escaping (MXP text: `#say <color red>Hello</color>`) | `<` and `>` are not special. `$locals` and `%1..%99` of the creating script are substituted into stored settings (`SubstituteStored` in `ZScriptEngine.cs`) | **cMUD** |
| `%%1` / `@@var` delayed expansion [2624] | `#ALIAS make {#ALIAS %1 {cast %1 %%1}}` (`%1` immediate, `%%1` delayed) | The help says removed, but the source counts parameter levels, the reverse of zMUD: in a stored block `%%1` is the creating script's `%1` and `%1` the new setting's. Zugg's test: `#ALIAS make {#ALIAS %1 {cast %%1 %1}}` | `SubstituteStored` counts levels as cMUD does, so the cMUD form works. The zMUD form (`cast %1 %%1`) gives `cast %1 heal`; azMUD's switch `zMUDParams` (Preferences › Scripting, "zMUD compatibility: %1 and %%1 in settings made by scripts") makes it work as in zMUD. `@@var` gives a literal `@` followed by the value | **cMUD** for `%%1`; `@@` matches neither but is harmless |
| Quotes around `%1..%99` [2628] | `%1` was substituted into the text before parsing, so `"%1"` or `{%1}` protected spaces and `;` | `%1` is a run-time value. Nothing expands inside `"..."`, so `#VAR message "%1"` stores `%1` | Arguments are run-time values; nothing expands inside quotes (README "Deliberate deviations", `ExpansionTests`) | **cMUD** |
| Lines must start with a command [2992] | `#forall @list {%i}` sent each item | Write `{#exec %i}` or `{#send %i}` ("a bug", to be fixed) | The expanded text is sent; the zMUD-source import reports such lines | **zMUD**, kept (summary #3) |
| Variable assignment syntax [3003] | `VarName = 2592` and `@VarName = 2592` | Only `VarName = 2592`; the `@` form does not compile | Both forms work; the zMUD-source import converts the `@` form | **Both** (summary #4) |
| `#FUNCTION` redefined [2994] | `#FUNC name {expr}` was an inline function | `#FUNCTION` defines a full script function (`#RETURN`, `#RESULT`); the old command is `#VARFUNC` | `#FUNCTION`/`#FU` creates a `FunctionSetting`; `#VARFUNC` creates an expanded-string variable with parameters | **cMUD** |
| `#MENU` command [2630] | `#MENU {File\|Exit}` ran a menu item by its path | Menus were renamed; use `#CMD Exit` | `#CMD name` and one-argument `#MENU name` call `IClientUi.ExecuteCommand` by command name. A zMUD menu path is reported as an unknown command | **cMUD** |
| `#GALIAS`, `#GVAR` removed [2632] | Global aliases and variables | Removed; use packages | Not in the command table, so they are reported as unknown commands and never sent to the MUD | **cMUD** |

## 2. Expressions and values

| Change [KB] | zMUD | cMUD | azMUD today | Verdict |
|---|---|---|---|---|
| `AND`/`OR` operators [2625] | `\|` and `&` were OR and AND | Only `\|\|`, `&&`, `OR`, `AND`; `\|` is the string-list separator | Single `\|`/`&` are text unless the profile's `%pref(zMUDCompat)` (or `ZScriptOptions.ZMudLogicalOperators`) is on; off by default. The zMUD-source import converts them to `\|\|`/`&&` | **cMUD** (summary #9) |
| Expression optimization [2637] | Every operand was evaluated | `AND`/`OR` short-circuit, so `(@ComVar AND @ComVar.Prop)` is safe | C# `&&`/`\|\|` in `Evaluator.Binary` | **cMUD** |
| `#VAR` evaluates [2629] | `#VAR b @a+1` stored `2+1`; `#MATH` evaluated | `#VAR b @a+1` and `(@a+1)` store 3; `{@a+1}` stores `2+1`; `"@a+1"` stores `@a+1` | As cMUD (`VariableCommandTests`); `#MATH` also works | **cMUD** |
| 64-bit integers [2631] | 32-bit integers, single-precision floats | 64-bit integers, double-precision floats | `ZValue` uses `long` and `double` | **cMUD** |

## 3. Variables and classes

| Change [KB] | zMUD | cMUD | azMUD today | Verdict |
|---|---|---|---|---|
| Class specifiers [2626] | `./x` = root class, `/x` = current class | Reversed, as file paths: `/x` = root, `./x` = current, `../x` = parent | `VariableStore.SplitPath` and `ResolveClassForCreate`: `/` root, `./` current, `../` parent, `//Package/...` absolute | **cMUD** |
| `#T+`/`#T-` and `#CLASS` [2844] | `#T+ name` created a missing class; `#CLASS name 1` did not | `#T+`/`#T-` never create a class; `#CLASS name 1` always creates it without making it current; `#CLASS name` creates it and makes it current | `Toggle` in `SettingCommands.cs` reports "not found"; `Class` creates through `ResolveClassForCreatePublic`, and one argument sets the default class | **cMUD** |
| `%lastcom` [2633] | The last command executed | Only set when text is sent to the MUD; `%lastinput` is the last command line | `LastCommands` is filled in `SendCommand` and `LastInputs` in `ProcessInputAsync` | **cMUD** |
| Local variables (new) [2638] | None | `$x`, `#LOCAL`, named arguments | `ExecutionFrame` locals | **cMUD** |

## 4. Aliases, events and functions

| Change [KB] | zMUD | cMUD | azMUD today | Verdict |
|---|---|---|---|---|
| Alias auto-append [2681] | Unused arguments were appended (`#alias k {kill}`, `k Zugg` → `kill Zugg`) | Not appended; write `kill %params`. The per-alias **Auto Append** option restores it and is on for aliases imported from `.MUD` files | `Alias.AutoAppend` appends after the highest `%n` or named parameter used (`Interpreter.CallAliasAsync`); it is in the alias editor, Lua (`autoappend`), XML and `.pkg` import/export. The zMUD-source text import turns it on for every alias | **cMUD** |
| Special aliases → events [2736] | `atconnect`, `atexit` aliases ran on connect or exit | Replaced by the `onConnect`, `onExit` events; convert by hand | Nothing runs `atconnect`/`atexit` aliases. The zMUD-source import turns `atconnect`, `atdisconnect`, `atexit`, `onroomenter`, `onroomcreate` and `onwalkend` aliases into the matching events | **cMUD** |
| `%btncol` argument order [2916] | `%btncol(btn, background, text)` | With two colours: `%btncol(btn, text, background)`; with one: background | As cMUD (`UiFunctionTests.ButtonColourAndImage`) | **cMUD** |
| New commands and functions [2635, 2634] | – | `#SWITCH`, `#LOCAL`, `#CMD`, `#NEWVAR`, `#MODULE`, `#EVENT`, `#RAISEEVENT`, `#THREAD`, `#WAITFOR`, `#WAITTHREAD` (the help misspells it `#WAITHREAD`), `#WAITSIGNAL`, `#SIGNAL`, `#SECTION`, `#FUNCTION`, `#RESULT`, `#RETURN`, `#VARFUNC`, `#LUA`, `#SORT`, `#NOSAVE`, `#SENDRAW`, `#SENDSB`, `#GAGSPACE`, `#SAYADD`, `#BREAK`, `#CONTINUE`, `#EXIT`, `#DEBUG`, `#EXECWIN`; `%pat`, `%switch`, `%pref`, `%params`, `%vartype`, `%exp`, `%threadid`, `%threadname`, `%section`, `%bitshift`, `%line`, `%htmlencode`, `%htmldecode`, `%iconstate`, `%dbkeys`, `%dbvalues`, `%dbitems`, `%isvalue`, `%priority` | All are **implemented** in `docs/status/zscript-coverage.md` | **cMUD** |
| `#SEND` semantics [2635] | `#SEND` sent raw text | `#SEND` echoes and goes through command-input triggers; `#SENDRAW` is zMUD's `#SEND` | `#SEND` → `SendCommand` → `ClientSession.SendLine` (`#ONINPUT` triggers and echo); `#SENDRAW` → `SendRaw` | **cMUD** |

## 5. Triggers

| Change [KB] | zMUD | cMUD | azMUD today | Verdict |
|---|---|---|---|---|
| `#GAG` in `#ONINPUT` [2739] | Stopped the command being sent | Only stops the echo; `#NOINPUT` stops the send | `#GAG` hides the echo (the command is sent); `#NOINPUT` stops the send. The zMUD-source import turns `#GAG` in `#ONINPUT` scripts into `#NOINPUT` | **cMUD** (summary #1) |
| `#PRIORITY` [2627] | Needed to stop MUD text arriving during `#WAIT` and loops | MUD text is never processed while a script runs; `#PRIORITY` is accepted and ignored | `#PRIORITY` runs its block. A long script still yields every 50 ms for the UI and ESC, but holds incoming MUD data until it ends or really waits | **cMUD** (summary #2) |
| Named arguments and patterns (new) [2638] | `%1..%99` only | `($name:pattern)` captures and `#ALIAS a($x)` arguments | Implemented (`PatternCompiler`, `Parameters`) | **cMUD** |

## 6. Threads and timing

| Change [KB] | zMUD | cMUD | azMUD today | Verdict |
|---|---|---|---|---|
| Multi-threaded `#WAIT` [2897] | `#WAIT` did not really work and could break scripts | `#WAIT`, `#WAITFOR`, `#WAITSIGNAL`... move the rest of the script to a new thread; scripts can race (`#SECTION` serialises them) | The rest of the script is continued through `IClientHost.Schedule`. Threads are cooperative on the script thread, so races happen only at waits and yields (a documented deviation in `src/AzMud.ZScript/README.md`). MUD text is held during yields, so it arrives only at waits. `#SECTION` works | **cMUD**, deterministic where cMUD was not |

## 7. Windows and multiplaying

| Change [KB] | zMUD | cMUD | azMUD today | Verdict |
|---|---|---|---|---|
| `:window:` syntax [2917] | A bare `:` sent to all windows; partial names, window numbers and variables named windows | Only exact names; use `#ALL`, and `#WINDOW`/`#EXECWIN` for names held in variables | `TryFocusPrefix` in `ZScriptEngine.cs` needs the exact name of an open window; anything else goes to the MUD as typed. `#ALL`, `#EXECWIN` and `#WINDOW` work | **cMUD** |

## 8. User interface

| Change [KB] | zMUD | cMUD | azMUD today | Verdict |
|---|---|---|---|---|
| Tab completion [2859] | Tab = dictionary; Shift-Tab = dictionary and output | Tab = output and dictionary; Shift-Tab = output only | Tab = `#TAB` words, then screen words (values and alias expansion as in the help); Shift-Tab = screen words only | **cMUD** (summary #5) |
| Settings Editor → Package Editor [2638, 2642] | Settings editor over one `.MUD` file | Package Editor with tabs per package, XML tab, Compatibility Report | Settings editor over the profile; imported packages are read-only copies | Partial (gap §5; package editor redesign planned) |
| Inherited settings → packages [2640] | A single inherited settings file | Any number of packages and modules, published or not | Several packages per session, loaded as read-only modules; publishing is not modelled | Partial (gap §1, §11) |
| Docked windows, auto-hide, custom toolbars [2638] | Fixed layout | Docking, fly-out windows, customisable menus and toolbars | Only the mapper docks; `%autohide` hides tabs | Partial (gap §9; docking planned) |
| Help system [2638] | Windows help file | Custom help, updated from the web site | Built-in reference plus a link to the online KB | Partial (gap §16) |
| Sounds (`#PLAY`) | One sound at a time | "Unlike in zMUD, multiple files can be played at the same time" | `SoundManager` keeps a list of scripted sounds that play together | **cMUD** |
| Script Debugger, Lua, threads (new in v2) [2638] | – | New | Implemented (gap §4, §15) | **cMUD** |

## 9. Mapper

The "Changes for zMUD users" section has no mapper article. cMUD 2's mapper was a direct port of zMUD's; cMUD 3
rewrote it ("New Mapper", k=3042). The details are in `zmud-mapper.md` §11.

| Change | zMUD / cMUD 2 | cMUD 3 | azMUD today | Verdict |
|---|---|---|---|---|
| Map file format | `*.mdb` (Jet/ADO) | SQLite `.dbm`; old maps are converted automatically | Reads and writes the cMUD 3 `.dbm` only (`src/AzMud.Mapper/Storage/CmudMapStore.cs`); `.mdb` maps must be converted in cMUD first | **cMUD** (no `.mdb` import) |
| Room scripts | In the map database (`ObjectTbl.Script`, sections `All`, `Walk`, `Explore`), deleted and recreated on each entry | Class folders in the map object, enabled on entry (OnEnable) and disabled on exit (OnDisable) | Room folders are enabled on entry and disabled on exit; legacy `All` scripts are copied into room folders when the map opens (the `Walk`/`Explore` sections are not used). How cMUD names a room folder is undocumented: azMUD uses the room key as the folder name (or the `mapper.room` extension) | **cMUD** (summary #7) |
| Several location markers, `#TRACK`, `:loc` | One location | Location objects; one tracking location for speedwalks | Implemented in scripts; only the current location is drawn | **cMUD** (display partial, gap §13) |
| Shared map databases | One copy of the map per session | Sessions can share one map database | Sessions that open the same `.dbm` share one in-memory `MapDatabase` (`SharedMapRegistry` in `src/AzMud.App/Mapping/SharedMaps.cs`), and each keeps its own `MapService` and tracker | **cMUD** |
| Do-Not-Enter | `%roomkind` +128 bit | Room cost | Cost and Do Not Enter from the cMUD 3 schema | **cMUD** |

## 10. Database

The manual documents no zMUD → cMUD change to the database module. azMUD's database scripting keeps its records in
its own SQLite files, and neither zMUD's nor cMUD's `.db` files are read (gap §14; the "Database, SQL and objects"
section of `src/AzMud.ZScript/README.md`).

## 11. Importing zMUD settings [2843]

| cMUD | azMUD today |
|---|---|
| Finds a zMUD installation on the first run and imports its characters and files (maps, databases, sounds) through an import wizard | **Partial**: no wizard over a zMUD installation, but File › Import from zMUD or cMUD… reads each `.MUD` settings file (October 2026; `ZMudSettingsReader`) |
| Opens a `.MUD` file named in Edit Session or in the Package Editor and converts it to a `.pkg` | **N/A** |
| Cannot read zMUD text exports (they can only be pasted into the editor with Parse on) | Reads them (`src/AzMud.Import/Text/ZScriptTextReader.cs`) with cMUD semantics, or, with the zMUD-source option, converts them as cMUD converts `.MUD` files (summary #6). File › Import asks which, proposing the conversion when the text uses zMUD-only syntax (`src/AzMud.Import/Text/ZMudSourceDetector.cs`) |
| Runs the Compatibility Report after an import | The zMUD-source import produces one (`SettingsImportResult.CompatibilityReport`, summary #8), and File › Import shows it (Copy, Save…) |

## Compatibility settings

cMUD itself had few switches: the per-alias **Auto Append** option (on for imported zMUD aliases), the undocumented
`zMUDCompat` preference, and the zMUD-era `%pref` IDs that no longer do anything in cMUD (`AllowEval`, `AllowExpand`,
`VarAssign`, `StripQuotes`, `ExpandVars`, `NullVar`; see `cmud-features-gap.md` §19.7). It relied on the
Compatibility Report to find what a converted script needed. azMUD takes the same approach:

1. **cMUD is the default run-time dialect.** The supersets that cannot break a cMUD script (`@var = value`, `{%i}`
   lines) are kept, and the zMUD-source import converts or reports them. `%%1` follows cMUD's parameter levels, which
   reverse zMUD's meaning.
2. **Two per-profile zMUD switches**, both off by default:
   - `%pref(zMUDCompat)` (`Profile.Options["pref.zMUDCompat"]`) makes zMUD's single `|`/`&` OR and AND. The zMUD-source
     import does not turn it on, because it converts the operators; it is for scripts typed or pasted in zMUD syntax later.
   - `%pref(zMUDParams)` (`Profile.Options["pref.zMUDParams"]`, azMUD's own) makes a running alias or trigger put its
     `%1` into the settings it creates at any depth and turn `%%1` into `%1`, as zMUD did. The import reports `%%1` and
     points to it rather than turning it on, since the switch applies to every script of the session.
   Both are checkboxes in Preferences › Scripting › General Scripting.
3. **The two run-time deviations** (`#GAG` in `#ONINPUT`, text processed during long scripts) follow cMUD, with no
   setting. zMUD scripts that relied on `#GAG` stopping the send are converted to `#NOINPUT` at import.
4. **The zMUD-source import mode plus a Compatibility Report** (summary #6 and #8) converts what can be converted
   mechanically, sets Auto Append on imported aliases, and lists the rest.

### What the zMUD-source import converts

| zMUD | cMUD result | Source |
|---|---|---|
| Aliases | Auto Append on | KB 2681 |
| `atconnect`, `atdisconnect`, `atexit`, `onroomenter`, `onroomcreate`, `onwalkend` aliases | `onConnect`, `onDisconnect`, `onExit`, `onRoomEnter`, `onRoomCreate`, `onWalkEnd` events | KB 2736; zMUD manual, "Special Aliases" |
| `#FUNC name {text}` (top level and in scripts) | `#VARFUNC` (an expanded-string variable) | KB 2994 |
| `./x` (root) and `/x` (current class) in class arguments, `#VAR`-style names and `@./x` references | `/x` and `./x` | KB 2626 |
| Single `\|` and `&` in expressions (`(...)` arguments, `#IF`/`#WHILE`/`#UNTIL` conditions, expression triggers) | `\|\|` and `&&`; `{a\|b}` lists, quoted text and `&Field` references are left alone | KB 2625 |
| `#VAR x [expr]` (also `#ADD`, `#MATH`...) | `#VAR x (expr)` | KB 2623 |
| `<@var>` in a statement | `$var = @var;` before the statement and `$var` in it | KB 2623 |
| `<%1>` | `%1` | KB 2623 |
| `@var = value` | `var = value` | KB 3003 |
| `#GAG` alone in an `#ONINPUT` script | `#NOINPUT` | KB 2739 |

Reported, not converted: `%%1` (see the `zMUDParams` switch) and `@@var` [2624], other `<...>` and `[...]` expressions, `#GALIAS`/`#GVAR` [2632],
`#MENU` with a menu path [2630], `#T+`/`#T-` of a class the file does not define [2844], `#VAR` with a bare
expression (zMUD stored the text, cMUD evaluates it) [2629], lines that are only a parameter [2992], `#PRIORITY`
[2627] and `%lastcom` [2633].
