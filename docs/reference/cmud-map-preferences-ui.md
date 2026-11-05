# cMUD's Map Preferences window

This page transcribes cMUD 3.34's **Map Preferences** window, the mapper's own preferences, from 9 screenshots of a
live install (the Aardwolf session, October 2026), control by control. azMUD's Map Preferences window follows it (see
[azMUD's Map Preferences window](#azmuds-map-preferences-window) at the end), and it lists the mapper options azMUD does not
have yet. The session Preferences window is
described separately in [`cmud-preferences-ui.md`](cmud-preferences-ui.md).

Sources:

- The screenshots (kept locally, not in the repository). The table below gives the number of each one.
- cMUD's help: "Manual Mapper configuration" (`references/extracted/cmud-help/cmud_manual_mapper_configuration.txt`,
  topic 2774) for the four Configuration tabs; "GMCP Support" (`gmcp.txt`, KB 3047) for Color rooms without Real vNum
  and Use vNum to match rooms; "Speedwalking with the Map" (KB 2769) for the Speedwalking page. No help topic
  describes the Appearance, Interface or Strings and Doors pages.
- cMUD's version history (`references/extracted/forum-xml/vh_9cf474.txt`), which names the pages: "Added default room
  Hint command to Map Properties/Interface", "Added option to Map Properties (Appearance) to display rooms without a
  'real vNUM'", "Added new 'Use vNUM to match rooms' option to the Speedwalking Configuration in the mapper
  properties".
- The mapper `.ini` files: the samples in `references/aardwolf/` and the 2021 install in
  `references/new-cmud/CMUD/Aardwolf/Aardwolf.ini`, which has three keys the older samples lack (`ColorvNum`, `RealCol`,
  `RoomHint`). The keys are listed in [`../formats/cmud-other-files.md`](../formats/cmud-other-files.md) §2; the
  mapper's behaviour is in [`zmud-mapper.md`](zmud-mapper.md).

Conventions: labels are copied exactly, including cMUD's capitalisation and spelling ("color"). **Truncated** means the
label is cut off in the screenshot; the missing text in brackets is a guess. `[x]` is a ticked check box, `[ ]` an
unticked one, `(•)` the selected radio button. The *Value* column is the value in the screenshot. The *cMUD setting*
column names the `.ini` key (`[Options]` unless another section is given) or other storage; a key marked
**INFERRED** was matched to its control by name and value, not by any document. The *azMUD* column names the azMUD
setting that does the same thing, and where it is kept:

- **map**: the map's `.ini` next to the `.dbm` (`MapPreferences`, `src/AzMud.Mapper/Model/MapPreferences.cs`), shared
  by every session that opens the map. Edited in azMUD's Map Preferences (`MapPreferenceCatalog.IniOptions`,
  `src/AzMud.App/Preferences/MapPreferenceCatalog.cs`) and, for some, the map panel's View menu.
- **session**: the session's profile (`MapperSettings`, `src/AzMud.Mapper/Services/MapperSettings.cs`, keys
  `azmud.mapper.*`; or `GmcpRoomMapping`, keys `azmud.gmcp.room.*`), with the `%pref` ID given. Edited in azMUD's Map
  Preferences too (`PreferenceCatalog.Mapper`, `src/AzMud.App/Preferences/PreferenceCatalog.cs`).
- **code**: fixed behaviour or a `TrackerOptions` default (`src/AzMud.Mapper/Tracking/RoomTracker.cs`) with no setting.
- "—": azMUD has nothing like it.

The values do not all match the 2021 `Aardwolf.ini` (`MapHue=142` there against a "Red" hue and -1 here,
`ColorvNum=1` against an unticked box, `MapSpeed=1` against FAST), so the screenshots show another session's or map's
values, probably mostly cMUD's defaults. That is also why a few key matches below stay INFERRED.

## The window

