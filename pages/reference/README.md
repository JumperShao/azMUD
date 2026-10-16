# Writing reference pages

One file per zScript command or function: `pages/reference/commands/<slug>.md` and
`pages/reference/functions/<slug>.md`. `pages/tools/gen_reference.py` turns each into a page of the site at
`/reference/commands/<slug>/` or `/reference/functions/<slug>/` (the deep link), with a standard header (title, badges,
summary, a table with the syntax, the shortest abbreviation, other names and the categories) and a "See also" footer.

The list of commands and functions, each one's shortest abbreviation and its implementation status come from
`docs/status/zscript-coverage.md` (generated from the engine's own tables), so a page never repeats them.

## File name (slug)

The name in lower case without `#` or `%`: `#WALK` → `walk.md`, `%roomtype` → `roomtype.md`. `+` becomes `-plus`,
a trailing `-` becomes `-minus`, `?` becomes `-query`: `#C+` → `c-plus.md`, `#T-` → `t-minus.md`, `#T?` → `t-query.md`.
Other names of the same command (`#GMCP` for `#SENDGMCP`) have no file of their own.

## Front matter

```yaml
---
summary: Walks to a room on the map along the shortest path.   # one sentence, present tense, no trailing jargon
syntax:                                                       # how a user writes it; [ ] = optional
  - "#WALK room [zone]"
categories: [Automapper, Speedwalking]                        # from the lists below
related: ["#RUN", "#SLOW", "%walkroom", "%walkmode"]          # see-also, by name (checked by the build)
---
```

## Body

No `# Title` (the generator adds it). Sections, in this order, leaving out any that would be empty:

1. An opening paragraph or two: what it does and when you would use it.
2. `## Parameters`: a table `| Parameter | Description |`, one row per argument, saying which are optional and what
   happens when they are left out.
3. `## Details`: how it behaves, edge cases, what it returns (functions), interactions with other settings. Bullets
   are fine.
4. `## Examples`: fenced code blocks (no language tag, or `text`), each followed by one line saying what it does or shows.
   Examples must work in aMUD as written.
5. `## Differences from cMUD` (only when aMUD differs, extends it, or a cMUD feature is not available): plain
   statements, for example "aMUD also accepts a room type name."

## Accuracy

The page documents **aMUD's** behaviour. Sources, in order of authority:

1. The implementation: `src/AMud.ZScript/Commands/*.cs`, `src/AMud.ZScript/Functions/*.cs` (and the services they
   call, e.g. `src/AMud.Mapper/Services/MapService.cs`), and their tests in `tests/AMud.ZScript.Tests`,
   `tests/AMud.Mapper.Tests`.
2. `docs/reference/zscript-commands.md` and `docs/reference/zscript-functions.md`: research notes for implementers,
   built from cMUD 3.34's help. Use their facts and examples, never their voice: no "UNVERIFIED", "DB", "the help
   says", "INFERRED", "p1/p2", parameter-kind codes or citations.
3. `docs/status/zscript-coverage.md`: the status and limitation notes (the header already shows them; mention a
   limitation in Details only when it changes how a user should use it).

When cMUD's help and aMUD's code disagree, describe what aMUD does (and add it under Differences from cMUD). If you cannot
tell what aMUD does, read the code; never guess.

## Links

Link other commands and functions with `[[#NAME]]` or `[[%name]]` (`[[%roomtype|the room's type]]` for other text). The
build checks every one. Link guides with ordinary relative links from the generated page, e.g.
`[the mapper guide](../../mapper/index.md)`.

## Style

Plain, direct English for players and script writers, in the second person ("you"). Short sentences. Name the user
interface as it appears in aMUD (Map Preferences › Speedwalking). Use `code` for script text, names and values. No
filler, no marketing words, no exclamation marks.

## Categories

Commands: Loops, Conditionals, Control, Triggers and events, Settings, Removing settings, Variables, Math, Lists,
Records, Functions, Display, Windows, Session, Files, Database, SQL, Automapper, Paths, Speedwalking, Tick timer,
Sounds and programs, Other languages, User interface, Threads, Debugger, Special characters, Protocols, Claude,
Miscellaneous.

Functions: Arrays, Automapper, Comparison, Conditionals, Control, Conversion, Database, Dice, Exits, Extraction, Files,
Lists, Math, Misc, Records, Rooms, Room types, Sessions, Settings, Sounds, String, System, Time, Triggers, Variables,
Windows, Protocols, Speedwalking, Colour.
