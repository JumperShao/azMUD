# zMUD settings file (`*.MUD`)

zMUD keeps a character's settings (aliases, triggers, variables, macros, classes, paths, buttons...) and its local
preferences in one binary file per character, `<character>.MUD`. `DEFAULT.MUD` is loaded first for every character and
`GLOBAL.MUD` holds the global settings (zMUD manual, "Settings Files"). Child windows have their own file
(`Tells.mud` for a window called Tells). cMUD converts a `.MUD` to a `.pkg` when it is set as a session's file or
opened in the package editor (cMUD help, "Importing zMUD files"); azMUD reads it directly
(`src/AzMud.Import/ZMud/ZMudSettingsFile.cs`, converted by `ZMudSettingsReader.cs`).

Nothing about this format is published. Everything below was reverse-engineered from the six `.MUD` files in the
official zMUD 7.21 installer (`zmud721.exe`, NSIS; kept locally in `references/downloads/zmud721`, not redistributed):

| File | Bytes | Layout | Contents |
|---|---|---|---|
| `default.mud` | 2,411 | current, kind 8 | 8 System classes, 11 keypad macros, 7 aliases (the special aliases, `recall`), 10 directions |
| `global.mud` | 1,876 | current, kind 2 | 13 buttons (the zMUD toolbar: Chars, Settings, Classes ... Quit) |
| `Sample/Sample.mud` | 8,346 | current, kind 0 | 14 classes, 16 macros, 24 aliases, 24 variables, 11 paths, 36 triggers (one alarm), 8 toggle buttons, a status line, 3 child windows, a speed menu |
| `Sample/Tell.mud` | 909 | current, kind 3 | 6 variables, 2 triggers |
| `Sample/Group.mud` | 635 | old | 5 variables, 1 trigger |
| `Sample/Gossip.mud` | 462 | old | no settings |

The sample files are older than zMUD 7 (their text mentions zMUD 3.24 and 3.6 and the path `C:\Projects\ZMUD5`); zMUD
7.21 still ships and reads them. Files written by zMUD 6 or 7 may have more fields (trigger states, for instance):
none was available, so such a file may fail to decode, and the importer then says so (UNVERIFIED for zMUD 6/7 files).

Status words: VERIFIED (true of every sample), INFERRED (consistent with the samples and the zMUD manual, but one
sample or none distinguishes it), UNKNOWN.

## 1. Encoding

- Little-endian. Text is Windows ANSI (azMUD decodes it as Latin-1).
- A **string** is a `UInt16` length, the characters, and a `00` byte, except that an empty string is just `00 00`
  (VERIFIED: every string in the six files).
- A **list** is written in one of three ways (VERIFIED):
  - *marked*: each record is preceded by `01`, and the list ends with `00`;
  - *keyed*: each record starts with a non-zero key (the macro key code, the direction character), and a zero key ends it;
  - the button list is marked with `01` but ends with `02` (§5.9).
- Fixed option bytes are `00`/`01` booleans unless noted.

## 2. Layouts

| First bytes | Layout | Special characters | Seen in |
|---|---|---|---|
| `00 kk 01` | current | 10 bytes from offset 3 | `Sample`, `default`, `global`, `Tell` |
| `E7` | old | 9 bytes from offset 1 | `Group`, `Gossip` |

`kk` (INFERRED) is the kind of file: 0 a character (`Sample.mud`), 2 `global.mud`, 3 a child window (`Tell.mud`), 8
`default.mud`. The special characters are zMUD's (Preferences › Special characters), e.g. `#;@!%.~>&/`: command
`#`, separator `;`, variable `@`, ...; the old layout has one fewer.

The two layouts differ only in the header (§3) and the size of a trigger record (§5.6) in the samples.

## 3. Header

From the special characters to the font, the header holds preferences whose layout differs between the files
(UNKNOWN). Hex after the special characters:

```
Sample   00 00 00 00 0a 00 01 00 05 00 "where" 00 01 ff ff 01 01 01 01 01 01 01 01 00
global   00 00 00 00 00 00 01 00 00 00 01 ff ff 01 01 01 01 01 01 01 01 00 01 01 00
Tell     (as global)
default  (as global) 01 00 00 00 00 00 00
old      00 00 00 00 00 00 01 00 00 00 01 ff ff 01 01 01
```

It ends with the **font record** (VERIFIED): `Int32` (the font height: `3c 00 00 00` or `3b 00 00 00`), a Delphi
`ShortString` name (one length byte: `07 "Courier"`), `UInt16` size in points (`0a 00`) and a style byte (`00`).
The reader finds the header's end by looking for this record (an `Int32` whose three high bytes are all `00` or all
`FF`, a 1–31 character alphanumeric name, a size of 1–200).

## 4. Order of the sections

After the font, in this order (VERIFIED: every file decodes to the same place with it):

1. classes (marked)
2. macros (keyed by the key code, `UInt16`)
3. aliases (marked)
4. variables (marked)
5. paths (marked)
6. triggers (marked)
7. directions (keyed by the character, one byte)
8. a list that is empty (`00`) in every sample (UNKNOWN; the reader stops with an error if it is not empty)
9. buttons (marked, ended by `02`)
10. the status line
11. not decoded: child windows, two colour tables, the speed menu, the colour-code characters, tab completion, the
    database module and the remaining preferences (§6).

Empty lists are a single `00` (or `00 00` for the macros).

## 5. Records

`??` marks an option byte with a known meaning; the other bytes have the value shown in every sample, and azMUD notes
any other value as an "unverified bits" import message, so a file that uses them can be decoded later.

### 5.1 Class

| Field | |
|---|---|
| name | string: the full path with `\|` between the levels (`System\|Keypad`) |
| 4 bytes | enabled ??, enable on connect ??, disable on connect ??, `00` |
| comment | string |
| 4 bytes | `00 00 00 00` |
| parent | string: the parent's path (`System`), empty at the top level |

The enable/disable-on-connect meaning is INFERRED from the zMUD manual's class options ("Enable class when connecting
to a MUD", "Disable class when connecting to a MUD") and the samples: the trigger classes `autoloot`, `endjoin` and
`autog`, which buttons and triggers turn on, are disabled and have the second flag; `tick` and the System classes
have the first. Remove, Set as Default, Submenu and Hidden are probably among the bytes that no sample sets.

### 5.2 Macro

| Field | |
|---|---|
| key | `UInt16`: low byte the Windows virtual-key code, high byte a Delphi `TShiftState` (1 Shift, 2 Alt, 4 Ctrl) |
| value | string |
| class | string |
| 7 bytes | `00`, Send to MUD ??, Daisy Chain ??, `00`, enabled ??, `00`, `00` |

Examples: `74 00` F5, `74 01` Shift-F5, `4a 02` Alt-J, `61 04` Ctrl-Keypad 1, `6a 00` the keypad `*`. The modifier
bits are INFERRED (Delphi's set order; the samples' Alt-J emote and Ctrl-keypad recall fit it). Send is VERIFIED
(`open door ` has it off), Daisy Chain INFERRED (on for exactly the keypad movement keys, which the manual says
chain). zMUD's Append option was not seen.

### 5.3 Alias

| Field | |
|---|---|
| name, value, class | strings |
| 2 bytes | `00`, enabled ?? |
| comment | string |

### 5.4 Variable

| Field | |
|---|---|
| name, value, default, class | strings |
| 5 bytes | Use Default ??, `00`, enabled ??, `00`, `00` |

Use Default (INFERRED): set on the character file's variables, which have empty or default values, and clear on the
child windows' (`hp` 911), whose values are kept.

### 5.5 Path

name, value (the speedwalk), class, then `00`, enabled ??, `00`, `00`.

