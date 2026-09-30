# cMUD feature gap analysis

This compares cMUD 3.34's features with aMUD as it is in the code today (October 2026; the feature counts were recounted from the tables then). The feature list comes from
cMUD's official [feature list](https://www.zuggsoft.com/page.php?p=cmud&file=cmud/features.htm) and
[product comparison](https://www.zuggsoft.com/page.php?p=cmud&file=cmud/compare.htm). The details come from the
cMUD 3.34 help in `references/extracted/cmud-help/` (the package editor, wizards, sessions, docking, preferences,
mapper, database, debugger and protocol pages). In September 2026 the list was checked against every topic of the
online knowledge base's [Feature Reference](https://forums.zuggsoft.com/modules/mx_kb/kb.php?page=3&mode=doc&k=2639);
the rows found missing are marked "added from the online KB", and the appendix maps each topic to its rows.

Each status was checked in the source, not taken from the READMEs. Paths are relative to the repository root. The
scripting commands and functions themselves are covered in [`zscript-coverage.md`](zscript-coverage.md) (241 of 250
commands and 219 of 231 functions are implemented). This page covers the features around them.

**Status**

- **Implemented**: works as cMUD's does (small differences are noted).
- **Partial**: works, but something is missing (the notes say what).
- **Missing**: not there.
- **N/A**: not wanted, because the feature is Windows-only, obsolete or superseded, or cMUD 3.34 did not have it
  either (the reason is given).
- **· Planned** / **· In progress**: already on the roadmap or being worked on. The base status says where the code
  is today.

**Sizes**: S = up to a few days, M = one to two weeks, L = more than two weeks.

## Summary

Features (§1–§18, one row per feature):

| Status | Rows | of which planned or in progress |
|---|---:|---:|
| Implemented | 165 | 2 |
| Partial | 42 | 1 |
| Missing | 19 | 2 |
| N/A | 14 | – |
| In progress (new code, no cMUD equivalent) | 2 | 2 |
| **Total** | **242** | **7** |

Preferences (§19, one row per cMUD `%pref` ID; details and scopes in §19):

| Status | IDs |
|---|---:|
| Implemented | 212 |
| Partial | 27 |
| Missing | 36 |
| N/A | 50 |
| **Total** | **325** |

Another 49 preferences have no `%pref` ID, and the map file's `.ini` preferences are listed separately in §19.17.

In short, the scripting engine, the protocols, import and the mapper core are close to cMUD. The largest gaps are all
in the user interface: the package editor (variable links, cMUD's pretty-printing options, undo), windows (customizable
toolbars, a window's own settings) and the command line (auto-correct). Since September 2026 aMUD has a preferences framework like cMUD's: a registry
of 186 preferences under cMUD's `%pref` IDs where cMUD has
one, on 11 categories of a Preferences window with a search, "All sessions" values that each session can override, and
`%pref` stored and re-applied per cMUD's rules (§19). What is left are the options aMUD has no feature for (auto-correct,
Pueblo, the editor font). Since late September 2026 aMUD also has cMUD's
auto-reconnect, the timestamp column, #MENU items and MXP link menus in the output's context menu, clickable web
addresses, File › Import's zMUD conversion with the Compatibility Report, dockable and floating panes with per-session
layouts, and cMUD's status bar (coloured items, clickable gauges, MXP gauges and stats, the status window, the timers),
button appearance and the four button bars, colour schemes and the ANSI attribute mapping; and File › Export Settings
back to cMUD, the syntax check and the package-wide Compatibility Report, cMUD's command-line keys (prefix recall, Down to
keep a line, F1, Ctrl-R, Ctrl-K, the clock and column), SOCKS and telnet proxies with the connect timeout and the
Emulation page, and the rest of the mapper editing (every location marker, Merge Rooms, favourites, the full Room
Properties, zone scripts, map image export). The editor-assistance and windows pass of late September 2026 added the
package editor's code completion, code hints, folding, brace matching, F1 and editor colours, all of cMUD's Script
Debugger categories with the class tree and a search, Load/Save Layout, #MAKEWINDOW's options, a capture window's own
command line and status bar, and the quick-create commands (a trigger or alias from the selection, Define Macro,
Record Path). The sessions, logging and MXP pass added Open Offline, session icons and notes, composite sessions and
reopening the tabs and the window's bounds, `LogAfterTrig` and File › View Log…, MXP `<FRAME>` and `<RELOCATE>`, the MXP
preferences with the line tags and the debugger's MXP tag table, the MSP sound list, the anti-spam, colour syntax on paste,
the command-line and status fonts, line spacing and wrap indent, the special-character switches and spell checking.
The menus pass of early October 2026 laid the session window's menus out as cMUD's (File, Edit, View, Options, Actions,
Tools, Layout, Window, Help) and added what was behind them: the package editor opened on one kind of setting, Close
All, Import from PuTTY, New/Append/Close Log, Spell Check, Enable Triggers, Record Alias, Speedwalk to Path, Make Button,
Add Tab Word, Define Status Bar, Sync Timer, Send File To Server, Execute Script, Command History, Statistics, Clear
Window, Auto-save Layout and Lock Layout, and cMUD's main toolbar; a denied Keychain prompt no longer risks the saved
password. The Preferences window follows cMUD's categories and tabs (§19).
In October 2026 the map panel got cMUD's AutoMapper window menus, with Save As, the map's preferences written to its
`.ini`, cMUD's Map Preferences window (the map's and the session's mapper options in one place), the portal list, a spreadsheet view, zone New/Rename/Delete, Keyboard Creation, the recall and start locations,
Look and Find, and the mapper configuration's export and import (§13).
In October 2026 the package editor got cMUD's menu bar (File, Edit, View, Editor, Help) with what it needed: settings
copied and pasted as XML, Import XML and the XML exports, new windows and modules, the toolbars and panels, sorting,
Auto Update, Reformat script, Check spelling, Execute script, find and replace in scripts and the editor switches.
In October 2026 the command line got cMUD's command editor (Ctrl-Shift-Enter, also ⌘⇧↩), character mode with its local
echo and macros, "Ctrl-Alt-key sends Ctrl-key", "Allow any key to be a macro", "Word-wrap command line", the switch for
alias expansion with Tab, and Ctrl-Backspace (§7, §17, §19.2, §19.4).

---

## 1. Automation settings (aliases, triggers, macros, events)