- **Title**: "Map Preferences" (with cMUD's "C" icon), a normal window with minimise, maximise and close boxes and a
  size grip at the bottom right.
- **Opened by**: the AutoMapper window's Config › Configuration Settings. cMUD's help says the same window opens from
  Edit › Map Properties ("You can choose your speedwalking preference in the Speedwalking section of the Map
  Properties in the Edit menu", KB 2769; "select Configuration Settings from the Config menu. The mapper properties
  dialog will be displayed, and the section for the Room Name configuration will be shown", topic 2774). So cMUD has one
  window for both, opened at a different page.
- **Left**: the category list, a column of buttons with names only (no icons), the selected one orange. Names are
  truncated to the column's width.
- **Right**: a row of tabs for the category's pages (only Appearance and Configuration have tabs), and the page.
- **Bottom**: a status bar, empty in every screenshot. There are **no OK, Cancel, Apply or Help buttons**, so the
  changes probably take effect as they are made (INFERRED). `cmud.ini` keeps two window positions for the mapper,
  `[MapProp]` (608 × 405) and `[MapConfig]` (543 × 322); which one is this window is **unknown**.

### Categories and tabs

| # | Category (as shown) | Full name | Tabs (as shown → full name) | Screenshots |
|---|---|---|---|---|
| 1 | Appearan… | Appearance (the version history's name) | General; Col… → Colors | 01–02 |
| 2 | Configurati… | Configuration | Room Na… → Room Name; Room Descripti… → Room Description; Room Ex… → Room Exits; MUD Prom… → MUD Prompt | 03–06 |
| 3 | Interfa… | Interface (the version history's name) | (no tabs) | 07 |
| 4 | Strings and Doors | Strings and Doors | (no tabs) | 08 |
| 5 | Speedwalki… | Speedwalking (the help's name) | (no tabs) | 09 |

The four Configuration tabs match the four pages of "Manual Mapper configuration". Those settings are the ones the
configuration wizard writes and Config › Save config stores in the session's `.zfg` (§2 below). azMUD's wizard (the map's
Config › New Configuration and Reconfigure, October 2026; `MapperConfigWizardViewModel`, `MapperConfigurator`) fills the
same tabs' session settings: the name colour or line, the vnum and exit patterns, the description, Exits come before the
description, A blank line ends the room and the prompt settings.

### Where cMUD keeps these settings

- **Appearance, Interface, Strings and Doors, most of Speedwalking**: the mapper `.ini`. cMUD writes two copies with
  the same keys, `<map>.ini` next to the map and `<session>.ini` in the session folder (`cmud-other-files.md` §2); which
  one this window edits, and which one wins, is **unknown**.
- **Configuration** (and, INFERRED, Automatic step confirmation, Use vNum to match rooms and the other controls with
  no `.ini` key): the mapper configuration, `*.zfg`, a binary file per session. The version history says Use vNUM to
  match rooms is "Enabled by default when doing a Config on a MUD using GMCP", i.e. set by the configuration.
  The 2021 install's `aardwolf.zfg` is the first non-empty sample (87 bytes, not the zero-filled 61-byte ones
  `cmud-other-files.md` §1 describes): it holds the string `exit` (the exit keyword), a one-character value `s`, and the
  regular expression `^\[ \w+\: \w+    \]` (a prompt pattern); `exit` and the pattern each follow a 16-bit length,
  among integer and flag fields that include two -1 values (paragraph numbers?). Decoding it is separate work.
- **The door strings**: INFERRED to be the map's link kinds, `ExitKindTbl.Script` of the Door and Locked Door rows
  (their stored values are the ones shown; `cmud-map-dbm.md` §6). The `.ini` has no key for them.
- **Marker color**: INFERRED to be the tracked location object's colour (package `kind=14`, `zmud-mapper.md` §1).
- **Icon in task bar, Transparent**: INFERRED to be the map window's placement options; `cmud.ini` has `Taskbar=` and
  `Alpha=` keys for other windows.

## 1. Appearance

### General (screenshot 01)

| Control | Type | Value | cMUD setting | azMUD |
|---|---|---|---|---|
| Show untested links as gray | checkbox | [ ] | `ShowTested` (links not walked yet, `ExitTbl.Tested`) | map: `ShowTested` (drawn dashed, not grey) |
| Show room numbers | checkbox | [ ] | `ShowRoomNum` | map: `ShowRoomNum`, "Show room numbers (vnums)" |
| *(gap)* | | | | |
| Draw X in Do Not Enter rooms | checkbox | [x] | `DrawDoNotEnter` | map: `DrawDoNotEnter`, "Mark Do Not Enter rooms" |
| Draw symbol in Pause rooms | checkbox | [x] | `DrawPaused` (rooms whose "Pause During speedwalking" flag pauses a walk, `%walkactive`) | — (azMUD has the Pause room flag, bit 512, but does not draw a symbol yet) |
| *(gap)* | | | | |
| Track session window changes | checkbox | [x] | `TrackWindow` | map: `TrackWindow` (October 2026): when several sessions share the map, the map panel follows the location of whichever session window is active (on the same map); the status bar's Select tracking location chooses one by hand (`MapperViewModel.OnActiveSessionChanged`) |
| *(gap)* | | | | |
| a colour button (grey swatch) | colour | grey (808080) | `RealCol` (`Aardwolf.ini`: 8421504) | map: `RealCol`, "Color of rooms without Real vNum" (a colour row after the check box) |
| Color rooms without Real vNum | checkbox | [ ] | `ColorvNum` ("display the rooms that still need to have their vNum data updated via GMCP") | map: `ColorvNum`: rooms without `RoomFlags.RealVnum` (`%roomload` bit 8, the MUD's number) are filled with `RealCol`, over their own and their kind's colour (`MapRenderSettings.ColorRoomsWithoutRealVnum`) |
| *(gap)* | | | | |
| Set Map Font | button (a font icon) | – | `FontName`, `FontSize`, `FontStyle`, `FontCol` | map: a block "Set Map Font" with Font (the installed fonts), Size (pt), Font style (Regular, Bold, Italic, Bold italic) and Color, in place of Windows' font dialog. `FontStyle` is INFERRED to be Delphi's `TFontStyles` as a number (1 bold, 2 italic, 4 underline, 8 strikeout): bold and italic are drawn, underline and strikeout kept |

azMUD adds, after cMUD's options on this tab: `UseRoomName` ("Show room names on the map"; cMUD sets it from the View
menu) and `ShowGrid` ("Show the grid").

**Not implemented in azMUD**: Draw symbol in Pause rooms (the Pause room flag itself is: Room Properties › Other). Show untested links as gray
draws them dashed instead. (October 2026: Track session window changes is there, for maps several sessions share.) (October 2026: Color rooms without Real vNum, its colour and Set Map Font are there.)

### Col[ors] (screenshot 02; the tab name is truncated)

A column of colour swatches with their labels (every label clipped by one letter: "Background colo", "Room colo"…),
and on the right two hue controls and two check boxes.

| Control | Type | Value | cMUD setting | azMUD |
|---|---|---|---|---|
| Background colo[r] | colour | none (no swatch: `clNone`, the window colour) | `[Colors] Color` (536870911 = `clNone`) | map: `Color`, "Background color" (empty = none: azMUD's theme; a background of its own switches the map to cMUD's colours) |
| Room colo[r] | colour | silver | `[Colors] RoomCol` | map: `RoomCol`, the default room fill |
| Line colo[r] | colour | black | `[Colors] LineCol` | map: `LineCol`, links whose kind has no colour |
| Level below colo[r] | colour | silver | `[Colors] BelowCol` | map: `BelowCol` |
| Level above colo[r] | colour | silver | `[Colors] AboveCol` | map: `AboveCol` |
| Selected colo[r] | colour | red | `[Colors] SelectCol` | map: `SelectCol` |
| Marker colo[r] | colour | blue | the tracked location's colour (INFERRED) | partly: markers are drawn in their `#LOCATION` colour (`MapLocationMarker`); the current room's marker is always blue (`MapRenderSettings.CurrentRoomColor`) |
| *right:* Overall Hue | choice | Red | `[Colors] MapHue` (INFERRED: with the fine tune, one hue value; -1 = none) | — (`MapHue` is read and kept, not used: the schemes are not known, see below) |
| Fine tune Hue | number (spin) | -1 | `[Colors] MapHue` | — |
| Solid below | checkbox | [x] | `FillBelow` | map: `FillBelow`, "Shade the level below" |
| Solid above | checkbox | [ ] | `FillAbove` | map: `FillAbove`, "Shade the level above" |

The `.ini` has three more colours with no control here: `GridCol`, `HighlightColor` and `DimColor`. azMUD draws
`GridCol` and edits it among its own options ("Grid color"); the other two are read and not used. azMUD adds
`MapCmudColors` (session: "Use cMUD's colours (a white map) instead of the app theme"; without it the map follows azMUD's
theme except for colours the `.ini` changed). In azMUD's window the colours are colour rows (a swatch, `#RRGGBB` and the
16 standard colours), written to the `.ini` as `TColor` numbers; only the keys changed are written, so a map whose
`.ini` never set a colour keeps following the theme, and a colour set to exactly cMUD's default (silver rooms, black
lines) follows the theme too.

**Overall Hue** (the user: "pre-defined colour schemes"): which schemes the list offers besides Red, and which colours
each sets, is **unknown**, so azMUD leaves the hue out. A clue: both sample `.ini` files have `MapHue=142` with blue
colours, and 142 on Windows' 0–239 hue scale is 213°, the hue of their background (214°), level above (212°), level
below (213°) and grid (213°) colours; a scheme probably tints those with one hue, which Fine tune Hue sets directly
(INFERRED; `cmud-other-files.md` §2).

**Not implemented in azMUD**: the marker colour of the current room (no `.ini` key: the location object's colour),
Overall Hue and Fine tune Hue. (October 2026: the six colours are edited and drawn.)

## 2. Configuration

The four pages of cMUD's help "Manual Mapper configuration". Paragraphs are numbered from 0 for the latest one received,
counting back; lines within a paragraph from 0. -1 is not explained in the help; it probably means "any" or "found
automatically" (**unknown**). azMUD's text capture (`ParagraphRoomCapture`, `src/AzMud.Mapper/Tracking/TextRoomCapture.cs`)
has no paragraph numbers: a paragraph (ended by a prompt or a blank line) that has an exit line is a room, and the name
and description are found in that paragraph. All of azMUD's settings on these tabs are **session** settings (saved with the
session, as the tabs say), as cMUD's `.zfg` is per session. They only apply when the room data comes from text
(`MapCapture` = Automatic with no GMCP or MXP room data, or Text capture).

### Room Na[me] (screenshot 03)

| Control | Type | Value | cMUD setting | azMUD |
|---|---|---|---|---|
| Room Name | checkbox | [x] | `.zfg` ("If the MUD does not display a room name… uncheck the Room Name option") | session: `MapCaptureName` (`azmud.mapper.capture.name`), "The MUD shows room names" |
| Name Paragrap[h] (truncated) | number (spin) | -1 | `.zfg` | — |
| Name Start Lin[e] (truncated) | number (spin) | 0 | `.zfg` | session: `MapNameLine` (`capture.name.line`), "Name line in the paragraph" |
| Parse vNum in Name | checkbox | [x] | `.zfg` ("look for the room number (called vnum) in the line containing the room name") | session, partly: `MapVnumPattern` (`capture.vnum.pattern`), a regular expression instead of a switch |
| *(gap)* | | | | |
| Match Room Name at Start of line | checkbox | [ ] | `.zfg` | — |
| Match Room Name at End of line | checkbox | [ ] | `.zfg` ("usually the best option since many MUDs display the MUD prompt before a room name") | session: `MapNameAfterPrompt` (`capture.name.afterprompt`), on by default in azMUD |
| Match partial room name | checkbox | [ ] | `.zfg` (not in the help) | — |
| Ignore upper/lower case when matching name | checkbox | [ ] | `.zfg` (not in the help) | code: azMUD always compares names ignoring case (`RoomTracker`) |
| *(gap)* | | | | |
| Name ends with period | checkbox | [ ] | `.zfg` | session: `MapNamePeriod` (`capture.name.period`) |
| Room Name uses Proper-case | checkbox | [ ] | `.zfg` | session: `MapNameProperCase` (`capture.name.propercase`) |

The Start and End of line options are also per room in cMUD's Room Properties (the speedwalk confirmation trigger's
match), so they probably decide how the room-name trigger is anchored as well as where the name is found.
azMUD adds `MapNameColor` (the name line's colour) and `MapNamePattern` (a regular expression for the name line).

**Not implemented in azMUD**: Name Paragraph, Match Room Name at Start of line, Match partial room name, a switch for
Ignore upper/lower case (always on), a Parse vNum switch (azMUD needs a pattern).

### Room Descripti[on] (screenshot 04)

| Control | Type | Value | cMUD setting | azMUD |
|---|---|---|---|---|
| Room Description | checkbox | [x] | `.zfg` | session: `MapCaptureDesc` (`capture.desc`), "Capture the room description" |
| Description Paragrap[h] (truncated) | number (spin) | -1 | `.zfg` | — |
| Description Start Lin[e] (truncated) | number (spin) | 0 | `.zfg` | — (the lines between the name and the exits) |
| Multiline Description | checkbox | [ ] | `.zfg` | code: descriptions are always every line between the name and the exits |
| Room Description changes | checkbox | [ ] | `.zfg` (not in the help) | — (probably "do not use the description to recognise rooms"; azMUD has `TrackerOptions.MatchDescription`, off, and `RelocateByDescription`, on, with no setting) |

**Not implemented in azMUD**: Description Paragraph, Description Start Line, a Multiline switch (always multi-line),
Room Description changes.

### Room Ex[its] (screenshot 05)

Two columns: the left one as on the other tabs, the right one the exit keyword.

| Control | Type | Value | cMUD setting | azMUD |
|---|---|---|---|---|
| Room Exits | checkbox | [x] | `.zfg` ("If your MUD does not display room exit information, you can turn this option off") | code: always on (azMUD finds rooms by their exit line) |
| Exits Paragraph | number (spin) | -1 | `.zfg` | — |
| Exits Start Line | number (spin) | 0 | `.zfg` | — |
| *(gap)* | | | | |
| Multiline Exits | checkbox | [ ] | `.zfg` | session (October 2026): `MapExitsMultiline` (`capture.exits.multiline`): the exit list goes on over the next lines, a list wrapped until its bracket closes (`[Exits: north east` / `south west]`) or one exit per line (`North - The Church`, each line's first word when it is a direction); the room then ends with its paragraph (a prompt or a blank line), not the exit line (`TextCaptureOptions.MultiLineExits`) |
| Exit in Prompt | checkbox | [ ] | `.zfg` | session (October 2026): `MapExitsInPrompt` (`capture.exits.prompt`): a room text without an exit line takes the exits of the prompt that ends it (`<100hp Exits: north, south>`; the word "exit" or "exits" and the list up to a closing bracket, `TextCaptureOptions.PromptExits`). Letter runs (`NSEW`) are not split (Single character exits is not built) |
| Exit in Room Name | checkbox | [ ] | `.zfg` | session (October 2026): `MapExitsInName` (`capture.exits.name`): a bracketed list at the end of the name line (`Market Street (n, e, s)`, `[Exits: n e]`) is the exits when there is no exit line, and is taken off the name either way (`TextCaptureOptions.NameExits`) |
| Use short exit names | checkbox | [ ] | `.zfg` ("only the shortest name for the exit will be searched for") | — |
| Single character exits | checkbox | [ ] | `.zfg` (not in the help; probably exits shown as letters, `NSEW`) | — |
| Use entire exit paragraph | checkbox | [ ] | `.zfg` ("for muds that put the exits in the description") | — |
| *right:* Exit line contains key | checkbox | [ ] | `.zfg` | session, partly: `MapExitPattern` (`capture.exits.pattern`); the keyword is part of the pattern, always required |
| Exits after keyword | checkbox | [ ] | `.zfg` (the exits are on the line after the keyword; not with the option above) | — |
| Exit line keyword | text | exit | `.zfg` (the sample `.zfg` holds `exit`) | session, partly: `MapExitPattern`, a regular expression (the default matches `exits:`, `obvious exits:`, `[Exits: …]`) |

azMUD adds `MapExitsFirst` ("Exits come before the description").

**Not implemented in azMUD**: Room Exits off, Exits Paragraph, Exits Start Line, Use short exit names, Single character
exits, Use entire exit paragraph, Exits after keyword, and the keyword as a plain word (azMUD has the pattern). (October
2026: Multiline Exits, Exit in Prompt and Exit in Room Name are there.)

### MUD Prom[pt] (screenshot 06)

| Control | Type | Value | cMUD setting | azMUD |
|---|---|---|---|---|
| Auto Prompt detect | checkbox | [ ] | `.zfg` | session: `MapAutoPrompt` (`capture.prompt.auto`), on by default |
| No Prompt | checkbox | [ ] | `.zfg` | — |
| Complex prompt | checkbox | [x] | `.zfg` ("should almost always be checked") | — |
| Number prompt | checkbox | [ ] | `.zfg` (the prompt starts with a number) | code, partly: the automatic detection counts a line with more digits than letters as a prompt |
| Allow string> prompt | checkbox | [x] | `.zfg` (text followed by `>`, `]` or `)`) | code, partly: the automatic detection accepts `text>` and `[text]` |
| *(gap)* | | | | |
| Prompt cha[r] (truncated) | text (one character) | empty | `.zfg` | session: `MapPromptChar` (`capture.prompt.char`), "Prompt character" |
| Prompt trigger pattern: | text (a full-width box under a divider) | empty | `.zfg` (the sample holds a pattern) | session: `MapPromptPattern` (`capture.prompt.pattern`), always a regular expression |
| PERL Regular Expression | checkbox | [ ] | `.zfg` (the pattern is a regular expression, not a zScript pattern) | session, partly: azMUD's pattern is always a regular expression |
| Wait for prompt in SAFE speedwalking | checkbox | [ ] | `PromptStepSafe` | map: `PromptStepSafe`: a Safe walk that sends its steps in bursts (Maximum steps in Safe mode) sends the next burst on the prompt after the last room is confirmed (`MapWalker.WaitForPromptSafe`) |
| Wait for prompt in SLOW speedwalking | checkbox | [x] | `PromptStepSlow` | map: `PromptStepSlow`: a Slow walk sends the next step on the prompt after the room is confirmed, as the `#OK` help says ("the next step will be sent to the MUD when the MUD Prompt is received"; `MapWalker.WaitForPromptSlow`) |
| Allow blank line to trigger speedwalking as prompt | checkbox | [x] | `BlankPrompt` | map: `BlankPrompt`: for the two waits, a blank line counts as the prompt |

The last three are the only Configuration controls with `.ini` keys, so this tab mixes the `.zfg` and the `.ini`.
azMUD also takes `#TAG prompt` from triggers (as cMUD does). For the waits, azMUD counts as the prompt a prompt the MUD
ends with GA/EOR (or the client's prompt timer), a line equal to the last prompt, and, with the text capture, a line it
takes for a prompt. A wait that gets no prompt within the Slow walking timeout sends the next step anyway (the last one
was confirmed); Fast walks never wait. azMUD's `MapBlankLineEnds` ("A blank line ends the room", `capture.prompt.blank`)
stays, as azMUD's own option for the text capture's paragraphs.

**Not implemented in azMUD**: No Prompt, Complex prompt, switches for Number prompt and Allow string> prompt (both are
part of the automatic detection), a zScript (non-regex) prompt pattern. (October 2026: the prompt waits and the blank
line as a speedwalk prompt are there.)

## 3. Interfa[ce] (screenshot 07; no tabs)

| Control | Type | Value | cMUD setting | azMUD |
|---|---|---|---|---|
| Icon in task bar | checkbox | [ ] | the map window's `Taskbar` (INFERRED) | — (N/A: Windows task bar) |
| Transparent (only on Win2000/XP) | checkbox | [ ] | the map window's `Alpha` (INFERRED) | — (N/A) |
| Snap to grid | checkbox | [x] | `Snap` | map: `Snap`, also View › Grid › Snap to Grid |
| Output room info when offline | checkbox | [x] | `ShowOutput` (INFERRED: shows the room's name and description in the session window when you move on the map while not connected) | map: `ShowOutput`: without a connection, moving on the map (Keyboard Creation, Set Current Position) shows the room's name, description and exits in the session window, as local lines after the room's scripts ran (`SessionMapper.ShowRoomOffline`) |
| Allow speedwalking in Map mode | checkbox | [x] | no `.ini` key (`.zfg`?) | code: always allowed |
| Use Room ID value instead of vNum | checkbox | [x] | no `.ini` key (`.zfg`?) | — (meaning **unclear**: the room key instead of the vnum in the hint's `<id>` and the spreadsheet, or `%roommode`?) |
| **Auto Connect** (group): All directions / Not diagonals / None | radio | (•) None | `AutoConnect`, `AutoDiag` (INFERRED: None = `AutoConnect=0`; Not diagonals = `AutoConnect=1`, `AutoDiag=0`; All directions = both 1) | map: `AutoConnect`, `AutoDiag` (a choice, in cMUD's order): a room made in Map mode is linked both ways, untested, to the room one grid step away in each compass direction (the four, or all eight; never up or down) when neither has a link that way (`RoomTracker.AutoConnect`). What cMUD links exactly is INFERRED from the labels (see the open questions) |
| Only autoconnect using keypad | checkbox (in the group) | [x] | `AlwaysConnect` inverted? (INFERRED: `AlwaysConnect=0` with the box ticked) | map, under azMUD's own key `AutoConnectKeypad` (on by default, as shown): Auto Connect only for the rooms Zone › Keyboard Creation makes, not for the rooms mapped from the MUD. Not `AlwaysConnect`, which azMUD uses for "Always link to an existing room in that direction" (open question 4) |
| Only autoconnect stub exits | checkbox (in the group) | [x] | `ConnectStub` (INFERRED: `ConnectStub=1`) | map: `ConnectStub`: Auto Connect links only to a neighbour with an unexplored stub pointing back; azMUD also uses it when a move leads to where a room of the same name is (it links to it if its exit back is a stub or missing) |
| Hint | text | `<name>\n#<id>` | `RoomHint` | map: `RoomHint` (`RoomHintTemplate`): `<name>`, `<id>` (the room key), `<vnum>`, `<x>`, `<y>` and `\n` are filled in and the session's @vars and %functions expanded (in the template only, never in the room's text); empty (a map whose `.ini` has no `RoomHint`): azMUD's own tooltip (name, short name, key, vnum and zone, `MapView.Describe`). The room's own hint, `ObjectTbl.Hint`, is kept but not shown |
| *(under Hint, text):* "Use @vars, %func, \n, <id>, <vnum>, <name>, <x>, <y>," | label | – | – | – |

The Hint help text ends with a comma, so more placeholders may be cut off (**truncated?**). azMUD adds `DragSelect`
("Drag on empty space to select rooms", View › Drag to Select rooms; an `.ini` key cMUD sets from its View menu) and
the displayed zone's grid spacing (cMUD's View › Grid X and Y spacing) on this tab.

In azMUD's window Auto Connect's three options are a block titled "Auto Connect", as cMUD's group box.

**Not implemented in azMUD**: a switch for Allow speedwalking in Map mode, Use Room ID value instead of vNum. Icon in task
bar and Transparent are N/A.

## 4. Strings and Doors (screenshot 08; no tabs)

| Control | Type | Value | cMUD setting | azMUD |
|---|---|---|---|---|
| "The door string is sent to open doors during walking Use %1 for the direction of the door, and %2 for the door name" | label | – | – | – |
| (door string) | text | `open %1` | the Door link kind's script, `ExitKindTbl.Script` (INFERRED) | map database (October 2026): "The door string", the script of the map's first door kind that is not locked (`MapDatabase.DoorKind`), saved in the map (one undo step; read only with Edit map off); walks send it (`PathFinder.MakeStep`). Edit › Link Kinds edits every kind's script |
| Command send to unlock and open locked door | text | `unlock %1;open %1` | the Locked Door kind's script (INFERRED) | map database (October 2026): the script of the map's first locked door kind, as above |
| Default door name if %2 is not defined (indented) | text | door | `DefDoor` | map: `DefDoor`: `%2` of a door script for a link with no door name, in walks and `%pathfrom` (`PathOptions.DefaultDoorName`; empty: `door`) |
| Only send door command, do not send direction | checkbox | [ ] | `SendDoorDir` (INFERRED: `SendDoorDir=0` with the box unticked) | map: `SendDoorDir`: a walk through a door link sends the door command in place of the move, for door scripts that move you (`open %1;%1`); the speedwalk string keeps the move when door commands are not in it (`PathOptions.DoorCommandOnly`) |
| Auto Door creation (indented) | checkbox | [x] | `AutoDoor` (VERIFIED October 2026: unticking it in cMUD 3.34 writes `AutoDoor=0`, nothing else) | map: `AutoDoor`: an exit the MUD shows as closed (`(north)`) is mapped as a door link (`TrackerOptions.AutoDoorCreation`) |
| *(a divider)* | | | | |
| Look Comman[d] (truncated) | text | look | `LookCommand` (`%look`, `#LOOK`) | map: `LookCommand` |

The label's `%1` is the direction and `%2` the door name, and azMUD does the same since October 2026 (before, it put the
door name in both).

**`AutoDoor` is Auto Door creation** (checked in cMUD 3.34, October 2026, on the user's own map: unticking the box
changed only `AutoDoor=1` to `AutoDoor=0` in the map's `.ini`). It does not decide whether doors are opened: with
`AutoDoor=0`, typing `n` towards a Door link (an unexplored stub, even) still sent `open n` and then `n`, and with
`AutoDoor=1` the same. cMUD sends the door string for door links on walks and typed moves alike, and `%1` is the
short direction (`n`; typing `north` also sent `open n`). Until then azMUD read `AutoDoor` as "open doors while walking";
that switch is now azMUD's own, under the key `OpenDoors` (on by default), and `AutoDoor` drives Auto Door creation.
INFERRED: what Auto Door creation does. azMUD reads it as making a door link of an exit the MUD shows as closed
(bracketed, `(north)`), which the help's `#TRIGGER {(%w) is closed} {#DOOR %lastdir() %1;#NODIR}` does by hand.

(October 2026: the door and locked-door strings are there, as the map's Door and Locked Door link kinds' scripts; a map
without such a kind shows the row read only, with Edit › Link Kinds to add one.) With Auto Door creation on, a door the
MUD shows in brackets in the exit line (`(north)`) becomes a door stub when the room is mapped; off, a plain stub.

## 5. Speedwalki[ng] (screenshot 09; no tabs)

| Control | Type | Value | cMUD setting | azMUD |
|---|---|---|---|---|
| **Speedwalking Mode** (group): FAST (ignore MUD output) / SAFE (send all commands, but step map movement) / SLOW (use slowwalking commands) | radio | (•) FAST | `MapSpeed` (`%walkmode`: 0 Fast, 1 Safe, 2 Slow) | session over map: `MapWalkMode` (`azmud.mapper.walk`; empty = the map's `MapSpeed`), also Actions › Speedwalk Mode and the Tracking toolbar |
| **Automatic step confirmation** (group): Match first line of room Description / Match Room Name / Disable automatic confirmation | radio | (•) Match Room Name | no `.ini` key (the help: "Match Room description during speedwalk", on the Speedwalk page of the configuration) | session, partly: `MapStepConfirm` (`azmud.mapper.walk.confirm`, `TrackerOptions.StepConfirmation`), a choice. During a Safe or Slow walk in Follow mode, Match Room Name recognises the step's room by its name (and vnum), Match first line of room Description by the first line of its description (by the name when the MUD sends none), and Disable takes no room from the MUD: only `#OK` confirms the step (your own trigger, the Slow walking timeout). Partly: as azMUD has always done with names, a room whose name or first line differs from the expected one still confirms the step (the map is trusted, the mismatch reported), where cMUD's confirmation trigger would not match |
| Center map after every movement | checkbox | [ ] | `AutoCenter` | partly: the map panel's Follow toggle (◎, per session view state) centres on every move; `AutoCenter` is not read |
| Speedwalk when double-click on room | checkbox | [x] | `DoubleSpeed` (INFERRED: `DoubleSpeed=1`; `cmud-other-files.md` reads it as "Fast speedwalk") | map: `DoubleSpeed`: off, a double-click selects the room (Speedwalk to room in its menu still walks) |
| Update map on each step | checkbox | [ ] | `WalkRefresh` (INFERRED) | map: `WalkRefresh`, INFERRED meaning: on, the map view scrolls with the marker at every step of a Safe or Slow walk; off, the marker moves and the view scrolls to it when the walk ends (`MapViewModel.HoldFollow`; a Fast walk jumps there at once either way) |
| Highlight speedwalk path | checkbox | [x] | `ShowPath` | map: `ShowPath`: the walk's rooms and links are highlighted (`#PATHHIGH` highlights either way) |
| Add door commands to Saved Paths | checkbox | [ ] | `SaveDoorPath` | map: `SaveDoorPath` |
| Warn about long speedwalks | checkbox | [x] | `WarnWalk` | map: `WarnWalk`: a walk started from the map (double-click, Speedwalk to room, the search, the nearby pane, a favourite) with more steps than azMUD's `WarnWalkSteps` (50 by default) asks first; `#WALK` in scripts does not. cMUD's limit is not known |
| Use vNum to match rooms | checkbox | [ ] | no `.ini` key (the version history: set by the configuration on GMCP MUDs) | session: `MapUseVnum` (`azmud.mapper.vnummatch`, `TrackerOptions.UseVnumMatching`), on by default |
| *right:* Maximum steps in Safe mod[e] (truncated) | number (spin) | 0 | `MaxSteps` | session: `MapSafeBurst` (`azmud.mapper.walk.burst`), "Safe mode: steps sent before waiting"; `MaxSteps` is not read |

azMUD adds `WarnWalkSteps` (map, azMUD's own key: "A long speedwalk has more than" so many steps), `MapRecordVnums`
(session: record the MUD's room numbers while walking in Follow mode), and `WalkTimeout` and `AbortWalk` (session;
cMUD's Preferences › Scripting › Slow walking, which cMUD's Slow walks also use).

**Not implemented in azMUD**: `AutoCenter` (the panel's Follow toggle instead). (October 2026: Automatic step
confirmation, in part; Speedwalk when double-click on room, Update map on each step, Highlight speedwalk path and Warn
about long speedwalks.)

## Summary

83 controls (radio groups counted as one): Appearance 19 (General 8, Colors 11), Configuration 38 (Room Name 10, Room
Description 5, Room Exits 12, MUD Prompt 11), Interface 10, Strings and Doors 6, Speedwalking 10.

| | Controls |
|---|---:|
| azMUD has the same setting | 47 |
| azMUD has it in part (read only, always on, a pattern instead of a switch, another place) | 15 |
| azMUD has nothing like it | 19 |
| N/A (Windows only) | 2 |

The main gaps: the hue, the Configuration tabs' paragraph numbers and remaining exit options.
(October 2026, with the shared maps: Track session window changes, the two door strings, Multiline Exits, Exit in Prompt
and Exit in Room Name became the same setting.) (October 2026: Output room info when offline, Auto Connect, the Hint template, Default door name and Only send
door command are now the same setting in azMUD; Only autoconnect using keypad is there under a key of azMUD's own, so in
part. Later in October 2026: the six map colours, Color rooms without Real vNum and its colour, Set Map Font, the two
prompt waits, the blank line as a prompt, Speedwalk when double-click on room, Update map on each step, Highlight
speedwalk path and Warn about long speedwalks became the same setting; Automatic step confirmation is there in part.)

## Not implemented in azMUD, per tab

- **Appearance › General**: Draw symbol in Pause rooms (the flag is there; the symbol is not drawn).
- **Appearance › Colors**: the current room's marker colour; Overall Hue and Fine tune Hue (the schemes are not known).
- **Configuration › Room Name**: Name Paragraph, Match Room Name at Start of line, Match partial room name, the Ignore
  case switch, the Parse vNum switch.
- **Configuration › Room Description**: Description Paragraph, Description Start Line, the Multiline switch, Room
  Description changes.
- **Configuration › Room Exits**: Room Exits off, Exits Paragraph, Exits Start Line, Use short exit names, Single
  character exits, Use entire exit paragraph, Exits after keyword, a plain exit keyword.
- **Configuration › MUD Prompt**: No Prompt, Complex prompt, the Number prompt and Allow string> prompt switches, a
  zScript prompt pattern.
- **Interface**: the Allow speedwalking in Map mode switch, Use Room ID value instead of vNum (Icon in task bar and
  Transparent: N/A).
- **Strings and Doors**: Auto Door creation.
- **Speedwalking**: reading `AutoCenter`; Automatic step confirmation's strict matching (a mismatched room still
  confirms a step in azMUD).

## azMUD's Map Preferences window

Since October 2026 azMUD has one window, **Map Preferences**, with cMUD's categories and tabs in cMUD's order. It replaced
the Map Properties dialog and the Preferences window's Mapper category. The options and how they work are unchanged;
only where they are shown moved.

- **Opened by**: the map panel's Edit › Map Properties (Ctrl-O), at Appearance; Config › Configuration Settings, at
  Configuration › Room Name (cMUD's help: "the section for the Room Name configuration will be shown"); the map
  panel's ⋯ › Map Preferences… and Options › Map Preferences…, at Appearance (at Configuration when no map is open).
  The Preferences window's Mapper category is now one page that says where the options went, with an **Open Map
  Preferences…** button; Protocols › GMCP room data is the same kind of page, and its button opens Configuration ›
  Room data. Map Preferences opens over the window it was opened from.
- **Look**: the Preferences window's (the category list with an icon per category, the tab strip, the blocks of rows,
  the search). Each row shows its label, then where it is kept: `ini: <key>` for the map's `.ini`, `zone: <field>` for
  the zone, `%pref(<ID>)` for the session's (scripts read and write these as before). On macOS the window has the
  unified title bar (the client area extends under it; the list's top and the page's header move the window).
- **Buttons**: OK, Apply and Cancel, as in the Preferences window (the user's rule for azMUD; cMUD's window has none and
  applies each change at once). Nothing is stored until OK or Apply; Cancel discards what was not applied. The line
  beside the buttons counts the changes, or says why nothing was stored (the `.ini` could not be written).
- **Where it is saved**: a line at the top of each tab: "Saved in AardMap.ini: every session that uses this map" for
  the map's tabs, "Saved with this session" for the session's. A tab with options of both kinds names the others in
  that line, and their rows say it too (Colors: Use cMUD's colours is the session's; Speedwalking: Add door commands to
  Saved Paths is the map's; Interface: the grid spacing is the zone's, in the map database). The map's options are read
  only when no map is open, the session's when no session is.
- **azMUD's options** come after cMUD's on their tab, in a block titled "azMUD options", and their row's ID says
  `· azMUD`. Configuration has two tabs of azMUD's own after cMUD's four (marked as azMUD's): Room data and Failed moves.
- **Left out**: every cMUD option azMUD does not implement (listed per tab above), until it does.

| Tab | Scope | cMUD's options (cMUD's labels) | azMUD's options |
|---|---|---|---|
| Appearance › General | map | Show untested links as gray (`ShowTested`), Show room numbers (`ShowRoomNum`); Draw X in Do Not Enter rooms (`DrawDoNotEnter`); Track session window changes (`TrackWindow`); Color rooms without Real vNum (`ColorvNum`), Color of rooms without Real vNum (`RealCol`); Set Map Font: Font (`FontName`), Size (`FontSize`), Font style (`FontStyle`), Color (`FontCol`) | Show room names on the map (`UseRoomName`), Show the grid (`ShowGrid`) |
| Appearance › Colors | map | Background color (`Color`), Room color (`RoomCol`), Line color (`LineCol`), Level below color (`BelowCol`), Level above color (`AboveCol`), Selected color (`SelectCol`); Solid below (`FillBelow`), Solid above (`FillAbove`) | Grid color (`GridCol`), Use cMUD's colours (a white map) instead of the app theme (`MapCmudColors`, session) |
| Configuration › Room Name | session | Room Name (`MapCaptureName`), Name Start Line (`MapNameLine`), Parse vNum in Name (`MapVnumPattern`, a pattern); Match Room Name at End of line (`MapNameAfterPrompt`); Name ends with period (`MapNamePeriod`), Room Name uses Proper-case (`MapNameProperCase`) | Room name colour (`MapNameColor`), Room name pattern (`MapNamePattern`) |
| Configuration › Room Description | session | Room Description (`MapCaptureDesc`) | – |
| Configuration › Room Exits | session | Multiline Exits (`MapExitsMultiline`), Exit in Prompt (`MapExitsInPrompt`), Exit in Room Name (`MapExitsInName`); Exit line keyword (a pattern) (`MapExitPattern`) | Exits come before the description (`MapExitsFirst`) |
| Configuration › MUD Prompt | session | Auto Prompt detect (`MapAutoPrompt`); Prompt char (`MapPromptChar`), Prompt trigger pattern (`MapPromptPattern`), Wait for prompt in SAFE speedwalking (`PromptStepSafe`, map), Wait for prompt in SLOW speedwalking (`PromptStepSlow`, map), Allow blank line to trigger speedwalking as prompt (`BlankPrompt`, map) | A blank line ends the room (`MapBlankLineEnds`; until October 2026 shown in cMUD's place of Allow blank line…) |
| Configuration › Room data (azMUD's) | session | – | Room data from (`MapCapture`); GMCP room data: `GmcpRoomPackage`, `GmcpRoomMaxNum`, `GmcpRoomNum`, `GmcpRoomName`, `GmcpRoomZone`, `GmcpRoomTerrain`, `GmcpRoomDesc`, `GmcpRoomExits`, `GmcpRoomFlags`, `GmcpRoomX`, `GmcpRoomY` |
| Configuration › Failed moves (azMUD's) | session | – | Messages that cancel a move (`MapFailures`) |
| Interface | map | Snap to grid (`Snap`), Output room info when offline (`ShowOutput`); Auto Connect: Auto Connect (`AutoConnect`, `AutoDiag`), Only autoconnect using keypad (`AutoConnectKeypad`, azMUD's key), Only autoconnect stub exits (`ConnectStub`); Hint (`RoomHint`) | Drag to select rooms (`DragSelect`), Always link to an existing room in that direction (`AlwaysConnect`); Grid of the zone *name*: Grid X spacing, Grid Y spacing (the displayed zone's `GridXInc`, `GridYInc`, saved with the zone) |
| Strings and Doors | map | The door string (`DoorString`: the Door link kind's script, saved in the map database), Command send to unlock and open locked door (`LockedDoorString`: the Locked Door kind's), Default door name if %2 is not defined (`DefDoor`), Only send door command, do not send direction (`SendDoorDir`); Look Command (`LookCommand`) | Open doors while walking (`AutoDoor`) |
| Speedwalking | session | Speedwalking Mode (`MapWalkMode`; "The map's default" is the `.ini`'s `MapSpeed`); Automatic step confirmation (`MapStepConfirm`); Speedwalk when double-click on room (`DoubleSpeed`, map), Update map on each step (`WalkRefresh`, map), Highlight speedwalk path (`ShowPath`, map), Add door commands to Saved Paths (`SaveDoorPath`, map), Warn about long speedwalks (`WarnWalk`, map), Use vNum to match rooms (`MapUseVnum`); Maximum steps in Safe mode (`MapSafeBurst`; empty: the `.ini`'s `MaxSteps`) | A long speedwalk has more than (`WarnWalkSteps`, map), Record the MUD's room numbers while walking in Follow mode (`MapRecordVnums`), Timeout value and Timeout aborts walk (`WalkTimeout`, `AbortWalk`: cMUD's Scripting › Slow walking, still there in the Preferences window too) |

A semicolon separates cMUD's gaps between options (each block is a card of its own). Not in the window:
`iMapDirChar` (the MapDir character stays on Preferences › Scripting › Special Characters, where cMUD has it), the
recall and start locations (Actions menu), the view state.

Where it is in the code: `MapPreferencesViewModel` (`src/AzMud.App/ViewModels/MapPreferencesViewModel.cs`) and
`Views/MapPreferencesWindow.axaml`, laid out by `MapPreferenceCatalog` (the tabs, their blocks and the map's `.ini` and
zone options); the session's options are `PreferenceCatalog` definitions marked `MapPreference`. The navigation, search
and OK / Apply / Cancel are shared with the Preferences window (`PreferencePagesViewModel`), as are the rows
(`Views/PreferenceGroupsView.axaml`) and the styles (`Styles/PreferenceWindow.axaml`). Tests: `MapPreferencesTests`.

Where it differs from the proposal written before it: azMUD's Room data tab comes after cMUD's four Configuration tabs
(the proposal put it first), as azMUD's own pages do in the Preferences window; cMUD's labels are used where cMUD's
window has the same option (the labels azMUD had are kept as search words); a row saved elsewhere than its tab says so
under its help. Set Map Font is a block of four rows (font, size, style, colour) rather than a button opening the system's
font dialog, as azMUD's rows are edited in place and stored on OK or Apply.

## Answers from the user (October 2026)

- **Applying**: cMUD's Map Preferences apply changes as they are made (no OK or Cancel). azMUD keeps its explicit OK /
  Apply / Cancel (the user's standing rule for azMUD), which this window will follow.
- **Use Room ID value instead of vNum**: scripting functions use the room key (the ID field) instead of the vNum, i.e.
  the switch behind `%roommode` 1 (see `cmud_ref_roomnumbers.txt`: the room key is the unique database key the mapper
  assigns; the vNum is unique within a zone and normally the MUD's number).
- **Track session window changes**: several sessions can share one map, each with its own tracked location; with this on
  the map follows (tracks) the location of whichever session window is active. The status bar's "Select tracking
  location" drop-down chooses it by hand. azMUD already keeps one location per session on a shared map (each session tab
  has its own map panel). Since October 2026 the panel can follow another session's location on the same map (Select
  tracking location, Set current location's drop-down), draws the other sessions as markers, and with this option on
  follows the active session.
- **Overall Hue**: pre-defined colour schemes for the map.

## Open questions

1. **Truncated names**: the categories are almost certainly Appearance, Configuration, Interface and Speedwalking (the
   help and the version history use those words); the tab "Col…" is taken to be Colors. A wider window would confirm
   them, and the clipped labels ("Name Paragrap[h]", "Prompt cha[r]", "Look Comman[d]", "Maximum steps in Safe
   mod[e]").
2. **Which `.ini`**: does this window write `<map>.ini`, the session's `<session>.ini`, or both, and which one wins when
   they differ? azMUD reads only `<map>.ini`.
3. **The values**: the screenshots do not match the 2021 `Aardwolf.ini`. The `.ini` (and `.zfg`) written right after
   taking them would settle the INFERRED matches: `MapSpeed`'s numbering (FAST shown), `DoubleSpeed`, `WalkRefresh`,
   `ShowOutput`, `SendDoorDir`, `AutoDoor`, `AlwaysConnect`, `AutoConnect`/`AutoDiag` and `ColorvNum`.
4. **AutoDoor and AlwaysConnect** (`AutoDoor` answered October 2026: it is Auto Door creation, and "Open doors while
   walking" moved to azMUD's own `OpenDoors`; `AlwaysConnect` is still open): if Auto Door creation is `AutoDoor` and Only autoconnect using keypad is
   `AlwaysConnect`, azMUD's Map Preferences uses both keys for other options ("Open doors while walking", "Always link to
   an existing room in that direction"). Should azMUD move its options to keys of its own? Until this is settled
   (October 2026): Only autoconnect using keypad is kept under azMUD's own key `AutoConnectKeypad` (on by default), so a
   cMUD map's `AlwaysConnect` keeps azMUD's meaning; Auto Door creation is not built, as it has no key of its own to use.
   If the answer is yes, `AutoConnectKeypad` becomes `AlwaysConnect` inverted, and Auto Door creation takes `AutoDoor`.
5. **Unclear options** (Track session window changes and Use Room ID value instead of vNum are answered above): Room Description changes,
   Single character exits, Match partial room name, Complex prompt against Auto Prompt detect, and what -1 means for a
   paragraph number. What does each do in cMUD?
6. **Door strings** (October 2026, decided as INFERRED): the two door strings are the scripts of the map's first Door
   and first Locked Door link kinds (`ExitKindTbl`, so they belong to the map and every session on it), and `%1` is the
   direction, `%2` the door name, as the window's label says. Still to confirm against cMUD: which kind a map with
   several door kinds edits.
7. **Hue** (answered: pre-defined colour schemes): which schemes, and what colours each sets? (The samples' `MapHue=142`
   matches the hue of their blue background, level and grid colours on Windows' 0–239 scale, so a scheme probably tints
   those; azMUD leaves the hue out until the list is known.)
8. **Buttons** (answered: yes, changes apply as they are made).
9. **azMUD's tabs in Configuration**: Room data (where rooms come from, and the GMCP paths) and Failed moves are after
   cMUD's four tabs, as azMUD's own pages are in the Preferences window; the proposal had Room data first, since it
   decides whether the four text tabs apply at all. Which does the user prefer?
10. **GMCP room data**: it moved from Preferences › Protocols to Map Preferences › Configuration › Room data, and the
    Protocols tab is now a link to it. Should it be on both (as Slow walking is), or only here?
11. **Labels**: cMUD's labels are used for the options cMUD's window has, even where azMUD's option differs a little
    (Show untested links as gray draws them dashed; Parse vNum in Name and Exit line keyword take a regular
    expression; Only autoconnect stub exits keeps azMUD's behaviour). Is that the wording wanted, or azMUD's older, more
    literal labels?
12. **Auto Connect's rules** (INFERRED from the labels; no help topic describes them): azMUD links a new room to the room
    one grid step away in each compass direction (four for Not diagonals, eight for All directions; never up or down),
    only when neither room has a link that way, only to a neighbour with a stub back when Only autoconnect stub exits is
    ticked, and, for a room mapped from the MUD, only in the directions the MUD listed. Does cMUD link up and down, look
    further than one grid step, or link rooms with names that differ? Which rooms does "using keypad" cover: Keyboard
    Creation only, or also the keypad's movement macros while mapping from the MUD?
13. **The configuration wizard's pages**: cMUD's wizard (help topics 2772, 2773) has a delay box, an Offline Setup button,
    a Log File control and a Capture from MUD button, and a page asking what to detect; its layout is not in the
    screenshots. azMUD's has three steps (the room text, marking the room, the settings) and a wait for the prompt
    (5 s by default) that can be changed. Is cMUD's delay a wait for the prompt, or a fixed pause?
14. **The speedwalking options' readings** (October 2026, INFERRED): does Update map on each step (`WalkRefresh`) mean
    the view scrolling with the marker, as azMUD reads it, or redrawing the marker itself? How many steps make a speedwalk
    "long" for Warn about long speedwalks (azMUD asks above its own `WarnWalkSteps`, 50)? Does Wait for prompt in SAFE
    speedwalking hold the next burst (azMUD's reading) or confirm each step on a prompt? Is `FontStyle` Delphi's
    `TFontStyles` number? Does a room whose name differs stop a Safe or Slow walk in cMUD (its confirmation trigger
    would not match), where azMUD trusts the map?
