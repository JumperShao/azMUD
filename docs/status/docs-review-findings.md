# Findings from writing the documentation site (October 2026)

Writing and reviewing `pages/` (the online documentation) meant checking every command, function, window and tutorial
step against the code. These are the things found along the way that look like **bugs, unintended deviations from
cMUD, UI inconsistencies or stale internal docs**. The documentation describes azMUD as it behaves today (with
"Differences from cMUD" sections), so fixing any of these means updating the matching page too (the page is named in
each item where it is not obvious).

Legend: **Bug** = likely wrong, **cMUD** = deviates from cMUD's documented behaviour, **UI** = inconsistent or
confusing interface, **Docs** = an internal doc is out of date, **Q** = a decision for the maintainer.

## Resolution (October 2026)

The findings were worked through to bring azMUD back in line with cMUD, except where the maintainer had asked for the
azMUD behaviour (the locked map refusing script changes apart from portal state, `%roomtype` alongside cMUD's
`%roomkind`, mazes, Pause rooms, `#RUN`, a line per speedwalk step, Force Entry as bit 4). What changed for users is
on the site's Breaking changes page (`pages/docs/scripting/breaking-changes.md`).

**Fixed:**
- Engine: 1 (`%eval`), 3 (`#ABORT` ends a loop), 6 (`#WAITFOR` matches prompts), 7 (`notrig` through waits), 8
  (`#BUTTON` toggles), 9 (`#STEP` leading `.`), 10 (colour attributes 8/128/256/512/1024), 11 (`#SAY`/`#ECHO` fire
  triggers, later triggers see the original line, `#COLOR`/`#GAG` act on the last line).
- From 13: `%numkeys`/`%iskey` record numbers, `%time` quoted text, `%class` window/module types.
- From 14: `#BEEP n`, `#ECHO` to the focused window, `#DESCRIBE` contents, `#CMD` names, `#DEFAULT` position 10,
  `#MXPTRIG Prompt|NoCr`, `#MXP 0`, `#MEDIA rewind`, `#FIRE` on the screen line, `#MENU` paths, `#KEY <ALT-D>=`,
  `#SEND` file prefix/suffix, `#REGEX` `\a` `\h` `\p`, `#SESSION` third argument, `#STYLE eolfilled`, `#UPDATE` type,
  `%dicedev`, `%format` bad type, `%setglobal` written on exit/`#SAVE`, `%priority`, `%yesno` buttons, `%window(n)`,
  `%btncol` on gauges, `%roomlink`'s fourth parameter, duplicate `%db`/`%sum` registrations.
- User interface and internal docs: the texts, portal Cost 1, `onWalkPause` on arrival, `#HELP`, the READMEs.

**Left as they are** (cMUD's documentation does not say what cMUD does, so a change would be a guess; each page's
"Differences from cMUD" section describes azMUD's behaviour): 2 (rest-of-line expressions), 4 (`#BREAK` outside a
loop), 5 (`#ADDITEM` case), 12 (the strings false/no/off — the comment was corrected), `%walk` to the current room,
the class `remove` option, `#CAPTURE 0`, `#CONDITION` state number, `#CASE 0`, `#DEBUG` default, `#DOOR` stub,
`#SENDRAW`, `#REPEAT` limit, `#SAVE` file name, `#WRAP`, `#TRIGGER` display form, `%ansi` bright background, `%isfloat`,
`%match`, `%find`, `%json`, `%arrget`, `%stdev`, `%random`, `%right`, `%dups` case, `%string` quotes, `%proper`,
`%roommob`, `%portal`/`%roomcol`, the previous-value returns. `#GAUGE`'s caption already matches cMUD (quote the
caption to keep variables). `#SQLDB` (SQLite only) and the locked map (13, **Q**) are by design.

## zScript engine

1. **Bug** `%eval` only re-evaluates a quoted argument: `%eval(@formula)` returns `50*2` unchanged
   (`src/AzMud.ZScript/Functions/StringFunctions.cs:139-146`, whose comment says expanded strings are evaluated too).
   Imported scripts that store formulas in variables likely break. Page: `reference/functions/eval.md`.
2. **cMUD** Expression parameters drop extra words without a warning: `#MATH x 2 * 2` stores 2, `#EVALUATE 7 / 2`
   shows `7 / 2` (`ScriptParser.cs:197-206` only joins the rest of the line when `RestFrom` is set). cMUD most likely
   reads the whole rest of the line. The docs tell users to parenthesise.
3. **Bug** `#ABORT` inside `#LOOP`/`#WHILE`/... acts like `#CONTINUE`: `RunNestedAsync` turns `Abort` into `Normal`
   (`Interpreter.cs:104-108`), so the `Flow.Abort` arm in `FlowCommands.cs:139` is unreachable; the `#nn` repeat form
   (`Interpreter.cs:248`) does leave the loop, and has no million-iteration limit.