| Feature | cMUD behaviour | aMUD status | Evidence | Suggested work (size) |
|---|---|---|---|---|
| Aliases | Named command lists, `%1`/`$name` arguments, any characters on the command line | **Implemented** | `src/AMud.ZScript/ZScriptEngine.cs` (`ICommandProcessor`), `Alias` in `src/AMud.Core/Model/Settings.cs` (Parameters, AutoAppend, ParseArguments), alias panel in `src/AMud.App/ViewModels/SettingNodes.cs` | – |
| Macros (keys) | A script on any key combination: Send, Append and Daisy chain options | **Implemented** | `src/AMud.App/Input/KeyNames.cs`, `ProfileKeyMacroHandler` in `src/AMud.App/Input/IKeyMacroHandler.cs`, `src/AMud.App/Controls/KeyCaptureBox.cs`; `MainWindow.axaml.cs` sends keys to macros first | `MacroOverride` lets a macro take a menu shortcut; imported modifiers match in any order (`SHIFT-CTRL-UP` = `CTRL-SHIFT-UP`). Keys macOS reserves need freeing in System Settings |
| Pattern and regex triggers | zMUD wildcards and full PCRE | **Implemented** | `src/AMud.ZScript/Patterns/PatternCompiler.cs` (zMUD patterns, and PCRE adapted to .NET), `src/AMud.Client/Triggers/TriggerProcessor.cs` | A few PCRE-only constructs are translated or rejected (documented in the ZScript README) |
| Multi-state triggers | States of type Within/Skip/Wait/Duration/Loop/Reparse/Expression/Alarm/Manual | **Implemented**; packages read and write the states as cMUD 3.34 stores them (parent = the trigger, owner = its class, each state's own ID), checked against the user's 2021 package (October 2026) | `TriggerProcessor.cs`; state table in `src/AMud.Client/README.md`; `docs/formats/cmud-package-pkg.md` §4.5 | – |
| Trigger options | prompt, case, repeat, stop, temporary, trigger-on-trigger (`notrig`), priority | **Implemented** | `TriggerFlags` in `Settings.cs`; `TriggerProcessor.cs` | – |
| Colour triggers | ANSI "color" option (match on colour codes) and `line=color` | **Implemented** | `TriggerProcessor` MatchColor through `src/AMud.Client/Ansi/AnsiEncoder.cs`, `LineColor` through `src/AMud.Client/Ansi/CmudColors.cs` | – |
| Command-line triggers | `#ONINPUT`: triggers on sent commands, can rewrite or gag them | **Implemented** | `TriggerConditionType.CommandInput`; OnInput triggers in `ClientSession.Send` (`src/AMud.Client/ClientSession.cs`) | – |
| MXP/XML triggers | `#MXPTRIG`: fire on MXP or XML tags | **Implemented** | `TriggerConditionType.Mxp`; closed elements from `src/AMud.Client/Mxp/MxpProcessor.cs`; `%mxp` attributes | – |
| Telnet triggers | Fire on the negotiation or subnegotiation of any telnet option (custom protocols) | **Implemented** (September 2026): as cMUD's help says, they fire on a subnegotiation (`IAC SB option text IAC SE`). aMUD agrees to an option it has no support of its own when an enabled Telnet trigger has that option as its Param (in any state), so `#TRIGGER {Char.Name (%w)} {…} "" {telnet\|param=200}` makes aMUD answer the MUD's WILL 200 with DO 200 and the trigger fires; Preferences › Session › Emulation also takes a list of extra options (`TelnetExtraOptions`) | `TriggerConditionType.Telnet` in `TriggerProcessor.cs`; `AcceptUnknownOption` and `ExtraOptions` in `src/AMud.Client/Telnet/TelnetSession.cs`, `TelnetSessionOptions.cs`; `TelnetTriggerOptionTests` | – |
| GMCP triggers | cMUD 3 GMCP trigger type | **Implemented**: the pattern matches the package name; "Trigger on Prompt" fires before the client acts (and on `core.hello` replaces the handshake), others after; `%gmcp.module/.package/.message/.data/.olddata`, `%0` = raw JSON. aMUD also raises `onGMCP` and `gmcp.<Package>` events (cMUD has none). In packages the type is `subkind` 17 (October 2026, from the user's 2021 package; imported and written back) | `TriggerProcessor.ProcessGmcp`, `src/AMud.Client/ClientSession.Gmcp.cs`; [`docs/reference/gmcp.md`](../reference/gmcp.md) | – |
| Expression triggers | Fire when an expression becomes true; tested only when its variables change | **Implemented** | Expression state and `VariableDependencies` in `TriggerProcessor.cs` | – |
| Alarms and timers | `#ALARM` `h:m:s`, `*N`, `+N` one-shot, `-N` connection time | **Implemented** | `src/AMud.Client/Alarms/AlarmSchedule.cs`, `AlarmScheduler.cs` | – |
| Tick timer | `#TIMER`/`#TSET`/`#TZERO`, tick warning, optional countdown in the status bar | **Implemented**: the timer, `%tick`, `onTick` and `onTickWarning`; the countdown ("Tick 23") in the status bar with cMUD's "Show tick timer" (aMUD's `ShowTickTimer`, Preferences › Scripting › Tick timer, off by default as in cMUD) | `src/AMud.ZScript/Runtime/TickTimer.cs`, `UpdateTimers` in `src/AMud.App/ViewModels/SessionViewModel.StatusBar.cs`; `StatusBarTests` | – |
| Events | `#EVENT`/`#RAISE`, predefined events, several handlers per event | **Implemented** | `EventSetting` in `Settings.cs`; `ClientSession.RaiseEvent`; onLoad, onConnect, onDisconnect, onExit, onGMCP, gmcp.*, onMSDP, onMSSP, onRoomEnter/Create/Walk, onWalkEnd, onTick | – |
| Event editor | Events edited in the package editor (name, parameters, script) | **Implemented** | Event panel in `src/AMud.App/Views/SettingsEditorWindow.axaml` (name, ID, parameters) | – |
| Paths (speedwalks) | Named paths, custom directions, reverse, recording with `#MARK` | **Implemented** in scripts | `src/AMud.Mapper/Directions/Speedwalk.cs`, `src/AMud.ZScript/Runtime/Speedwalker.cs`; `#PATH`, `#MARK`, `#DIR` | – |
| Path editor | Direction buttons, entry from the keypad, Reverse/Expand/Collapse, record-path shortcut (Ctrl-E) | **Partial**: the path is a plain text field; Actions › Record Path (cMUD's Ctrl-E, September 2026) records the walk (#MARK) and saves it as a path, with "Recording path: .3n2e" in the status bar | Path panel in `SettingsEditorWindow.axaml`; `RecordPath` in `src/AMud.App/ViewModels/SessionViewModel.QuickCreate.cs`; `QuickCreateTests` | Direction buttons, keypad entry, Reverse/Expand/Collapse (S) |
| Functions | Inline (`#VARFUNC`) and full (`#FUNCTION` with `#RESULT`/`#RETURN`) | **Implemented** | `FunctionSetting`; `ZScriptEngine.Run`; Lua function bodies | – |
| Right-click menu items | `#MENU` items added to the output's context menu (with `%selword`) | **Implemented** (September 2026): the enabled MenuItem settings, by priority, above the standard items; captions expanded when the menu opens (`%selword`, `%selline` and `%selpos` are the right-clicked place's), `-` separators, sub-menus from `SubMenuClass`; the items of a sub-menu class (or of a class with a menu button) appear only there. `%caption` is the item's caption while it runs | `MenuFor`/`MenuEntries` in `src/AMud.App/ViewModels/SessionViewModel.Output.cs`, `IOutputMenuProvider` in `src/AMud.App/Controls/MudOutputView.cs`; `OutputMenuTests` | – |
| Menu items on the menu bar | Menu objects placed on the main menu or toolbars | **Missing** | Fixed `NativeMenu` in `src/AMud.App/Views/MainMenu.cs` | A "Scripts" menu built from menu classes (S–M) |
| Classes | Enable/disable, enable or disable on connect, OnEnable/OnDisable scripts, hidden, sub-menu | **Implemented** | `ClassFolder` in `Settings.cs`; Classes section of the Client README; class panel in `SettingNodes.cs` | – |
| Modules and windows | Published modules; per-module visibility of packages | **Partial**: module, window and map objects are imported (`ClassFolder.ObjectType`), but all settings share one scope. Publishing and package visibility are not modelled | `src/AMud.Import/Package/CmudPackageReader.cs`, `src/AMud.Core/Model/Profile.cs` | Model publishing and visibility if name clashes between packages appear in practice (M) |

## 2. Variables and data

| Feature | cMUD behaviour | aMUD status | Evidence | Suggested work (size) |
|---|---|---|---|---|
| Persistent variables | Saved with the session; auto-typed or one of the explicit types | **Implemented** | `Variable` with all nine `VariableType`s in `Settings.cs`; saved in the profile JSON (`src/AMud.Import/Native/NativeProfileSerializer.cs`) | – |
| Non-persistent variables | `#NOSAVE`, or a default value | **Implemented** | `SettingItem.Transient`, `Variable.DefaultValue`; `#NOSAVE` in the coverage table | – |
| Local variables | `#LOCAL`, `$x`, stored on the runtime stack | **Implemented** | `src/AMud.ZScript/Runtime/ExecutionFrame.cs` | – |
| Indirect variables (added from the online KB) | `@{@b}` and nested `@{a@i}`: the variable name is computed at run time | **Implemented** | `IndirectVariableExpr` in `src/AMud.ZScript/Syntax/Ast.cs`, `Runtime/Evaluator.cs`; `ExpansionTests` | – |
| String lists | Indexed lists, `%additem`…, usable in trigger patterns | **Implemented** | `src/AMud.ZScript/Functions/ListFunctions.cs`, `Runtime/ZCollections.cs`; `{@list}` in `PatternCompiler.cs` | – |
| Record (database) variables | `key=value` tables, `@var.key`, `%db` | **Implemented** | `ZCollections.cs`, `Runtime/VariableStore.cs` | – |
| Arrays | Numeric arrays (cMUD's COM arrays) | **Implemented** (the data type; COM itself is N/A) | `VariableType.Array` | – |
| 64-bit integers, doubles | Larger range than zMUD | **Implemented** | `src/AMud.ZScript/Runtime/ZValue.cs` (`long`, `double`) | – |
| Variable editor | Table editor for string lists and records | **Partial**: the value is edited as text | Variable panel in `SettingNodes.cs` | A table editor for lists and records (S) |

## 3. The zScript language and engine

| Feature | cMUD behaviour | aMUD status | Evidence | Suggested work (size) |
|---|---|---|---|---|
| zScript v2 | cMUD's scripting language (#commands, %functions) | **Implemented** | `docs/status/zscript-coverage.md`; `src/AMud.ZScript` | – |
| Compiled scripts | Compiled once to byte code, run many times | **Implemented**, differently: the parsed syntax tree is cached per script text | Parse cache (`_scripts`) in `ZScriptEngine.cs` | – |
| Compiled-code view | "Compiled Code" tab in the editor (for debugging) | **Missing** | – | Optional "Parsed" tab that shows the syntax tree (S, low priority) |
| Sequential scripting | `#WAIT`, `#WAITFOR`, `#WAITSTATE`… inside a script | **Implemented** | Coverage table; asynchronous commands in `src/AMud.ZScript/Commands/FlowCommands.cs` | – |
| Threads | `#THREAD`, `#SECTION`, `#SIGNAL`, a thread per script | **Implemented**, cooperatively on the script thread (a documented deviation) | Deviations table in `src/AMud.ZScript/README.md`; `Runtime/ThreadStopTable.cs` | – |
| zMUD compatibility (added from the online KB) | Fixed cMUD rules, with a few switches for old scripts: per-alias Auto Append (on for imported `.MUD` aliases), the `zMUDCompat` preference, the Compatibility Report | **Implemented** (September 2026): Auto Append; `%pref(zMUDCompat)` per profile, also a checkbox in Preferences › Scripting; `#GAG`/`#NOINPUT` in `#ONINPUT`, MUD text held during running scripts, tab completion and room folders follow cMUD; a zMUD-source text import converts zMUD syntax. `@var = value` is still accepted (a superset) | [`zmud-to-cmud-changes.md`](../reference/zmud-to-cmud-changes.md) lists each change and aMUD's behaviour | – |
| Syntax errors at run time | Errors are reported | **Implemented**: reported once per script | `ReportDiagnostics` in `ZScriptEngine.cs`; `src/AMud.ZScript/Syntax/ScriptDiagnostic.cs` | – |
| Compatibility Report | Checks every script for syntax errors and zMUD-to-cMUD problems, with links to each setting | **Implemented** (September 2026): Tools › Check Scripts… checks every setting of the session and its packages (scripts, trigger states, patterns, class scripts, button off scripts; zScript with the parser, Lua with the Lua compiler, patterns with the pattern compiler) and flags zMUD-only syntax with AMud.Import's detection (`ZMudSourceDetector.DetectScript`) and zMUD's special aliases; a double-click opens the setting in the package editor at the problem. A zMUD-source import still shows its own report of what it converted (`ReportWindow`) | `src/AMud.App/ViewModels/ScriptCheck.cs`, `ScriptCheckViewModel.cs`, `Views/ScriptCheckWindow.axaml`; `src/AMud.Import/CompatibilityReport.cs`, `Text/ZMudSourceDetector.cs`; `ScriptCheckTests` | – |
| Special characters | Command, separator, variable, parameter, focus, class, movement, history, quote, MapDir, database and line-quote characters | **Partial**: Preferences › Scripting › Special Characters (per session; `Profile.Syntax`, also imported from packages and set by `#DEFAULT`), with the history, focus and map-direction characters saved too; the class character is fixed as `/`, the database character as `&`, and they cannot be switched off (§19.16) | `src/AMud.ZScript/Syntax/SyntaxChars.cs`, `src/AMud.App/Preferences/PreferenceCatalog.cs` | The `*CharEn` switches (S) |
| Smart command line | Decides whether a line is a script or text for the MUD (e.g. a `:` without a window name is sent as typed) | **Partial**: only the window-focus rule (`name:` must be an open window) | `ProcessInputAsync` in `ZScriptEngine.cs` | Check further cases against cMUD (S) |
| Parsing toggle (Ctrl-R) | Switches script parsing of the command line off and on | **Implemented** (September 2026): Ctrl+R (and Options › Parse), `#VERBATIM` and `%pref(DoParse)` switch it; while it is off a "No parse" badge sits beside the command line, its border is amber and the status bar says NO PARSE (the indicator follows the engine, `ZScriptEngine.ParsingChanged`) | `SessionViewModel.CommandLine.cs`, `MainWindow.axaml.cs`; `CommandLineParityTests` | – |
| `%subregex` | PCRE substitutions | **Implemented** | `src/AMud.ZScript/Functions/SubRegex.cs` | – |
| SQL scripting | `#SQLDB`, `%sql` (SQLite; CMUDPro adds remote databases) | **Implemented** (SQLite; the remote drivers are N/A) | `src/AMud.ZScript/Runtime/SqlObjects.cs` | – |
| Web scripting | `%url` GET/POST and downloads (CMUDPro) | **Implemented** | `src/AMud.ZScript/Runtime/UrlObject.cs` | – |
| COM objects | `%comcreate`, Excel automation… | **N/A**: Windows COM | Coverage table (`%comcreate` n/a) | – |
| COM server API | Other applications drive cMUD through COM | **N/A**: Windows COM. A local automation interface could replace it later | – | Optional: an AppleScript command, URL scheme or local socket (L, later) |
| DDE | `#DDE`, `%dde…` | **N/A**: Windows-only | Coverage table | – |

## 4. Other script languages

| Feature | cMUD behaviour | aMUD status | Evidence | Suggested work (size) |
|---|---|---|---|---|
| Lua | Built-in Lua with the `zs` API, `#LUA`, Lua triggers, aliases and buttons | **Implemented** (Lua 5.4 with Lua 5.1 compatibility). Not supported: `windows[...]` for windows other than the session, and `module()` | `src/AMud.Lua` (README section 2), `src/AMud.App/Scripting/SessionScripting.cs` | – |
| Mixing languages | zScript and Lua in one session, `%mss`/`#LUA` inside scripts | **Implemented** for zScript and Lua | `src/AMud.App/Scripting/ZScriptBridge.cs` | – |
| Windows Script Host | VBScript, JScript, Perl, Python through Active Scripting (`#MSS`, `%mss`) | **N/A**: Windows ActiveX | Coverage table | – |

## 5. Package editor (settings editor)

The planned **cMUD-style package editor redesign** covers most of the rows marked Planned.

| Feature | cMUD behaviour | aMUD status | Evidence | Suggested work (size) |
|---|---|---|---|---|
| Settings tree | Tree of classes and settings, enable checkboxes | **Implemented** | `src/AMud.App/Views/SettingsEditorWindow.axaml`, `ViewModels/SettingsEditorViewModel.cs`, `SettingNodes.cs` | – |
| Menu bar (added in October 2026) | File, Edit, View, Editor and Help menus (the user supplied cMUD's items) | **Implemented** (October 2026): the menus laid out as cMUD's, every item bound to a command, switches as check items and choices as radio items: File (New Package, Open, Save, Save Package As, Remove Package, Import XML, Export XML (All), Compatibility Report, Close), Edit (Cut, Copy, Paste, Enabled, Export Selection to XML, New ▸ with New Window/Module/Map Module, Delete Setting, Package Properties), View (Find, Group by class, Toolbars ▸, Panels ▸ Tree/Editor panel, Show ▸ All/Show only this class/a kind, Sort by Name/Priority, Use script wizard, Show hidden classes, Show default packages, Show options panels, Show advanced tabs, Auto Update, Restore default layout, Refresh; cMUD's F3–F11 show one kind), Editor (Load/Save script from/to file, Reformat script, Check syntax, Check spelling, Execute script, Find, Find Again, Replace, Auto spell checking, Syntax Highlighting, Show code completion, Show syntax tips, Show line numbers, Show folding, Word wrap), Help (Contents, Getting Started, Package Editor). Left out: Edit › Options ▸ (cMUD's class panel), Toolbars › Customize, Panels › Show dock panels and Class panel, Show › Styles; and, because what cMUD does with them is not documented, View Package, New child setting, Reset Priorities and Refresh Script. The switches and the toolbars shown are not saved between runs | `src/AMud.App/Views/PackageEditorMenu.cs`, `ViewModels/SettingsEditorViewModel.Menus.cs`, `SettingsEditorViewModel.Script.cs`, `Controls/ScriptEditorSettings.cs`; `PackageEditorMenuTests` | The four undocumented items once cMUD's behaviour is known; saving the switches (S) |
| Editor panel per kind | A panel per setting kind, advanced options behind More/Less | **Implemented** (all options are always shown) | `SettingNodes.cs`, one DataTemplate per kind | – |
| Package tabs | One tab per loaded package, a package list, default packages hidden | **Implemented** (October 2026): All (aMUD's), the session's own settings, and one tab per package: each loaded package (#LOAD, the session's package list) and each top-level window, module or map object; the Package selector in the toolbar lists the same. cMUD's default packages (the `DefPackages` preference) have no tab and are left out of All's tree until View › Show default packages; #EDITOR on a setting in one shows them | `src/AMud.App/ViewModels/SettingsEditorViewModel.Panels.cs` (`RefreshPackages`, `IsDefaultPackage`), `SettingsEditorViewModel.Menus.cs` (`ShowDefaultPackages`), `Views/SettingsEditorWindow.axaml`; `SettingsEditorWorkflowTests`, `PackageEditorGapTests` | – |
| Saving edits to loaded packages | Edits are written back to that package's `.pkg` | **Implemented** (October 2026): Save (and only Save) writes each edited loaded package back: a library package to its `package.amud.json` (an imported `package.pkg` stays beside it untouched), a package loaded from a file to that file in its format, with its cMUD rows kept. Before aMUD first overwrites a package file in a run, the file as it was is copied beside it as cMUD's backup name `<name>_bak<ext>` (a dated `<name>-yyyyMMdd-HHmmss_bak<ext>` when a backup exists already, so none is replaced); the status bar names the backup. Changes made by scripts (`#VAR` in a package's class) are not written to the package | `SettingsEditorViewModel.Save`, `src/AMud.App/Services/PackageExport.cs` (`SaveModule`, `BackUp`); `SettingsEditorWorkflowTests`, `PackageEditorGapTests` | Writing script changes to their package too (S); cMUD's periodic backups (Backups preferences) (S) |
| Filters | Filter buttons per kind (F3–F11), show or hide class folders, class selector | **Implemented** (October 2026): the filter bar down the left: Show class folders, All, and a button per kind (a click shows that kind, ⌘/Ctrl-click combines kinds); View › Show ▸ the same; cMUD's keys F3 classes, F4 all, F5 aliases, F6 variables, F7 paths, F8 triggers, F9 macros, F10 buttons, F11 menus (not while a macro's key box has the focus; F3 in a script is its Find Next); the class selector above the tree roots it at a class. With class folders off aMUD lists every setting of the tab (or of the selected class) without its classes; cMUD's help says only the settings "within the current folder" are shown, which may leave out the subfolders' settings (unclear, not followed) | `SettingsEditorViewModel.Panels.cs` (`KindFilters`, `ShowClassFolders`, `ClassChoices`, `FunctionKeyKinds`), `Views/SettingsEditorWindow.axaml.cs`; `SettingsEditorWorkflowTests`, `PackageEditorGapTests` | Class folders off as cMUD's once its behaviour is confirmed (S) |
| Search | Find settings by name or content | **Implemented** (October 2026): the toolbar's search box (⌘F) filters the tree as you type: names, patterns, scripts and values, any case, or with Names the names only (a trigger's pattern, a macro's key); the box shows the match selected and the count ("2 of 5"), and Enter / ⇧Enter or its ▴▾ select the next or previous match in tree order (wrapping, opening its classes); Esc clears it. cMUD's help does not describe its search box's options | `SettingsEditorViewModel.Panels.cs` (`SearchMatches`, `FindNext`, `FindPrevious`, `SearchNamesOnly`), `Views/SettingsEditorWindow.axaml`; `SettingsEditorWorkflowTests`, `PackageEditorGapTests` | – |
| Drag and drop | Move between classes and packages; Shift copies | **Implemented** (October 2026): drag a setting onto a class, or next to a setting, to move it there (into another package's class on the All tab); with Shift (or ⌥/Alt) held it is copied, as edited (a class with its contents); a copy of a whole loaded package becomes the session's own module. Nothing changes before Save. Not onto a package tab or between editor windows | `SettingsEditorViewModel.cs` (`MoveTo`, `CopyTo`), `Views/SettingsEditorWindow.axaml.cs`; `SettingsEditorWorkflowTests`, `PackageEditorGapTests` | Dropping on a package tab (S) |
| Copy and paste as XML | Copy settings to the clipboard as XML and paste them back | **Implemented** (October 2026): Edit › Cut, Copy and Paste with the tree focused put the selected setting (a class with its contents) on the clipboard as cMUD XML and add the clipboard's XML as new settings after the selection (unsaved until Save; a focused text box or script keeps its own clipboard); File › Import XML… and Export XML (All)…, Edit › Export Selection to XML… do the same with files | `src/AMud.App/ViewModels/SettingsEditorViewModel.Menus.cs` (`AddXml`), `Views/SettingsEditorWindow.axaml.cs`; `PackageEditorMenuTests` | – |
| XML tab | View and edit a setting's XML | **Implemented** (October 2026): the XML tab shows the setting (as edited) in cMUD XML with XML highlighting; edit it and Apply XML, or just Save, and it is read back with `CmudXmlReader` into the setting's draft; XML that does not hold one setting of that kind shows the error and Save saves nothing. Pending XML edits count as unsaved; selecting another setting takes valid ones into the draft (the status bar says when they could not be). A class's XML holds its contents and is read-only | `SettingsEditorViewModel.Panels.cs` (`ApplyXmlTo`, `ApplyPendingXml`), `SettingsEditorViewModel.TrySave`, `Views/SettingsEditorWindow.axaml`; `SettingsEditorWorkflowTests`, `PackageEditorGapTests` | Editing a class's XML (S) |
| Undo, delete confirmation | – | **Partial**: Delete asks first (and the setting only goes on Save); no undo beyond Revert | `SettingsEditorViewModel.Delete`; known gaps in the App README | Undo stack for editor edits (M) |
| New and opened packages (added from the online KB) | File › New Package creates a package whose first module (same name, published) is added to the session's package list; File › Open loads a `.pkg` into its own tab and adds it to the list (a zMUD `.MUD` is converted first) | **Partial**: File › New Package… makes an empty package in the shared library, loads it into its own tab and adds it to the session's list, but without a first module; File › Open… (Load Package…) copies a `.pkg`, cMUD XML, text or `.json` package into the library, loads it into its own tab and adds it to the list. A zMUD `.MUD` binary is not read | `SettingsEditorViewModel.Panels.cs` (`CreatePackage`, `LoadPackage`), `src/AMud.App/Services/PackageLibrary.cs`; `SettingsEditorWorkflowTests` | The first module of a new package (S); reading zMUD `.MUD` files (M) |
| Package properties | Name, version, description; Save Package As | **Partial** (October 2026): Edit › Package Properties… shows what the package tab is, its file, its place in the load order and its contents, read-only (aMUD keeps no package description or version); File › Save Package As… writes the tab to a new `.pkg`, XML or `.json` file, but the session keeps loading the package from where it was (cMUD switches to the new file) | `SettingsEditorViewModel.Menus.cs` (`PackageProperties`, `SavePackageAs`); `PackageEditorMenuTests` | Editable name, version and description; Save As switching the file (S) |
| Export from the UI | Export to `.pkg` or XML | **Implemented** (September 2026): File › Export Settings… writes the session's own settings and/or its loaded packages as a cMUD package (`.pkg`, SQLite 3) or cMUD XML with the lossless writers; a package on its own keeps its original rows (every sample package round trips through a session row for row), several parts become one file with a module per package, in the chosen order. The package editor's Export… does the same for a class or a tab | `src/AMud.App/Services/PackageExport.cs`, `ViewModels/ExportSettingsViewModel.cs`, `Views/ExportSettingsWindow.axaml`; `ExportSettingsTests` | – |
| Syntax highlighting | Colours for commands, functions and variables; brace matching; colours set in the preferences | **Implemented** (September 2026): zScript and Lua highlighting (operators and logical operators too), XML on the XML tab; the bracket at the caret and its partner are highlighted (red when it has none; brackets in strings and comments are left out); the colours are cMUD's `stx` preferences (Preferences › Styles › Syntax Editor, §19.8) | `src/AMud.App/Controls/ScriptEditor.cs` (`ScriptHighlighting`, the brace renderer), `src/AMud.App/Scripting/ScriptText.cs`, `src/AMud.App/Assets/Highlighting/*.xshd`; `EditorAssistanceTests` | – |
| Line numbers | Gutter with line numbers | **Implemented** | `ScriptEditor.ShowLineNumbers` | – |
| Syntax check (Ctrl-K) | Moves the cursor to the error and shows the message | **Implemented** (September 2026): Ctrl+K (and the toolbar's Check Syntax) checks the selected setting's scripts and patterns, its unsaved draft included; the status bar shows the first problem and the caret moves to it. The script editor also underlines errors as you type. Ctrl+K on the command line checks the typed line | `SettingsEditorViewModel.SyntaxCheck.cs`, `SettingsEditorWindow.axaml.cs`, `ScriptCheck`; `ScriptCheckTests` | – |
| Reformat script (Ctrl-M) | Pretty-prints a script as indented multi-line code | **Partial** (October 2026): Editor › Reformat script (Ctrl+M on Windows and Linux; ⌘M is Minimize on macOS) puts each statement on its own line and indents the `{}` blocks of commands that run script, from the parser's syntax tree; patterns, strings, string lists and comments are kept, and the result is parsed again and compared, so scripts with errors are left alone. cMUD's `pp…` options (capitalising or expanding command names, spacing) are not applied, and Lua is not reformatted | `src/AMud.App/Scripting/ScriptFormatter.cs`, `SettingsEditorViewModel.Script.cs`; `PackageEditorMenuTests` | The `pp…` options (§19.8) (S) |
| Code folding | Collapse blocks, indentation guides | **Partial** (September 2026): `{}` blocks that span lines fold (AvaloniaEdit's `FoldingManager`), and in Lua also `function`, `if`, `do` and `repeat` blocks; braces in strings and comments are left out. No indentation guides | `ScriptText.Blocks` in `src/AMud.App/Scripting/ScriptText.cs`, `ScriptEditor.cs`; `EditorAssistanceTests` | Indentation guides (S) |
| Code completion | Pop-up list of commands, functions and words while typing | **Implemented** (September 2026): typing `#` and a letter lists the commands (in the case typed, with their minimum abbreviation), `%` the functions and predefined variables, `@` the session's variables with their values, `$` the script's locals and named parameters; in Lua `zs.`, `zs.cmd.`, `zs.func.`, `zs.sys.`, `zs.var.` and the keywords; Ctrl+Space opens the list anywhere. Each item shows its syntax and summary from the command reference. Nothing is offered in strings or comments. Words of the MUD output are not in the list | `src/AMud.App/Scripting/ScriptAssistance.cs` (from AMud.ZScript's `ZScriptEngine.AllCommands`, `AllFunctions`, `PredefinedVariableNames`), `ScriptEditor.cs` (AvaloniaEdit's `CompletionWindow`); `EditorAssistanceTests` | – |
| Code hints | Syntax tooltip for the command or function being typed | **Implemented** (September 2026): a hint line under the script shows the syntax of the `%function` whose parentheses hold the caret, else of the `#command` that starts the statement, with the argument the caret is in and the summary (`zs.cmd.x(` and `zs.func.x(` in Lua); from `docs/reference` through `HelpLibrary`, else from the syntax table's parameter kinds | `ScriptAssistance.SignatureAt`, `ScriptEditor.cs`; `EditorAssistanceTests` | – |
| Variable and alias links | Hover shows a variable's value; click jumps to the setting; back and forward | **Missing** | – | (M) |
| F1 in the editor | Quick reference for the word under the cursor | **Implemented** (September 2026): F1 in a script opens the command reference at the command or function under the caret (else the statement's command, else the word; `zs.cmd.x` is `#x` in Lua) | `ScriptAssistance.HelpTopicAt`, `ScriptEditor.cs`, `SettingsEditorOptions.ShowHelp`; `EditorAssistanceTests` | – |
| Spell checking in the editor | Ctrl-L | **Implemented** (October 2026): with `SpellCheckEditor` (User Interface › Spelling, or Editor › Auto spell checking; off by default) the script editor underlines misspelled words in quoted text and comments (the rest of a script is commands and names); Editor › Check spelling… (⌘L / Ctrl+L) goes through them with the dictionary's suggestions or Ignore. The underlines themselves offer no suggestions | `src/AMud.App/Spelling/ScriptSpellingRenderer.cs`, `SettingsEditorViewModel.Script.cs`; `SpellingTests`, `PackageEditorMenuTests` | – |

## 6. Wizards and testers

| Feature | cMUD behaviour | aMUD status | Evidence | Suggested work (size) |
|---|---|---|---|---|
| Script Wizard | Builds simple scripts step by step: colour, gag, substitute, capture, send, print, play a sound | **Implemented** (October 2026): the package editor's Wizard tab for every scripted setting, reached from the tab strip, the button in the corner of a trigger's script box and the Pattern Wizard's Next: Add Actions. Overview (each step a link to it) and the numbered steps; Select an action + Add new step, Convert step (any step into a Custom script, text steps into each other, a Custom script into the step its code is), Delete, Move up/down; a form per step: colour the line (#COLOR) or the matching words (#CW) with a preview, capture to a window, run an alias or command, #SEND, #PRINT/#SAY, #GAG, set a variable, #PLAY/#BEEP, #HIGHLIGHT, #SUB, #RAISE, custom script; `// description` lines; the generated zScript shown as the Current script summary and written to the setting's draft, so it needs Save (Revert discards it); the script parsed back into steps (only unindented lines split, blocks stay whole, unknown parts are Custom steps, as cMUD); Hide wizard by default. Steps cannot be dragged to reorder | `src/AMud.App/ViewModels/ScriptWizardViewModel.cs`, `Views/ScriptWizardView.axaml`; `EditorWizardTests`, `TriggerWizardTests` | Drag-and-drop of steps (S) |
| Trigger Pattern Wizard | Pick a MUD line, mark the parts that change, choose wildcards, Merge several lines, see the regex | **Implemented** (October 2026): the trigger's Pattern tab (the first tab of a new trigger unless Hide wizard by default), reached from the tab strip, the wand button beside the Pattern box, Actions › Simple Trigger Wizard… and Make Trigger…, and the output's Create Trigger from Selection/This Line. A Text field (typed, or one of the last 30 lines from the MUD; Enter or ↑ makes it the pattern, ↓ puts the pattern's sample back); highlight a part and choose the match (exact text, `%d`, `%n`, `%w`, `%a`, `%s`, `%p`, `%x`, `*`, `{a\|b}`), Save captured subpattern, a Name (`($name:%d)`, or `&%d{name}` into a variable): applied as chosen, one Undo step per highlight, as cMUD; coloured parts, each wildcard over its sample text, clicked to change it; Merge (a highlight, or another line with the least greedy wildcards); unlimited Undo/Redo; ^/$ anchors; the match banner, the captured subpatterns, the matching recent lines, the regex with Copy; regex and alarm tips; the trigger is a new unsaved setting that needs Save. Not done: highlighting in the Pattern field, the Syntax Editor's `stxTrig*` colours for the parts | `src/AMud.App/ViewModels/PatternWizardViewModel.cs`, `Views/PatternWizardView.axaml`; `EditorWizardTests`, `TriggerWizardTests`, `QuickCreateTests` | Highlighting in the Pattern field; the `stxTrig*` colours (S) |
| Trigger tester | Test a pattern against sample or recent lines and show `%1..` | **Implemented** (October 2026): cMUD's Test Pattern tab for triggers (from the tab strip or the flask button beside the Pattern box): Sample text (typed, or one of the last 30 lines from the MUD), Test Trigger, whether it matches, the named patterns and `%1..%99` (and `&var` captures), every recent line marked matching or not with its captures, the regex. The Pattern Wizard has the same tester live, as cMUD's. Both match through AMud.Client's `TriggerTester`, which `TriggerProcessor` also compiles and splits captures with: the session's own pattern compiler (its `@variables`) and the trigger's Case sensitive, Verbatim and Repeat within line options, so the captures are the ones the script gets. Only state 0 is tested; an ANSI colour trigger is tested on plain text (the tab says so) | `src/AMud.Client/Triggers/TriggerTester.cs`, `src/AMud.App/ViewModels/TriggerTesterViewModel.cs`, `Views/TriggerTesterView.axaml`; `TriggerWizardTests` (the tester against the session's trigger on the same line) | Testing a multi-state trigger's other states (S) |
| AutoLog wizard | Detects the login on the second connection, offers the triggers, `#CH`/`#PW` | **Implemented · In progress** | `src/AMud.App/Session/AutoLog.cs`, `AutoLogDetector.cs`, `ViewModels/AutoLogWizardViewModel.cs`, `Views/AutoLogWindow.axaml` | In progress |
| Mapper configuration wizard | Sends a move, captures the room and highlights name, description and exits; Reconfigure | **Implemented** (October 2026): the map's Config › New Configuration… and Reconfigure… open a three-step wizard. **Room text**: Send and Capture sends the move typed (cMUD's default `south`, then the last one used) to the MUD once, straight (no aliases), and captures what the MUD shows until the prompt (GA/EOR, or a prompt-like line after the exits) or until the wait runs out (cMUD's delay, 5 s); nothing is ever sent again on its own. The mapper is told about the move only in Follow mode (the marker follows), not in Map mode (no room is made while the configuration is being replaced). Detect: room name, description (exits always, as aMUD finds rooms by them). **Mark the room**: the lines in the MUD's colours with the proposed name, description, exits and prompt highlighted, as cMUD's wizard does: the exit keyword (the current pattern, `exits:`, the word "exit", or a line of directions only), the line in a colour of its own as the name (else the first line of the block before the exits), the lines between as the description (after the exits for a MUD that shows them right after the name), the GA prompt; buttons mark the selected line as another part. **Settings**: what the marking gives (the name colour as a cMUD colour name, else its line; a vnum pattern for `[1234]` after the name; the exit pattern, or one made from the line's keyword; "a blank line ends the room" off when one is inside the room; a prompt pattern for a prompt the automatic detection misses; cMUD's Use vNum to match rooms on a GMCP MUD), as before/after rows, and a test that runs the capture on the text and says whether it finds the marked room. Finish stores them in the session and saves the profile; Cancel changes nothing. Reconfigure starts from the session's settings and proposes what they find; New Configuration starts from the default capture settings (failure messages, walking and colours kept). Not done: cMUD's paragraph numbers, multi-line exits and the other Room Exits switches aMUD lacks (the wizard sets only what aMUD has) | `MapperConfigurator` in `src/AMud.Mapper/Services/MapperConfigurator.cs`; `src/AMud.App/ViewModels/MapperConfigWizardViewModel.cs`, `Views/MapperConfigWizardWindow.axaml`, `Mapping/MapperConfigCapture.cs`, `RunConfigWizardAsync` in `ViewModels/MapperViewModel.Menu.cs`; `MapperConfiguratorTests`, `MapperConfigWizardTests` | – |
| Mapper wizard offline mode | Configure from pasted text or a log file | **Implemented** (October 2026): the wizard's first step is also cMUD's offline mode, with or without a connection: text pasted into its box (ANSI escape codes in it become colours, so the name colour is found), or Load Log File… (a text, ANSI or HTML log: its last 300 lines with their colours, `LogReader`); a captured text can be edited too, as with cMUD's Capture from MUD. Without a connection Send and Capture is disabled. The rest is as with a capture | `MapperConfigWizardViewModel` (`LoadLogFileAsync`, `CurrentLines`); `MapperConfigWizardTests` | – |

## 7. Command line

| Feature | cMUD behaviour | aMUD status | Evidence | Suggested work (size) |
|---|---|---|---|---|
| Multi-line input | Shift-Enter for a soft line break, the box grows, long lines wrap | **Implemented** | `src/AMud.App/Controls/CommandTextBox.cs` (up to 8 lines) | – |
| Full-screen editor | Ctrl-Shift-Enter opens a multi-line editor ("Shift-Ctrl-Enter open text editor window"; in the editor "Ctrl-Shift-Enter send and close") | **Implemented** (October 2026): Ctrl+Shift+Enter on the command line (on macOS ⌘⇧↩ too) opens the Command Editor on the command line's text; Send (or Ctrl+Shift+Enter / ⌘⇧↩ in it) sends it through the command line, a line per command, into the history, and closes; Cancel (Esc) keeps the command line as it was. cMUD's separate Window › Editor (a text-file editor with Send Line, Send Selected, Parse and capture) is not this | `src/AMud.App/ViewModels/CommandEditorViewModel.cs`, `Views/CommandEditorWindow.axaml`, `CommandTextBox.cs`, `SessionViewModel.OpenCommandEditorAsync`; `CommandEditorTests` | cMUD's Window › Editor (M) |
| History | Up/Down, configurable size, `#HISTORY` | **Implemented** | `src/AMud.App/Input/CommandHistory.cs` | – |
| Prefix recall | Type the start of a command and press Up | **Implemented** (September 2026): with text typed, Up recalls the last command starting with it (cMUD's "Tab Completion" topic), Up again goes further back, Down returns to the typed text; an empty line walks the whole history. aMUD's `HistoryPrefix` switches it off; ⌘/Ctrl+Up searches by prefix either way | `CommandInputViewModel.NavigateHistory`, `src/AMud.App/Input/CommandHistory.cs`; `CommandLineParityTests` | – |
| Save without sending | Down (or Alt-Down) stores the current line in the history without sending it | **Implemented** (September 2026): Down on a typed line (not while recalling) and Alt+Down at any time store the line in the history unsent and clear the command line; passwords are never stored | `CommandInputViewModel.StoreInHistory`, `CommandTextBox.cs`; `CommandLineParityTests` | – |
| `!` history syntax | `!!`, `!3`, `!text` | **Implemented** | `ProcessInputAsync` in `ZScriptEngine.cs` | – |
| Tab completion from screen words | Words from the output that start with the typed text; Tab cycles through them; Shift+Tab uses only the output | **Implemented** (Tab and Shift+Tab cycle forwards) | `src/AMud.App/Input/WordCompletionIndex.cs`, `CommandInputViewModel.Complete` | – |
| Tab completion words | `#TAB` words with values ("zugg" → "tell zugg"), alias expansion with Tab, `name:` + Tab focuses a window | **Implemented**: Tab completes from the TabWord settings first, then the output; values work, and alias expansion with "Expand Aliases with tab completion" (off by default, as in cMUD: "feature is now OFF by default"; §19.2, October 2026); `name:` + Tab (the focus character) focuses that session and clears the line, and `!k` + Tab (`!3`, `!!`) puts the matching history command on the line for editing (September 2026) | `Complete` in `src/AMud.App/ViewModels/CommandInputViewModel.cs` (`TabCompletionTests`, `CommandLineParityTests`) | – |
| Server-assisted tab completion | Asks the remote shell (cMUD 3's change log: "Added: Server-based tab completion (for linux shell connections)"; "Pressing the Right-arrow key at the end of the command line will activate local tab completion (used when server-based tab completion is enabled)") | **Missing** (unclear, October 2026): cMUD 3.34's Command line page has the switch (§19.2), but no help page says what is sent or how the shell's answer reaches the command line, so it is left until that is known | – | Find out what cMUD sends (S–M) |
| Spell checking | Spell checking as you type, auto-correct, personal dictionary, checks for #commands, @variables and aliases | **Partial** (September 2026): as-you-type checking of the command line (`SpellCheck`, on by default as in cMUD): misspelled words get a wavy underline and a right-click offers suggestions, Learn (the personal dictionary) and Ignore; #commands, %functions, @variables, $locals, speedwalks, numbers and addresses are skipped, or checked against what exists with `SpellCommands`, `SpellFunctions`, `SpellVars` and `SpellAliases`; `IgnoreFirst`. On macOS the system's spell checker (`NSSpellChecker` through the Objective-C runtime), elsewhere Hunspell (WeCantSpell.Hunspell) with the bundled en_US dictionary (SCOWL, permissive licence in `Spelling/Dictionaries`). No auto-correct list | `src/AMud.App/Spelling/` (`ISpellChecker`, `MacSpellChecker`, `HunspellSpellChecker`, `CommandLineSpelling`), `CommandTextBox.Spelling.cs`; `SpellingTests` | Auto-correct (S) |
| F1 help | F1 shows the quick reference for the command or function on the command line | **Implemented** (September 2026): F1 (and Help › Commands and Functions) opens the reference at the word at the caret (`#al`, `%len`), else the line's first word; a macro on F1 runs instead, as macros come first in cMUD | `CommandInputViewModel.HelpTopicAtCaret`, `SessionViewModel.ShowHelpForCommandLine`; `CommandLineParityTests` | – |
| Lua mode | Ctrl-backtick switches the command line to Lua | **Implemented** | `ToggleLuaMode` in `src/AMud.App/ViewModels/SessionViewModel.Features.cs`; `LuaScriptEngine.ExecuteCommandLine` | – |
| Password masking | Hides the text while the server turns echo off | **Implemented** | `IsPasswordMode` in `CommandInputViewModel.cs` | – |
| Auto-clear option | Keep the sent command, selected | **Implemented** (`AutoClear`, Preferences › User Interface › Command line) | `AppPreferences.KeepInputSelected` | – |
| Numeric keypad | The "English Keypad" package: keypad keys walk | **Implemented** (built in; macros override it) | `AppPreferences.KeypadNavigation`, `ProfileKeyMacroHandler` | NumLock activation is N/A on macOS |
| Clock, column and bell column | Clock on the command line, column number, beep at a column | **Implemented** (September 2026): the clock at the right of the command line (`Clock`, on by default; `TwentyFourhr`, off: 12-hour with am/pm), the caret's column in the status bar (`ColumnNum`) and a beep when typing reaches `BellColumn` (-1: off), in Preferences › User Interface › Command line | `src/AMud.App/ViewModels/CommandLineClock.cs`, `OutputDocumentView.axaml`, `MainWindow.axaml`; `CommandLineParityTests` | – |
| Quick-create shortcuts | Ctrl-A make alias, Ctrl-K define macro, Ctrl-Y make trigger, Ctrl-T trigger wizard, Ctrl-W tab word, Ctrl-D record alias, Ctrl-E record path, Ctrl-I colour picker, Ctrl-Z split screen | **Partial** (September 2026), as menu commands (plain Ctrl letters belong to macros on macOS): the output's right-click menu has Create Trigger from Selection… (or from This Line…: the package editor with the Pattern Wizard filled in, cMUD's Ctrl-Y/Ctrl-T) and Create Alias from Selection…; cMUD's Actions menu has Make Alias… (the command line's text), Record Alias (#RECORD, then the alias's name), Record Path (Ctrl-E), Speedwalk to Path…, Simple Trigger Wizard…, Make Trigger…, Define Macro Key… (press the key, type its command, Save or Cancel; cMUD's Ctrl-K), Make Button…, Add Tab Word… (#TAB) and Define Status Bar…. Split screen is Layout › Split Window. Not done: the colour picker | `src/AMud.App/ViewModels/SessionViewModel.QuickCreate.cs`, `SessionViewModel.Menus.cs`, `DefineMacroViewModel.cs`, `Views/DefineMacroWindow.axaml`, `MainMenu.cs`; `QuickCreateTests`, `SessionMenuTests` | Colour picker (S) |
| Other keyboard shortcuts (added from the online KB) | cMUD's list: Ctrl-B make button, Ctrl-G settings editor, Ctrl-H history, Ctrl-J clear window, Ctrl-L toggle logging, Ctrl-N next window, Ctrl-S speedwalk to a path, Ctrl-Up/Down scroll one line, Ctrl-Backspace clear the line, ESC clears the line and aborts scripts; mapper Ctrl-G merge, Ctrl-R relink, Ctrl-Q/Ctrl-W centre view, Ctrl-Z move to zone | **Partial**: menu equivalents on the platform's modifier (Find, Clear Output, Settings Editor, Log, Next Session, Mapper); ESC clears the line and aborts scripts; Ctrl-R toggles parsing, Ctrl-K checks the syntax, and on Windows and Linux Clear Output is Ctrl-J (September 2026); Ctrl-Backspace clears the command line (October 2026). No make-button, history, speedwalk-to-path or scroll-one-line keys, and no mapper keys except Delete | `src/AMud.App/Views/MainMenu.cs`, `src/AMud.App/Controls/CommandTextBox.cs`, `MainWindow.axaml.cs` (`AbortScripts`), `src/AMud.Mapper.UI/MapView.cs`; `CommandEditorTests` | Add the missing ones as menu items (S) |
| Command line as a toolbar | Dockable, with its own buttons | **Missing · Planned** (docking) | – | Docking plan |

## 8. Output window and display

| Feature | cMUD behaviour | aMUD status | Evidence | Suggested work (size) |
|---|---|---|---|---|
| Split-screen scrollback | Scrolling back splits the screen, with live text below; the splitter can be dragged | **Implemented** | `src/AMud.App/Controls/MudOutputView.cs` | – |
| Scrollback size | Limited only by memory; separate limits for child windows | **Implemented** (`MemMain`, 20,000 lines by default, and `MemChild` for named windows; per session with an All sessions default) | `AppPreferences.ScrollbackLines`, `PreferenceCatalog` | – |
| Freeze | `#FREEZE`, the Pause button, ScrollLock | **Implemented** (`#FREEZE`, View › Freeze Output) | `SessionViewModel.Features.cs` | – |
| Find | Ctrl-F, searches backward and forward | **Implemented** (incremental search, case, regex) | `src/AMud.App/ViewModels/FindViewModel.cs` | – |
| Copying | Copy as text and ANSI; copied automatically when the mouse is released; click the left margin to select a line | **Partial**: copy as text, HTML, ANSI and with timestamps (Edit and the context menu's Copy with Timestamps); no copy-on-select, no margin click | `src/AMud.App/Controls/MudTextView.cs`, `src/AMud.App/Output/OutputFormatter.cs` | Optional copy-on-select (S) |
| Word wrap | Wrap at the window edge or at a column; wrap indent; horizontal scrolling when wrap is off | **Partial**: window edge or column, and (September 2026) cMUD's wrap indent (`WrapIndent`, 3 columns by default: the wrapped part of a line starts further in, in the output and the named windows); long lines are cut when wrap is off | `MudTextView.cs` (`WrappedText`); known gaps in the App README; `DisplayPreferencesTests` | Horizontal scrolling (S) |
| Timestamps | A timestamp column per window, a custom format, sub-millisecond delta times, optionally in logs | **Implemented** (September 2026): a timestamp column in the main output and the named windows (`ShowTime`, per session with an All sessions default; View › Timestamps, ⌥⌘T), the `%time` format (aMUD's `TimeFormat`, also used by the log's timestamps, as in cMUD), delta timestamps to a microsecond (`DeltaTime`), the colour from `#STYLE 3`, and Copy with Timestamps. The column is drawn only for the visible lines. cMUD keeps the option per window; aMUD's named windows follow the main output unless `ShowTimeWindows` (Session › Scrollback) says always or never | `src/AMud.App/Controls/MudTextView.cs` (the gutter), `src/AMud.App/Output/OutputTimestamps.cs`, `SessionViewModel.Output.cs`, `ApplyWindowDisplay` in `SessionViewModel.StatusBar.cs`; `TimestampAndLinkTests`, `ColourSchemeTests` | – |
| ANSI colours and schemes | Remap the 16 foreground and 8 background colours; VT100/ANSI/Windows schemes; colours for echo, info messages and selection | **Implemented** (September 2026): Preferences › ANSI Colors and Styles (Session, General, Schemes): the 16 foreground and 8 background colours, bold as bright, lock background, the default text and background, the echo, information, selection (`HighlightColor`) and status window (`StatusColor`) colours, per session with an All sessions default; colour schemes (`Scheme`): aMUD Dark, cMUD's default (its ANSI scheme, silver on black), VT100 and Windows, and schemes saved under a name (application-wide); a package's window colours from its `config` rows 350 and 376 (§11) | `src/AMud.App/Preferences/PreferenceCatalog.cs`, `src/AMud.App/Preferences/ColorSchemes.cs`, `src/AMud.App/Services/CmudConfigColors.cs`, `AnsiParser.cs` (`AnsiParserOptions`); `ColourSchemeTests` | cMUD's exact VT100 green and its default message and echo colours are not documented (aMUD's are used) |
| ANSI attribute mapping | Map bold, blink, underline and the rest to highlight, bold font, reverse, italic… | **Implemented** (September 2026): `ANSIBold`, `ANSIUnderline`, `ANSIBlink`, `ANSIReverse` and `ANSIStrike` each disabled, highlight, toggle bright/dim, bold, underline, blink, reverse, italic or strikeout (Preferences › ANSI Colors › Attributes). Blink is shown steady; colour triggers match what the MUD sent, not the remapped style | `AnsiAttributeMap` in `src/AMud.Client/Ansi/AnsiAttributeMap.cs`, `SgrState.Resolve`; `AnsiParserTests`, `ColourSchemeTests` | – |
| Fonts | Fonts for output, command line, editor and status window; line spacing | **Partial**: the output font and size, per session with an All sessions default, and (September 2026) the command-line font (`InputFontName`, `InputFontSize`; empty: the output's), the status window's (`StatusFontName`, `StatusFontSize`) and the line spacing (`VerticalAdjust`, in the output and the named windows). The editor font is not separate | `src/AMud.App/Preferences/PreferenceCatalog.More.cs`, `SessionViewModel.More.cs`, `MudTextView.LineSpacing`; `DisplayPreferencesTests` | The editor font (S) |
| Themes | Skins (Office, Aqua…), tint and contrast | **Partial**: Dark, Light and System themes; every colour is a resource | `src/AMud.App/Styles/Theme.axaml` | Windows skins are N/A; user colour schemes come from the colours page |
| Blink | Blinking text | **Partial**: shown steady | Known gaps in the App README | Animate it (S, low priority) |
| Images | MXP `<IMAGE>` and `#IMAGE` inline | **Partial**: one image in a pane, not inline | `ShowImage` in `SessionViewModel.Features.cs`, `src/AMud.App/Services/ImageLoader.cs` | Inline image runs in `MudTextView` (M) |
| MXP links | `<SEND>` with pop-up menus for several commands, hints, `prompt` (text goes to the command line), `<A>` | **Implemented** (September 2026): a click sends the first command (or opens the URL); a right-click shows the link's commands instead of the context menu, captioned with the hints (cMUD's `buy\|examine\|steal` example); the first hint is the mouse-over text; `prompt` puts the command on the command line instead of sending it; `%caption` is the item's caption | `OpenLink` in `src/AMud.App/ViewModels/SessionViewModel.cs`, `MenuFor` in `SessionViewModel.Output.cs`, `OutputUrls.LinkToolTip`; `src/AMud.Client/Mxp/MxpLink.cs`; `OutputMenuTests` | – |
| URLs in plain text | URLs in the text are highlighted and clickable (`#STYLE 4`) | **Implemented** (September 2026): `http://`, `https://` and `www.` addresses are found when a line is laid out (trailing punctuation left out, text that is already a link left alone), underlined in the link colour (`#STYLE 4`), opened in the browser on a click, with Open Link and Copy Link Address on the right-click menu; aMUD's `UrlLinks` preference (Styles › Session, on by default) switches it off | `src/AMud.App/Output/OutputUrls.cs`, `MudTextView.BuildLayout`; `TimestampAndLinkTests` | – |
| Activity indicators | Tab dots: new text (green), disconnected (red), reconnected (yellow), connecting (bolt) | **Partial**: connection dot (yellow after an automatic reconnect) and `%iconstate`; no dot for new text in inactive tabs, no connecting state | `src/AMud.App/Views/MainWindow.axaml`, `SetIconState` in `SessionUi.cs`, `WasAutoReconnected` in `SessionViewModel.Reconnect.cs` | Unread and connecting states on the tabs (S) |
| Status on the application icon | The taskbar icon shows the active window's status | **Partial**: the tab only on macOS; a badge on Windows | App README | Dock badge through `NSApp.dockTile` (S) |
| Window stay-on-top, transparency | System-menu options (rollup, minimize to tray, stay on top, opacity) | **Missing** (the tray is N/A on macOS) | – | Stay on top and opacity (S) |
| Printing | Print the screen, the selection or the scrollback | **Missing** | – | Print the HTML export through the system print dialog (S, low priority) |

## 9. Windows, docking, toolbars, buttons and status

Docking shipped in c1149d7 (September 2026): every session tab is a dock layout (Dock.Avalonia) with the output in the
middle and the map, named windows, status bar, status window, button bars and debugger as tools that dock at any edge,
tab together, float in their own windows, pin as auto-hide tabs and close; the layout is saved per session, View ›
Reset Layout restores the default, and cMUD's `.xly` layouts are imported (App README, *Dock layout*).

| Feature | cMUD behaviour | aMUD status | Evidence | Suggested work (size) |
|---|---|---|---|---|
| Capture windows | `#CAPTURE`, `#WIN`, MXP `<DEST>` open separate windows, each with its own settings, optional command line and status bar | **Partial**: each window is a dock tool (docked below the output by default, tabbed, floating or pinned) and is created again, empty, in its place when the session connects; timestamps and an imported window's colours. Since September 2026 a window's right-click menu (cMUD's Window Options) shows or hides its own command line (its own history; what is typed runs in the session) and status bar (the session's status items and gauges), kept per window in the profile. No triggers or scrollback limit of their own (all windows share `MemChild`) | `src/AMud.App/ViewModels/NamedWindowViewModel.cs`, `SessionViewModel.Windows.cs`, `Views/NamedWindowView.axaml`, `src/AMud.App/Docking/SessionLayout.cs`; `WindowGapsTests` | Settings and a scrollback size per window (M) |
| `#MAKEWINDOW` options | Size, position, docking | **Implemented** (September 2026): `internal` docks the window at the edge `align` names (left is right, as cMUD's help says; top docks above the output), `top`/`left`/`width`/`height` (pixels, `xx%` of the screen, `xxC` characters) or `floating` float it in its own window there (floating windows always stay in front of the main window; `floating` also makes it Stay on Top), `title` names its tab, `scrolling=no` hides its scroll bar, `persistant` keeps the place it had (the saved layout, or where it was when it closed) unless `force` is given. Without options it opens at its home, as #WIN does | `src/AMud.App/Docking/MakeWindowOptions.cs`, `ApplyWindowOptions` in `SessionLayout.cs`, `SessionViewModel.Windows.cs`; `WindowGapsTests` | – |
| Session window menus | File, Edit, View, Options, Actions, Tools, Layout, Window and Help, each with cMUD's items | **Implemented** (September 2026): the menu bar follows cMUD's session window: File (New Connection, Open Session, Save Session As, Reconnect, Disconnect, Close Window, Close All, Import from zMUD/cMUD, Import from PuTTY, New Log, Append Log, Log, Close Log, Save Buffer), Edit (Cut, Copy, Paste, Select All, Clear, Spell Check, Find), View (All Settings, Library, the package editor on Classes, Aliases, Variables, Paths, Triggers, Macro Keys, Buttons, Menus, Status Bars, Tab Completion, Directions or Locations), Options (General, Colours, Fonts, Sounds, Theme, Parse, Lua Command Line, Enable Triggers, Session Properties), Actions (see Quick-create; Tick Timer, Sync Timer, Send File To Server, Execute Script), Tools (AutoMapper, Room Properties, Editor, Command History, Script Debugger, Status Window, Statistics), Layout (Auto-save Layout, Lock Layout, Split Window, Clear Window, Empty Scrollback, Save Session Layout), Window (Next Window, Status Window, Reference, Editor, Script Debugger, the numbered sessions) and Help (Contents, Search, Reference, Commands and Functions). aMUD's own items sit beside the cMUD items they belong with. Left out rather than shown disabled: printing, the thesaurus, the database, FTP, the colour picker, the message log, cMUD's Windows themes (Options › Theme has Dark, Light and Follow the System), Show containers/caption, Lock Button, Refresh, and the licence, update, home page and forum items | `src/AMud.App/Views/MainMenu.cs`, `MainWindowViewModel.Menus.cs`, `SessionViewModel.Menus.cs`, `Services/PuttySessions.cs`, `AMud.Client/ClientSession.Statistics.cs`; `SessionMenuTests`, `StatisticsTests` | Printing (S), database (L), colour picker (S) |
| Docking and layouts | Dock to any edge, tab together, float, auto-hide; the layout is saved per session; Load/Save Layout | **Implemented** (September 2026): every tool docks at any edge (drag by its header onto a dock target), tabs with others, floats in an OS window (▾ › Float, Layout › Float Panel), pins as an auto-hide tab and closes; the layout (splits, proportions, tabs, pinned tools, floating windows) is saved per session in `layout.json` and restored on connect; Layout › Reset Layout; File › Import cMUD Layout… reads cMUD's `.xly`, and File › Import brings the package's `.xly` along. Layout › Save Layout As… keeps the tab's layout under a name for the session (`layouts/<name>.json` in its folder), Load Layout… applies one of them, the default layout or aMUD's built-in one, and Save Layout as Default makes it the layout sessions without one of their own start with (`~/.aMUD/layouts/default.json`) | `src/AMud.App/Docking/SessionLayout.cs`, `LayoutState.cs` (`ILayoutStore`), `CmudLayoutImport.cs`, `src/AMud.App/ViewModels/SessionViewModel.Layouts.cs`, `src/AMud.App/Views/SessionView.axaml.cs`, `ToolHostWindow.cs`; `DockLayoutTests`, `CmudLayoutImportTests`, `WindowGapsTests` | – |
| Auto-hide windows | Fly-out windows on the edges; `%autohide` | **Implemented**: any tool can be pinned to its edge as an auto-hide tab (the pin button, ▾ › Auto Hide) and flies out when clicked; `%autohide` hides or shows a named window or the map (or shows it for 3 s) | `SessionLayout.cs` (pinned tools), `AutoHide` in `SessionViewModel.Features.cs` | – |
| Window with its own connection | A window object can override the host and port | **Missing** | – | Rarely used (M) |
| Customizable toolbars and menus | Office-style customization: add, remove and move commands, captions, icons | **Partial** (October 2026): cMUD's main toolbar with its buttons in cMUD's order — Sessions (▾: the saved sessions, Reconnect, Disconnect), Settings, Library, Aliases, Variables, Paths, Triggers, Macros, Buttons, Prefs, Map — as minimal icons over captions (in the title bar on macOS), shown or hidden by Layout › Main Toolbar (`%pref(Toolbar)`); the menus follow cMUD's (see Session window menus). cMUD's DB and FTP buttons are left out (no database module, no FTP), and cMUD's Editor button is not there yet because what cMUD's Editor window is for is unclear (documented for later). Nothing can be customized: no adding, removing or moving commands, no Office themes | `src/AMud.App/Views/MainWindow.axaml`, `Styles/ToolbarIcons.axaml`, `MainMenu.cs`; `SessionMenuTests` | Customization (M, low priority) |
| Button bar | Push, toggle, multi-state, menu and separator buttons; expanded captions; state variable | **Implemented**: push and toggle buttons, multi-state buttons as cMUD numbers them (0 the master state, 1.. the states) with a menu of their states, separators, menu buttons, expanded captions and tooltips, the state variable | `ButtonBarItemViewModel.cs`, `ButtonBarViewModel.cs`, `src/AMud.App/Views/ButtonBarView.axaml`; `ButtonBarTests`, `ScriptUiFeatureTests` | – |
| Button appearance and placement | Colours, images, size and position, four button bars on any edge, stacked or right-aligned buttons | **Partial** (September 2026): the imported button options (checked against cMUD's XML exports in `references/extracted/forum-xml`): button and text colours (HTML names, `#rrggbb`, zMUD colour numbers, Delphi TColor numbers; Transparent), a multi-state button's colour per state, Auto Size off (width and height) or the session's `DefButtonWidth`/`DefButtonHeight`, an image from the session folder with Image on Left and Image Margin, Toolbar Style, Inset, Stacked, Align Right, Show on session toolbar, and the Toolbar (PanelNum, 1–4). The four bars go on the edge `Toolbar1`–`Toolbar4` name (top, bottom, left, right or none), as dock strips or, with `ButtonBarStyle` fixed, fixed on the output's edges. Not done: Auto Position off (Top and Left: the buttons are placed in order), cMUD's built-in images (no image shows) and the Value expression | `ButtonAppearance` in `src/AMud.App/ViewModels/ButtonBarViewModel.cs`, `ButtonBarItemViewModel.cs`, `ButtonBarView.axaml`, `SessionLayout.cs` (bar docks), `OutputDocumentView.axaml` (fixed bars); `ButtonBarTests` | Absolute positions and the Value expression (S) |
| Floating buttons | Unlock the bar and drag buttons anywhere, including over the text | **Missing** | – | Low priority (M) |
| Gauges | A button type drawing a progress bar, clickable, on the button bars | **Implemented** (September 2026): `#GAUGE` settings and gauge buttons (`#BUTTON … Gauge\|colour\|low colour\|max\|low`) are drawn in the status strip, or on the button bar their Toolbar names; a click runs the gauge button's command (cMUD's XML `<value>`; the value is `<expr>`); caption expansion, the low colour, the background and text colours, the size | `GaugeDefinition` and `GaugeViewModel` in `src/AMud.App/ViewModels/StatusStripViewModel.cs`; `StatusBarTests`, `ButtonBarTests` | – |
| MXP `<GAUGE>` and `<STAT>` | Create gauges and status items automatically | **Implemented** (September 2026): `<GAUGE entity Max=entity Caption=text Color=colour>` makes a gauge and `<STAT entity Max=entity Caption=text>` a status item in the status strip; both follow the entities as the MUD changes them (`<!EN>`), per `MXPGauges` and `MXPStatbar` (on by default, as in cMUD); they last for the connection and are not saved as settings | `SetMxpGauge`/`SetMxpStat` in `StatusStripViewModel.cs`, `OnStatusMxpTag` in `SessionViewModel.StatusBar.cs`; `StatusBarTests` | – |
| Status bar items | `#STATUS` text with variables, `%color` and MXP | **Implemented** (September 2026): the items are shown in their `%ansi` colours and MXP styles (`<color>`, `<b>`…), and a click on an MXP `<send>` or `<a>` link in an item runs it; `MXPStatus` off shows the tags as text. The window's bottom bar shows the status line's plain text | `StatusItemViewModel`, `StatusText` in `StatusStripViewModel.cs`, `src/AMud.App/Controls/StyledTextBlock.cs`; `StatusBarTests` | – |
| Status window | `#STWIN`: several lines, follows the focused window | **Implemented** (September 2026): a dock tool (Status Window, at the right by default; it can be docked anywhere, floated or closed) with the `#STWIN` items on their lines (`%cr` breaks, `%ansi` colours, MXP links), shown while it has something to show; items with Show in status window on join it; `StatusColor` (and aMUD's `StatusBackColor`) colour it, else it has the theme's colours (the aMUD Dark scheme: the dark status background and light text; cMUD's silver window only with the "cMUD default" scheme; fixed in September 2026, when an unset colour left the window transparent and its text invisible); a cMUD layout's "Status Window" becomes it. One window per session tab (cMUD's follows the focused window) | `StatusWindowViewModel`, `StatusWindowTool` in `src/AMud.App/Docking/SessionTools.cs`, `Views/StatusWindowView.axaml`; `StatusBarTests` | – |
| Status bar extras | Connection timer, clock, tick timer, column number | **Implemented** (September 2026): the connection timer (`ConnTimer`, on by default) and the tick timer (cMUD's "Show tick timer") at the right of the window's status bar; the clock next to the command line and the column number come with the command-line options (§7, `Clock`, `ColumnNum`) | `src/AMud.App/Views/MainWindow.axaml`, `SessionViewModel.StatusBar.cs` | – |

## 10. Sessions and connections

| Feature | cMUD behaviour | aMUD status | Evidence | Suggested work (size) |
|---|---|---|---|---|
| Session manager | Session list: new, edit, delete; host, port, character, password, packages | **Implemented** | `src/AMud.App/ViewModels/SessionsViewModel.cs`, `Views/SessionsWindow.axaml` | – |
| Save and Cancel in the sessions dialog | Changes are applied explicitly | **Partial · In progress**: Save and Revert buttons, `HasUnsavedChanges`, `ResolveChangesAsync` | `SessionsViewModel.cs`, `SessionsWindow.axaml` | In progress |
| Icons, folders and notes | Session icons, folders, Show All, notes shown under the list, drag an icon to the desktop | **Partial** (September 2026): each session shows its icon (cMUD's Image file, `Profile.SessionIcon`: an image file, absolute or in the session's folder, shown 32×32; Browse… picks one) or its initial for cMUD's built-in image names; its notes (`amud.notes`, an imported session's description until edited) are edited in the details and shown under the list when it is selected (a double-click there edits them); both are drafts saved with Save. No folders, Show All or desktop icons | `SessionsViewModel.cs` (`ProfileItemViewModel.SessionIcon`, `Notes`), `src/AMud.App/Services/SessionIcons.cs`, `SessionsWindow.axaml`; `SessionsOfflineRestoreTests` | Folders (M); a Dock menu or recent list in place of desktop icons (S) |
| Open a session offline | Open the session to edit scripts without connecting | **Implemented** (September 2026): the sessions dialog's Open Offline opens the session in a tab with its settings, packages, map and scripts (onLoad runs, aliases and #commands work locally) and no connection; the status bar says Offline and File › Reconnect connects it | `SessionsViewModel.OpenOffline`, `SessionViewModel.ConnectTo(profile, connect: false)`, `ClientMudSession.OpenOffline`, `IWindowService.ChooseSessionAsync` (`SessionChoice`); `SessionsOfflineRestoreTests` | – |
| Import cMUD sessions | Read cMUD's `sessions.db` | **Implemented**: cMUD 3.x's `chardb` + `hosts` schema (checked on the user's 2021 file, October 2026: the host comes from `hosts` when the session's own is empty, and a copied data folder's session folders are found next to it); other files heuristically | `CmudSessionsDb` in `src/AMud.Import/Session/`, `src/AMud.App/Services/CmudSessionList.cs` | – |
| Import zMUD sessions | Import `.mud` sessions and files | **N/A**: the binary `.mud` format is undocumented; cMUD converts it | `SettingsImporter` (`UnsupportedFormatException`) in `src/AMud.Import` | – |
| Several sessions at once | Several characters in several windows | **Implemented** (tabs) | `src/AMud.App/ViewModels/MainWindowViewModel.cs`; `MultiSessionTests` | – |
| Sessions talk to each other | `#ALL`, `name:cmd`, `#EXECWIN`, `#SESSION` | **Implemented** | `SessionUi.cs` (`ExecuteInWindow`, `ExecuteInAllSessions`, `OpenSession`) | – |
| Composite session | "Save Session As" reopens several sessions and their layout together | **Implemented** (September 2026): File › Save Session As… saves the open tabs as one entry of the sessions list (`amud.composite`: the members' names, a disconnected one marked offline); connecting it opens each member in its own tab with its own saved layout. The open tabs (and the active one) are also reopened at the next start with aMUD's `RestoreSessions` (User Interface › Window options, off by default: cMUD shows the sessions list) | `MainWindowViewModel.Sessions.cs` (`SaveComposite`, `OpenSession(SessionChoice)`, `RecordOpenSessions`, `RestoreOpenSessions`), `AppPreferences.OpenSessions`; `SessionsOfflineRestoreTests` | – |
| Tabs in their own windows | Each session window can be moved, floated and docked | **Missing · Planned** (docking) | Known gaps in the App README | Docking plan |
| Session ID | `#SESSION id`; a session named on cMUD's command line | **Implemented** | `--connect "Profile"` (App README), `#SESSION` | – |
| Password protection | "Prompt for password" before a session opens or is edited; a master password encrypts all passwords | **Partial**: passwords are kept in the Keychain or the platform's store (this replaces the master password); no per-session prompt. They are read only when a session connects or is shown, and written only when they change. When the macOS Keychain's prompt for a build it does not trust is denied (October 2026), aMUD asks no more that run, never deletes the saved password, says so under the password in the sessions list, and saves a password typed again as a new entry the build may read. Each ad-hoc-signed build is a new identity to the Keychain, so a build asks once for each saved password | `src/AMud.App/Services/Credentials.cs`, `SessionsViewModel.cs`; `CredentialTests` | Optional Touch ID or password prompt before connecting (S); a stable signing identity for the packaged builds (S) |
| DNS lookup, ping, total play time | Buttons in Edit Session; last-connected time and total time in the status bar | **Missing** | – | (S) |
| Auto-login | The AutoLog class with `#CH` and `#PW` | **Implemented · In progress** | `src/AMud.App/Session/AutoLog.cs` | In progress |
| Auto-reconnect | Up to 20 tries (10 s, then 60 s apart); yellow tab dot | **Implemented** (September 2026): after the MUD closed the connection or the network failed, the output counts down to each try (one line, updated each second, with Cancel and Reconnect now links); 20 tries, the first 10 `ConnTime` seconds apart, the rest `ConnTime2` apart (Preferences › Network › Connection, per session with an All sessions default, on by default as in cMUD); never after Disconnect, `#DISCONNECT` or a quit command (aMUD's `QuitCommands`), Disconnect and File › Reconnect cancel the countdown; the tab's dot is yellow after an automatic reconnect; onConnect's ReconnectFlag is 1. aMUD's `ConnRetries` allows fewer than 20 tries, never more | `src/AMud.Client/Net/AutoReconnect.cs`, `src/AMud.App/ViewModels/SessionViewModel.Reconnect.cs`; `AutoReconnectTests` (Client and App, on in-memory transports) | – |
| Connect timeout | Configurable | **Implemented** (September 2026): `ConnTimeout` (Preferences › Network › Connection, 30 s by default, per session with an All sessions default); it covers the TCP connect, the proxy handshake and TLS | `ClientSessionOptions.ConnectTimeout`, `TcpTransport.cs`; `ConnectionOptionsTests`, `ProxyTests` | – |
| Proxy servers | SOCKS4 and SOCKS5 (with login), or a telnet proxy with a connect command | **Implemented** (September 2026): Preferences › Network › Proxy server (cMUD's IDs; All sessions with a per-session override): SOCKS4 (SOCKS4a for names the client cannot resolve), SOCKS5 with a user name and password (the MUD's name is resolved by the proxy), or a telnet proxy with a login and a connect command with `%host`/`%port`; the passwords are kept in the credential store. TLS runs inside the tunnel | `src/AMud.Client/Net/ProxySettings.cs`, `SocksProxyConnectors.cs`, `TelnetProxyConnector.cs` (`IProxyConnector`), `TcpTransport.cs`; `src/AMud.App/Preferences/ConnectionPreferences.cs`, `PreferenceSecrets.cs`; `ProxyTests`, `ConnectionOptionsTests` (a SOCKS5 server in the test) | – |
| Character encoding | – | **Implemented** (per profile) | Encoding field in `SessionsWindow.axaml` | – |
| MUD Connector list | A browsable list of MUDs from The Mud Connector | **Missing** | – | Optional (M, low priority) |
| Update check | "Check for new versions" | **Missing** | – | GitHub releases or Sparkle (S–M) |

## 11. Packages, import and export

| Feature | cMUD behaviour | aMUD status | Evidence | Suggested work (size) |
|---|---|---|---|---|
| cMUD `.pkg` import | – | **Implemented** (all 14 sample packages round trip). Of the undocumented `config` rows, the session icon, colour codes, map file and character are imported, and (September 2026) the window styles 350 (the session's window) and 376 (each capture window) give the session's and the named windows' text and background colours; the other rows are kept for export only (their meanings are listed in `CmudConfigColors`) | `src/AMud.Import/Package/CmudPackageReader.cs`, `src/AMud.App/Services/CmudConfigColors.cs`; the Import README | – |
| XML and text import | The XML format; zMUD's text scripts on the command line | **Implemented**; File › Import offers the zMUD-source conversion for text exports, by default when the text looks like zMUD's (`ZMudSourceDetector`: `@var = value`, `[expr]`, `<@var>`, `%%1`, single `\|`/`&`, the special aliases, `#GALIAS`/`#GVAR`, `#MENU` paths), and shows the Compatibility Report | `src/AMud.Import/Xml/CmudXmlReader.cs`, `src/AMud.Import/Text/ZScriptTextReader.cs`, `src/AMud.Import/Text/ZMudSourceDetector.cs`, `ImportSettingsFileAsync` in `MainWindowViewModel.cs`; `ImportUiTests` | – |
| Session folder import | – | **Implemented** | `src/AMud.Import/Session/CmudSessionImporter.cs` | – |
| Export to `.pkg`/XML | Save Package, XML export | **Implemented** (September 2026): File › Export Settings… (see §5); a loaded package's Save writes it back with its original rows too | `PackageExport.cs`, `ExportSettingsViewModel.cs`, `CmudPackageWriter.cs`, `CmudXmlWriter.cs` | – |
| Several packages per session | A package list in load order, with Up/Down | **Implemented**: the package editor loads, creates, unloads and exports packages and writes edits back to them; its ▲/▼ move a package in the session's list (the load order, also the order between settings of the same name; September 2026) | `SettingsEditorViewModel.Panels.cs` (`MovePackage`), `PackageLoader.OrderPaths`; `ExportSettingsTests` | – |
| Default packages | Packages added to every new session (Package preferences) | **Implemented** | `DefPackages` (Preferences › Scripting › Packages); `SessionsViewModel.Add` | A list editor with add/reorder buttons (S) |
| `#LOAD`, `#UNLOAD`, `%packages` | – | **Implemented** | `PackageLoader.cs` | – |
| Shared package library | Zuggsoft's online library: browse, download, rate, upload | **N/A**: a Zuggsoft service tied to its forum accounts | – | Optional "Install package from URL" (S) |

## 12. Logging

| Feature | cMUD behaviour | aMUD status | Evidence | Suggested work (size) |
|---|---|---|---|---|
| Logs in text, ANSI and HTML | `#LOG`; ANSI and MXP/HTML colour logs | **Implemented** (the format comes from the extension) | `src/AMud.Client/Logging/LogWriter.cs`, `StartLog` in `SessionUi.cs` | – |
| Logging preferences | Log commands, log before or after triggers, ANSI, write the scrollback when opening, timestamps | **Implemented**: Preferences › Session › Logging: log commands, ANSI, the scrollback when a log opens, timestamps, gagged lines, and (September 2026) cMUD's "Log after triggers are executed" (`LogAfterTrig`, on by default; off, the log has each line as the MUD sent it, a prompt with the command typed after it, and a trigger's #GAG does not keep the line out while #GAGLOG does) | `LogWriter.cs`, `ClientSessionOptions.LogCommands`/`LogAfterTriggers`, `ClientSession.ProcessIncomingLine`/`CommitPrompt`, `SessionViewModel.StartLog`; `LogAfterTriggerAndAntiSpamTests` | – |
| ANSI log viewer | Open an ANSI log in colour in the built-in editor | **Implemented** (September 2026): File › View Log… opens a `.log`, `.txt`, `.ans` or `.htm(l)` log read-only in a window of its own, with its colours: ANSI codes in the session's palette, aMUD's `<span style>` HTML logs and cMUD/zMUD-style `<font color>` HTML, links, and Find (⌘F); plain text stays plain | `src/AMud.Client/Logging/LogReader.cs`, `LogViewerViewModel.cs`, `Views/LogViewerWindow.axaml`; `LogReaderTests`, `DisplayPreferencesTests` | – |
| Save the scrollback | – | **Implemented** | File › Save Buffer | – |
| Raw debug file | `#DEBUGFILE` | **Implemented** | `SetDebugFiles` in `ClientSession.cs` | – |

## 13. Mapper

| Feature | cMUD behaviour | aMUD status | Evidence | Suggested work (size) |
|---|---|---|---|---|
| Automapping from text | Configurable (or auto-configured) capture of the room name, description and exits | **Partial**: capture with name colour, patterns, vnum and prompt settings; the configuration is exported and imported as text (the map menu's Config, October 2026); no multi-line exits, no exits in the prompt or in the name line, and of cMUD's binary `.zfg` only the prompt trigger pattern is imported (the layout is partly decoded from the user's 2021 file, `CmudMapperConfigFile`; the check boxes are not). Since October 2026 the configuration wizard (Config › New Configuration, Reconfigure; §6) proposes the settings from a room the MUD sends, pasted text or a log | `src/AMud.Mapper/Tracking/TextRoomCapture.cs`, `src/AMud.Mapper/Services/MapperConfigurator.cs`, `src/AMud.App/Views/MapPreferencesWindow.axaml`; known gaps in the App README | Multi-line exits and exits in the prompt or name line (S–M) |
| GMCP mapping | Maps from GMCP `Room.Info` | **Implemented**: field names come from a per-profile mapping (standard names by default, which also cover the IRE and Aardwolf shapes); `Room.WrongDir` cancels the move | `GmcpRoomMapping` in `src/AMud.Mapper/Tracking/GmcpRoomMapping.cs`, `MapService.OnGmcp`, `SessionMapper.OnGmcp` | – |
| MXP room tags | – | **Implemented** | `RoomTagAccumulator` in `src/AMud.App/Mapping/SessionMapper.cs` | – |
| ATCP mapping | IRE's room data | **N/A**: IRE games moved to GMCP | – | – |
| Mapper overrides | `#TAG`, `#NOMAP`, `#NODIR`, `#OK` | **Implemented** | `src/AMud.ZScript/Commands/MapperCommands.cs` | – |
| Non-standard exits while mapping (added from the online KB) | `>enter` creates a room linked by the "enter" exit; `>enter>e` places it to the east | **Implemented** | MapDir handling in `ProcessInputAsync` (`src/AMud.ZScript/ZScriptEngine.cs`); `UiCommandTests`, `TrackingTests` in `tests/AMud.Mapper.Tests` | – |
| Direction queue | Shown in the map window's status bar ("Dir: <none>"); double-click clears it | **Implemented**: the map's status bar shows "Dir:" and the moves waiting for the MUD (and a Slow walk's unsent steps), with pause/resume and ✕ (clears the queue and stops the walk) | `src/AMud.App/Views/MapPanel.axaml`; `MapperToolbarTests` | – |
| Mapper window menus | The AutoMapper window's File, Edit, View, Zone, Actions, Config and Help menus | **Implemented** (October 2026): a menu bar inside the map panel (so it is there docked, tabbed or floating) with cMUD's items in cMUD's order, toggles as check items and choices as radio items: File (New, Open, Save As, Off/Follow/Map, Exit), Edit (Move, Move Rooms to Zone, Merge Rooms, Delete, Add Link, Add Room, Find Room, Portals, Room Properties, Map Properties: Map Preferences at Appearance), View (Toolbars ▸ Main Toolbar/Draw/Tracking/Room Name/Zone, Grid ▸ Grid/Snap to Grid, Show Panels, Drag to Select rooms, Zoom In/Out, Normal Size, Center on selected/current room, Spreadsheet view), Zone (New Zone, Rename, Delete Zone, Zone Script, Keyboard Creation, Refresh), Actions (Speedwalk Mode ▸ Fast/Safe/Slow, Recall, Set current position, Set recall location, Set start location, Clear start location, Look, Find location on MUD), Config (New Configuration and Reconfigure: the configuration wizard, §6; Import config ▸ zfg/txt/clipboard, Export config ▸ txt/clipboard, Save config, Configuration Settings: Map Preferences at Configuration › Room Name) and Help (the five mapper topics); cMUD's Ctrl-F/G/M/O/P/Q/W keys. X spacing and Y spacing (text boxes in cMUD's Grid menu) are in Map Preferences › Interface and set the displayed zone's grid. Left out: Print, toolbar Customize, Lock Toolbars, and Relink Link (cMUD's help names it, Ctrl-R, but does not say what it does). The configuration is exported as aMUD's own text (`[Mapper]`): cMUD's `.zfg` is binary and undocumented, so a binary one is refused | `src/AMud.App/Views/MapPanel.axaml(.cs)`, `ViewModels/MapperViewModel.Menu.cs`, `MapperWindows.cs`, `Views/MapPreferencesWindow.axaml`, `PortalsWindow.axaml`, `RoomListWindow.axaml`; `MapPreferences.SaveChanges`, `MapEditor.DeleteZone`, `MapperSettings.ToConfigText` in `src/AMud.Mapper`; `MapperMenuTests`, `MapMenuSupportTests` | Relink Link once its behaviour is known |
| Mapper window toolbars (added from `mapper.tbz` and the user's screenshots) | Main Toolbar: Off, Follow, Map | Find (#FIND), Look (#LOOK), Set current position ▾ (a tracker), Room Properties | Fast, Safe, Slow | Up zone | Zoom In, Zoom Out ▾ (sizes 16%–4800%) | Edit map; the Zone bar ("Zone", the zone list, "Lvl 0" ▲ ▼); the Draw bar; the Tracking bar (◀/▶ Show Nearby Pane, the tracked location, the hovered item's hint, the direction queue) and the Room Name bar | **Implemented** (October 2026): the map panel's toolbars in the `.tbz` order with cMUD's hints, as single-colour icons (pressed = the mode, the walk mode, Edit map): Search map for room is `#FIND`, Refresh current room `#LOOK`; Set current location moves the tracker chosen in its drop-down (this session, another session sharing the map, or a `#LOCATION` marker) to the selected room; Zoom Out's drop-down lists cMUD's sizes with the current one checked and a zoom that is none of them slotted in (cMUD showed 3243%), then Zoom to Fit and Zone Overview; the zone row adds ⋯ (aMUD's view options: Find Room, centre, keep centred, Zone Properties, Map Preferences); the status bar shows the hovered control's hint, else the room. View › Toolbars shows or hides each bar. Not there: cMUD's toolbar customising; choosing another tracker shows its room once but the map does not keep following it, and "Track session window changes" has no option (each session has its own map panel) | `src/AMud.App/Views/MapPanel.axaml(.cs)`, `ViewModels/MapperViewModel.Toolbar.cs`, `Styles/ToolbarIcons.axaml` (`MapIcon*`), `Styles/Controls.axaml`; `MapperToolbarTests` | Keep following another tracker, and draw the other sessions on a shared map (S) |
| Map Preferences window (added from the Map Preferences screenshots) | One window, Map Preferences, opened by Edit › Map Properties and Config › Configuration Settings: Appearance (General, Colors), Configuration (Room Name, Room Description, Room Exits, MUD Prompt), Interface, Strings and Doors, Speedwalking; 83 controls, kept in the mapper `.ini` and the session's `.zfg` | **Implemented** (October 2026): one Map Preferences window with cMUD's categories and tabs in cMUD's order, and aMUD's Room data and Failed moves tabs after cMUD's in Configuration. Edit › Map Properties opens it at Appearance, Config › Configuration Settings at Configuration › Room Name, the ⋯ menu and Options › Map Preferences… at Appearance; the Preferences window's Mapper category and Protocols › GMCP room data are now pages with a button that opens it (the `%pref` IDs are unchanged). It holds the Map Properties dialog's options (the map's `.ini` and the displayed zone's grid spacing, on Interface) and Preferences › Mapper's (the session's), with cMUD's labels, aMUD's own options after cMUD's and marked; each tab says whether it is saved in the map's `.ini` (every session using the map) or with the session, and a row saved elsewhere says so. OK / Apply / Cancel as in the Preferences window (cMUD applies each change at once); the unified title bar on macOS. cMUD's options aMUD does not implement are left out (of the 83 controls aMUD has 25 and 26 in part; the others are the rows below and [`cmud-map-preferences-ui.md`](../reference/cmud-map-preferences-ui.md)) | `MapPreferencesViewModel`, `PreferencePagesViewModel` in `src/AMud.App/ViewModels/`, `Views/MapPreferencesWindow.axaml`, `Views/PreferenceGroupsView.axaml`, `Styles/PreferenceWindow.axaml`, `Preferences/MapPreferenceCatalog.cs`, `PreferenceCatalog.Mapper`; `MapPreferencesTests` | The options aMUD lacks (the rows below) |
| Map appearance options (added from the Map Preferences screenshots) | Appearance: the map colours (background, room, line, levels below and above, selected, marker), Overall Hue and Fine tune Hue, the map font, Draw symbol in Pause rooms, Color rooms without Real vNum and its colour | **Partial**: the `.ini` colours and font are read and drawn, but cannot be edited; the hue, the font style, the Pause room symbol (aMUD has no Pause room flag) and the real-vnum colouring are missing | `MapRenderSettings.FromPreferences` in `src/AMud.Mapper.UI/MapRenderSettings.cs`; `RoomFlags.RealVnum` in `src/AMud.Mapper/Model/MapRoom.cs` | Colour and font controls writing the `.ini` (S); real-vnum colouring (S); hue (S, once its effect is known) |
| Speedwalking options (added from the Map Preferences screenshots) | Automatic step confirmation (first line of the description, the room name, or none), Wait for prompt in Safe and Slow walks, a blank line as a prompt, Update map on each step, Warn about long speedwalks, switches for double-click walking, path highlighting and vnum matching, Maximum steps in Safe mode (`MaxSteps`) | **Partial**: the walk modes, the Safe burst (`MapSafeBurst`, per session instead of the `.ini`'s `MaxSteps`) and vnum matching (`MapUseVnum`) are there, in Map Preferences › Speedwalking; double-click walking and the path highlight are always on; a step is confirmed when the tracker recognises the room, with no choice; there are no prompt waits and no long-walk warning | `MapWalker`, `SessionMapper.WalkTo`, `TrackerOptions` in `src/AMud.Mapper/Tracking/RoomTracker.cs` | The prompt waits and the step-confirmation choice (S–M); the two switches and the warning (S) |
| Auto Connect, door and interface options (added from the Map Preferences screenshots) | Auto Connect (all directions, not diagonals, none; only with the keypad; only stub exits), Output room info when offline, a room Hint template (`<name>\n#<id>`), the door and locked-door strings, Default door name, Only send door command, Auto Door creation | **Partial** (October 2026), on the Map Preferences tabs where cMUD has them. Interface: **Auto Connect** (All directions / Not diagonals / None, the map's `AutoConnect` and `AutoDiag`): a room made in Map mode is linked, untested, to the room one grid step away in each compass direction when neither has a link that way (never up or down); with Only autoconnect stub exits (`ConnectStub`) the neighbour needs an unexplored stub back, and a room whose exits the MUD listed is linked only in those directions; **Only autoconnect using keypad** (on, as cMUD's window shows it): only Keyboard Creation's rooms, kept under aMUD's own `.ini` key `AutoConnectKeypad` because cMUD's is not known. Follow mode never links anything. **Output room info when offline** (`ShowOutput`): without a connection, moving on the map (Keyboard Creation, Set as Current Room) shows the room's name, description and exits in the session window as local lines. **Hint** (`RoomHint`): the room tooltip from the template (`<name>`, `<id>`, `<vnum>`, `<x>`, `<y>`, `\n`, the session's @vars and %functions; empty: aMUD's own tooltip). Strings and Doors: **Default door name** (`DefDoor`, which the walks now use as well as `%pathfrom`) and **Only send door command, do not send direction** (`SendDoorDir`, INFERRED key: the door command in place of the move, for door scripts that move you). Not done: editing the door and locked-door strings (the map's link kinds), and Auto Door creation, whose key clashes with aMUD's "Open doors while walking" (`AutoDoor`; open question 4 in [`cmud-map-preferences-ui.md`](../reference/cmud-map-preferences-ui.md)) | `MapPreferences`, `RoomTracker.AutoConnect`, `RoomHintTemplate`, `PathOptions.DoorCommandOnly`, `MapService.ApplyPreferences` in `src/AMud.Mapper/`; `MapPreferenceCatalog`, `SessionMapper.ShowRoomOffline`, `MapperViewModel.KeyboardMove` in `src/AMud.App/`; `MapInterfaceOptionsTests`, `MapperConfigWizardTests`, `MapPreferencesTests` | Editing the door strings (S); Auto Door creation once `AutoDoor`'s meaning is settled (S) |
| Dockable map window | Docks with the other windows; reopens where it was; Stay on Top | **Implemented**: the map is a dock tool (docked at the right by default; any edge, tabbed, floating in its own window or pinned) and reopens where it was, per session; Tools › Map › Mapper Window floats it. Since October 2026: **Stay on Top** (cMUD's window Stay on Top) keeps the floating map above aMUD's own windows while aMUD is in front, not above other applications (topmost only while aMUD is active; the pin in the floating window's header, the map's View › Stay on Top, Tools › Map › Stay on Top; a docked map floats first), saved with the window's bounds in the layout and kept through dock/float cycles and reconnects; the pin works for every floating tool, and #MAKEWINDOW `floating` turns it on. The header's ▾ › Dock At ▸ Top/Right/Bottom and Tools › Map › Dock at Top dock it above the output. On macOS a floating window's tool header is its title bar (traffic lights at its left, drag to move, double-click to zoom) | `MapTool` in `src/AMud.App/Docking/SessionTools.cs`, `SessionLayout.cs` (`SetStayOnTop`, `DockAt`), `LayoutState.cs` (`WindowBounds.StayOnTop`), `Views/ToolHostWindow.cs`, `Views/StayOnTopButton.cs`, `Views/AppActivation.cs`, `Styles/Dock.axaml`; `DockLayoutTests`, `StayOnTopTests` | – |
| Levels above and below | The current level with the levels above and below shaded; mouse wheel on the level indicator | **Implemented** (shading, ▲/▼); no wheel on the indicator | `src/AMud.Mapper.UI/MapRenderer.cs` (FillBelow/FillAbove) | Wheel over the level label (S) |
| Moving rooms | Drag rooms, multiple selection | **Implemented** | `src/AMud.Mapper.UI/MapViewModel.Editing.cs` | – |
| Relinking | Drag a link's end to another room | **Implemented** | `MoveLinkEnd` in `src/AMud.Mapper/Editing/MapEditor.cs`, `MoveLinkEndTo` in `MapViewModel.Editing.cs` | – |
| Link bends | – | **Implemented** (add, remove, straighten) | Link menu in `src/AMud.App/Views/MapPanel.axaml.cs` | – |
| Merging rooms | Merge stacked duplicate rooms (Ctrl-G) | **Implemented** (September 2026): Merge Rooms in the edit-mode room menu merges the selected rooms into the one clicked, or else the rooms stacked on its place (links, notes and favourites move to it; one undo step); `#MERGE` in scripts | `MergeRooms` in `MapperViewModel.Features.cs` and `src/AMud.Mapper/Editing/MapEditor.cs`, `MapPanel.axaml.cs`; `MapperFeaturesTests` | – |
| Labels | Add, move and edit labels; labels kept with their rooms | **Implemented** | `MapPanel.axaml.cs`; `MoveRoomsViewModel` moves labels too | – |
| Adding rooms and links | – | **Implemented** (Room tool, drag from a room's edge, Add Room Here) | `MapViewModel.Editing.cs` | – |
| Moving to another level or zone | – | **Implemented** (Move… dialog, Move to Zone, New Zone) | `src/AMud.App/Views/MoveRoomsWindow.axaml`, `MoveRoomsViewModel` in `src/AMud.App/ViewModels/MapperDialogs.cs` | – |
| Room search | – | **Implemented** (by name, vnum, key or short name; Show; Walk): a search field over the map (Edit › Find Room, Ctrl-F, ⋯ › Find Room) | `src/AMud.App/ViewModels/MapperViewModel.cs` | – |
| Favourites | Favourite rooms for quick access | **Implemented** (September 2026): Add to Favourites… in the room menu (a name, the room's by default), and the nearby pane's Favorites tab lists them (folders with their rooms indented below them): click shows one, double-click walks there, right-click has Show on Map, Walk To Room, Rename…, Remove; Add My Location… and New Folder…; saved in `FavTbl`, undoable. The list is flat, not cMUD's drag-and-drop tree | `MapEditor.AddFavorite`…, `MapDatabase.FavoriteTree`, `MapperViewModel.Features.cs`, `MapPanel.axaml.cs`; `FavoriteTests`, `MapperFeaturesTests` | Drag and drop between folders (S) |
| Nearby rooms list | The nearby pane (◀/▶ Show Nearby Pane): Nearby, Zones and Favorites tabs | **Implemented** (October 2026): the nearby pane at the left of the map (View › Show Panels, ◀/▶ in the status bar, ‹ in its header; resizable): Nearby lists the rooms up to six steps from the current room by the links, nearest first, with the steps and the moves there (click shows one, double-click walks), Zones the zones with room counts, Favorites the favourites. What cMUD's Nearby tab lists exactly is not documented: aMUD takes the rooms near the current room | `src/AMud.App/Views/MapPanel.axaml`, `NearbyRooms` in `ViewModels/MapperViewModel.Toolbar.cs`; `MapperToolbarTests` | – |
| Spreadsheet view | Edit room data in a grid | **Partial** (October 2026): View › Spreadsheet view lists the zone's rooms (or every zone's) with key, vnum, name, short name, zone, level, position and exits, sorted by any column and filtered; double-click opens Room Properties, Show on Map centres the room. The cells are not edited in place | `RoomListViewModel` in `src/AMud.App/ViewModels/MapperWindows.cs`, `Views/RoomListWindow.axaml`; `MapperMenuTests` | Editing in the cells (S) |
| Custom directions and portals | Custom directions, a portal list, portals switched on and off for pathing | **Implemented**: `#DIR`, the directions and portals all work in pathfinding; Edit › Portals (October 2026) lists the map's portals to rename, change the cost, switch on and off, remove, or add one to the selected room, as one undo step | `src/AMud.Mapper/Pathing/PathFinder.cs` (portals), `src/AMud.Mapper/Directions/DirectionTable.cs`, `PortalsViewModel` in `src/AMud.App/ViewModels/MapperWindows.cs`; `MapperMenuTests` | – |
| Keyboard creation | Zone › Keyboard Creation: Map mode, then the keypad moves and creates rooms | **Implemented** (October 2026): the keypad's eight compass keys follow a link or make a linked room in that direction, with the map focused; nothing is sent to the MUD. No keys for up and down (cMUD's help does not say which), and not while Room Properties is open | `KeyboardMove` in `MapperViewModel.Menu.cs`, `MapPanel.axaml.cs`; `MapperMenuTests` | Up/down keys once known (S) |
| Doors | Doors, locked doors, door names, opened automatically while walking | **Implemented** | Door menu in `MapPanel.axaml.cs`; `SendDoorCommands` in `PathFinder.cs` | – |
| Custom exit types | Your own exit kinds and styles; links centred or offset on the room edge | **Partial**: ExitKindTbl is kept, but all links are drawn in the standard style | `CmudSchema.cs` (ExitKindTbl), `MapRenderer.cs` | Draw the exit kinds' colours and styles (M) |
| Room kinds and colours | Colours for one or many rooms; room kinds | **Implemented** | Colour and Kind menus in `MapPanel.axaml.cs`; `src/AMud.Mapper/Model/MapKinds.cs` | – |
| Room shapes and icons | Custom shapes, icons and textures (zMapper) | **Missing**: `MapRoomKind.IconId` is read but not drawn | `MapKinds.cs` | (M, low priority) |
| Shortest-path speedwalking | Double-click to walk; Fast, Safe and Slow; room cost; Do Not Enter; across zones | **Implemented**; door scripts take `%1` = the direction and `%2` = the door name (the map's `DefDoor` when it has none), as cMUD's Map Preferences say (October 2026: aMUD used the name for both, which broke the user's `opendoor %1 %2`); a Safe walk sends the map's `MaxSteps` steps at a time unless the session sets its own burst | `PathFinder.cs`, `src/AMud.Mapper/Walking/MapWalker.cs`, `SessionMapper.cs` | Slow walk waits for the room confirmation rather than the next prompt (known gap; `PromptStepSlow`) |
| Zones | Several zones, zone links, parent zones | **Implemented**; the zone list (the Zones tab) is flat (no drag-and-drop tree); Up zone shows the parent zone | Zone row, Zones tab and Up zone in `MapPanel.axaml`; `src/AMud.App/Views/ZonePropertiesWindow.axaml` | Zone tree (S) |
| Several map windows, shared maps | One map database shared by several sessions; several views of one map | **Partial**: one view per session (the panel and the window share it); two sessions on the same `.dbm` hold separate copies | `SessionMapper.cs` | Share a `MapService` between sessions that use the same file (M) |
| Several location markers | `#LOCATION` markers in other colours; `#TRACK` picks the tracked one; `:loc` room references | **Implemented** (September 2026): every enabled marker is drawn on its room in its colour (a ring and a dot; several on one room in its corners), except the session's own remembered location and the `#TRACK`ed one, which are the current room. The tracked marker is chosen with `#TRACK`; the map's Set current location ▾ and the status bar's "Select tracking location" (October 2026) list this session, the other sessions on the map and the markers, and move the chosen one to the selected room | `MapRenderer.cs`, `MapLocationMarker.cs` in `src/AMud.Mapper.UI`, `RefreshLocations` in `MapperViewModel.Features.cs`; `MapperFeaturesTests` | – |
| Room Properties | cMUD 3's window: six pages behind icon tabs down the right (Description, Exits, Appearance, Other, Contents, Script), a compass that moves around, the map and the control's hint in the status bar; each change is written as it is made | **Implemented** (October 2026): cMUD 3's layout and labels. Description (name, short name, description, notes, the key; the compass shows the neighbouring room, the rose the current one), Exits (the list's To/Dir/DirTo/Name, Go To Room, Add, Delete; the From and To compasses, Normal/One-way, Door, Draw Link, Door Locked, Tested, Name, Label, Door, Kind), Appearance (room type, width, height, fill colour, label position), Other (VNum, UserInt, Cost, Do Not Enter, UserStr, Hint, the reload flags, MUD Room Number = flag 1024, Force Entry), Contents (the `%roomcontents` references, Delete, Move Up/Down) and Script (the room folder's OnEnable, read only, and Edit Scripts for This Room). aMUD's differences: the pages are a draft applied by OK/Apply as one undo step (Cancel drops it; moving to another room with changes asks first), the window is modal and its compass browses the map's rooms rather than moving the character; Null Link, Generate Name from Desc, the Room Name at beginning/end of line overrides and Pause when speedwalking are shown disabled, and the room border and a link's Offset are left out, as cMUD's storage for them is not known; Contents' Add needs the Database module | `src/AMud.App/Views/RoomPropertiesWindow.axaml(.cs)`, `DirectionPicker.cs`, `Styles/RoomPropertiesIcons.axaml`, `ViewModels/RoomPropertiesViewModel.cs`, `RoomExitItem.cs`; `MapRoom.ReloadName`… in `src/AMud.Mapper/Model/MapRoom.cs`, `RoomTracker`; `RoomPropertiesTests`, `MapperFeaturesTests`, `RoomFlagTests` | The flags' bits and the border/offset columns once known (S); a dockable window that follows the current room (M) |
| Room Properties pane and compass | A dockable pane with a clickable compass of the room's exits | **Partial** (October 2026): the compass is on Room Properties' Description page (arrows for the eight directions and up/down, enabled where the room has a link; the rose is the current room), but it shows the neighbouring room's properties rather than moving the character, and Room Properties is a modal window, not a dockable pane that follows the current room | `src/AMud.App/Views/RoomPropertiesWindow.axaml`, `RoomPropertiesViewModel.Go`; `RoomPropertiesTests` | A dockable Room Properties pane that follows the current room, its compass sending the moves (M) |
| Room scripts | cMUD 3: each room's class folder in the map object is enabled on entry and disabled on exit; Execute Room Script | **Implemented**: room folders are enabled on entry and disabled on exit; legacy "All" scripts are converted to room folders when the map opens; the room menu has Execute Room Script and Edit Room Script… (the folder in the package editor), and Room Properties edits the script (September 2026) | `RoomFolders` in `src/AMud.Mapper/Services/RoomFolders.cs`, `OnRoomChanged` and `SetRoomScript` in `SessionMapper.cs`; `RoomFolderTests`, `MapperFeaturesTests` | – |
| Zone entry and exit scripts | cMUD 3.10: a Zone Script command opens the zone's scripts in the settings editor; `onZoneEnter` (%1 new zone, %2 previous zone) | **Implemented** (September 2026): as room scripts, a class folder per zone in the map object, enabled while the character is in the zone (OnEnable on entry, OnDisable on leaving) and opened by Zone Script… (the map's empty-space menu); `onZoneEnter` gets the new and the previous zone's names; legacy `ZoneTbl.Script` scripts are converted like room scripts. How cMUD names the folder is not documented: aMUD names it after the zone | `src/AMud.Mapper/Services/ZoneFolders.cs`, `SessionMapper.OnRoomChanged`; `ZoneFolderTests`, `MapperFeaturesTests` | – |
| Map scripting | Map commands and functions | **Implemented** | `MapperCommands.cs`, `src/AMud.ZScript/Functions/MapFunctions.cs`; Lua `amud.map` | – |
| Printing and exporting the map | Print the map | **Partial**: Tools › Map › Export Map Image… writes the shown zone and level as a PNG in the view's colours, with the current room and the location markers (September 2026); there is no printing | `src/AMud.Mapper.UI/MapImageExporter.cs`, `ExportImageAsync` in `MapperViewModel.Features.cs`; `MapperFeaturesTests` | Print through the system dialog (S, low priority) |
| Mapping offline | Use and edit a map without a connection | **Implemented** (a standalone map when no session is open) | App README (Mapper) | – |
| zMapper and COM map objects | – | **N/A**: Windows COM | – | – |

## 14. Database module

| Feature | cMUD behaviour | aMUD status | Evidence | Suggested work (size) |
|---|---|---|---|---|
| Database scripting | `#DB…`, `#NEW`, `#FIND`, `#QUERY`, `%query`, record numbers such as `20eq` | **Partial**: implemented on aMUD's own SQLite files; cMUD's `.db`/`.dbd` files are not read; fields have no types or formats | `src/AMud.ZScript/Runtime/RecordDatabase.cs`, `Commands/DatabaseCommands.cs`; database section of the ZScript README | Import cMUD database files (M) |
| Database window | Views, field design, grid and form editing, quick filters, templates, Excel import and export | **Missing** | – | A database window with a grid, view designer, filter panel and CSV import/export (L) |
| Mapper integration | The Contents page links rooms to records; walk to an item's room | **Partial**: `ObjectTbl.Content` is read and written verbatim (`%roomcontents`, the Room Properties Contents field: `<recno><2-letter db code>` items separated by `\|`, parsed only for display, NULL kept NULL); with no Database window, the records are not resolved and there is no Walk to Object | `MapRoom.Content`, `src/AMud.Mapper/Model/RoomContents.cs`, `RoomPropertiesViewModel`; `RoomContentsTests`; [`cmud-map-dbm.md`](../formats/cmud-map-dbm.md) §14 | Resolve the references once there is a Database window (M) |

## 15. Script debugger and diagnostics

| Feature | cMUD behaviour | aMUD status | Evidence | Suggested work (size) |
|---|---|---|---|---|
| Script debugger | Messages for session text, `#DEBUG`, thread start, end and resume, triggers with `%1..`, output-line changes, ANSI codes, raw I/O, text sent, variable changes and compiles; class-tree filter; Save, Clear, Separator | **Implemented** (September 2026): cMUD's whole Show list, each ticked on or off: session text, `#DEBUG`, `#WATCH`, errors, thread start (every script run and #THREAD), thread end (ended, stopped, suspended, waiting), thread resume, triggers with their captures, output line changes (the original text and the result, gags), ANSI codes, raw input and output (the bytes as #DEBUGFILE writes them, telnet commands and options by name, and the options negotiated), text sent, variable changes (old and new value; other settings that change) and compiles; the class tree at the left (Refresh reads the classes again) hides unticked classes' messages, and a search box filters the entries; Save, Clear, Separator. Passwords never appear. A category is only listened to while it is recorded. The class tree filters what is shown, not what is recorded | `src/AMud.App/ViewModels/DebuggerViewModel.cs`, `SessionViewModel.Debugger.cs`, `Views/DebuggerView.axaml`; `ZScriptEngine.Trace` (`src/AMud.ZScript/ZScriptEngine.Trace.cs`), `ClientSession.RawData`/`TelnetNegotiation`/`CommandSent`/`LineChanged` (`src/AMud.Client/ClientSession.Debug.cs`); `DebuggerCategoriesTests`, `ScriptTraceTests`, `DebugEventsTests` | – |
| App Nap | – (a macOS need) | **In progress** | `src/AMud.App/Services/BackgroundActivity.cs` (NSProcessInfo activity while connected) | In progress |
| Crash log | – | **In progress** | `src/AMud.App/Services/CrashReporter.cs`, `Program.cs`, `App.axaml.cs` | In progress |

## 16. Help

| Feature | cMUD behaviour | aMUD status | Evidence | Suggested work (size) |
|---|---|---|---|---|
| Command and function reference | Quick-reference pane (F1), `#HELP` | **Implemented** (search, topic list, Markdown) | `src/AMud.App/Services/HelpLibrary.cs`, `Views/HelpWindow.axaml` | – |
| Full help system | About 14,000 topics, related topics, back and forward, links between topics | **Partial**: the reference topics only; no links, related topics or history; a link to the online KB | `HelpLibrary.cs` (`OnlineUrl`) | Back and forward, topic links, and user-guide topics for aMUD itself (M) |
| Help updates and offline viewer | "Get Updates" from the online KB | **N/A**: a Zuggsoft service; aMUD links to the online KB | – | – |

## 17. Protocols and emulation

| Feature | cMUD behaviour | aMUD status | Evidence | Suggested work (size) |
|---|---|---|---|---|
| Telnet negotiation | Full negotiation; MUDs that send raw data also work | **Implemented** (RFC 1143) | `src/AMud.Client/Telnet/TelnetOptionNegotiator.cs`, `TelnetSession.cs` | – |
| Telnet preferences | Switch MXP, MSP, MCCP, NAWS and EOR on or off; strict telnet; terminal type | **Implemented**: Preferences › Session › Emulation (cMUD's tab; also MSDP, MSSP, CHARSET and MCP; GMCP is on Protocols › GMCP and MSP on the MSP category), per session with an All sessions default, from the next connection; cMUD's "Telnet Options" (`TelnetOptions`, off: no negotiation at all) and aMUD's `TelnetExtraOptions` (September 2026); strict telnet is N/A (§19.4) | `src/AMud.App/ViewModels/SessionViewModel.Preferences.cs`, `TelnetSessionOptions.cs` | – |
| NAWS, TTYPE/MTTS, CHARSET, EOR/GA | – | **Implemented** | `TelnetSession.cs` | – |
| MCCP | v1 and v2 | **Implemented** (and v3) | `src/AMud.Client/Telnet/ZlibCodec.cs` | – |
| ANSI colour | 16 colours, bold, underline, blink, italic | **Implemented**, plus 256 colours, truecolour and strikethrough | `src/AMud.Client/Ansi/AnsiParser.cs`, `SgrState.cs` | – |
| ANSI cursor, VT100 | Cursor movement, scrolling regions (MUD status bars), application keypad | **Missing**: every CSI sequence except `m` and `z` is ignored | `AnsiParser.cs` ("Cursor movement, erase, scroll regions … are meaningless in a scrollback view") | A VT100 screen mode for scroll-region status bars and shells (L) |
| Character mode | Type into the output; each key goes to the server immediately | **Implemented** (October 2026): `CharMode` (Preferences › Session › Keyboard): a click on the output makes it the typing target (a "Char mode" badge shows it); typed text goes as typed, Enter CR LF, Esc, Tab, Backspace DEL (0x7F; cMUD's byte is not documented), the arrows ESC[A–D, Home ESC[1~, End ESC[4~, Ins ESC[2~, Del ESC[3~, F1–F12 ESC[nn~ and the Ctrl-letters (Ctrl-A…Ctrl-Z, Ctrl-[ \ ] ^ _) their control codes. PageUp and PageDown still scroll, ⌘ keys stay shortcuts, Ctrl-Tab switches windows, Shift-Tab moves between the output and the command line (TeSSH's change log), Paste sends the clipboard, and the output or the command line keeps the keyboard when the window comes back. `LocalEcho` and `CharMacros` (§19.2, §19.4). Not done: Alt-key as ESC+key, the per-key "do not send" lists and the VT100 keypad mode (§19.4) | `src/AMud.App/Input/CharacterModeKeys.cs`, `SessionViewModel.CharMode.cs`, `MainWindow.axaml.cs` (`RouteKey`, `OnPreviewTextInput`), `OutputDocumentView.axaml.cs`, `ClientSession.SendKeys`; `CharacterModeTests` | Alt-key, the key lists (S) |
| SSH | Encrypted shell connections (CMUDPro and TeSSH only) | **N/A**: not in cMUD itself; aMUD has TLS | `Profile.UseTls` | Optional (L) |
| MXP | The full MXP 1.2 specification | **Partial**: elements, entities, line modes, custom TAGs 20–99, secure mode, `<DEST>`, `<SEND>`/`<A>`, `<IMAGE>` (in the pane), FLAG and PUBLISH variables. `<GAUGE>` and `<STAT>` feed the status strip (§9). Since September 2026 `<FRAME>` opens, names (Title), redirects to and closes frames, which are named windows (Internal: docked at the right for Align left/right, else at the bottom; the others float; `_top` and `_previous` as the spec says), and `<RELOCATE>` moves the connection to another server after asking (`ReportRelocate`). Left: FRAME's Left/Top/Width/Height and Scrolling, inline images | `src/AMud.Client/Mxp/MxpProcessor.cs` (`Frame`, `RedirectFrame`), `MxpElements.cs`; `SessionViewModel.More.cs` (`OnMxpUiTag`), `SessionLayout.DockAt`; `MxpPreferencesTests`, `MxpUiTests` | FRAME sizes and positions (S), inline images (M) |
| MXP preferences | Element and entity lists, line tags 20–99 (gag, colour, window), image downloads, Debug MXP, underlined links | **Implemented** (September 2026): Preferences › MXP › MXP/HTML Options: underlined links, commands in links, typed tags (`ExpandMXP`), Report RELOCATE, image downloads, Debug MXP (the tags shown in grey italics), the line tags 20–99 (`MXPTags`: gag, colours, window, or off) and the elements switched off; the script debugger's MXP tab is cMUD's Elements and Entities pages (the MUD's, #MXP's and the built-in elements with their switches, open/secure, attributes, definitions, tags and flags; the entities, a PRIVATE one's value hidden), filtered by origin. Pueblo's options are not (§19.14) | `MxpDisplayOptions.cs`, `MxpProcessor.DescribeElements`/`DescribeEntities`, `ClientSession.DescribeMxpElements`, `MxpTablesViewModel.cs`, `DebuggerView.axaml`, `PreferenceCatalog.More.cs`; `MxpPreferencesTests`, `MxpUiTests` | – |
| MSP | Sounds and music, downloads, volume, priority, MP3 | **Implemented** | `src/AMud.App/Sound/SoundManager.cs` | – |
| MSP preferences | Echo MSP triggers, inline MSP, list of sounds, switch single sounds off | **Implemented**: Preferences › MSP › Sound Protocol (MSP) Options and Sounds (MSP on or off, echo, inline, downloads, the default URL, mute), and (September 2026) Options › MSP Sounds…, cMUD's list of the sounds the MUD asked for: filtered by class, each with its class, trigger, URL and file (both editable, the file can be anywhere on disk), a Play button, cMUD's "Enable this sound" and "Enable this sound class", and the ones not found marked in red; kept in the profile, with Save and Cancel | `PreferenceCatalog`, `SoundManager`, `src/AMud.App/Sound/SoundList.cs`, `SoundListViewModel.cs`, `Views/SoundListWindow.axaml`; `SoundListTests` | – |
| MCP | MCP 2.1 with `simpleedit` (edit server text in an editor) | **Partial**: negotiation only; no simpleedit editor | `src/AMud.Client/Mcp/McpSession.cs` | Simpleedit with an editor window (M) |
| XML tags | Define the MUD's own XML tags with MXP | **Implemented** (`<!ELEMENT>`) | `MxpProcessor.cs` | – |
| Simutronics GSL | Proprietary login and data (GemStone, DragonRealms) | **N/A**: retired, undocumented protocol | Coverage table (`%gsl` n/a) | – |
| Pueblo | Automatic detection, a subset of HTML, `xch_` attributes | **Partial**: `#PUEBLO` sends the acknowledgement only; no detection and no Pueblo HTML | `PUEBLO` in `src/AMud.ZScript/Commands/UiCommands.cs` | Detection trigger and `xch_cmd`/`xch_hint` mapped to MXP (S–M, low priority) |
| ATCP | IRE's Achaea Telnet Client Protocol | **N/A**: obsolete, IRE games use GMCP. Telnet triggers on option 200 get its data (aMUD accepts the option for them, §1) | – | – |
| GMCP | Data sent to scripts and the mapper | **Implemented** (also MSDP and MSSP): Core.Hello with the build's version, Core.Supports.Set of the standard packages plus the profile's changes, Add/Remove at runtime, merged case-insensitive data (`%gmcp`, Lua `gmcp`), Core.Ping, Core.Goodbye, Client.Media → sounds, opt-in channel window and gauges, the debugger's GMCP tab | `src/AMud.Client/Gmcp/`, `ClientSession.Gmcp.cs`, `TelnetSession.cs`, `src/AMud.Client/Telnet/Msdp.cs`; [`docs/reference/gmcp.md`](../reference/gmcp.md) | Preferences UI for the GMCP profile options (S) |
| FTP and SFTP | Built-in FTP client, `#FTP` (CMUDPro and TeSSH) | **N/A**: not in cMUD (its `#FTP` is not implemented either) | Coverage table | – |

## 18. Other options

| Feature | cMUD behaviour | aMUD status | Evidence | Suggested work (size) |
|---|---|---|---|---|
| Preferences editor | Hundreds of options on category pages, with a search | **Implemented** (September 2026): the Preferences window has 11 categories with their pages in a tree, a search over all of them (label, help, `%pref` ID), a scope switch (All sessions, or the session's own values), reset per preference and per page, and OK / Apply / Cancel. It holds the 137 preferences aMUD implements (§19 lists the rest). The mapper's preferences are in Map Preferences (§13), which its Mapper page opens | `src/AMud.App/Views/PreferencesWindow.axaml`, `src/AMud.App/Preferences/` | – |
| Inherited preferences | Each window or module has its own preferences, inherited in load order; changed options shown in bold | **Partial**: a session's own values (in `Profile.Options`) inherit the All sessions values, and changed options are bold; there is no inheritance between modules or windows of one session | `src/AMud.App/Preferences/PreferenceService.cs` | Per-module preferences, if a need shows (M) |
| Chat (zChat, MudMaster) | Peer-to-peer chat with other players | **N/A**: not in cMUD 3.34 (the comparison page lists chat as "planned"; zMUD needed the zChat add-on) | – | Optional feature later (L) |

## 19. Preferences

This lists every preference that cMUD's `%pref` function accepts (the 325 IDs in `cmud_%pref.txt`, which "correspond
with obvious options in the Preferences user interface"). It also lists the options on the cMUD preference pages
that have no ID, and the zMUD preferences cMUD dropped. The descriptions come from zMUD's
[Preferences](https://www.zuggsoft.com/zmud/help7/Preferences.htm) pages (all 37 sub-pages were read; a few show
their options only in screenshots) and cMUD's `cmud_pref_*.txt`, `cmud_mxpoptions.txt` and `cmud_timestamps.txt`.

**Columns**

- **cMUD**: *Page* means the option is on one of cMUD's preference pages. *Listed* means it is only in the `%pref` list.
  cMUD's help warns that "some of these preferences are left over from zMUD and no longer have any function in CMUD";
  the likely leftovers are marked. *zMUD* means cMUD no longer has the option.
- **Scope**: cMUD's scope, then the suggested aMUD scope. G means global (cMUD's INI file) and L means local (stored
  per window or module in the package, inherited in load order). zMUD's help marks each option global or local, and
  cMUD kept the split. In aMUD, *App* means `AppPreferences` and *Profile* means `Profile.Options`, saved with the
  session. *Profile (app default)* means a per-session value with an app-wide default, which is how cMUD's
  inheritance behaves in practice. The implemented preferences use these scopes (`PreferenceScope`); a few differ
  from the suggestion where a consumer reads its settings from the profile itself (the mapper, the GMCP details:
  per session only).
- **aMUD**: what exists today, with the setting's name. A preference is only *Implemented* when it has an effect and can
  be set by the user, through the UI or `%pref`. Options that exist in the code but have no UI and no `%pref` mapping
  are *Partial*.

**How `%pref` works in aMUD.** The app has a preferences registry (`src/AMud.App/Preferences/PreferenceCatalog.cs`):
every preference aMUD implements, under cMUD's `%pref` ID where cMUD has one (aMUD's own IDs are marked "aMUD" in the
Preferences window), with its category, type, default and scope. `%pref(id[, value])` asks the registry first
(`PreferenceService.Script`, through `IClientUi.Preference`): it returns the effective value and stores a new one where
cMUD keeps it, an application-wide (G) preference in the app's preferences file and any other in the session's profile
(cMUD's current window). The value takes effect at once (or on the next connection, for telnet negotiation) and again
whenever the session opens. An ID the registry does not know goes to the zScript engine (`EnginePreference` in
`src/AMud.ZScript/Functions/UiFunctions.cs`: `DoParse`, `TickOn`), else it is only kept in `Profile.Options["pref.<id>"]`,
so it reads back but has no effect. Those `pref.*` values stay where they are: the registry reads a session's values
from the same keys, so what scripts set before the registry existed is applied now. cMUD 3.34 has no `#OPTION` command.

**Implemented preferences** are marked **Implemented** below: 202 cMUD IDs, 192 of them in the registry (and so in the
Preferences window and `%pref`); the others are features without a setting (`HelpTips`, `FullScreen`, `DoParse`,
`MUDPrompt`, `AutoSave`...). The registry also has 75 options of aMUD's own (the GMCP options of
[`gmcp.md`](../reference/gmcp.md), the mapper's capture settings, telnet switches, the echo style, timestamps in
logs, the timestamp format, clickable web addresses, the reconnect limit and quit commands, the button bar style, the
status window background, timestamps in named windows, the tick timer display, prefix recall, extra telnet options...):
267 in all, of which the window lists 261 (the older `keepselected` ID and the window bounds are only for scripts). The counts were re-derived from the rows in September
2026 (the earlier summary was one Implemented ID short); the status bar, button and colour pass of late September 2026
added 17 cMUD IDs and 4 of aMUD's own, and the export, command-line, syntax-check, connection and mapper pass 16 cMUD IDs
(the clock, column and bell column, the connect timeout, the ten proxy IDs, `TelnetOptions`) and 2 of aMUD's own; the
editor-assistance pass 9 cMUD IDs (the editor colours `stxBackground`, `stxText`, `stxComment`, `stxCommand`,
`stxVariable`, `stxFunction`, `stxOperator`, `stxLogical`, `stxDelim`); and the sessions, logging, MXP and display pass 67 cMUD
IDs (the window bounds, the command-line and status fonts, `VerticalAdjust`, `WrapIndent`, the 29 colour-syntax IDs, the
seven spelling IDs, the anti-spam, `LogAfterTrig`, the eleven special-character switches and six MXP options) and 5 of
aMUD's own (`RestoreWindow`, `RestoreSessions`, `WindowMaximized`, `MXPTags`, `MXPDisabledElements`).

**Counts** (one per `%pref` ID, 325 in all)

| aMUD status | IDs |
|---|---:|
| Implemented | 212 |
| Partial | 27 |
| Missing | 36 |
| N/A | 50 |

A further 49 options have no `%pref` ID (18 implemented, 9 partial, 16 missing, 6 N/A): 18 from the help pages, and 31
more from the screenshots of cMUD 3.34's window (October 2026).

**The window.** aMUD's Preferences window follows cMUD 3.34's layout: its categories on the left (User Interface,
Session, Scripting, Network, Styles, ANSI Colors, Sounds, MSP, MXP, Protocols, SSH), their tabs across the top, and
Set as Default, Reset, OK, Apply and Help at the bottom. [`cmud-preferences-ui.md`](../reference/cmud-preferences-ui.md)
transcribes it control by control, from 41 screenshots, with what aMUD does not have on each tab; the pages named in
the rows below are aMUD's (Category › Tab). cMUD 3.34 differs from the 2.x help in places: Colors and Fonts became
Styles (a style tree), Color Syntax moved to ANSI Colors, and Simutronics became Protocols (with GMCP). The tables below
take the option names of the 3.34 window where they differ.

| Scope (suggested for aMUD) | IDs |
|---|---:|
| App-wide | 92 |
| Per profile (most with an app-wide default) | 183 |
| None (N/A, or package metadata) | 50 |

### 19.1 General, window and user interface

| Preference (`%pref` ID) | What it does | cMUD | Scope | aMUD |
|---|---|---|---|---|
| `NumLock` | Switches NumLock on at startup, so keypad macros work | Page (Command line) | G → – | **N/A**: macOS has no NumLock state, and the keypad keys are always distinct (`KeyNames.cs`) |
| `AutoSave` | Saves the settings on exit without asking | Listed (cMUD saves in the background) | L → Profile | **Implemented**: what scripts and the UI change is saved in the background a few seconds later (`ProfileLibrary.MarkDirty`, debounced), and when the session closes, on `#SAVE` and from the settings editor |
| `PromptSave` | Asks before saving | Listed (zMUD leftover) | L → – | **N/A**: saving is automatic |
| `Backup` | Keeps backup files when saving | Page (Backups: "Automatic backups") | G → App | **Partial**: saves are atomic (temp file and rename: `AppPaths.WriteAllTextAtomic`, `ProfileStore`) and `#BACKUP` works, but no backup copies are kept |
| `Toolbar` | Shows the main toolbar | Listed | G → App | **Implemented** (October 2026): cMUD's main toolbar, Layout › Main Toolbar |
| `HelpTips` | Pop-up hints over controls | Listed | G → App | **Implemented**: tooltips are always on |
| `Clock` | Clock next to the command line | Page (Command line) | G → App | **Implemented**: `%pref(Clock)`, Preferences › User Interface › Command line (on by default, as in cMUD): the clock at the right of the command line (`CommandLineClock`) |
| `TwentyFourhr` | 24-hour clock | Page (Command line) | G → App | **Implemented**: `%pref(TwentyFourhr)`, Preferences › User Interface › Command line (off: 12-hour with am/pm, as in cMUD) |
| `Translate` | Translates the UI with `ZMUD.LNG` | Listed (zMUD leftover) | G → App | **N/A**: this would be ordinary localisation |
| `AutoExpand` | Not documented | Listed | – | **N/A**: meaning unknown (likely a zMUD leftover) |
| `CharDays` | Not documented | Listed | – | **N/A**: meaning unknown |
| `DoTheme` | Use themes (skins) | Listed | G → App | **Implemented**: themes are always on; the theme is `ThemeName` |
| `ThemeIndex`, `ThemeName` | The selected theme | Listed | G → App | **Implemented**: `%pref(ThemeName)`, Preferences › User Interface › Window options (Dark, Light, System; `AppPreferences.Theme`). `ThemeIndex` is not mapped (2 IDs) |
| `ThemeHue`, `ThemeBright` | Theme tint and brightness | Listed | G → App | **N/A**: Windows skins (2 IDs) |
| `Scheme` | Colour scheme: VT100, ANSI, Windows or user-defined | Page (Colour schemes) | L → Profile (app default) | **Implemented**: Preferences › Styles › Schemes and `%pref(Scheme)`: aMUD Dark, cMUD default (= ANSI), VT100, Windows and schemes saved under a name ("Save as Scheme", application-wide, in `aMUD.json`); choosing one sets its colours in the scope shown (`ColorSchemeLibrary`) |
| `RefreshNum` | Lines buffered before the screen is updated | Listed (zMUD leftover) | L → – | **N/A**: output is batched automatically (`SessionViewModel.Flush`) |
| `FullScreen` | Full-screen mode | Listed | L → App | **Implemented** by macOS (the green button; Window › Zoom) |
| `Alpha` | Window transparency | Listed (system menu) | L → App | **Missing** |
| `WindowTop`, `WindowLeft`, `WindowWidth`, `WindowHeight` | Position and size of the main window | Listed | L → App | **Implemented** (September 2026): saved as the window closes and restored at the next start (aMUD's `RestoreWindow`, on by default; a position no screen shows is not used), with the maximised state; `%pref` reads them (4 IDs) |
| `Statbar` | Shows the window's status bar | Listed | L → Profile | **Missing**: the session's window always has one; a capture window's is switched in its right-click menu (Window Options, kept in the profile), not through `%pref` |
| `CommandLine` | Shows a command line in the window (zMUD "Attached command line") | Listed | L → Profile | **Missing**: always shown in session tabs; a capture window's is switched in its right-click menu (Window Options), not through `%pref` |
| `SplitPos` | Position of the split-screen splitter | Listed | L → Profile | **Partial**: kept while the app runs (`MudOutputView._liveHeight`), not saved |
| `HorzPos` | Horizontal scroll position | Listed | L → Profile | **Missing**: there is no horizontal scrolling |
| `Activity` | Updates the main icon with the session's status | Page (Window) | G → App | **Partial**: tab dot and Windows taskbar badge; no Dock badge |
| `AutoFront` | Brings windows with new text to the front | Page (Window) | G → App | **Missing** |
| `ALTDock` | Hold Alt to dock | Page ("not currently used in CMUD") | G → – | **N/A** |
| `MenuFront` | Shows the menu at the top edge in full screen | Listed (zMUD) | G → – | **N/A**: macOS does this |
| `DefWindowSize` | Uses the window sizes saved in `DEFAULT.MUD` | Listed (zMUD leftover) | G → – | **N/A** |
| `WindowTab`, `CommandTab` | Window tabs under the menu, or in the command line | Listed (zMUD) | G → App | **Implemented**: session tabs are always shown (2 IDs) |
| `AutoTile` | Layout: none, tabbed, tiled horizontally or vertically, multiple tabs | Listed (zMUD; docking replaced it) | G → App | **Partial**: session tabs, and the docking of the tools within a tab (§9); no tiling of sessions |
| `taskMUD`, `taskChild`, `taskMapper`, `taskSettings`, `taskEditor`, `taskDB` | Taskbar icon per window type | Listed | G → – | **N/A**: the Windows taskbar; macOS lists windows in the Window menu (6 IDs) |
| `DefButtonWidth`, `DefButtonHeight` | Default size of auto-sized buttons | Page (Buttons) | L → Profile | **Implemented**: Preferences › User Interface › Buttons, per session with an All sessions default; 0 (the default) sizes a button to its caption (2 IDs) |
| `Toolbar1`, `Toolbar2`, `Toolbar3`, `Toolbar4` | Where each of the four button bars goes: top, bottom, left, right or none | Page (Buttons) | L → Profile | **Implemented**: Preferences › User Interface › Buttons (defaults top, bottom, left, right: cMUD's are not documented), per session with an All sessions default; a bar moves when its edge changes. aMUD's `ButtonBarStyle` chooses dock strips or fixed bars (4 IDs) |
| `DefPackages` | Packages added to every new session | Page (Packages) | G → App | **Implemented**: one package per line (library name or file); New in the sessions list adds them |
| `zMUDCompat` | zMUD compatibility for scripts | Listed | L → Profile | **Implemented**: Preferences › Scripting › General Scripting (per session), `%pref(zMUDCompat)`; stored in `Profile.Options["pref.zMUDCompat"]`, which the engine reads (zMUD's single `\|`/`&` operators; `ZScriptEngine.ZMudCompatOption`) |
| `SmartCom` | Smart command line | Page (Command line) | L → Profile | **Partial**: only the window-focus rule (§3); always on |
| `SyntaxCheck` | Checks script syntax as you type | Listed (editor option) | G → App | **Partial**: always on (the script editor underlines syntax errors as you type; Ctrl-K checks and moves to the error); there is no switch |
| `SpellCheckEditor` | Spell checking in the script editor | Listed (editor option) | G → App | **Partial**: User Interface › Spelling, or the package editor's Editor › Auto spell checking (off by default): misspelled words in quoted text and comments are underlined; the underlines offer no suggestions (Editor › Check spelling… does, §5) |
| `PkgName`, `Author`, `Version`, `Modified` | Package properties | Listed (Package Properties) | package → package | **Partial · Planned**: read from and written back to the `desc` table (`CmudProfileData.Package`); no UI (4 IDs) |
| *(zMUD)* Status bar, MUD output, caption on top | Show or hide parts of the window; caption on the left | zMUD | L → – | **N/A**: replaced by cMUD's docking (3 options) |
| *(no ID)* F1 opens help instead of the reference | Chooses the window F1 opens | Page (Command line) | G → – | **N/A**: aMUD has one help window |
| *(no ID)* The advanced menu | Bold changed options, Bold Global options, Relative and Absolute options, and the Modules, Inherited and Dependant menus (which module's preferences to edit) | The window's drop-down (`cmud_pref_advanced.txt`) | – | **Partial**: bold marks a session's own value, or a value changed from the default; the scope switch picks the session or All sessions |
| *(no ID)* Show session output | Not documented; probably shows the session window's output pane | Page (Window options) | – | **Missing** |
| *(no ID)* Automatically copy highlighted text to clipboard | Copies the output selection as it is made | Page (Window options) | G → App | **Implemented**: aMUD's `AutoCopySelection` (on, as in cMUD), Preferences › User Interface › Window options; a drag copies on release, a double or triple click at once |
| *(no ID)* Show Close button on window tabs | A close box on each window tab | Page (Window options) | G → App | **Partial**: aMUD's session tabs always have one |
| *(no ID)* Number of backup files to keep, Minimum time between backups (minutes) | Backup copies (1 and 30 in the screenshot) | Page (Backups) | G → App | **Missing** (2 options) |
| *(no ID)* Use threads for command line | Not documented (a Windows implementation detail) | Page (Command line) | – | **N/A** |

### 19.2 Command line and keys

| Preference (`%pref` ID) | What it does | cMUD | Scope | aMUD |
|---|---|---|---|---|
| `AutoClear` | Clears the command line after Enter (off: keeps it, selected) | Page | L → App | **Implemented**: `%pref(AutoClear)`, Preferences › User Interface › Command line (the inverse of `AppPreferences.KeepInputSelected`; the older aMUD ID `keepselected` still works) |
| `WrapCommand` | Word-wraps the command line | Page | G → App | **Implemented** (October 2026): `%pref(WrapCommand)`, Preferences › User Interface › Command line (on by default); off, a long command stays on one line and scrolls sideways (Shift+Enter still makes lines) |
| `MultiPaste` | Pastes several lines as lines, or joined with `;` | Listed (zMUD) | G → App | **Partial**: always kept as separate lines |
| `ColumnNum` | Shows the caret's column in the status bar | Page | L → App | **Implemented**: `%pref(ColumnNum)`, Preferences › User Interface › Command line (off by default): "Col n" in the status bar |
| `BellColumn` | Beeps when typing reaches a column | Page | L → Profile | **Implemented**: `%pref(BellColumn)`, Preferences › User Interface › Command line, per session with an All sessions default (-1: off); one beep when typing reaches the column |
| `HistoryNum` | Number of commands kept in the history (default 20) | Page | G → App | **Implemented**: `%pref(HistoryNum)`, Preferences › User Interface › Command line (default 500, `AppPreferences.HistorySize`); the command line's history and the engine's `!` history |
| `ForceLower` | Lower-cases Shift-Tab completions | Listed (zMUD) | G → App | **Implemented**: Preferences › User Interface › Command line; Shift+Tab completions from the MUD output are lower-cased |
| `WindowKeys` | Ctrl-keys run menus and macros, or go to the MUD as control codes | Listed (zMUD "Enable menu key shortcuts") | L → Profile | **Missing**: Ctrl-keys go to macros; nothing is ever sent as a control code |
| `MacroOverride` | Macros override menu shortcuts | Page | L → App | **Implemented**: Preferences › User Interface › Command line; a menu shortcut steps aside while the active session has a macro on its key. Keys macOS reserves (⌃-arrows, F11, F-keys as media keys) must be freed in System Settings; aMUD says which on connect |
| `AnyMacro` | Allows macros on plain typing keys | Page (Command line: "Allow any key to be a macro") | L → Profile | **Implemented** (October 2026): `%pref(AnyMacro)`, Preferences › User Interface › Command line, per session with an All sessions default (off): macros on the keys that type text (letters, digits, punctuation, Space, with or without Shift) run only when it is on; before, they always ran (`ProfileKeyMacroHandler.AllowAnyKey`) |
| `CtrlAlt` | Ctrl-Alt-key sends Ctrl-key to the MUD | Page | L → Profile | **Implemented** (October 2026): `%pref(CtrlAlt)`, Preferences › User Interface › Command line, per session with an All sessions default (off, as in cMUD: "this conflicts with some foreign keyboards"): Ctrl+Alt+key sends Ctrl+key's control code at once, from the command line or anywhere in the window; a macro on the key wins. On macOS it is ⌃⌥+key (Control and Option): the Mac's Control key is cMUD's Ctrl, and plain ⌃-keys stay macros and text editing (in character mode plain ⌃-keys send their codes anyway) |
| `CharMacros` | Macros stay active in character mode | Page | L → Profile | **Implemented** (October 2026): `%pref(CharMacros)`, Preferences › User Interface › Command line (cMUD's "Enable Macros in Character Mode", on): in character mode a macro on a Ctrl-key runs instead of the control code going to the MUD; off, the code is sent. Macros on other keys (F-keys, the keypad) run either way |
| *(no ID)* Keypad navigation | cMUD: the "English Keypad" default package | Package | – → App | **Implemented**: Preferences › Session › Keyboard (`AppPreferences.KeypadNavigation`, `%pref(KeypadNav)`) |
| *(no ID)* Scroll to the end on input | – (aMUD's own) | – | – → App | **Implemented**: Preferences › User Interface › Command line (`AppPreferences.ScrollToEndOnInput`, `%pref(ScrollOnInput)`) |
| *(no ID)* Up recalls by prefix | – (cMUD's behaviour; aMUD's switch) | – | – → App | **Implemented**: Preferences › User Interface › Command line (`%pref(HistoryPrefix)`, on by default): with text typed, Up recalls the last command starting with it |
| *(no ID)* Show tick timer | The tick timer's countdown in the status bar | Page (Command line) | L → Profile (app default) | **Implemented**: aMUD's `ShowTickTimer`, Preferences › User Interface › Command line |
| *(no ID)* Expand Aliases with tab completion | Tab on a command line that is an alias's name puts the alias's script there (help, "Tab Completion"); cMUD's change log: "Added an option to the User Interface preferences for expanding aliases using tab completion (feature is now OFF by default)" | Page (Command line) | L → Profile | **Implemented** (October 2026): aMUD's `TabExpandAliases`, Preferences › User Interface › Command line, per session with an All sessions default (off); a tab word of the same name wins |
| *(no ID)* Server-based Tab completion | For shell connections (cMUD 3's change log: "Added: Server-based tab completion (for linux shell connections)", and Right at the end of the line then does the local completion) | Page (Command line) | L → Profile | **Missing** (unclear): what is sent and how the shell's completion comes back into the command line is not documented (§7) |
| *(no ID)* Minimum command length to save | Shorter commands are not added to the history (2 in the screenshot) | Page (Command line) | G → App | **Implemented**: aMUD's `HistoryMinLength` (default 2), Preferences › User Interface › Command line |

### 19.3 Spelling

| Preference (`%pref` ID) | What it does | cMUD | Scope | aMUD |
|---|---|---|---|---|
| `SpellCheck` | Spell checking as you type in the command line | Page | G → App | **Implemented**: User Interface › Spelling (on by default, as in cMUD): underlines, suggestions, Learn and Ignore (§7) |
| `AutoCorrect` | Replaces words from the auto-correct list | Page | G → App | **Missing** |
| `SpellCommands`, `SpellFunctions`, `SpellVars`, `SpellAliases` | Also checks #commands, %functions, @variables and the first word as an alias | Page | G → App | **Implemented**: User Interface › Spelling: a #command or %function aMUD (or the session) does not know, an @variable the session does not have, and a first word that is neither an alias nor a word are underlined (4 IDs) |
| `IgnoreFirst` | Skips the first word | Page | G → App | **Implemented**: User Interface › Spelling |

### 19.4 Emulation and telnet

| Preference (`%pref` ID) | What it does | cMUD | Scope | aMUD |
|---|---|---|---|---|
| `DoANSI` | Parses ANSI colour codes | Page | L → Profile | **Partial**: always on; `AnsiParserOptions` has no switch |
| `DoVT100` | Parses VT102 codes | Page | L → Profile | **Missing**: the codes are dropped (`AnsiParser.cs`) |
| `DoMrTerm` | Parses MrTerm (Mortal Realms) codes | Page | L → – | **N/A**: obsolete terminal |
| `DoMCP` | MUD Client Protocol | Page | L → Profile | **Implemented**: Preferences › Session › Emulation, per session with an All sessions default (`ClientSessionOptions.EnableMcp`) |
| `DoPueblo` | Pueblo emulation | Page | L → Profile | **Partial**: `#PUEBLO` only (§17) |
| `DoATCP` | ATCP | Page (Emulation) | L → – | **N/A**: superseded by GMCP |
| `CharMode` | Character mode | Page (3.34: Session › Keyboard) | L → Profile | **Implemented** (October 2026): `%pref(CharMode)`, Preferences › Session › Keyboard, per session with an All sessions default (off): click the output and type, each key goes to the MUD as it is pressed (§17) |
| `LocalEcho` | Local echo in character mode | Page (3.34: Session › Keyboard) | L → Profile | **Implemented** (October 2026): `%pref(LocalEcho)`, Preferences › Session › Keyboard (off): in character mode the typed characters show at once, as a line Enter completes; Backspace takes back the last one (`ClientSession.SendKeys`) |
| `ControlCodes` | Interprets control codes | Page | L → Profile | **Partial**: always interpreted |
| `DisplayControl` | Shows control codes readably when not interpreted | Page | L → Profile | **Partial**: the readable `#DEBUGFILE` shows them; there is no on-screen mode |
| `TelnetOptions` | Telnet negotiation on or off | Page | L → Profile | **Implemented**: Preferences › Session › Emulation, per session with an All sessions default (from the next connection; off: aMUD answers and starts no negotiation, `TelnetSessionOptions.EnableNegotiation`) |
| `DoMXP` | MXP (option 91) | Page (Emulation; "Enable MXP" is global) | L → Profile | **Implemented**: Preferences › Session › Emulation (cMUD's "MXP/HTML" telnet option), per session with an All sessions default (telnet option 91 and the MXP layer; from the next connection) |
| `DoMCCP` | MCCP (options 85 and 86) | Page | L → Profile | **Implemented**: Preferences › Session › Emulation (MCCP v2 and v1, from the next connection; `EnableMccp3` stays a code switch) |
| `DoNAWS` | Sends the window size (NAWS) | Page | L → Profile | **Implemented**: Preferences › Session › Emulation (from the next connection) |
| `DoEOR` | GA/EOR mark the end of a prompt | Page | L → Profile | **Implemented**: Preferences › Session › Emulation (from the next connection); Session › Prompt has the prompt timeout and "GA/EOR end the line" (`PromptTimeout`, `PromptMarkerEndsLine`) |
| `StrictTelnet` | Strict telnet negotiation | Page | L → – | **N/A**: RFC 1143 negotiation is tolerant anyway (`TelnetOptionNegotiator.cs`) |
| `TermType` | Terminal type sent for TTYPE (default "cmud") | Page | L → Profile | **Implemented**: Preferences › Session › Emulation (default "XTERM-256COLOR", sent after the MTTS client name; from the next connection) |
| *(no ID)* MSP, GMCP, MSDP, MSSP, CHARSET options | – | – | – → Profile | **Implemented**: `DoGMCP` (Preferences › Protocols › GMCP, per session with an All sessions default, `amud.gmcp.enabled`), `DoMSDP`, `DoMSSP` and `DoCharset` (Session › Emulation), and every `amud.gmcp.*` option on the Protocols › GMCP and GMCP room data tabs (`GmcpSettings`, `GmcpRoomMapping`); MSP is `DoMSP` (MSP › Sound Protocol (MSP) Options) |
| *(no ID)* TLS | – (aMUD's own) | – | – → Profile | **Implemented**: `Profile.UseTls`, Preferences › Network › Connection (not in the sessions dialog) |
| *(no ID)* Extra telnet options | – (aMUD's own; cMUD accepted the options of its Telnet triggers) | – | – → Profile (app default) | **Implemented**: Preferences › Session › Emulation (`%pref(TelnetExtraOptions)`: option numbers aMUD agrees to for Telnet triggers; an enabled Telnet trigger's option is accepted anyway) |
| *(no ID)* Send lowercase terminal type | Sends the terminal type in lower case | Page (Emulation) | L → Profile | **Missing**: `TermType` is sent as typed |
| *(no ID)* MSP (Sound Protocol) telnet option | Telnet option 90 on its own (the MSP page's switch is `DoMSP`) | Page (Emulation) | L → Profile | **Partial**: aMUD's `DoMSP` switches option 90 and MSP together |
| *(no ID)* Keys that do not send control codes | In character mode, per key (PageUp, PageDn, Home… Ctrl-A…Ctrl-_, F1…), for normal and VT100 keypad mode | Page (Keyboard) | L → Profile | **Partial** (October 2026): cMUD's defaults for normal mode are built in (PageUp and PageDown scroll, every other key sends); the lists cannot be changed, and there is no VT100 keypad mode |

### 19.5 Logging and timestamps

| Preference (`%pref` ID) | What it does | cMUD | Scope | aMUD |
|---|---|---|---|---|
| `LogCommands` | Writes the echoed commands to the log | Page | L → Profile | **Implemented**: Preferences › Session › Logging; off keeps the echoed commands (and the command after a prompt) out of the log (`ClientSessionOptions.LogCommands`) |
| `LogAfterTrig` | Logs the line before or after triggers change it | Page | L → Profile | **Implemented**: Preferences › Session › Logging (on by default), per session with an All sessions default (`ClientSessionOptions.LogAfterTriggers`) |
| `LogANSI` | Writes ANSI codes to the log | Page | L → Profile | **Implemented**: Preferences › Session › Logging; `.ans` logs are always ANSI and `.htm`/`.html` always HTML, the preference decides for the others (`LogWriter`) |
| `SaveScrollback` | Writes the scrollback when a log is opened | Page | L → Profile | **Implemented**: Preferences › Session › Logging; the scrollback is written when a log opens |
| `LogSaveTime` | Autosave interval of the log file | Listed (zMUD) | L → – | **N/A**: logs are flushed after every line (`LogWriter`, AutoFlush) |
| `ShowTime` | Timestamps in the window, with a time format | Page (Scrollback, timestamps) | L → Profile | **Implemented**: Preferences › Session › Scrollback, per session with an All sessions default; View › Timestamps sets the session's value; the named windows follow it unless aMUD's `ShowTimeWindows` says always or never (§8) |
| `DeltaTime` | Delta timestamps (time since the previous line) | Page (Scrollback) | L → Profile | **Implemented**: Preferences › Session › Scrollback (`+0.004125`: seconds, to a microsecond) |
| `DBSaveTime` | Autosave interval of database files | Listed (zMUD) | L → Profile | **Partial**: fixed at 5 minutes (`RecordDatabase.AutosaveInterval`) |
| *(zMUD)* Map autosave interval | Autosave interval of the map | zMUD | L → Profile | **Partial**: fixed at 1 minute (`SessionMapper.AutoSaveInterval`) |
| *(no ID)* Timestamps in the log file | Log-file preferences | Page | L → Profile | **Implemented**: Preferences › Session › Logging, "Start each line with the time" (`LogTimestamps`, `LogWriter.IncludeTimestamps`), in the window's time format |
| *(no ID)* Time format of the timestamps | `%time` codes (Scrollback page) | Page | L → Profile | **Implemented**: Preferences › Session › Scrollback (aMUD's `TimeFormat`, default `hh:nn:ss`); logs use it too, as cMUD's help says |
| *(no ID)* Log MXP/HTML | Writes the MXP/HTML tags to the log | Page (Logging) | L → Profile | **Missing** |
| *(no ID)* Save command history across sessions | Keeps the command history when the session closes | Page (Logging) | L → Profile | **Partial**: aMUD always saves the history with the session |
| *(no ID)* Splitscreen scrolling | Splits the window while scrolled back | Page (Scrollback) | L → App | **Implemented**: aMUD's `SplitScroll`, Preferences › Session › Scrollback |
| *(no ID)* Scrollbars | Shows the output's scroll bars | Page (Scrollback) | L → Profile | **Partial**: always shown |

### 19.6 Anti-spam and word wrap

| Preference (`%pref` ID) | What it does | cMUD | Scope | aMUD |
|---|---|---|---|---|
| `SpamLimit` | Number of repeats before the anti-spam command | Page | L → Profile | **Implemented**: Session › Anti spam, per session with an All sessions default (0, the default, is off): after that many identical commands in a row, `SpamCommand` is sent in between (`ClientSession.AntiSpamBreak`). cMUD's anti-spam is about commands sent, not repeated lines received |
| `SpamLen` | Commands shorter than this are ignored | Page | L → Profile | **Implemented**: Session › Anti spam |
| `SpamCommand` | Command sent to break the spam chain | Page | L → Profile | **Implemented**: Session › Anti spam (empty: off) |
| `WordWrap` | Word-wraps text from the MUD | Page | L → Profile | **Implemented**: Preferences › Session › Word wrap, per session with an All sessions default; `%pref(WordWrap)`; `#WRAP` changes it for the session until the preference changes |
| `AutoWrap` | Wraps at the window width (off: at the wrap column) | Page | L → Profile | **Implemented**: Preferences › Session › Word wrap; off wraps at `WrapCol` (the version 2 `WrapColumn` is migrated to these two) |
| `WrapCol` | Wrap column | Page | L → Profile (app default) | **Implemented**: Preferences › Session › Word wrap, per session with an All sessions default (default 80, used when `AutoWrap` is off) |
| `WrapIndent` | Indent of wrapped lines (default 3) | Page | L → Profile | **Implemented**: Session › Word wrap, per session with an All sessions default (default 3; named windows use the All sessions value) |

### 19.7 Script parsing

| Preference (`%pref` ID) | What it does | cMUD | Scope | aMUD |
|---|---|---|---|---|
| `ShowTrig` | Shows a message when a trigger fires | Page (General Scripting: "Show trigger debug messages") | L → Profile | **Partial**: the debugger's trigger trace instead (`DebuggerViewModel.cs`) |
| `EchoCom` | Echoes typed commands | Page (Scripting) | L → Profile | **Implemented**: Preferences › Scripting › General Scripting, per session with an All sessions default (`ClientSessionOptions.LocalEcho`) |
| `EchoMessage` | Shows information messages | Page (Scripting) | L → Profile | **Missing** |
| `EchoScripts` | Echoes commands that scripts send | Listed (zMUD) | L → Profile | **Partial**: always echoed |
| `CaptureCom` | Also captures echoed commands | Listed (zMUD) | L → Profile | **Missing** |
| `GagPassword` | Hides any line that contains the password | Page (Scripting) | L → Profile | **Partial**: `#PW` and input while the server's echo is off are never echoed or logged; other lines that contain the password are not hidden |
| `TriggerCom` | Triggers also fire on typed commands | Listed (zMUD, global) | G → Profile | **Partial**: set per trigger (OnInput, CommandInput), as cMUD does |
| `SendDelay` | Delay between speedwalk steps (cMUD's help: "the number of milliseconds of delay to add between each speedwalk step") | Page (Scripting) | L → Profile | **Implemented**: Preferences › Scripting › General Scripting; the script waits for the walk, #ABORT ALL stops it |
| `Wildcards` | Allows wildcards within `{}` lists in trigger patterns (zMUD: wildcard expansion) | Page (General Scripting: "Allow wildcards within {} trigger patterns"; the ID is matched by its place in the list, UNVERIFIED) | L → Profile | **Missing**: no switch (UNVERIFIED whether aMUD's patterns treat wildcards inside `{}` as cMUD does with the option on) |
| `AllowEval`, `AllowExpand`, `VarAssign`, `StripQuotes`, `ExpandVars`, `NullVar`, `SemiComments`, `InlineComments` | zMUD v1 switches: `[]` evaluation, `<>` expansion, `a=b` assignment, strip quotes, expand variables, undefined variables give "", `;` and `//` comments | Listed (cMUD's v2 parser has fixed rules) | L → – | **N/A**: aMUD follows cMUD's fixed rules. `AppPreferences.WarnUndefinedVariables` is aMUD's own hint for the `NullVar` case (8 IDs) |
| `VBScript`, `JScript` | Shows the VBScript and JScript tabs | Listed | L → – | **N/A**: Windows Script Host (2 IDs) |
| `DoParse` | Parses the command line as script (off: sends it verbatim) | Listed (Ctrl-R) | L → Profile | **Implemented**: `%pref(DoParse)`, `#VERBATIM` and Ctrl+R / Options › Parse (`ZScriptEngine.ParsingEnabled`), with the No parse badges; per session, not saved |
| *(zMUD)* Enable autologin | Creates and runs the autologin triggers | zMUD (a session property in cMUD) | L → Profile | **Implemented**: `Profile.Options["amud.autoLogin"]` (sessions dialog) |
| *(no ID)* Output compatible string lists | Not documented; probably writes string lists in the zMUD-compatible form | Page (General Scripting) | L → Profile | **Missing** |
| *(no ID)* Delay between sending editor lines | Milliseconds between the lines sent from the editor | Page (General Scripting) | L → Profile | **Missing** |
| *(no ID)* Default scripting language | zScript or another language for new settings | Page (General Scripting) | L → Profile | **Missing**: each setting picks zScript or Lua in the package editor |

### 19.8 Syntax editor and pretty printing

| Preference (`%pref` ID) | What it does | cMUD | Scope | aMUD |
|---|---|---|---|---|
| `stxBackground`, `stxText`, `stxComment`, `stxCommand`, `stxVariable`, `stxFunction`, `stxOperator`, `stxLogical`, `stxDelim` | Editor colours for each kind of token | Listed (Syntax Editor colours) | L → App | **Implemented** (September 2026): Preferences › Styles › Syntax Editor and `%pref` (application-wide; empty keeps aMUD's colour, the theme's for the background and text); the highlighting definitions are loaded again with them and open editors redraw (`ScriptHighlighting.Apply`). Lua's keywords take `stxCommand` and its library names `stxFunction` (9 IDs) |
| `stxAlias`, `stxTrigWildcard`, `stxTrigSaved`, `stxTrigRange`, `stxTrigSelection`, `stxTrigAnchor`, `stxWindow` | Colours for alias names, the pattern wizard's parts and window names | Listed (Syntax Editor colours) | L → App | **Missing**: aliases and window names are not highlighted, and the Pattern Wizard's chip colours are fixed (7 IDs) |
| `ppSpaceBefore`, `ppCapCom`, `ppExpandCom`, `ppLowerFunc`, `ppAlignBlock`, `ppSingleBlock`, `ppIndent` | Reformat options: spaces before arguments, capitalised or expanded command names, lower-case functions, block alignment, indent | Listed (Pretty Printing) | L → App | **Missing**: Reformat script (§5) lays scripts out with a fixed two-space indent and applies none of these (7 IDs) |
| `ppMouseEval`, `ppMouseVar`, `ppClickVar` | Hover shows an expression's or variable's value; double-click edits a variable | Listed (Pretty Printing) | L → App | **Missing** (3 IDs) |

### 19.9 Colours

| Preference (`%pref` ID) | What it does | cMUD | Scope | aMUD |
|---|---|---|---|---|
| `ANSIBold` | Maps ANSI bold to highlight, bright/dim toggle, bold, underline… or nothing | Page (ANSI attributes) | L → Profile (app default) | **Implemented**: Preferences › ANSI Colors › Attributes: "Brighter colour (and bold font)" (zMUD's, the default), "Brighter colour only" (cMUD's Highlight), or any of cMUD's other mappings (`AnsiAttributeMap`); colour triggers follow bold-as-bright |
| `ANSIUnderline`, `ANSIBlink`, `ANSIReverse`, `ANSIStrike` | The same for underline, blink, reverse and strikeout | Page (ANSI attributes) | L → Profile (app default) | **Implemented**: Preferences › ANSI Colors › Attributes (disabled, highlight, toggle bright/dim, bold, underline, blink, reverse, italic, strikeout), for text received from then on; blink is shown steady (4 IDs) |
| `ForeCol0` … `ForeCol15` | The 16 foreground colours; Reverse Bright/Dim | Page (Foreground) | L → Profile (app default) | **Implemented**: Preferences › ANSI Colors › Foreground Colors, per session with an All sessions default; numbered as cMUD's colour numbers (DOS order: 1 blue, 4 red; UNVERIFIED that cMUD's IDs use that order). New text uses them; colour triggers and ANSI logs follow (16 IDs) |
| `BackCol0` … `BackCol7` | The 8 background colours | Page (Background) | L → Profile (app default) | **Implemented**: Preferences › ANSI Colors › Background Colors (`AnsiParserOptions.BackgroundPalette`) (8 IDs) |
| `LockBack` | Ignores background colours from the MUD | Page (Background) | L → Profile | **Implemented**: Preferences › ANSI Colors › Background Colors (`AnsiParserOptions.IgnoreBackground`) |
| `DefColor` | Default text and window background | Page (Colour schemes) | L → Profile (app default) | **Implemented**: Preferences › Styles › Session, the default text colour and (aMUD's `DefBackColor`) the window background; empty follows the theme; `#STYLE 0` changes them for the session |
| `MessageColor` | Colour of information messages | Page (Colour schemes) | L → Profile (app default) | **Implemented**: Preferences › Styles › Session; `#STYLE 1` changes it for the session |
| `CommandColor` | Colour of the command echo | Page (Colour schemes) | L → Profile (app default) | **Implemented**: Preferences › Styles › Session, with aMUD's `CommandStyle` (normal, bold, italic, underlined); `#STYLE 2` changes it for the session |
| `HighlightColor` | Colour of selected text | Page (Colour schemes) | L → App | **Implemented**: Preferences › Styles › Session (the colour behind selected text, in the output and the named windows), per session with an All sessions default; empty is the theme's. The selected text keeps its own colour |
| `StatusColor` | Status window colours | Page (Colour schemes) | L → Profile | **Implemented**: Preferences › Styles › General, the status window's text colour, with aMUD's `StatusBackColor` for its background; the schemes set both |
| `colstxFore0` … `colstxFore15`, `colstxBack0` … `colstxBack7` | The MUD's colour code for each colour (colour syntax) | Page (Colour syntax) | L → Profile | **Implemented**: ANSI Colors › Color Syntax, per session (empty: the package's codes, `Profile.ColorCodes`, imported from config 141–155); `%colorsyntax` and pasting use them (24 IDs) |
| `colsyxFore`, `colsyxBack`, `colsyxBoth`, `colsyxReset` | Syntax of the MUD's colour commands | Page (Colour syntax) | L → Profile | **Implemented**: ANSI Colors › Color Syntax (F and B are the codes; empty foreground: the package's prefix, config 164); `colsyxBoth` is kept but the two commands are sent (4 IDs) |
| `ColorSyntax` | Colour syntax on or off | Page (Colour syntax) | L → Profile | **Implemented**: ANSI Colors › Color Syntax (`Profile.ColorCodes.Enabled`, config 168): text copied from the output is pasted into the command line with the MUD's colour codes for its colours (`OutputClipboard`, `SessionViewModel.ColorSyntaxPaste`) |
| *(no ID)* Reverse Bright/Dim, Set colors to default | Buttons: swap the dim and bright colours; restore the default colours | Page (Foreground Colors, Background Colors) | – | **Missing**: each colour row has its own reset, and Reset resets the tab |

### 19.10 Connection, lookup and proxy

| Preference (`%pref` ID) | What it does | cMUD | Scope | aMUD |
|---|---|---|---|---|
| `CheckVers` | Checks for new versions | Page (Connection) | G → App | **Missing** |
| `AutoConnect` | Reconnects automatically when the connection drops | Page (Connection) | L → Profile | **Implemented**: Preferences › Network › Connection, per session with an All sessions default, on by default as in cMUD (§10); aMUD adds `ConnRetries` (at most cMUD's 20) and `QuitCommands` |
| `ConnTime`, `ConnTime2` | Seconds between the first 10 and the last 10 reconnect tries (10, 60) | Page (Connection) | L → Profile | **Implemented**: Preferences › Network › Connection (2 IDs) |
| `ConnTimeout` | Connect timeout | Page (Connection) | L → Profile | **Implemented**: Preferences › Network › Connection, per session with an All sessions default (30 s; `ClientSessionOptions.ConnectTimeout`, covering the proxy and TLS too) |
| `ConnTimer` | Connection timer in the status bar | Page (Connection) | L → Profile | **Implemented**: Preferences › Network › Connection (on by default, as in cMUD), per session with an All sessions default: h:mm:ss at the right of the status bar |
| `NewLineCRLF` | Line ending sent to the MUD (zMUD "LF / CR") | Listed (zMUD) | L → Profile | **Partial**: always CR LF (`ClientSession.SendRaw` callers) |
| `MinLookup`, `MaxLookup`, `LookupInc` | DNS retry timing | Page (Lookup) | L → – | **N/A**: the system resolver handles retries (3 IDs) |
| `ProxyType`, `ProxyHost`, `ProxyPort`, `ProxyUser`, `ProxyPassword` | SOCKS4 or SOCKS5 proxy | Page (Proxy) | G → App (profile override) | **Implemented**: Preferences › Network › Proxy server, All sessions with a per-session override: `ProxyType` none, SOCKS4 or SOCKS5 (or a telnet proxy), the host, port (1080), user and password (kept in the credential store) (5 IDs) |
| `TelnetHost`, `TelnetPort`, `TelnetUser`, `TelnetPassword`, `ProxyCommand` | Telnet proxy and its connect command (with `%host`, `%port`) | Page (Proxy) | G → App | **Implemented**: Preferences › Network › Proxy server (`ProxyType` telnet): host, port (23), login, password (in the credential store) and the connect command (`telnet %host %port`) (5 IDs) |
| `WWWHost`, `WWWPort` | HTTP proxy for web features | Page (Proxy) | G → App | **Implemented** by the system proxy settings (.NET's default proxy); `%url` objects also take `ProxyHost` and `ProxyPort` (`UrlObject.cs`) (2 IDs) |
| *(no ID)* Set KeepAlive for network socket | TCP keep-alive on the connection | Page (Connection) | L → Profile | **Partial**: always on (`TcpTransport`) |

### 19.11 Folders, fonts and memory

| Preference (`%pref` ID) | What it does | cMUD | Scope | aMUD |
|---|---|---|---|---|
| `SoundDir` | Extra folder searched for sound files | Page (Sounds) | G → App | **Implemented**: Preferences › Sounds; searched after the session's `sounds/` folder (MSP, `#PLAY`, the sound preferences) |
| *(zMUD)* Folders of `zmud.ini`, `mudchar.dat`, settings files | Where zMUD keeps its files | zMUD | G → – | **N/A**: fixed per-user folders (`AppPaths`: `~/Library/Application Support/aMUD` on macOS) |
| `OutputFontName`, `OutputFontSize` | Output font | Page (Fonts) | L → Profile (app default) | **Implemented**: Preferences › Styles › Session, per session with an All sessions default (`AppPreferences.FontFamily`, `FontSize`); View › Bigger/Smaller Text changes the All sessions size; `#STYLE 0` per session (2 IDs) |
| `InputFontName`, `InputFontSize` | Command-line font | Page (Fonts) | L → App | **Implemented**: Styles › General (empty or 0: the output font and size) (2 IDs) |
| `EditorFontName`, `EditorFontSize` | Editor font | Page (Fonts) | L → App | **Missing** (2 IDs) |
| `StatusFontName`, `StatusFontSize` | Status window font | Page (Fonts) | L → App | **Implemented**: Styles › General: the #STWIN status window (empty or 0: the output's) (2 IDs) |
| `VerticalAdjust` | Extra space between lines | Page (Fonts) | L → App | **Implemented**: Styles › Session, per session with an All sessions default (−8 to 24 px; the named windows use the All sessions value) |
| `MemMain` | Scrollback lines of the main window | Page (Scrollback) | L → Profile (app default) | **Implemented**: Preferences › Session › Scrollback, per session with an All sessions default (default 20,000, `AppPreferences.ScrollbackLines`; aMUD's older ID `scrollback` still works) |
| `MemChild` | Scrollback lines of capture windows | Page (Scrollback) | L → Profile (app default) | **Implemented**: Preferences › Session › Scrollback (default 5,000), applied to open named windows too |
| `MemEdit` | Lines in the editor | Listed (zMUD) | L → – | **N/A**: the editor has no line limit |
| *(no ID)* The style tree | cMUD 3.34's Styles page: per style a text and background colour, a font and size, "Use default font", Bold, Underline, Italic and Hot spot; User styles, MXP styles, the Text Editor and Debugger window styles and the syntax styles of other languages | Page (Styles) | L → Profile | **Missing**: aMUD has the fonts and colours above as preferences (Styles › General, Session, Syntax Editor), without the per-style attributes |

### 19.12 Slow walking, prompt, map and database

| Preference (`%pref` ID) | What it does | cMUD | Scope | aMUD |
|---|---|---|---|---|
| `AbortWalk` | A timeout aborts the slow walk (otherwise it confirms the step) | Page (Slow walking) | L → Profile | **Implemented**: Preferences › Scripting › Slow walking, per session (`amud.mapper.walk.timeoutaborts`) |
| `WalkTimeout` | Slow-walk timeout in ms | Page (Slow walking) | L → Profile | **Implemented**: Preferences › Scripting › Slow walking, per session (`amud.mapper.walk.timeout`) |
| *(no ID)* Strings for a successful slow-walk step | Trigger patterns that run `#OK` | Page (Slow walking) | L → Profile | **Partial**: room data or `#OK` confirm a step; the failure patterns are configurable, but there is no list of success strings |
| `MUDPrompt`, `PromptVars` | Start text of the prompt, and the variables for its numbers (`#SETPROMPT`) | Page (MUD prompt) | L → Profile | **Implemented** with `#SETPROMPT`; there is no preferences page (2 IDs) |
| `MapFile` | The session's map file | Listed | L → Profile | **Implemented**: `Profile.MapFile` (sessions dialog) |
| `MapOn` | Opens the mapper with the session | Listed | L → Profile | **Partial**: the map opens whenever `MapFile` is set; the panel's visibility is app-wide (`AppPreferences.MapperDocked`) |
| `DBFile`, `DBOn` | Database opened with the session | Listed | L → Profile | **Missing**: use `#DBLOAD` in an onLoad event (2 IDs) |
| `TickTime`, `TickMargin`, `TickCommand`, `TickMess` | Tick timer: interval, warning margin, warning command, warning message | Page (Tick timer) | L → Profile | **Implemented**: Preferences › Scripting › Tick timer, per session; applied to the engine's tick timer when the session opens (`ZScriptEngine.ConfigureTicks`); `#TSET` changes it for the session (4 IDs) |
| `TickOn` | Tick timer running | Page (Tick timer) | L → Profile | **Partial**: `%pref(TickOn)` and `#TON`/`#TOFF` for the session (`src/AMud.ZScript/Runtime/TickTimer.cs`); not saved |

### 19.13 Sounds and MSP

| Preference (`%pref` ID) | What it does | cMUD | Scope | aMUD |
|---|---|---|---|---|
| `Sound` | Sounds on or off | Page (Sounds) | L → Profile | **Implemented**: Preferences › Sounds, per session with an All sessions default; View › Sounds sets the session's value (`amud.sounds`) |
| `OldSound` | Old sound driver | Listed (zMUD leftover) | G → – | **N/A** |
| `BeepSound` | Sound played by `#BEEP` | Page (Sounds) | G → App | **Implemented**: Preferences › Sounds; a file for `#BEEP` and the bell (empty: the system beep) |
| `StartupSound`, `ConnectSound`, `DisconnectSound` | Sounds at startup, connect and disconnect | Page (Sounds) | G → App | **Implemented**: Preferences › Sounds (3 IDs) |
| `DoMSP` | MSP on or off | Page (MSP; global in zMUD) | G → Profile | **Implemented**: Preferences › MSP › Sound Protocol (MSP) Options, per session with an All sessions default (telnet option 90 and the `!!SOUND` triggers) |
| `EchoMSP` | Shows MSP triggers on screen | Page (MSP) | L → Profile | **Implemented**: Preferences › MSP › Sound Protocol (MSP) Options (`ClientSessionOptions.EchoMsp`) |
| `InlineMSP` | Recognises MSP in the middle of a line | Page (MSP) | L → Profile | **Implemented**: Preferences › MSP › Sound Protocol (MSP) Options; off, only a line that starts with a trigger plays (`ClientSessionOptions.InlineMsp`) |
| `DownloadSound` | Downloads missing sounds | Page (MSP) | L → Profile | **Implemented**: Preferences › MSP › Sound Protocol (MSP) Options (`SoundManager.AllowDownloads`, 20 MB limit) |
| `DownloadProgress` | Progress window for downloads | Page (MSP) | L → App | **N/A**: downloads run in the background |
| `DownloadPlay` | Plays the sound once it has downloaded | Page (MSP) | L → Profile | **Implemented**: Preferences › MSP › Sound Protocol (MSP) Options (`SoundManager.PlayAfterDownload`) |
| `SoundURL` | Default URL for sound downloads | Page (MSP) | L → Profile | **Implemented**: Preferences › MSP › Sound Protocol (MSP) Options, per session; used until the MUD names a URL (`SoundManager.PreferredUrl`) |
| *(no ID)* MSP sound list | Sounds received so far: per-sound enable, file mapping, URL; sound classes | Page (MSP Sounds) | L → Profile | **Implemented**: Options › MSP Sounds… (§17), kept in the profile (`amud.msp.sounds`, `amud.msp.classesOff`) |
| *(no ID)* Browse and play buttons | Pick a sound file; play it | Page (Sounds) | – | **Missing**: type the path; `#PLAY` plays a sound |

### 19.14 MXP and Pueblo

| Preference (`%pref` ID) | What it does | cMUD | Scope | aMUD |
|---|---|---|---|---|
| `MXPUnderline` | Underlines MXP links | Listed (not on 3.34's MXP/HTML Options tab) | L → App | **Implemented**: MXP › MXP/HTML Options (on by default), per session with an All sessions default; off, links show by their colour only |
| `ExpandMXP` | Parses MXP tags typed on the command line | Listed (not on 3.34's MXP/HTML Options tab) | L → Profile | **Implemented**: MXP › MXP/HTML Options (off by default): a typed line that starts with a tag is shown as `#MXP` shows it instead of being sent |
| `ReportRelocate` | Asks before `<RELOCATE>` moves the connection | Page (MXP) | L → Profile | **Implemented**: MXP › MXP/HTML Options (on by default): aMUD asks Connect / Stay; off, it reconnects at once |
| `MXPCommandMenu` | Allows cMUD commands in `<SEND>` links | Page (MXP) | L → Profile | **Implemented**: MXP › MXP/HTML Options (on by default); off, a link's command is sent to the MUD as it is |
| `MXPStatus` | Allows MXP in `#STWIN` items | Page (MXP) | L → Profile | **Implemented**: Preferences › MXP › MXP/HTML Options (on by default); off, MXP tags in status window and status bar items are shown as text |
| `DownloadImage` | Downloads images that are not on disk | Page (MXP) | L → Profile | **Implemented**: MXP › MXP/HTML Options (on by default; `ImageLoader`, 16 MB limit); off, `<IMAGE URL=…>` shows only a file on disk |
| `MXPGauges` | Creates gauges from `<GAUGE>` | Page (MXP) | L → Profile | **Implemented**: Preferences › MXP › MXP/HTML Options (on by default): `<GAUGE>` makes status strip gauges that follow the entities; off removes them |
| `MXPStatbar` | Creates status items from `<STAT>` | Page (MXP) | L → Profile | **Implemented**: as `MXPGauges`, for `<STAT>` status items |
| `MXPDebug` | Shows MXP tags in the output | Page (MXP) | L → Profile | **Implemented**: MXP › MXP/HTML Options (off by default): each tag is also shown where it was received, in grey italics (`MxpDisplayOptions.ShowTags`); `#DEBUGFILE` and the protocol diagnostics as before |
| `PuebloDetect` | Detects "This world is Pueblo … enhanced" and answers | Page (MXP) | L → Profile | **Missing** |
| `PuebloImagemap` | Hides the commands from image-map clicks | Page (MXP) | L → Profile | **N/A** until Pueblo images exist |
| `PuebloPopup` | Allows Pueblo pop-up windows | Page (MXP) | L → Profile | **Missing** |
| *(no ID)* MXP elements and entities | Lists of MUD, user and system elements and entities; switch elements off | Page (Elements, Entities) | L → Profile | **Implemented**: the script debugger's MXP tab (§17) and aMUD's `MXPDisabledElements` (MXP › MXP Elements); entities are also available to scripts through `%mud` |
| *(no ID)* MXP line tags 20–99 | Per tag: enabled, gagged, colours, capture window | Page (Tags) | L → Profile | **Implemented**: aMUD's `MXPTags` (MXP › MXP Tags, one line per tag: `20 gag`, `21 fore=red back=navy`, `22 window=Chat`, `23 off`), per session with an All sessions default |
| *(no ID)* Enable Local MXP/HTML, Force remote MXP, Show unknown tags, Capture MXP | Not documented (3.34's MXP/HTML Options) | Page (MXP/HTML Options) | L → Profile | **Missing** (4 options) |

### 19.15 Simutronics GSL

| Preference (`%pref` ID) | What it does | cMUD | Scope | aMUD |
|---|---|---|---|---|
| `DoGSL`, `GSLPrompt`, `GSLClient`, `GSLHp`, `GSLMaxHp`, `GSLLife`, `GSLMaxLife`, `GSLMana`, `GSLMaxMana`, `GSLHighCol`, `GSLNameCol`, `GSLDescCol` | GSL on or off, prompt, client name, the variables that receive the vitals, and the name, description and highlight colours | Page (GSL) | L → – | **N/A**: retired proprietary protocol (12 IDs) |
| *(no ID)* GSL Mode | A second GSL choice next to GSL Client (empty in the screenshot) | Page (General GSL) | L → – | **N/A** |

### 19.16 Special characters

| Preference (`%pref` ID) | What it does | cMUD | Scope | aMUD |
|---|---|---|---|---|
| `iComChar`, `iSepChar`, `iVarChar`, `iParamChar`, `iMoveChar`, `iQuoteChar` | Command `#`, separator `;`, variable `@`, parameter `%`, movement `.` and quote `~` characters | Page | L → Profile | **Implemented**: Preferences › Scripting › Special Characters (per session), `%pref` and `#DEFAULT`; stored in `Profile.Syntax` (6 IDs) |
| `iHistChar`, `iFocusChar`, `iMapDirChar` | History `!`, focus `:` and map-direction `>` characters | Page | L → Profile | **Implemented**: Preferences › Scripting › Special Characters (per session, `pref.*`); applied to the engine when the session opens (3 IDs) |
| `iClassChar` | Class path separator `/` | Page | L → Profile | **Partial**: fixed as `/` (a documented deviation) |
| `iDBChar` | Database field character `&` | Page | L → Profile | **Missing**: fixed as `&` |
| `ComCharEn`, `SepCharEn`, `VarCharEn`, `ParamCharEn`, `FocusCharEn`, `MoveCharEn`, `HistCharEn`, `QuoteCharEn`, `MapDirCharEn` | Switch each special character on or off | Listed (the Special Characters page mentions "disabling special characters") | L → Profile | **Implemented** (September 2026): Scripting › Special Characters (per session, `pref.*`): switched off, the character is plain text on the command line (stored scripts keep it, as cMUD says) (`ZScriptEngine.CommandLineChars`, `SpecialCharEnabled`) (9 IDs) |
| `ClassCharEn`, `DBCharEn` | Switch the class and database characters on or off | Listed | L → Profile | **Partial**: stored and read back; aMUD's command line does not treat `/` or `&` as special on their own, so there is nothing to switch (2 IDs) |
| *(no ID)* Line quote character `` ` `` | Sends the whole line verbatim | Page | L → Profile | **Implemented**: `SyntaxChars.Direct`; Preferences › Scripting › Special Characters (aMUD's `iLineQuoteChar`) |

### 19.17 Mapper file preferences (the map's `.ini`)

These belong to the map file, not the session: cMUD keeps them in `<map>.ini` next to the `.dbm` and edits them in
the mapper's own Map Preferences window (Edit › Map Properties, Config › Configuration Settings; transcribed in
[`cmud-map-preferences-ui.md`](../reference/cmud-map-preferences-ui.md), which matches each control to its key).
`MapPreferences` (`src/AMud.Mapper/Model/MapPreferences.cs`) reads the keys aMUD uses and
keeps the others in `Raw`. Since October 2026 aMUD writes them back: Map Preferences (Edit › Map Properties), View › Grid,
Drag to Select rooms and the recall and start locations write only the keys they change (`MapPreferences.SaveChanges`),
keeping the rest of the file. They are listed here because they complete the preferences picture. The mapper's
*session* settings (capture method, text-capture configuration, failure messages, walk mode) are per profile
(`MapperSettings`, `amud.mapper.*`) and are covered in §13. These rows are not counted with the `%pref` IDs.

| `.ini` key | What it does | aMUD |
|---|---|---|
| `AutoDoor`, `SaveDoorPath` | Opens doors while walking; puts the door commands in speedwalks | **Implemented** (`ToPathOptions` → `PathFinder`). cMUD's dialog labels `AutoDoor` "Auto Door creation", so aMUD's reading (send door commands) is doubtful (`docs/formats/cmud-other-files.md` §2) |
| `DefDoor` | "Default door name if %2 is not defined" | **Implemented** (October 2026): `%2` of the door scripts (`PathOptions.DefaultDoorName`), in the walks too (`MapService.ApplyPreferences`); Map Preferences › Strings and Doors |
| `SendDoorDir` | "Only send door command, do not send direction" (INFERRED) | **Implemented** (October 2026): a door link's step sends the door command in place of the move (`PathOptions.DoorCommandOnly`); Map Preferences › Strings and Doors |
| `ConnectStub`, `AlwaysConnect` | Connect stub exits when mapping | **Implemented** (the tracker in Map mode) |
| `AutoConnect`, `AutoDiag` | Auto Connect: all directions, not diagonals, or none | **Implemented** (October 2026): rooms made in Map mode are linked to their grid neighbours (`RoomTracker.AutoConnect`); "Only autoconnect using keypad" is aMUD's key `AutoConnectKeypad` (cMUD's is not known); Map Preferences › Interface |
| `MaxSteps` | "Maximum steps in Safe mode" | **Implemented** (October 2026): the Safe walk's burst when the session has not set one (`MapperSettings.SafeWalkBurst` null → `MapPreferences.MaxSteps`) |
| `DoubleSpeed` | "Speedwalk when double-click on room" | **Implemented** (October 2026): off, a double-click on a room does nothing (`MapViewModel.WalkOnDoubleClick`) |
| `PromptStepSafe`, `PromptStepSlow`, `BlankPrompt` | Wait for the prompt to confirm Safe/Slow steps; a blank line counts as a prompt | **Missing**: read, not used (steps are confirmed by the room) |
| `WarnWalk`, `WalkRefresh` | Warn about long walks; redraw the map at each step | **Missing**: read, not used (aMUD redraws each step anyway) |
| `ShowOutput` | "Output room info when offline" | **Implemented** (October 2026): moving on the map without a connection shows the room in the session window (`SessionMapper.ShowRoomOffline`); Map Preferences › Interface |
| `DrawPaused`, `TrackWindow` | Mark pause rooms; follow the focused session window | **Missing**: read, not used |
| `RoomHint` | "Hint": the room tooltip template | **Implemented** (October 2026): `RoomHintTemplate` (`<name>`, `<id>`, `<vnum>`, `<x>`, `<y>`, `\n`, the session's @vars and %functions); Map Preferences › Interface |
| `ColorvNum`, `RealCol` | Colour rooms without a real vnum (flag 1024) | **Missing**: read, not used |
| `ShowGrid`, `GridInc`, `GridIncY` | Grid display and spacing | **Partial**: `ShowGrid` is used (View › Grid › Grid, Map Preferences › Appearance); the spacing comes from the zone's grid (Map Preferences › Interface, Zone Properties), as in cMUD 3 maps, so `GridInc`/`GridIncY` are read but not used |
| `Snap`, `DragSelect` | Snap to Grid; Drag to Select rooms | **Implemented** (October 2026): View › Grid › Snap to Grid and View › Drag to Select rooms, and Map Preferences › Interface |
| `UseRoomName`, `ShowRoomNum`, `ShowTested`, `DrawDoNotEnter` | Room labels, room numbers, tested exits, Do Not Enter marks | **Implemented** (`MapRenderSettings`) |
| `FillAbove`, `FillBelow`, `AboveCol`, `BelowCol` | Shade the levels above and below | **Implemented** (`MapRenderer`) |
| `AutoCenter` | Centre on the current room | **Partial**: the Follow toggle does this; the key is read but not used |
| `ShowPath` | Highlight the walk path | **Partial**: always shown |
| `LookCommand`, `MapSpeed`, `ParseMode` | Look command; walk mode (`%walkmode`); parse mode (`%parsemode`) | **Implemented** |
| `FontName`, `FontSize`, `FontStyle`, `FontCol` | Map label font (Set Map Font) | **Partial**: the name, size and colour are drawn (`MapRenderSettings`); `FontStyle` is not applied and there is no font picker |
| `Color`, `RoomCol`, `LineCol`, `SelectCol`, `GridCol` | Map colours | **Partial**: drawn ("use cMUD colours", or automatically when the `.ini` sets them), but there are no controls to change them (cMUD's Appearance › Colors) |
| `HighlightColor`, `DimColor`, `MapHue` | Highlight and dim colours; hue shift | **Missing**: read, not used |
| `StartRoom`, `DoStart`, `RecallRoom` | Start and recall rooms | **Implemented** (`#RECALL` and Actions › Recall through `MapService.RecallRoomId`; Actions › Set recall location, Set start location and Clear start location write them; with a start location a session opening the map starts there, `MapService.StartRoomId`). `PrevRoom` is not used: each session remembers its own room in its profile |

### 19.18 SSH

cMUD Pro and TeSSH have an SSH category (screenshots 38–41 of [`cmud-preferences-ui.md`](../reference/cmud-preferences-ui.md)).
None of its options has a `%pref` ID.

| Preference | What it does | cMUD | Scope | aMUD |
|---|---|---|---|---|
| *(no ID)* SSH options | SSHv1 and SSHv2, compression and its level, authentication methods, key generation, auto SFTP, the algorithm lists, terminal modes, environment variables | Page (SSH: General, Algorithms, Terminal, Environment) | L → Profile | **N/A**: aMUD connects over telnet (and TLS); SSH is cMUD Pro's |

---

## Prioritised backlog

These are the Missing and Partial items that matter most to a cMUD user moving over, in order. Each has a size and
the section of this page it comes from.

### Already planned or in progress (not re-ranked)

- ~~Dockable and floating panes (capture windows, map, status window) with saved layouts (§9, §13)~~ (done in c1149d7,
  September 2026: docked, tabbed, floating and pinned tools, per-session layouts, Reset Layout, cMUD `.xly` import).
  Since then (late September 2026) also `#MAKEWINDOW`'s options, Load/Save Layout with a default layout, and a named
  window's own command line and status bar. Left: tear-off session windows.
- ~~The cMUD-style package editor redesign (§5): package tabs, filters, search, drag and drop, copy and paste as XML,
  the XML tab, package properties, and writing edits back to loaded packages.~~ (done, October 2026, except editable
  package properties: search with next and previous, F3–F11, default packages hidden, Shift-drag copies, XML read back on
  Save, and packages backed up before they are written back.)
- ~~The trigger pattern wizard, trigger tester and script wizard (§6)~~ (done, October 2026: the Pattern tab, the Test
  Pattern tab and the Wizard tab, reached from the trigger panel's buttons and the Actions menu).
- AutoLog login detection with `#CH`/`#PW` (§6, §10).
- Explicit Save/Cancel in the sessions dialog (§10).
- App Nap prevention and the crash log (§15).

### New work, in priority order

1. ~~**Auto-reconnect**~~ (done, September 2026, §10, §19.10): `AutoConnect`, `ConnTime`, `ConnTime2` per session, a
   countdown with Cancel in the output, no reconnect after Disconnect, `#DISCONNECT` or quit, the yellow tab dot.
2. ~~**Background profile save**~~ (done, September 2026, §19.1): a changed profile (what scripts set, the location
   marker, preferences) is saved in the background a few seconds later (`ProfileLibrary.MarkDirty`), as cMUD does.
3. ~~**Preferences framework**~~ (done, September 2026, §18, §19): the registry, per-session values with All sessions
   defaults, the Preferences window with categories, search, scope and OK/Apply/Cancel, `%pref` under cMUD's IDs, and
   the `pref.*` values applied when the session starts. The imported package's `config` rows: their numeric IDs are
   not documented; the window styles (350, 376) are applied as colours (September 2026, §11), the rest is not mapped.
   October 2026: the window is laid out as cMUD 3.34's (categories, tabs, Set as Default, Reset, OK, Apply, Help;
   `docs/reference/cmud-preferences-ui.md`), and Options › General, Colours, Fonts and Sounds open their tab.
4. ~~**Timestamps**~~ (done, September 2026, §8, §19.5): `ShowTime`, `DeltaTime` and the time format, View › Timestamps,
   Copy with Timestamps, the format in logs, and the named windows (`ShowTimeWindows`).
5. ~~**Export to cMUD from the UI**~~ (done, September 2026, §5, §11): File › Export Settings to `.pkg` or cMUD XML with
   the lossless writers (a package on its own round trips row for row), and ▲/▼ reordering of the session's packages in
   the package editor, where package management now lives.
6. ~~**Colour preferences**~~ (done, September 2026, §8, §19.9): colour schemes (aMUD Dark, cMUD default, VT100,
   Windows, saved schemes), the attribute mappings (`ANSIBold`…`ANSIStrike`), the selection and status window colours,
   and the package's window colours from its `config` rows. Left: cMUD's undocumented exact VT100 and message colours.
7. ~~**Command-line parity**~~ (done, September 2026, §7, §19.2): Down (and Alt+Down) keeps the line unsent, Up recalls
   by the typed prefix, F1 on the word at the caret, Ctrl-R toggles parsing with its badges, the clock, the column number
   and the bell column, and `name:` + Tab and `!k` + Tab beside the tab words' values and alias expansion. The command
   editor (Ctrl-Shift-Enter) followed in October 2026. Left: the quick-create keys.
8. ~~**`#MENU` items in the output's right-click menu**~~ (done, September 2026, §1).
9. ~~**MXP link menus, hints and prompt, and clickable plain-text URLs**~~ (done, September 2026, §8).
10. ~~**Status strip fidelity**~~ (done, September 2026, §9, §17, §19.14): coloured status items with MXP links,
    clickable gauges (gauge buttons too), MXP `<GAUGE>`/`<STAT>` (`MXPGauges`, `MXPStatbar`, `MXPStatus`), the `#STWIN`
    status window as a dock tool, and the tick and connection timers.
11. ~~**Button appearance and placement**~~ (done except absolute positions, September 2026, §9, §19.1): colours,
    images, sizes, alignment, stacking and hints from the imported button options, multi-state buttons with their
    states' captions, colours and menu, and the four button bars on any edge (`Toolbar1`–`Toolbar4`) as dock strips or
    fixed bars. Left: Auto Position off (Top/Left), cMUD's built-in images and the Value expression.
12. **Mapper configuration wizard** (M, §6, §13): the wizard and its offline mode are done (October 2026, Config › New
    Configuration and Reconfigure). Left: the remaining capture cases (multi-line exits, exits in the prompt or the name
    line), which the wizard will then set too.
13. ~~**Remaining mapper editing**~~ (done, September 2026, §13): every location marker drawn, Merge Rooms in the room
    menu, favourites (FavTbl) with the ★ menu, Room Properties' pages (description, exits, room script, reload flags and
    Force Entry, label), Edit/Execute Room Script, zone scripts with `onZoneEnter`, and Tools › Map › Export Map Image. Left: a
    tracking picker, drag-and-drop zone and favourite trees, printing.
14. ~~**Syntax check and Compatibility Report**~~ (done, September 2026, §3, §5): Ctrl-K in the package editor and the
    command line, and Tools › Check Scripts, the package-wide report of parse errors and zMUD-only syntax with
    click-through to the editor.
15. ~~**Connection options**~~ (done, September 2026, §10, §17, §19.4, §19.10): SOCKS4/5 (with a login) and telnet proxies
    behind `IProxyConnector` with Preferences › Network › Proxy server (All sessions and per session; passwords in the credential
    store), the connect timeout, the Emulation page (the telnet switches, terminal type, `TelnetOptions`), and extra telnet
    options, accepted too for every enabled Telnet trigger's option.

### After those

- ~~Editor assistance~~ (done, September 2026, §5, §19.8): code completion (commands, functions, predefined variables,
  `@variables`, `$locals`, Lua's `zs` API) with signature hints, folding of `{}` blocks, brace matching, F1 in the
  editor and cMUD's `stx` editor colours. Reformatting (Ctrl-M) followed in October 2026 with the menu bar, without
  the `pp…` options. Left: indentation guides, variable links, and the alias, window and pattern-wizard colours.
- ~~Debugger categories~~ (done, September 2026, §15): threads, line changes, ANSI codes, raw I/O with the telnet
  negotiation, sent text, variable changes, compiles, the class tree and a search.
- ~~Open a session offline, session icons and notes, restoring the open tabs and the window position, composite
  sessions~~ (done, September 2026, §10, §19.1). Left: session folders and Show All (M).
- Database window (L, §14) and reading cMUD database files (M).
- ~~`LogAfterTrig` and an ANSI log viewer~~ (done, September 2026, §12, §19.5): File › View Log… for text, ANSI and HTML.
- ~~Spell checking in the command line and the editor~~ (done, September 2026, §7, §19.3): the macOS spell checker or
  Hunspell with a bundled en_US dictionary; the editor's Check spelling with suggestions followed in October 2026.
  Left: auto-correct (S).
- ~~MXP `<FRAME>`/`<RELOCATE>` and the MXP preferences, the MSP sound list and the MXP tag table~~ (done, September 2026,
  §17, §19.13, §19.14). Left: FRAME's sizes and positions (S).
- Help navigation and topic links (M, §16).
- ~~Anti-spam, colour syntax on paste, program sounds, the other fonts, line spacing and wrap indent~~ (done, September
  2026, §19; the program sounds were already there). Left: the editor font (S).
- ~~The special-character switches (`*CharEn`)~~ (done, September 2026, §19.16).
- ~~Quick-create shortcuts~~ (done, September 2026, §7): a trigger (the Pattern Wizard) or an alias from the selection,
  Define Macro and Record Path, as menu commands. Left: make button, tab word, record alias, the colour picker (S).
- VT100 cursor and scroll regions (L, §17, §19.4): only needed for shells and a few MUDs. Character mode came in
  October 2026; left: its per-key lists and the VT100 keypad mode.
- MCP simpleedit, Pueblo, room shapes and icons (M, low priority). (The portal list and a spreadsheet view came with
  the map panel's menus, October 2026.)

---

## Appendix: online Feature Reference coverage (added from the online KB)

Every topic of the online [Feature Reference](https://forums.zuggsoft.com/modules/mx_kb/kb.php?page=3&mode=doc&k=2639)
(208 topics under the index page, KB ids in brackets) and the row or section of this page that covers it. The language topics are
described in [`zscript-language.md`](../reference/zscript-language.md), and the zMUD changes in
[`zmud-to-cmud-changes.md`](../reference/zmud-to-cmud-changes.md).

| Feature Reference topic | Covered by |
|---|---|
| Aliases [2693], Macros [2694], Functions [2893], Classes [2695], Events [2737], Menus [2701] | §1 (Aliases, Macros, Functions, Classes, Events, menu rows) |
| Variables [2691]: Local Variables [2646], Variable Types [2692], Indirect Variables [2696] | §2 |
| Triggers [2697]: Pattern Matching [2684], Auto Login [2676], Trigger Types [2891], Trigger Tester [2895], Multistate triggers [2993] | §1 (trigger rows), §6 (tester, AutoLog), §10 (Auto-login) |
| Buttons [2698], Gauges [2783], Status items [2788] | §9 |
| Paths [2699], Directions [2703] | §1 (Paths, Path editor) |
| Modules [2668], Windows [2669] | §1 (Modules and windows), §9 (Capture windows, Window with its own connection) |
| Packages [2640]: Editing [2663], Copy [2664], Create [2665], Loading [2666], Sharing [2667]; Shared Package Library [2641] | §5 (Package tabs, New and opened packages, Package properties, Saving edits), §11 |
| Package Editor [2642] and its 13 sub-pages (Editing Aliases … Editing Status items [2789], Terminology [2995]) | §5 (settings tree, panel per kind, XML tab, Compiled-code view in §3) |
| Docked Windows [2643], Customizeable Toolbars [2644] | §9 |
| Sessions [2674]: Edit Session [2838] (Session [2839], Character [2840], Files [2841]), MUD Connector [2675] | §10; the `.XLY` layout file of the Files page is part of "Docking and layouts" (§9) |
| Expressions [2683] | §3 (zScript v2); `zscript-language.md` §5 |
| Automapper Module [2763]: Configuration [2765] (Automatic [2772], Wizard offline [2773], Manual [2774], Overriding the Mapper [2775]), Creating and Editing [2766] (Editing your Map [2777], Map Object Properties [2778], Room Scripts [2779]), Using Zones [2767], Speedwalking with the Map [2769], Advanced Mapping [2770] (Improving Room Detection [2780], Shortcuts and Tricks [2781]) | §6 (mapper wizard), §13 |
| Database Module [2745] and its 16 sub-pages (views, quick filters, programming, column calculations, advanced usage) | §14; the column functions (`%sum`, `%stdev`, `%dblist`…) are in `zscript-coverage.md` |
| Syntax Checking [2785], Compatibility Report [2786] | §3, §5 |
| Tab Completion [2787] | §7 |
| Preferences [2791] and its 44 sub-pages | §18, §19 |
| Simutronics Support [2835], Pueblo Emulation [2836], MXP [2860], ATCP [2898] | §17 |
| Keyboard shortcuts [2857] | §5, §7 (Quick-create shortcuts, Other keyboard shortcuts) |
| Threads [2892] | §3 |
| Script Debugger [2918] | §15 |
| Timestamps [2919] | §8 |
| Lua Scripting [2920] and its 66 sub-pages (Lua command line, `echo`, `print`, `send`, `sendraw`, the `windows` table, the `zs` object and its zScript objects) | §4, §7 (Lua mode) |
