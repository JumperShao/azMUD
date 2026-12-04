# What azMUD leaves out

azMUD runs on Windows, macOS and Linux, so it cannot have the parts of cMUD 3.34 that only Windows provides. A few other
features are left out because they depend on Zuggsoft's services, or on cMUD behaviour that was never documented. This
page lists all of them, so you know what to change before you move a script or a habit over from cMUD.

Commands and functions that azMUD dropped still have a reference page, which explains why and what to use instead. azMUD
still accepts them, so an imported script loads and runs; the line shows a one-time "not supported on this platform"
message and does nothing.

For cMUD behaviour that azMUD changed rather than removed, see [Breaking changes](../scripting/breaking-changes.md).

## Windows-only integrations

**Dropped:**

- **DDE**: [[#DDE]], [[%dde]], [[%ddeopen]], [[%ddeclose]], [[%ddemacro]] and [[%ddepoke]]. azMUD also is not a DDE
  server, so other programs cannot send it commands with `#DDE CMUD CMUD "..."`.
- **COM (OLE Automation)**: [[%comcreate]] and [[%comactive]] cannot start or control other programs such as Word or
  Excel, and other programs cannot control azMUD through cMUD's COM interface. The predefined variables `%cmud` and
  `%session` (cMUD's COM objects) are not available.
- **Windows Script Host**: [[#MSS]], [[#SCRIPT]], [[#SS]] and [[%mss]]. Rewrite VBScript or JScript code in Lua
  ([[#LUA]]) or zScript. Triggers and aliases set to a Windows script language are imported, but do nothing when they
  fire.
- **zMapper and the COM map objects.** `%zmap` is always 0.
- **Windows desktop features**: taskbar icons and Minimize to Tray, rolling a window up, Windows skins and Office
  themes (azMUD has Dark, Light and System), turning NumLock on at startup, and Windows event sounds by number.

**Reduced:**

- [[%handle]] always returns 0: there are no native window handles to give out, and no plugin interface.
- [[#LAUNCH]] opens documents, folders and web or mail addresses with their default program. It never runs a program.
- [[#BEEP]] with a number plays the normal beep on macOS and Linux.
- [[#PLAY]] cannot play audio CDs or MCI devices, and [[#MEDIA]] ignores `back`, `eject`, `next`, `prev` and `step`.
- [[%comget]], [[%comset]] and [[#COM]] work on azMUD's own objects only: [[%url]], [[%sqldb]], [[%sql]] and [[%ref]].

## Commands and functions

**Dropped:**

- [[#PLUGIN]] and [[#FTP]]: cMUD 3.34 did not implement them either. azMUD has no plugin interface.
- [[#TEST]]: an undocumented internal cMUD command.
- [[#CMD]] names that are not in azMUD's list (`Theme`, `InstallPlugin` and others) report an unknown command.
- [[%pref]] names azMUD has no setting for are stored and read back, but do nothing.
- zMUD leftovers that cMUD had already dropped: `#GALIAS`, `#GVAR`, `[expr]`, `<text>` and `@@var`. (`%%1` is still
  there, with cMUD's meaning; see [Migrating scripts](../scripting/migrating-scripts.md).)

**Reduced:**

- [[#STYLE]]: `font:` and `size:` apply to the built-in styles only. User styles set colours and attributes.
- [[%roommob]] and [[%roomobj]] are kept while azMUD runs, not saved with the map (cMUD had nowhere to save them either).
- [[#SQLDB]], [[%sqldb]] and [[%sql]] use SQLite files in azMUD's data folder only. CMUDPro's MySQL, PostgreSQL,
  MS SQL, Firebird, Oracle and ADO drivers are not available, `ATTACH` is turned off, and the server, port, user name and
  password of [[%sqldb]] are not used.
- Files: scripts can read and write files only in the session's data folder ([[#FILE]], [[#READ]], [[#LOAD]],
  [[#HISTSAVE]], [[#DEBUGFILE]], [[#IMAGE]], [[#SEND]] with a file, [[%url]] downloads). cMUD accepted any path.
- [[%db]]'s third argument, [[%viewrec]]'s format and [[%dbget]]'s format are accepted and ignored.
- [[%format]]'s money type `m` has no currency sign, and [[%sort]] sorts as text only.
- [[#CAPTURE]] `0` captures one line, [[#CLR]] clears the whole scrollback, [[#WRAP]] without a column switches word
  wrap, and [[#SCROLL]] searches only the lines kept for scripts.
- [[#CONDITION]] has no state number: a new state always goes at the end.
- [[#MENU]] runs azMUD's menu items, so some cMUD menu paths do nothing.
- [[#MXPTRIG]]: MXP tags in [[#SHOW]] or [[#MXP]] text do not fire MXP triggers.
- [[#DBONLINE]] and [[#DBOFFLINE]] do nothing, as there is no database window.
- Class paths in stored scripts always use `/`; only the command line's class character can be changed.
- [[#VERSION]] shows the cMUD version azMUD is compatible with.
- Threads take turns on one script thread rather than running at the same time. Deep recursion (200 levels) and
  runaway loops (about a million passes) stop with an error, where cMUD hangs.
- Regular expressions use .NET's engine. A few PCRE-only constructs are translated or refused.
- [[%prompt]], [[%pick]] and [[%yesno]] cannot wait inside a gauge or an expression trigger.
- Lua is Lua 5.4 in a sandbox: no `io`, `os.execute`, `os.exit`, `os.getenv`, `os.remove`, `os.rename`, `debug` (except
  `debug.traceback`), binary chunks, C modules, `module()` or `setfenv(0, ...)`, and files can be read only from the
  profile's scripts folder and the shared `common/` folder. See [Lua scripting](../scripting/lua.md).

## Protocols

**Dropped:**

- **GSL** (Simutronics' retired protocol): [[%gsl]] and the GSL preferences.
- **ATCP**: games that used it moved to GMCP. A telnet trigger on option 200 can still read its data.
- **MrTerm** emulation and **SSH** connections (azMUD has TLS).
- **Server-assisted tab completion**, which cMUD never documented.
- DNS retry settings and web proxy fields: azMUD uses the system's resolver and proxy.

**Reduced:**

- **MXP**: the local MXP/HTML, forced remote MXP, show-unknown-tags and capture-MXP switches, and the element, entity
  and tag editors in Preferences, are not available.
- **Pueblo**: no Pueblo HTML layout, no `xch_sound`, `<xch_page>` is ignored, Pueblo's `<IMG>` is not shown and
  image-map commands are echoed.
- ANSI colour, control codes, TCP keep-alive and CR LF line ends are always on. MSP and its telnet option share one
  switch.
- Character mode: Alt-keys are not sent as ESC+key, and the keys that never send control codes cannot be edited.
- Control codes are shown only in the [[#DEBUGFILE]] log, not on screen.

## The database module

**Dropped:**

- The **Database window**: its grid, form editing, view designer, filter panel and CSV import and export. The toolbar's
  DB button and the Database menu are left out.
- Opening a database with the session. Use [[#DBLOAD]] in an `onLoad` event.
- Room Properties › Contents › **Add**, which needs the database window.

**Reduced:**

- The database commands work on azMUD's own SQLite files. cMUD's `.db` and `.dbd` files are not read. Fields have no
  types, number formats or formulas, and are created when a record first uses them. [[#DBLOAD]] of a missing database
  creates it.

## The mapper

**Dropped:**

- Room shapes and icons are read from cMUD maps but not drawn.
- In Room Properties: Null Link, Generate Name from Desc, Room Name at the beginning or end of the line, Pause when
  speedwalking, the room border and a link's offset (links are always centred on the room's edge).
- Customising the mapper's toolbars, Lock Toolbars and Relink Link.
- Binary `.zfg` mapper configurations: importing reads only the prompt pattern, and Config import refuses them.
- Map configuration: paragraph numbers and start lines for the room name, description and exits; Match Room Name at
  Start of line, Match partial room name, Ignore case and Parse vNum; Use short exit names, Single character exits,
  Use entire exit paragraph and the exit keywords; No Prompt, Complex prompt, Number prompt and zScript prompt patterns;
  Allow speedwalking in Map mode; Use Room ID value instead of vNum; automatic door creation.
- Appearance: the symbol in Pause rooms, a current-room marker colour, and the overall hue controls.

**Reduced:**

- Grid spacing comes from the zone's grid. The walked path is always shown. The map saves itself every minute.
- Automatic step confirmation is lenient: a room that does not match still confirms a step.
- Scripts cannot change a locked map (Edit map off), except to open and close portals. See
  [Breaking changes](../scripting/breaking-changes.md#by-design).

## The user interface

**Dropped:**

- Customising toolbars and menus, and moving, docking or floating the command line's toolbar. [[#MENU]] items go on the
  right-click menu and a Scripts menu instead.
- The **Library** button (Zuggsoft's shared package library) is shown but disabled. The DB and FTP buttons are left out.
- Menu items for Print Setup, the thesaurus, the database, FTP, the message log, Windows themes, licences, updates and
  Zuggsoft's web pages. Help links to the online knowledge base instead of an offline viewer.
- A window with its own connection, window-owned triggers and aliases in capture windows, and tiling session windows
  (azMUD uses tabs and docking).
- The MUD Connector list and the update check.
- Backup copies of settings files (saves are safe against crashes, and [[#BACKUP]] still works).
- The style tree in Preferences: per-style bold, underline and italic, user and MXP styles, and syntax styles of other
  languages. Aliases and window names are not highlighted in the editor.
- Hover to evaluate and double-click to edit a variable in the editor.
- Translations of the interface.
- Publishing modules and per-module package visibility, and preferences inherited per module or window (azMUD has the
  session and All sessions).
- A package's author and modified date.
- zMUD's chat (zChat, MudMaster), which cMUD 3.34 did not have either.

**Reduced:**

- Pasting several lines always sends them as separate lines. The syntax check, scroll bars, command history and tab close
  buttons are always on. Spell checking underlines words but offers no suggestions.
- [[#PW]] and no-echo input are hidden in the output, but other lines that contain the password are not.
- The package editor's Compiled Code tab shows azMUD's parse tree, not cMUD's byte code.
- [[#GAUGE]] shows gauges in the status strip by default.

## Importing from cMUD and zMUD

**Dropped:**

- Packages from the cMUD 1.x and 2.x betas: open and save them once in cMUD 3 first.
- cMUD record databases (`.db`, `.dbd`), session list folders and zMUD's installation wizard (import each `.MUD` file on
  its own; `DEFAULT.MUD` is not merged). A zMUD `.MUD` file's child windows, colours, speed menu, tab completion and
  preferences are not read.

**Reduced:**

- Package columns azMUD has no use for are kept as they are and written back when you export to cMUD.
- Exporting to cMUD cannot write azMUD-only features ([[#ELSE]], [[#ELSEIF]], the `azmud` Lua library, the Expression
  variable type and a few trigger options); the export warns about each one.

See [Importing settings](importing.md) and [Coming from cMUD or zMUD](../scripting/migrating-scripts.md).