4. **cMUD** `#BREAK`, `#CONTINUE`, `#RETURN` outside a loop/function end the script silently (`FlowCommands.cs:32-41`).
5. **Bug** `#ADDITEM`'s duplicate check is case-sensitive (`VariableCommands.cs:231`, `IndexOfExact`) while `#DELITEM`
   and `%ismember` ignore case.
6. **cMUD** `#WAITFOR`'s temporary trigger fires on complete lines only (`FlowCommands.cs:451`), so cMUD login scripts
   such as `#WAITFOR {^Password:}` (a prompt without a newline) can hang.
7. **Bug** `notrig` stops covering a script at its first wait (`TriggerProcessor.cs:774-785`).
8. **Bug** `#BUTTON id` on a toggle picks the script by the setting's Enabled flag instead of the toggle's state and
   never flips it; `#BUTTON n 0|1` redefines the caption instead of setting the state (`SettingCommands.cs:671-690`).
9. **Bug** `#STEP path` does not strip a leading speedwalk `.` (`MapperCommands.cs:258`; compare line 281).
10. **cMUD** Colour attributes: `Colors.FromAttribute` (`Colors.cs:134-141`) treats +128 as blink and drops reverse
    (256) and underline (512); cMUD reads 159 as bold white on blue.
11. **cMUD** `#SAY`/`#ECHO` text never reaches triggers (`ClientSession.cs:842`); later triggers do see `#SUB`'s
    replacement (`TriggerProcessor.cs:763`); `#COLOR`/`#SUB`/`#GAG` without a pattern do nothing outside a trigger
    (cMUD acts on the last line).
12. **Bug** A variable holding `false`, `no` or `off` counts as true (`ZValue.cs:150-164`), against the method's own
    doc comment.
13. Smaller:
    - `%walk` to the current room returns `.` (`PathFinder.cs:238`, `Speedwalk.cs:124`).
    - `%numkeys`, `%item`, `%numitems` do not resolve `1sa`-style record numbers (`ListFunctions.cs:126,139`).
    - `%time`'s 12-hour detection also scans quoted literal text (`TimeFunctions.cs:26-27`).
    - `%class(name, window)` gives -1: there is no `window` type (`SettingCommands.cs:507-548`); the class option
      `remove` is stored but nothing acts on it.
    - **Q** Setting a room property on a locked map aborts the whole script ("The map is locked…") rather than failing
      quietly (`MapFunctions.cs:437-440`, `ZScriptEngine.cs:744`). Possibly intended.
