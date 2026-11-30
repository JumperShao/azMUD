---
summary: "Runs the lines of a script file, or runs a line read from a file opened with #FILE."
syntax:
  - "#READ filename [arguments]"
  - "#READ filenum [recnum [arguments]]"
categories: [Files]
related: ["#FILE", "#RESET", "#DEBUGFILE", "#EXECUTE"]
---

`#READ` runs commands stored in a text file, as if you had typed them one after the other.

## Parameters

| Parameter | Description |
|---|---|
| `filename` | A script file in the data folder. Each line is run in turn. Empty lines are skipped. |
| `filenum` | Instead of a name: the number (1 to 10) of a file opened with [[#FILE]]. One line or record is read and run. |
| `recnum` | Optional, with a file number. The line (text files 1 to 5) or record (record files 6 to 10) to read. `0` or missing reads the next one. |
| `arguments` | Optional. Values that take the place of `%1`, `%2`... in the lines (`%0` is all of them). If the only argument is `_noexpand`, they are not replaced. |

## Details

- Files must be inside the data folder. Program and package files are refused.
- A number as the first argument always means a file number.
- `#READ file raw` replays a raw capture made with [[#DEBUGFILE]], as if the MUD had sent it again.
- A file that cannot be read gives an error and nothing runs. An error in one line is reported and the next line runs.
- Each line runs on its own, so a `{...}` block must be on one line. Preferences › Scripting › cMUD Compatibility ›
  **#READ works statement by statement** makes it work as cMUD's does (see below). Packages loaded from cMUD files run
  that way too.

## Examples

```
#READ mud.txt
```
Runs every line of `mud.txt`.

```
#FILE 1 mudlist.txt;#READ 1 10
```
Runs line 10 of `mudlist.txt`.

```
#READ 1 10 "zugg"
```
The same, with `%1` in that line replaced by `zugg`.

## Differences from cMUD

cMUD skips lines whose first character is `;`, joins lines until their `{` and `}` balance (so a multi-line
`#ALIAS foo {...}` is one statement), and runs each statement on its own, so a `$local` set on one line is gone on
the next. azMUD runs each line by itself and leaves `;` to the comment setting, unless the switch above is on.
