---
title: Breaking changes
description: Changes in azMUD that can make an existing script behave differently, and the places where azMUD deliberately differs from cMUD.
---

# Breaking changes

azMUD aims to run cMUD scripts exactly as cMUD did. When it finds a place where it does not, it changes to match cMUD,
and that can change what an existing script does in azMUD. This page lists those changes, release by release, and the
few places where azMUD differs from cMUD on purpose.

Each entry says what changed, what to look for in your scripts, and what to do.

## Since v0.2.17 { #v0-2-18 }

These changes follow the cMUD source code, Zugg's own release test script (which azMUD now passes except where cMUD
3.34 itself changed since: bare `true` in [[%if]] is 1, as 3.34 has it) and checks run in cMUD 3.34 itself.

### Variables

- **An Auto variable that looks like an expression is worked out when it is read**, as in cMUD. `5-3` reads as 2,
  `100/@temp` as 20, a value starting with `@`, `%`, `(` or `-` is evaluated, and other text with `@` or `%` in it is
  expanded (`hi @who` reads as `hi Zugg`). *Look for* variables that hold text from the MUD such as `10/20` or
  `-5 hp`: store them in quotes (`#VAR hp "10/20"`) or give them the String type.
- **[[#VARFUNC]]'s delimiters set its type**: `{...}` is String (expanded) as before, `"..."` a literal, `(...)` a
  number, and no delimiter is Auto, so `#VARFUNC B @A+1` reads as 2 (before, `1+1`).
- **A braced value is String (expanded)**, as cMUD 3.34 does (checked in cMUD itself): `#VAR x {...}` and
  `x = {...}` expand the value when it is set and again when it is read if it still holds `@` or `%`, and never work it
  out as an expression (`#VAR bs {5-3}`, then `@bs*2` is 0; use [[%eval]]). [[%vartype]] gives `string`. Before, the
  type was String (literal).
- **[[%expand]]'s level counts variable lookups**: `%expand(@c,1)` is the variable's stored text, one level further
  per extra lookup. Before, each level expanded the whole text once.

### Aliases and settings made by scripts

- **`%%1` reaches the creating alias's argument, and `%1` in a nested block stays as written**, as in cMUD:
  `#ALIAS make {#ALIAS %1 {cast %%1 %1}}` then `make heal` creates `heal` as `cast heal %1`. Before, every `%1` was
  filled in and `%%` became `%`. *Look for* scripts that create aliases, triggers or buttons and use `%1` inside the
  new setting's commands; use `%%1` for the creator's argument, or a local. zMUD scripts can turn on Preferences ›
  Scripting › **zMUD compatibility: %1 and %%1 in settings made by scripts**.
- **`%1` in a trigger pattern is a wildcard**, even when an alias creates the trigger: `{%1 follows you}` captures the
  name. Before, it matched the text `%1`, or took the alias's argument.
- **`${name}` in a trigger pattern is filled in when the trigger is created** (`$a=123;#TRIGGER {${a}test}` stores
  `123test`).
- **An alias argument that starts with `(` is worked out**: `sh (@a+1)` passes 124 when `@a` is 123. Before, the text
  with its parentheses was passed.
- **`%-1`, `%-2`... are the parsed arguments joined with single spaces**: quotes are removed and runs of spaces become
  one. Before, they kept the text as typed. Turn off the alias's Parse arguments option for the typed text.

- **A `( ... )` word in a command's text is worked out** (checked in cMUD 3.34): `#SHOW a (1+2) b` shows `a 3 b`,
  `#SAY (@hp)` the value, `#SHOW (abc)` just `abc`, and a function argument in brackets too (`%concat((1+2),x)` is
  `3x`). Before, the text kept its brackets. Braces or quotes keep them: `#SHOW {(1+2)}`.
- **[[%alias]] expands the alias's text** with its extra arguments as `%1`, `%2`... (missing ones empty), variables and
  functions included: with `#ALIAS hw2 {say %1 and %2}`, `%alias(hw2)` is `say  and `.

### Files and special characters

- **[[%read]] by line number moves the read position**, so the next `%read(1,0)` gives the following line, and
  [[#WRITE]] starts reading from the top again. [[%read]] and [[%grep]] fill in `%3`, `%4`... from their extra
  arguments, and `%grep` searches from the read position.
- **[[%char]] translates all ten special characters** (`!` is the history character, `&` the database character...),
  no longer `~` and `` ` ``, and gives the first character of other text (`%char(x)` is `x`).
- **[[#DEFAULT]]'s positions follow cMUD's**: 10 is the database character, 11 the class character (was 10), 12 the
  line escape (was 11). `%def` lists all twelve.

### New switches

- **#READ works statement by statement** (Preferences › Scripting › cMUD Compatibility): cMUD's way of reading a
  script file. azMUD still runs each line by itself unless it is on, or the script is in a package loaded from cMUD.
- **zMUD compatibility: %1 and %%1 in settings made by scripts** (Preferences › Scripting › General Scripting): zMUD's
  meaning of `%1` and `%%1`, for old zMUD scripts.

## Since v0.2.14 { #v0-2-15 }

**aMUD is now azMUD**, and the names it uses on disk and in scripts changed with it. azMUD does not look for the old
names, so after upgrading from aMUD 0.2.14 or earlier:

- **Your data folder is `~/.azMUD`** (was `~/.aMUD`). *Do this:* quit the app, rename `~/.aMUD` to `~/.azMUD`, then
  start azMUD. Without that it starts with no sessions or settings.
- **Session and package files end in `.azmud.json`** (were `.amud.json`). *Do this:* rename each
  `~/.azMUD/sessions/<session>/session.amud.json` to `session.azmud.json`, and any `.amud.json` package you keep.
- **The Lua API is `azmud.*`** (was `amud.*`). *Look for* `amud.` in your Lua scripts and change it to `azmud.`.
- **Environment variables start with `AZMUD_`** (`AZMUD_HOME` was `AMUD_HOME`).
- **Saved passwords are not found**: they are stored under the name azMUD now (aMUD before). *Do this:* type each
  password again in the session's settings, with "Save the password" on.
- **On macOS the app is `com.azmud.client`**, so macOS treats it as a new app: it asks again for the permissions aMUD
  had (notifications, the Keychain).
- **The Claude assistant's tools are `mcp__azmud__…`** (were `mcp__amud__…`). *Look for* `mcp__amud__` in your Claude
  Code settings' allowed tools and change it to `mcp__azmud__`.
- **MUDs see `azMUD`** in GMCP's `Core.Hello`, MXP's `<VERSION>` and TTYPE. A MUD script that checks for `aMUD` needs
  the new name.

The icon also changed: azMUD asks which one you want the first time it starts, and **Preferences › User Interface ›
Window options › App icon** changes it later.

## Since v0.2.13 { #v0-2-14 }

- **A direction typed towards a door opens the door first**, as cMUD does (checked in cMUD 3.34): from a room whose
  north link is a door, `n` sends the door string (`open n`) and then `n`. Door strings run as commands, so an alias such
  as `opendoor %1 %2` works. Before, only walks opened doors. Map Preferences › Strings and Doors › "Open doors while
  walking" turns it off for walks and typed moves alike.
- **`%1` in a door string is the short direction** (`open n`, as cMUD sends it), not the long one (`open north`).
- **Auto Door creation is cMUD's `AutoDoor`**: with it off, an exit the MUD shows as closed (`(north)`) is no longer
  mapped as a door. "Open doors while walking" now has a key of its own, so a map that had `AutoDoor` off opens doors
  again until you untick it.
- Pasting text copied from the output with colour syntax on no longer adds a colour code for the colour the text starts
  in; Shift with the paste pastes it without colour codes.

## Since v0.2.12 { #v0-2-13 }

These changes bring azMUD in line with cMUD 3.34. If you wrote scripts in an earlier azMUD, check the ones that use
these features.

### Display and triggers

- **[[#SAY]] and [[#ECHO]] text now fires triggers**, as in cMUD (only colour codes and MXP tags in it are
  interpreted). A trigger that matches text your own `#SAY` shows now runs. *Look for* triggers whose patterns match
  your own messages; a trigger that `#SAY`s text matching itself is stopped by azMUD's nesting limit. [[#PRINT]]'s text
  still never fires triggers: use it for messages that must not.
- **[[#ECHO]] shows its text in the window that has the focus** (cMUD's help), not always in the script's own window.
  Use [[#SAY]] to show text in the script's window.
- **After a [[#SUBSTITUTE]], later triggers match the line as it was received**, not the replaced text ("substituted
  strings are not processed by further triggers"). *Look for* a trigger chain where one trigger relied on another's
  `#SUB` text; match the original text instead.
- **[[#COLOR]] and [[#GAG]] without a trigger act on the last line received** from the MUD. Before, they did nothing
  outside a trigger.
- **[[#FIRE]]'s triggers act on the line on screen**: what they colour, replace or gag is the line that fired the
  calling trigger (or the last line received), and text they `#SAY` is shown.
- **Colour attribute numbers follow cMUD's table**: +8 bright, +128 bold, +256 underline, +512 blink, +1024 reverse
  (before, +128 was blink and underline and reverse were dropped). `#COLOR 159` is bold white on blue, and
  `%color(bold)` is now 128. *Look for* numeric colours above 127 in [[#COLOR]], [[#CW]], [[%color]] and [[%ansi]].

### Scripts

- **[[%eval]] evaluates text it is given from a variable or function**: with `#VAR formula {@hp*2}`,
  `%eval(@formula)` is a number, where it used to return the text unchanged.
- **[[#ABORT]] inside a loop's commands ends the loop** (cMUD: it aborts the current block, such as the current
  `#LOOP` block). Before, it ended only the current pass, like [[#CONTINUE]]. Use `#CONTINUE` for that.
- **A `notrig` trigger keeps the other triggers off until its script ends, through any [[#WAIT]]**, as cMUD's help
  says. Before, they came back at the first wait. A [[#WAITFOR]] in that script still sees the MUD's text.
- **[[#WAITFOR]] also matches prompts** (text with no end of line yet), so `#WAITFOR {^Password:}` works on a login
  prompt.
- **[[#BUTTON]] on a toggle button flips it and runs the matching command**; `#BUTTON n 0` and `#BUTTON n 1` set its
  state. Before, `#BUTTON n 0|1` replaced the caption.
- **[[%setglobal]] values are written when azMUD exits or on [[#SAVE]]**, to `globals.ini` in azMUD's data folder (cMUD:
  "not actually written until CMUD exits"). Before, every change was written at once, and the file was not kept by the
  app at all.
- **[[%priority]] without a type searches triggers first**, then the other settings.
- **[[%yesno]] without buttons shows Yes, No and Cancel**; Cancel gives 0, like No.
- **Regular expressions: `\a`, `\h` and `\p` mean a letter, a hex digit and `|`**, as in cMUD's [[#REGEX]] help
  (before, `\h` was a space or tab, as in PCRE). This applies to [[#REGEX]], [[%regex]] and [[%subregex]].
- **[[%dicedev]] uses cMUD's formula**, in single precision and not rounded, as cMUD 3.34 gives it: `%dicedev(2d6+2)` is
  2.04124140739441 (cMUD's help rounds it to 2.04).
- **[[%format]] returns empty for a field with a letter that is not a format type**, as cMUD's "any error … return
  null".
- **[[#SEND]] with a file adds the prefix and suffix to each line**, exactly as written (no space is added).
- **[[%roomkind]] is cMUD's again**: a number of 64 or more is the type plus 64 (Force Entry) and 128 (Do Not Enter),
  even when the map has a room type of that number. Use [[%roomtype]] to set a room's type by number or name, and
  [[%roomforceentry]], [[%roompause]] and [[%roomdonotenter]] for the flags.
- **Force Entry is stored as cMUD's room flag (bit 4)**, read from and written to cMUD maps as cMUD does.

### Expressions (checked against cMUD 3.34 itself)

azMUD ran the same scripts through cMUD 3.34 and azMUD side by side. These rules now follow what cMUD did, where the help
was silent or said otherwise. Where what cMUD did is a bug (case-sensitive comparisons, dividing by zero giving 0 and
others), azMUD keeps the expected behaviour and offers cMUD's as a switch: see
[where azMUD differs on purpose](#by-design).

- **A quoted literal is text, never a number.** `"2"*"3"` is 0, `1+"2"` is 12, `"1.5"+1` is 1.51, `"2"=2.0` is 0 and
  `"10">"9"` compares text (0). A variable that holds `5` is still a number: with `zn = "5"`, `@zn+1` is 6. *Look for*
  numbers written in quotes in expressions, such as `#IF (@count > "10")`; drop the quotes.
- **Only `true` and `false` are constants** (1 and 0, in any case). `yes`, `no`, `on` and `off` are ordinary words:
  `#IF (no)` is true, `1 = yes` is 0, `%if(1,yes,no)` is `yes`, and `#VAR v true` stores 1. *Look for* conditions
  like `#IF (@flag = on)` written for values such as `yes` or `1`.
- **XOR binds tighter than AND and OR**: `1 xor 0 and 0` is 0, `1 or 1 xor 1` is 1.
- **`=~` gives the position of the match** (`"abc" =~ "c"` is 3), still 0 when it does not match. There is no `!~`
  operator: use `!("abc" =~ "z")`.
- **An unquoted function argument loses its spaces in an expression**, because cMUD reads it as an expression:
  `%upper(a b)` is `AB`, and in `zr = %additem(x,{kill orc|b c})` the braced list becomes `killorc|bc`. As a bare
  command argument the spaces stay (`#VAR zr %upper(a b)` is `A B`), and quoted or `{braced}` text keeps them
  (`%upper("a b")`). *Look for* function arguments with spaces and no quotes; quote them.
- **In a trigger, `%0` is the captured text**: empty for a pattern without parentheses, `%1` for `^hp (*)$`. Use
  [[%line]] for the whole line.
- **`%i` is the outermost loop's counter and `%j` the next one in**, for [[#LOOP]] and [[#FORALL]]. *Look for* nested
  loops that use `%i` for the inner loop; use `%j` there.
- **A line that does not compile does not run at all.** An unknown function (`%nosuch()`), an unknown `#command`, a `!`
  right after a value (`zr = abc !x`, and so `"abc" !~ "z"`), an argument that is only `=`, `=~`, `||` or `not`
  (`#VAR v 1 = yes`), or a condition that starts with `.` (`#IF (.5)`) stops the whole line or script, and is reported.
  Before, azMUD ran the rest. `#ALIAS` with such a body creates nothing. A command line whose first word is not a command
  or alias is still sent to the MUD as typed (the smart command line).
- **AND and OR give the left side when it decides**: `abc or 0` is `abc`, `off or no` is `off`, and `"" and 1` is "".
  Otherwise they give 1 or 0, as before.
- **A single `&` or `|` is AND or OR inside a condition** ([[#IF]], [[#WHILE]], [[#UNTIL]]): `#IF (1 & 0)` is false.
  Elsewhere it is text: `zr = 1 & 0` stores `1 & 0`.
- **Text that is not an expression stays text, as cMUD keeps it**: a word that starts with a letter goes on through a
  hyphen (`abc-def`, `a-1`); a value that starts with `.` is stored as written (`zr = .5+.5`); `zr = (1 & 0)` stores
  `1 & 0`.
- **Inside quotes `~` is plain text**: `"a~b"` is `a~b`, and `"a~"b"` is `a~` followed by `b"`. Outside quotes it still
  escapes the next character.
- **`%%` is kept as written** (`50%%` stays `50%%`; before, it gave `50%`).
- **A key on a value that does not have it is empty**: `@who.How are you` is ` are you` when `@who` is `Bob`. A
  variable that does not exist keeps the key as text, without a method's arguments (`@nomsg.Add(2,3)` is `.Add`).
  `%{i}.corpse` still gives `1.corpse`.
- **A variable name is looked up in the root class, then in the classes starting with the last one created**, as
  cMUD's help says. Before, azMUD took the first class in the tree.

### Functions and commands (checked against cMUD 3.34 itself)

- [[%round]] rounds halves to the even number: `%round(2.5)` is 2, `%round(-2.5)` is -2.
- [[%isnumber]] is 0 for a number with a decimal point (`%isnumber(1.5)`); use [[%isfloat]] for those.
- [[%begins]] and [[%ends]] are case-sensitive.
- [[%vartype]] returns the type's name (`auto`, `literal`, `stringlist`, `record`...) and "" for no variable; it
  still sets a type from a number or a name.
- [[%pref]] returns the value after the call (`%pref(HistoryNum,20)` is 20), and the character preferences are
  character codes: `%pref(iClassChar)` is 47, and `%pref(iComChar,35)` sets `#`.
- [[%pathcompress]] and [[%pathreverse]] start with the speedwalk character (`.3new`), and a command after directions
  starts a new speedwalk: `.4e;.(escape storm)es`. Map paths ([[%pathfrom]], [[%walk]]) are written the same way.
- [[%roomexit]] lists every exit of the room, unexplored ones included.
- [[%iskey]] also takes the table variable's name, as cMUD does (`%iskey(kt,level)`); before, it gave 0.
- [[%reversedir]] gives the reverse direction's command (`%reversedir(ne)` is `sw`), not its speedwalk letter.
- [[%sort]] reads whole numbers as numbers (`008` becomes `8`) but still sorts as text.
- [[%replaceitem]] with item 0 puts the item in front, and past the end pads the list with empty items.
- [[%stripq]] removes
  only the surrounding quotes; `%ascii("")` is empty; [[%dice]] of text that is not a dice roll is 1.
- [[%time]] with no format writes the full day name (`Saturday October 17, 2026 2:49:59 pm`).
- Database functions such as [[%find]] return empty when no database is open, and the script goes on. [[#READ]] goes
  on with the next line after an error.
- `#VAR zr 1 and 0` takes the extra words as the default value and class (class `0` is no class), so it sets `zr` to 1.
- `#EXEC {#WRITE 1 {two words}}` keeps the inner braces.
- `[%w ]` and the other wildcards work inside a trigger range: `^name ([%w ]) end$`.
- [[#FILE]] shows `Opened <file> as file 1` and [[#CLOSE]] `Closed <file> on file 1`. [[%line]], `%line2` and
  `%line3` count every line shown, local echoes such as `#SAY` text included.
- [[%format]] has `&x` (hexadecimal) and gives "" for a `&` that starts no field; [[%bitshift]]
  shifts right logically.
- [[%array]] makes an array that reads `<Array>` and is one item to the list functions; the `%arr*` functions take the
  variable's name and give "" for one that does not exist.
- [[%priority]] of a setting that does not exist is -1; [[%class]] with a type is "" for one that does not exist;
  [[%btnenable]] of a missing button is ""; [[%tick]] is "" while the tick timer is off; [[%handle]] is 0;
  `%sessionnum` counts from 0.
- [[%sum]] is "" with no database open, even for a list; [[%norm]] rounds in single precision (`%norm(1.0/3.0)` is
  0.333332985639572); [[%item]] of a record gives its `key=value` text.
- [[%expand]] with level -1 or -3 no longer evaluates `<...>` and `[...]` (cMUD 3.34 removed them); in an expression it
  expands the references once. [[%literal]] expands its argument in an assignment, and keeps it as written elsewhere.
- With no map open the mapper's room, zone and walk functions ([[%roomnum]], [[%numzones]], [[%walkactive]]...) are "".
  [[%pathreverse]] drops characters that are not directions (`%pathreverse(2fb)` is "" with no f or b direction).

### Smaller changes

- [[#STEP]] accepts a path with a leading `.`.
- [[#DESCRIBE]] also shows the room's contents.
- [[%dblist]] leaves out blank values (cMUD: "Blank values are not included").
- `#SESSION host port 1` (any third argument) connects the current window instead of opening a new one.
- `%window(n)` with a number returns the name of the nth window ([[%window]]).
- [[#KEY]] accepts cMUD's other form, `<ALT-D>={drink water}`.
- [[#UPDATE]] takes an optional type; [[#MENU]] runs menu bar items by their path (`#MENU {File|Exit}`).
- [[#DEFAULT]] position 10 sets the command line's class character (position 11 since v0.2.18).
- [[%class]] finds windows and modules by type; [[%iskey]] and [[%numkeys]] accept database record numbers (`1sa`).
- `#MXP 0 text` shows the text with secure mode off; [[#MXPTRIG]] with `Prompt|NoCr` fires on the opening tag.
- `#BEEP 16` plays that Windows event sound (on Windows) ([[#BEEP]]); [[#STYLE]] understands `eolfilled`;
  [[%btncol]] also colours gauges; [[#CMD]] knows more of cMUD's command names.
- The mapper: new portals start at Cost 1; `#WALK` and `#RUN` raise `onWalkPause` when the walk reaches the Pause room
  (not when it starts); a script may change portal state (`%portalenable`, `#PORTAL`, `#UNPORTAL`) while Edit map is
  off.

## Where azMUD differs from cMUD on purpose { #by-design }

These differences are deliberate. A cMUD script that depends on them needs a change.

- **Scripts cannot change a locked map.** While Edit map is off, script changes to the map are refused ("The map is
  locked") and stop the script, so a script cannot change your map while you are only following. Portal state is the
  exception: [[%portalenable]], [[%portalenabled]], [[#PORTAL]] and [[#UNPORTAL]] work with Edit map off. Turn Edit map
  on (or use Map mode) for scripts that build or edit the map.
- **Windows-only features are not available**: DDE and COM ([[#DDE]], [[%comcreate]] and the like), MSS and GSL. They
  warn once and do nothing. [[%comget]] and [[%comset]] work on azMUD's own objects ([[%url]], [[%sqldb]]).
  [What azMUD leaves out](../getting-started/not-in-azmud.md) lists every cMUD feature azMUD does not have.
- **[[#LAUNCH]] opens web pages, folders and documents with their default program, and never runs programs.**
- **A bare `$name` in a trigger pattern is the local's value when that local exists** (`$mob=orc;#TRIGGER {$mob
  arrives}`, which the cMUD forum shows working). The older cMUD source reads it as the end of the line, which could
  never match there. `${name}` and any other `$` work as in cMUD.
- **A `( ... )` group joined to other text** (`#SHOW (1+2)x`, `#SHOW x(1+2)`, `#SHOW (@a)(@a)`, `#SHOW [(5)]`) is a
  Parse Error in cMUD 3.34, and the line does not run. azMUD shows it as text.
- **[[#DEFAULT]]'s database character (position 10) is reported by [[%char]] and `%def` but does not change parsing**:
  `&field` is always written with `&`.
- **[[#SQLDB]] opens SQLite databases in azMUD's data folder only.**
- **Lua is Lua 5.4**, with azMUD's `azmud` library; see [Lua scripting](lua.md).
- **cMUD 3.34 bugs azMUD does not copy.** Preferences › Scripting › **cMUD Compatibility** has a switch for each one,
  to turn the cMUD behaviour on for a session whose scripts rely on it:
  - *A condition tests only the low 32 bits of a whole number*: in cMUD `#IF (4294967296)` and `%if(4294967296,a,b)`
    take the false branch (while `!4294967296` is 0). azMUD tests the whole 64-bit value.
  - *Text comparisons see case*: in cMUD `abc=ABC` is 0, `"a"<"B"` is 0 (character codes) and
    `#IF (@class = "cleric")` is false when `@class` is `Cleric`, although cMUD's help says comparisons ignore case.
    azMUD ignores case, in [[#SWITCH]]'s matching too.
  - *Text after a minus makes the result 0*: in cMUD `5-abc` and `7-"2"` are 0 (while `abc-5` is -5). azMUD counts text
    as 0 on either side, so `5-abc` is 5.
  - *Dividing by zero gives 0*: in cMUD `5/0`, `5\0`, `5.0/0` and `%mod(5,0)` are 0, with no message. In azMUD dividing
    by zero is an error that stops the script. Note that a quoted literal is text, which is 0 in arithmetic, so
    `"10"/"4"` divides by zero too.
  - *Numbers join a sum when the line compiles*: in cMUD `abc+1+2` is `abc3` and `1+2+abc+3+4` is `3abc7`. azMUD works
    `+` out left to right: `abc12` and `3abc34`.
  - *`&name` inside a word is a database field*: in cMUD `R&D` is `R` (the field `D`, empty with no database) and
    `a&&b` is `a&`. In azMUD `&` starts a field only at the start of a word, so `R&D` stays `R&D`.
  - *The space before the first `|` is dropped*: in cMUD `zr = a b | c` stores `a b| c`. azMUD stores the value as
    written.
  - *`//name` paths reach only packages, modules and windows*: in cMUD `@//Combat/hp` is empty when `Combat` is an
    ordinary top-level class. azMUD also finds the class.
  - *Tables keep their keys in hash order*: cMUD keeps a table's keys in a hash tree, so a stored table lists them in
    that order (`level=20|name=Zugg` after adding `name`, then `level`), and `%iskey("Name=Zugg|Level=20",level)` is 1.
    azMUD keeps keys in the order they were added, and [[%iskey]] gives that place (2).
  - *String functions' edge cases*: in cMUD `%begins(x,"")` is 0 (while `%ends(x,"")` is 1); [[%numwords]] and
    [[%word]] count the empty word between two spaces (`%numwords("a b  c")` is 4); [[%hexnum]] reads a character that
    is not a hex digit as -1 and keeps 32 bits (`%hexnum(g)` is 4294967295, `%hexnum(12g)` 287); and [[%concat]] of
    digits is a number (`%concat("00",5678)` is 5678). In azMUD an empty prefix matches, a run of spaces is one
    separator, `%hexnum` gives 0 for text that is not hex (`%hexnum(12g)` is 0) and `%concat`
    keeps the text (`005678`).
  - *Whole numbers beyond 2^53 lose digits*: cMUD works out `+`, `-` and `*` in floating point once the result passes
    2^53 (`9007199254740992+1` is `9007199254740992`), gives 0 past 2^63, and prints zeros after the 17th digit
    (`1234567890123456789*1` is `1234567890123456600`). azMUD keeps 64-bit integers exact. The switch prints most
    results as cMUD does, not all: near 2^63 cMUD prints garbled digits (`9223372036854772G00`).
  - *`{X|@t.hp}` changes `@t.hp`*: in cMUD a braced list holding a key or item reference adds the other items to that
    member, so after `#SHOW {X|@t.hp}` `t.hp` is `50|X` (and so is the list). azMUD only builds the list (`X|50`).
  - *#READ works statement by statement*: cMUD's [[#READ]] skips lines that start with `;`, joins lines until their
    `{` and `}` balance, and runs each statement on its own. azMUD runs each line by itself. This is a difference in
    design rather than a cMUD bug; the switch is here so a cMUD script file runs as it did.
  - *Stored function results are expanded again*: in cMUD `zr = %upper("@zv")` stores `@zv`'s value, `zr = %upper("%1")`
    stores nothing and `%concat("@v","x")` reads `@vx`. azMUD stores what the function returned.
- **Packages from cMUD run with cMUD's bugs.** A package loaded from a file azMUD has not written runs with every switch
  above on, whatever the preferences say, so an old package behaves as it did in cMUD. Once azMUD saves the package, or
  for a package created in azMUD, it runs as azMUD. Package Properties (Edit › Package Properties) sets a package to
  **cMUD 3.34 behaviour** or **azMUD behaviour** for good; **Auto** decides as above. The mark is kept in an azMUD package
  and in a module's cMUD XML; for a cMUD `.pkg` the session remembers it.
- **azMUD has functions cMUD 3.34 does not**: [[%reverse]], [[%trunc]], [[%date]], [[%connected]] and azMUD's other
  extensions, [[%json]] conversion (cMUD 3.34 returns its argument unchanged), [[%addkey]] with several pairs (cMUD
  uses the first), [[%subregex]]'s `(?...)` conditionals and [[%colorsyntax]]'s colour codes. In cMUD a line that uses
  a function it does not have does not compile.

For everything else, each command's and function's reference page has a **Differences from cMUD** section listing what
azMUD does differently, including cases where cMUD's own documentation is unclear and azMUD made a choice.