14. Deviations found by the reference writers (documented on each page under "Differences from cMUD"; listed so they
    can be reconsidered):
    - `#BEEP` ignores its number; `#CAPTURE 0` captures one line (cMUD: a block to the next blank line); `#ECHO` goes
      where `#SAY` does (cMUD: the focused window); `#CONDITION` has no state-number argument; `#DESCRIBE` omits room
      contents; `#DOOR` adds a stub when there is no exit; `#CMD` supports a subset of names; `#DEFAULT` ignores
      position 10; `#DEBUG` is on by default.
    - `#MXPTRIG` fires only on closed elements (no `Prompt|NoCr` open-tag form); the `#MXP` 0/1 secure prefix has no
      effect; `#MEDIA` next/prev/eject/rewind/step do nothing; `#FIRE` discards `#COLOR`/`#SUB` changes; `#MENU`'s
      execute form only knows UI commands and `Mapper|…` paths; `#KEY <ALT-D>={cmd}` is not parsed as a command.
    - `#SEND file` ignores prefix/suffix; `#REGEX`'s `\a`, `\h`, `\p` are .NET's, not cMUD's; `#SESSION`'s third
      argument is ignored; `#SENDRAW` = `#SENDPROMPT` (no newline); `#REPEAT` stops above 1,000,000; `#SQLDB` is
      SQLite-only; `#SAVE` ignores a file name.
    - `#WRAP` with no column toggles wrapping; `#STYLE` does not parse `eolfilled` for user styles and applies
      font/size only to the built-in styles; `#WAITFOR` sets `%pat(n)` not `%1`; `#TRIGGER` with only a pattern
      overwrites an existing trigger (cMUD shows it); `#UPDATE` ignores the item type; `#TIMER`'s margin is at least
      1 s; `#ZONE` creates a missing zone.
    - `%dicedev` uses √(x·(y²−1)/12) while cMUD's example (2.04 for 2d6+2) fits √(x·(y−1)²/12); `%format` copies a bad
      type letter through, treats `m` as `n`, accepts `%` as a field start; `%expand` stops after 32 passes;
      `%isfloat(3)` is 0; `%dups`/`%ismember`/`%iskey`/`%isvalue` ignore case; `%match` returns the 1-based position;
      `%find` is a contains-match and errors if the view is closed; `%json` parses only `{`/`[` text.
    - `%arrget`: cMUD's own example contradicts its zero-based rule (azMUD is zero-based); `%comget`/`%comset` work on
      azMUD's objects only (members case-insensitive); COM/DDE are removed on every platform; `%db`/`%dbget` ignore the
      "formatted" argument; `%db` and `%sum` are registered twice (`ListFunctions` and `DatabaseFunctions`, the latter
      wins, so the former's notes are dead); `%btncol` works on buttons only; bit functions are 64-bit; `%countlist`
      keys ignore case; `%ansi` sends a bright background as plain 47; `%clip` needs a UI.
    - `%pref` returns the previous value when setting; `%priority` searches classes first; `%pos`/`%regex`/`%subregex`/
      `=~` ignore case while `%replace`/`%remove`/`%quote` do not; `%portal` returns a key, not a `%roommode`-formatted
      number; `%roomcol` reads back a BGR number; `%proper` capitalises only the first character.
    - `%roommode` defaults to 1 (keys) and returns the previous mode; `%vartype` returns the previous type; `%yesno` with
      no buttons shows Yes/No (cMUD: Yes/No/Cancel); `%window` matches by prefix and has no `%window(number)`;
      `%roomlink`'s fourth argument works but the table declares three; `%roommob`/`%roomobj` are kept in memory only;
      `%string` adds no quotes; `%setglobal` writes the globals file on every change; `%stdev` is the sample (n−1)
      deviation ×100.
15. **Q** `%portal(name, room)` creates a portal but does not get the Edit-map exemption that `#PORTAL` has (only
    `%portalenable`/`%portalenabled`, `#PORTAL` and `#UNPORTAL` work with the map locked). Should it?

## User interface

- **Bug** A `#GAUGE` caption with a variable (`HP @hp`) is not re-evaluated: at 18 HP it reads "HP 100 18/100".
- **UI** The Door Name prompt and the Room Properties hint call the door name `%1` of the door command; Link Kinds and
  Map Preferences (correctly) say `%1` is the direction and `%2` the door name.
- **UI** Room Properties › Exits › Door Locked is only drawn; the unlock script comes from the link's kind, so the two
  can disagree.
- **UI** Room Types…, Portals… and Link Kinds… exist only in the map panel's own Edit menu, not the main Edit menu; the
  Room Properties pages are unlabelled icon tabs (tooltips only).
- **UI** The toolbar's Library button is always disabled; TLS is set only in Preferences › Network › Connection, not the
  session dialog; `--loopback` has no UI; the loopback world sends no GMCP vitals (the tutorials fake prompts with
  `#SHOWPROMPT`).
- **UI** A toggle button's "Caption when on" is stored as `OffCaption`.
- **UI** The package editor's variable Type list shows the raw names (StringList, Record, ExpandedString).
- **UI** `#HELP` without a UI points to `docs/reference/zscript-commands.md`; it could point to the documentation site.
- **UI** Stale menu names in messages and help: `SessionMapper.WalkTo`'s "location unknown" message and the ShowOutput
  help (`MapPreferenceCatalog.cs`) say "Set as Current Room" (the item is **Set Current Position**); the DoubleSpeed
  help says "Walk Here" (the item is **Speedwalk to room**).
- **UI** `RoomPropertiesWindow.axaml`'s Room type hint says "what %roomkind returns"; it is `%roomtype` (`%roomkind`
  adds the flag bits).
- **UI** One toggle, three spellings: "Edit Map" (the map menu, `MapPanel.axaml.cs:350`), "Edit map" (tooltips, the
  docs) and "Map Edit Mode" (Tools › Map).
- **UI** A new portal starts at Cost 0 though the Portals dialog says "at least 1" (the path finder treats 0 as 1).
- **UI** `#WALK`/`#RUN` say "pauses in a Pause room" and raise `onWalkPause` when the walk starts; the map's walks
  (`SessionMapper`) do both when the walk reaches the Pause room.
- **Bug** On a map with no file `MapService.MapQuery` returns an empty list while `QueryRooms` returns null; only the
  in-memory fallback in `MapQuery.Run` makes `%mapquery` work there.
- **Q** `#ALL` passes its block unexpanded (`UiCommands.cs:110-114`), as cMUD does, so a calling alias's `%1` and
  `$locals` never reach the other sessions. Documented; worth keeping in mind.
- **Q** The FAQ links issues to `github.com/peter-dolkens/azMUD`; make sure the repository is public (or change the link)
  before the site is published.

## Internal docs out of date

- `src/AzMud.ZScript/README.md`'s deviation row on `%maplocked` says scripts can still edit a locked map; since
  October 2026 they cannot, except portal state.
- `src/AzMud.App/README.md` describes the Move dialog as picking a level (it has dX/dY/dZ, Use grid, Absolute, Apply,
  Undo) and lists "Pause when speedwalking" as disabled (it is live).
- `src/AzMud.App/README.md` also says Tools has Make Trigger from Selection…/Make Alias…/Define Macro… (they are
  Actions › Make Trigger…, Make Alias…, Define Macro Key…), that the split scrollback is in the View menu (it is
  Layout › Split Window), and that Scripting › Packages is not shown (it is), and names the Speedwalk run command's
  page as Scripting (it is Scripting › General Scripting).
- `docs/reference/zscript-functions.md` says `%url`'s `Params(...)`/`PostParams(...)` ignore their arguments; they work
  (`UrlTests`).