### 5.6 Trigger

| Field | |
|---|---|
| pattern, value, class | strings |
| 29 bytes (current) or 21 (old) | see below |

| Byte | |
|---|---|
| 0 | enabled ?? (always 1) |
| 2 | trigger on newline ?? |
| 3 | set on the one alarm (`-*10:00`) only (UNKNOWN) |
| 6 | trigger on prompt ?? |
| 11–14 | `ff ff ff ff` (perhaps "no line colour", UNKNOWN) |
| 19–22 | current layout: the trigger type, cMUD's state type numbering (0 pattern, 2 alarm) |
| 25–28 | current layout: `01 00 00 00` (UNKNOWN) |

Newline and prompt are VERIFIED: the Autolog triggers `^Who would'st thou be?` and `^Password: ` and the
`<(%d)hp (%d)m (%d)mv>` prompt trigger have newline off and prompt on, every other trigger the reverse. The alarm's
type 2 matches cMUD's alarm state type (INFERRED from one record). The old layout has no type.

### 5.7 Direction

character (byte), reverse character (byte), map direction (byte: 0 north ... 9 down, cMUD's direction codes), value
(the commands as a string list, `n|north`), class, then `00`, enabled ??, `00`, `00`.

### 5.8 The unknown list

Always `00`. It sits between the directions and the buttons.

### 5.9 Button

| Field | |
|---|---|
| on caption | string: shown when a toggle is down (`Rescue`, `Quiet`); empty = the caption |
| caption | string: the up (off) caption, or a push button's caption |
| text 3 | string, always empty (UNKNOWN; perhaps zMUD's button Value) |
| value | string: the commands run when pressed (a toggle: when turned on) |
| off value | string: a toggle's commands when turned off |
| variable | string: a toggle's state variable (`@autoloot`) |
| 22 bytes | width `UInt16` (60, 48, 40, 73), height `UInt16` (23), left `UInt16`, top `UInt16`, 8 × `00`, toggle ??, `01`, `01`, `00`, `ff ff` |
| image | string: zMUD's built-in image name (`CHAR`, `FOLDOPEN`, `ARROW1R`) |
| 29 bytes | mostly constant; byte 0 is set when there is an image, byte 3 on the character file's buttons, byte 4 on Quit (perhaps Align Right) (UNKNOWN) |

After the last button comes `02` (VERIFIED in every file, with or without buttons).

### 5.10 Status line

`01`, the status line (`Hp: @hp Mana: @mana ...`), the text it last showed, then 9 bytes; or `00` when there is none.

## 6. Not decoded

After the status line `Sample.mud` has a `UInt16` count of child windows (3) with their names and settings files
(`tell`, `tell.MUD`), two 16-colour tables (`TColor`), the speed menu (`Kill %selword` / `kill %selword`), the colour
codes (`&+F`, `&-B`, `&=FB`, `&n`), tab completion (`look`), the database module (`Sample.mdb`, `sample.dbd`), a
second copy of the special characters, and preferences. The other files have parts of this. azMUD does not read them
and says so in an import message.

## 7. How azMUD converts it

`ZMudSettingsReader` builds the settings as cMUD's zMUD import does (cMUD help, "Changes for zMUD users"):

- classes nest by their `|` path (created when a setting names a class the file does not define), with Enabled, the
  connect options and the comment;
- aliases get Auto Append (KB 2681); the special aliases `atconnect`, `atdisconnect`, `atexit`, `onroomenter`,
  `onroomcreate` and `onwalkend` become events (KB 2736);
- every script goes through the zMUD-to-cMUD script converter, and `[expr]` variable values become `(expr)`;
- macros get zMUD key names (`SHIFT-F5`, `KEY8`); alarms (type 2) become alarms; buttons become push or toggle
  buttons (the image name is kept as `button.image`; built-in images do not show);
- the result carries a Compatibility Report, shown after File › Import as for a zMUD text export.
