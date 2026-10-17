---
title: Breaking changes
description: Changes in aMUD that can make an existing script behave differently, and the places where aMUD deliberately differs from cMUD.
---

# Breaking changes

aMUD aims to run cMUD scripts exactly as cMUD did. When it finds a place where it does not, it changes to match cMUD,
and that can change what an existing script does in aMUD. This page lists those changes, release by release, and the
few places where aMUD differs from cMUD on purpose.

Each entry says what changed, what to look for in your scripts, and what to do.

## Since v0.2.12 { #next }

These changes bring aMUD in line with cMUD 3.34. If you wrote scripts in an earlier aMUD, check the ones that use
these features.

### Display and triggers

- **[[#SAY]] and [[#ECHO]] text now fires triggers**, as in cMUD (only colour codes and MXP tags in it are
  interpreted). A trigger that matches text your own `#SAY` shows now runs. *Look for* triggers whose patterns match
  your own messages; a trigger that `#SAY`s text matching itself is stopped by aMUD's nesting limit. [[#PRINT]]'s text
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
- **[[%setglobal]] values are written when aMUD exits or on [[#SAVE]]**, to `globals.ini` in aMUD's data folder (cMUD:
  "not actually written until CMUD exits"). Before, every change was written at once, and the file was not kept by the
  app at all.
- **[[%priority]] without a type searches triggers first**, then the other settings.
- **[[%yesno]] without buttons shows Yes, No and Cancel**; Cancel gives 0, like No.
- **Regular expressions: `\a`, `\h` and `\p` mean a letter, a hex digit and `|`**, as in cMUD's [[#REGEX]] help
  (before, `\h` was a space or tab, as in PCRE). This applies to [[#REGEX]], [[%regex]] and [[%subregex]].
- **[[%dicedev]] uses cMUD's formula** (`%dicedev(2d6+2)` is 2.04, as in cMUD's help).
- **[[%format]] returns empty for a field with a letter that is not a format type**, as cMUD's "any error … return
  null".
- **[[#SEND]] with a file adds the prefix and suffix to each line**, exactly as written (no space is added).
- **[[%roomkind]] is cMUD's again**: a number of 64 or more is the type plus 64 (Force Entry) and 128 (Do Not Enter),
  even when the map has a room type of that number. Use [[%roomtype]] to set a room's type by number or name, and
  [[%roomforceentry]], [[%roompause]] and [[%roomdonotenter]] for the flags.
- **Force Entry is stored as cMUD's room flag (bit 4)**, read from and written to cMUD maps as cMUD does.

### Smaller changes

- [[#STEP]] accepts a path with a leading `.`.
- [[#DESCRIBE]] also shows the room's contents.
- [[%dblist]] leaves out blank values (cMUD: "Blank values are not included").
- `#SESSION host port 1` (any third argument) connects the current window instead of opening a new one.
- `%window(n)` with a number returns the name of the nth window ([[%window]]).
- [[#KEY]] accepts cMUD's other form, `<ALT-D>={drink water}`.
- [[#UPDATE]] takes an optional type; [[#MENU]] runs menu bar items by their path (`#MENU {File|Exit}`).
- [[#DEFAULT]] position 10 sets the command line's class character.
- [[%class]] finds windows and modules by type; [[%iskey]] and [[%numkeys]] accept database record numbers (`1sa`).
- `#MXP 0 text` shows the text with secure mode off; [[#MXPTRIG]] with `Prompt|NoCr` fires on the opening tag.
- `#BEEP 16` plays that Windows event sound (on Windows) ([[#BEEP]]); [[#STYLE]] understands `eolfilled`;
  [[%btncol]] also colours gauges; [[#CMD]] knows more of cMUD's command names.
- The mapper: new portals start at Cost 1; `#WALK` and `#RUN` raise `onWalkPause` when the walk reaches the Pause room
  (not when it starts); a script may change portal state (`%portalenable`, `#PORTAL`, `#UNPORTAL`) while Edit map is
  off.

## Where aMUD differs from cMUD on purpose { #by-design }

These differences are deliberate. A cMUD script that depends on them needs a change.

- **Scripts cannot change a locked map.** While Edit map is off, script changes to the map are refused ("The map is
  locked") and stop the script, so a script cannot change your map while you are only following. Portal state is the
  exception: [[%portalenable]], [[%portalenabled]], [[#PORTAL]] and [[#UNPORTAL]] work with Edit map off. Turn Edit map
  on (or use Map mode) for scripts that build or edit the map.
- **Windows-only features are not available**: DDE and COM ([[#DDE]], [[%comcreate]] and the like), MSS and GSL. They
  warn once and do nothing. [[%comget]] and [[%comset]] work on aMUD's own objects ([[%url]], [[%sqldb]]).
- **[[#LAUNCH]] opens web pages, folders and documents with their default program, and never runs programs.**
- **[[#SQLDB]] opens SQLite databases in aMUD's data folder only.**
- **Lua is Lua 5.4**, with aMUD's `amud` library; see [Lua scripting](lua.md).

For everything else, each command's and function's reference page has a **Differences from cMUD** section listing what
aMUD does differently, including cases where cMUD's own documentation is unclear and aMUD made a choice.
