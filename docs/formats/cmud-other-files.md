# Other cMUD session files

This covers the non-package, non-map files in a cMUD session directory, the files of cMUD's data folder around it (§8), and the two text interchange formats: cMUD XML and the zMUD text script export. The samples are in `references/aardwolf/` (2009-2011) and the user's 2021 cMUD data folder `references/new-cmud/CMUD/`.

A typical cMUD 3 session directory (`My Games/CMUD/<mud>/`) contains:

| File | What it is |
|---|---|
| `<mud>.pkg` | Session package: scripts and settings (`cmud-package-pkg.md`) |
| `<mud>_bak.pkg` | Automatic backup of the package. After cMUD 3.09 this can also be the pre-conversion SQLite 2 copy. |
| `<map>.dbm` | Map database (`cmud-map-dbm.md`) |
| `<map>.ini` | Mapper preferences for that map (§2) |
| `<mud>.ini` | Mapper preferences stored per session (§2) |
| `<map>.zfg`, `<mud>.zfg`, `*_bak.zfg` | Mapper configuration: the MUD-output parsing configuration (§1) |
| `<mud>.xly` | Window docking layout (§3) |
| `<mud>.tbz` | Toolbar/menu layout (§4) |
| `<mud>.txt` | MUD description text (§5) |
| `<mud>.gif` | Session icon (32×32 GIF), shown in the session list |

---

## 1. `*.zfg`: mapper configuration

The mapper configuration: Map Preferences › Configuration (the Room Name, Room Description, Room Exits and MUD Prompt
tabs; the Configuration Wizard writes the same options). The `.ini` `[Config]` section lists the `.zfg` files used
with the map, and the file name follows the map/session name. It is a small binary record written field by field.

Samples:

| File | Size | Version byte | Content |
|---|---:|---|---|
| `references/aardmap.zfg`, `references/aardwolf/{Aardwolf,aardmap,aardmap_bak}.zfg` (2009) | 61 | `0xD3` (211) | all zero after the first byte: no configuration |
| `references/new-cmud/CMUD/Aardwolf/aardwolf.zfg` and `aardwolf_bak.zfg` (2021, identical) | 87 | `0xD6` (214) | the layout below |

```
00000000: d600 0000 00ff ffff ffff ffff ff00 0000  ................
00000010: 0000 0000 0001 0000 0000 0000 0000 0000  ................
00000020: 0000 0000 0100 0004 0065 7869 7400 0100  .........exit...
00000030: 0000 0002 7300 0000 0001 1300 5e5c 5b20  ....s.......^\[
00000040: 5c77 2b5c 3a20 5c77 2b20 2020 205c 5d00  \w+\: \w+    \].
00000050: 0100 0000 0000 00                        .......
```

Layout of version 214 (every byte accounted for; *n* and *m* are the two string lengths):

| Offset | Size | 2021 value | Meaning | Status |
|---:|---:|---|---|---|
| 0 | 1 | `D6` | Format version. 211 files are 3 bytes shorter (the only one is blank), so the version adds fields. | INFERRED |
| 1 | 4×7 | `0, -1, -1, 0, 0, 1, 0` | int32 little-endian. After a leading 0, the paragraph and start-line numbers of the Room Name, Room Description and Room Exits tabs ("Name Paragraph", "Description Paragraph", "Exits Paragraph" = -1, -1, 0; "… Start Line" = 0, 1, 0). They fit Aardwolf's output: the name and the description in the paragraph before the exits one, the description one line after the name. | INFERRED (order) |
| 29 | 10 | `00×7 01 00 00` | Flag bytes (0/1): check boxes of the three room tabs (Room Name/Description/Exits, Parse vNum in Name, Match Room Name at Start/End of line, Multiline …). Which is which is UNVERIFIED. | UNVERIFIED |
| 39 | 2 + *n* | `04 00` `exit` | **Exit line keyword** (Room Exits tab): uint16 LE length, then the characters (cp1252; no terminator). `exit` is also the documented default. | VERIFIED (length prefix); INFERRED (field) |
| 41+*n* | 13 | `00 01 00 00 00 00 02 73 00 00 00 00 01` | Flag bytes of the Room Exits and MUD Prompt tabs (Exit line contains key, Exits after keyword; Auto Prompt detect, No Prompt, Complex prompt, Number prompt, Allow string> prompt) and probably the **prompt character** (`73` = `s`?) with a type byte before it. | UNVERIFIED |
| 54+*n* | 2 + *m* | `13 00` `^\[ \w+\: \w+    \]` | **Prompt trigger pattern** (MUD Prompt tab): uint16 LE length + characters. The only free-text field of the MUD Prompt tab, and it is a regular expression. | INFERRED |
| 56+*n*+*m* | 1 | `00` | UNVERIFIED | |
| 57+*n*+*m* | 1 | `01` | **PERL Regular Expression** (the prompt pattern is a regex) | INFERRED |
| 58+*n*+*m* | 6 | `00×6` | UNVERIFIED (padding or unset options) | |

The three "Wait for prompt in SAFE/SLOW speedwalking" and "Allow blank line …" check boxes on the same tab are not in
the `.zfg`: they are the `.ini` keys `PromptStepSafe`, `PromptStepSlow` and `BlankPrompt` (§2).

**azMUD** (`CmudMapperConfigFile` in `src/AzMud.Mapper/Services/`): the map menu's Config › Import Config › From zfg File
reads a binary `.zfg` in this layout (version 214, and only when the whole file is accounted for) and imports the
prompt trigger pattern into the session's mapper settings (a zScript pattern is converted to a regex when the PERL flag
is off). A blank file (the 2009 ones) reports that there is nothing to import, and any other layout is refused rather
than misread. `#CONFIG name` accepts a binary `.zfg` without applying anything to the map. The exit keyword is decoded
but not applied (azMUD's exit line is a regular expression, `TextCaptureOptions.DefaultExitPattern`); the flag bytes
wait for a second sample with known settings. To decode them, save a `.zfg` from cMUD with one check box changed at a
time and compare.

## 2. `*.ini`: mapper preferences (`AardMap.ini`, `Aardwolf.ini`)

These are plain Windows INI files, CRLF, written next to the map (`<map>.ini`) and edited in the mapper's Map
Preferences (Edit › Map Properties). The 2009 samples (`references/aardwolf/AardMap.ini`, `Aardwolf.ini`) and the
user's 2021 `references/new-cmud/CMUD/Aardwolf/Aardwolf.ini` have the same keys; the 2021 file adds `ColorvNum`,
`RealCol` and `RoomHint`.

The meanings below pair each key with a label of cMUD's Map Preferences dialog (screenshots in
`references/screenshots - mapper configuration/`; the dialog is transcribed in
`docs/reference/cmud-map-preferences-ui.md`). The pairing is by name and by elimination: INFERRED unless a row says
otherwise. The last column says what azMUD does with the key (`MapPreferences` reads every key; unknown ones are kept,
and saving writes only the keys an edit changed).

`[Options]` (booleans are 0/1; "2021" is the user's value):

| Key | 2021 | Map Preferences label (page) | Meaning | azMUD |
|---|---|---|---|---|
| `MaxSteps` | 0 | "Maximum steps in Safe mode" (Speedwalking) | A Safe walk sends this many steps, then waits for their rooms; 0 = all at once | **Used**: the default of the session's Safe-mode burst (`MapperSettings.SafeWalkBurst`, preference `MapSafeBurst`, key `walk.burst`), which overrides it when set |
| `DoubleSpeed` | 1 | "Speedwalk when double-click on room" (Speedwalking) | Double-clicking a room walks there | **Used** (`MapViewModel.WalkOnDoubleClick`; edited in Map Preferences since October 2026) |
| `MapSpeed` | 1 | Speedwalking Mode: FAST / SAFE / SLOW | `%walkmode` | **Used** (0 Fast, 1 Safe, 2 Slow; INFERRED order) |
| `AutoCenter` | 0 | "Center map after every movement" (Speedwalking) | | read |
| `WalkRefresh` | 0 | "Update map on each step" (Speedwalking) | Redraw (scroll) the map at each walk step | **Used** (October 2026), INFERRED meaning: on, the map view scrolls with the marker at every step of a Safe or Slow walk; off, the marker moves and the view scrolls to it when the walk ends (`MapViewModel.HoldFollow`) |
| `ShowPath` | 1 | "Highlight speedwalk path" (Speedwalking) | The walk's rooms and links are highlighted | **Used** (October 2026; `#PATHHIGH` highlights either way) |
| `SaveDoorPath` | 0 | "Add door commands to Saved Paths" (Speedwalking) | Door commands go into the speedwalk strings of saved paths | **Used** (`PathOptions.DoorCommandsInSpeedwalk`) |
| `WarnWalk` | 1 | "Warn about long speedwalks" (Speedwalking) | Ask before a long walk | **Used** (October 2026): a walk started from the map with more than `WarnWalkSteps` steps asks first; cMUD's limit is not known |
| `WarnWalkSteps` | – | azMUD's own key ("A long speedwalk has more than", Speedwalking) | The step count `WarnWalk` warns above (50 by default) | **Used** (azMUD only; cMUD ignores it) |
| `PromptStepSafe` | 0 | "Wait for prompt in SAFE speedwalking" (Configuration › MUD Prompt) | A Safe walk's next burst waits for the prompt | **Used** (October 2026): a Safe walk sending bursts (`MaxSteps`) sends the next one on the prompt after the last room is confirmed (`MapWalker.WaitForPromptSafe`) |
| `PromptStepSlow` | 1 | "Wait for prompt in SLOW speedwalking" (MUD Prompt) | Slow walking sends the next step when the prompt arrives (the `#OK` help: "the next step will be sent to the MUD when the MUD Prompt is received") | **Used** (October 2026): the next step goes on the prompt after the room is confirmed (`MapWalker.WaitForPromptSlow`); no prompt within the Slow walking timeout, it goes anyway |
| `BlankPrompt` | 1 | "Allow blank line to trigger speedwalking as prompt" (MUD Prompt) | A blank line counts as the prompt for the two waits | **Used** (October 2026) |
| `DefDoor` | `door` | "Default door name if %2 is not defined" (Strings and Doors) | `%2` of a door script when the link has no door name | **Used** (`PathOptions.DefaultDoorName`, in walks and `%pathfrom`) |
| `SendDoorDir` | 0 | "Only send door command, do not send direction" (Strings and Doors) | After opening a door, do not send the move itself (INFERRED; the key's name reads the other way) | **Used** (October 2026: `PathOptions.DoorCommandOnly`) |
| `AutoDoor` | 1 | "Auto Door creation" (Strings and Doors) | Create a door when the MUD reports one (INFERRED from the dialog: it is the page's only other door check box). azMUD reads it as "send door commands while walking" (`PathOptions.SendDoorCommands`), a doubtful reading | used (as the walk's door commands) |
| `LookCommand` | `look` | "Look Command" (Strings and Doors) | `%look` | **Used** |
| `ShowTested` | 0 | "Show untested links as gray" (Appearance › General) | `ExitTbl.Tested` | **Used** |
| `ShowRoomNum` | 0 | "Show room numbers" (Appearance › General) | | **Used** |
| `DrawDoNotEnter` | 1 | "Draw X in Do Not Enter rooms" (General) | | **Used** |
| `DrawPaused` | 1 | "Draw symbol in Pause rooms" (General) | | read, not used |
| `TrackWindow` | 1 | "Track session window changes" (General) | The map follows the session window that has focus | read, not used |
| `ColorvNum`, `RealCol` | 1, 8421504 | "Color rooms without Real vNum" + colour (General) | Fill rooms without flag 1024 (cmud-map-dbm.md §4.1) in this colour | **Used** (October 2026: over the room's own and its kind's colour) |
| `FontName`, `FontSize`, `FontStyle`, `FontCol` | Segoe UI, 9, 0, 0 | "Set Map Font" (General) | Map label font. `FontStyle` is INFERRED to be Delphi's `TFontStyles` as a number (1 bold, 2 italic, 4 underline, 8 strikeout) | **Used** (edited in Map Preferences since October 2026; bold and italic are drawn, underline and strikeout kept) |
| `FillAbove`, `FillBelow` | 0, 1 | "Solid above", "Solid below" (Appearance › Colors) | Shade the levels above and below | **Used** |
| `Snap` | 1 | "Snap to grid" (Interface) | | **Used** |
| `ShowOutput` | 1 | "Output room info when offline" (Interface) | Print the room's name and description when moving on the map offline | **Used** (October 2026: the room's name, description and exits as local lines) |
| `UseRoomName` | 1 | "Use Room ID value instead of vNum" (Interface)? | Label rooms with their short name (ID) | **Used** (room labels) |
| `AutoConnect`, `AutoDiag` | 0, 0 | Auto Connect: "All directions" / "Not diagonals" / "None" (Interface) | `AutoConnect` off = None; on, `AutoDiag` picks all directions or not diagonals | **Used** (October 2026: `RoomTracker.AutoConnect`, Map mode only) |
| `AlwaysConnect` | 0 | "Only autoconnect using keypad" (Interface), inverted (INFERRED) | | **Used** (the tracker), as azMUD's "Always link to an existing room in that direction" |
| `AutoConnectKeypad` | 1 | azMUD's own key for "Only autoconnect using keypad" (Interface), until cMUD's is known | Auto Connect only for Keyboard Creation's rooms | **Used** (azMUD only; cMUD ignores it) |
| `ConnectStub` | 1 | "Only autoconnect stub exits" (Interface) | | **Used** (the tracker) |
| `RoomHint` | `<name>\n#<id>` | "Hint" (Interface): "Use @vars, %func, \n, <id>, <vnum>, <name>, <x>, <y>" | The room tooltip | **Used** (October 2026: `RoomHintTemplate`; absent or empty: azMUD's own tooltip) |
| `ShowGrid`, `GridInc`, `GridIncY` | 0, 120, 120 | View › Grid | Grid display and spacing | `ShowGrid` **used**; the spacing comes from the zone |
| `DragSelect` | 0 | View › Drag to Select Rooms | | **Used** |
| `ParseMode` | – | (`%parsemode`) | | **Used** |
| `SortZone`, `SortFav`, `ShowNearby2`, `SplitSize`, `TabPage` | 1, 1, 0, 150, 0 | the zone/favourite/nearby panes | UI state | kept |

Not in the `.ini`: the dialog's "Icon in task bar", "Transparent", "Allow speedwalking in Map mode", the Automatic step
confirmation choice (Match first line of room Description / Match Room Name / Disable) and "Use vNum to match rooms"
have no key here, so they are stored elsewhere (the `.zfg`, `cmud.ini` or the package; UNVERIFIED). The door and
locked-door strings are the map's `ExitKindTbl` scripts (cmud-map-dbm.md §6).

`[Startup]`: `StartRoom`, `DoStart`, `PrevRoom`, `RecallRoom`: the room keys of the start position and the "recall"
room (`#RECALL`), and the room the map was left in. The 2021 file has `StartRoom=5`, `DoStart=1`, `PrevRoom=10303`,
`RecallRoom=538` (The Grand City of Aylor, whose Aardwolf vnum 32418 the package's `MapData.Recall` also names).

`[Colors]`: `TColor` integers in BGR; negative values are Windows system colours (`0xFF0000nn`). Keys: `MapHue` (-1 or
hue; "Overall Hue" / "Fine tune Hue"), `Color` (background), `RoomCol`, `LineCol`, `SelectCol` (255 = red), `AboveCol`,
`BelowCol`, `GridCol`, `HighlightColor`, `DimColor`. The dialog's "Marker color" is the location object's colour in the
package (cmud-package-pkg.md §4.10). Since October 2026 azMUD's Map Preferences edits `Color`, `RoomCol`, `LineCol`,
`SelectCol`, `AboveCol`, `BelowCol` and `GridCol` (writing only the keys changed, so a map that never set one keeps
following azMUD's theme); `MapHue`, `HighlightColor` and `DimColor` are kept, not used.

`MapHue`: the user said Overall Hue picks one of cMUD's predefined colour schemes, but the list of schemes and what each
sets are not known (the screenshot shows "Red" and a Fine tune Hue of -1). One clue: both samples have `MapHue=142` with
blue colours, and 142 on Windows' 0–239 hue scale is 213°, the hue of their `Color` (214°), `AboveCol` (212°), `BelowCol`
(213°) and `GridCol` (213°). So a scheme probably tints the background, the level shades and the grid with one hue,
which Fine tune Hue sets directly (INFERRED). azMUD leaves the hue out until the schemes are known.

`[Config]`: a list of `.zfg` paths used with this map, each followed by `=` (2021: the full Windows path and
`aardwolf.zfg=`).

## 3. `*.xly`: docking layout

This is XML (`<?xml version="1.0"?>`) written by the Developer Express docking library (`TdxDockingManager`). Root element: `<Docking Version="8" FormPlacementInfo.*=...>`, then `<Sites><Site TypeId Key HasMainItem><Control ...>` nested as a tree. Each `Control` has these attributes:

`TypeId`, `Key` (GUID), `ScreenRect` (`l;t;r;b`), `Caption`, `Alignment`, `ShowCaption`, `AHOrientation`, `AHSite`, `AHContainer`, `PlacementInfo.Position/Size/FloatPosition/FloatSize/State/ContainerId/Order/ParentKey/TabOrientation/Alignment/HideSize`, `ChildrenCount`, `CurrentTab`, `Orientation`.

Other elements: `Left`, `Right`, `Top`, `Bottom`, `Controls`, `Tabs`.

- `Key` values equal the window GUIDs in the package (`settings.userval` of `kind=0` rows). For example `{690BC1EB-...}` = window "Clan", and `{E69A4DB3-...}` = the main "Aardwolf" window.
- Captions in the sample: Clan, Ftalk, Group, Personal, Helper, Aardwolf, AardMap Map, Status Window, Reference, Editor, TempDock.
- The 2021 `Aardwolf/Aardwolf.xly` docks nothing in the main form (`<Site TypeId="0" HasMainItem="false">` with four empty `Controls`): the map ("Aardwolf Map"), three channel windows (clantalk, auction, wangrp) and cMUD's Room Properties float in their own `Site TypeId="1"` with `FormBounds`; 11 more channel windows and the Status Window, Reference, Editor and TempDock are listed as closed in the top-level `Controls`.
- `settings.xly` in cMUD's data folder is the package editor's own layout ("Tree Panel", "Class Panel", "Editor Panel"), not a session's.
- **azMUD** (`CmudLayoutImport`, App README *Dock layout*): windows become tools by caption; a layout with nothing docked in the main form gives the session window alone plus the floating windows; cMUD's own windows (Editor, Reference, TempDock, Room Properties, the package editor's panels) are left out.

## 4. `*.tbz`: toolbar and menu layout

An INI file written by the Developer Express bar manager (`TdxBarManager`'s `SaveToIniFile`), CRLF. It stores how the
bars and menus are arranged, not what the items are: items are referred to by their internal component names, and the
captions, hints and icons are compiled into `cMUD.exe`. cMUD's data folder holds one per bar manager:

| File | Section prefix | Form | Bars |
|---|---|---|---|
| `<mud>/<mud>.tbz` (`Aardwolf/Aardwolf.tbz`, 1,159 lines) | `ParentForm.BarManager` | the main window | Main Menu (9 items), ComHelp (hidden), Main Toolbar (14 items); the 2011 sample also has the session's own bar, `Session Toolbar: Aardwolf` (docked in `MUDForm.MUDDock`: the command line, history button, and status items whose `UserCaption` is their current text, e.g. `Parsing language is zScript`, `Triggers are On`) |
| `mapper.tbz` (888 lines) | `NewMapF.MapBarManager` | the AutoMapper window | see below |
| `settings.tbz` (1,098 lines) | `PkgMainF.BarManager` | the package editor | Script, Filter (12), MainMenu, Navigator, Main Toolbar (5), Search, AddChild, Packages, SaveChange |

Sections:

- `[<prefix>.Main]`: `MenusShowRecentItemsFirst`, `ShowFullMenusAfterDelay`, `LargeIcons`, `MenuAnimations`, `ShowHint`, `ShowShortCutInHint`, `BarCount`.
- `[<prefix>.BarN]`: `Name`, `Caption`, `DockedDockingStyle`/`DockingStyle` (0 floating, 1 left, 2 top, 3 right, 4 bottom), `DockedLeft`, `DockedTop`, `OneOnRow`, `Row`, `FloatLeft/Top/ClientWidth/ClientHeight`, `Visible`, `ItemLinkCount`; `DockControl`/`DockedDockControl` for a bar docked in a panel.
- `[<prefix>.BarN.ItemLinkM]`: `ItemName` (the item's component name), `Deleted`, `BeginGroup` (a separator before it), `UserDefine` (bit 0: user caption, bit 1: user visibility, INFERRED), `Visible`; `UserCaption`, `UserLayout` when the user changed them.
- `[<prefix>.SubItem_<name>]` + `.ItemLinkM`: the contents of a submenu (a menu of the menu bar, or a dropdown), in the same form.

**The AutoMapper window (`mapper.tbz`, 2021).** Six bars: Main Menu (row 0), Main Toolbar (row 1), Zone (row 2), Draw
(hidden, left), Tracking and RoomName (bottom). The item names give each button's action; the functions below match
the map window's menus (`SubItem_` sections) and the screenshots in `references/screenshots - mapper/`, whose status bar
shows the hint of the item under the mouse. Captions and hints marked "shown" are from those screenshots; the others
are cMUD's menu captions for the same action, as the tbz itself has no text.

Main Toolbar (`MapBarManagerBar1`, "Main Toolbar", docked top, row 1):

| # | Item | Separator before | Action (menu item it repeats) | Icon (2021 screenshot) |
|---:|---|:-:|---|---|
| 0 | `Off1` | | File › Off: mapper off | red ✕ |
| 1 | `Track1` | | File › Follow (tracking) | footprints (pressed when active) |
| 2 | `Explore1` | | File › Map (map mode: create rooms) | pencil and rooms |
| 3 | `Find2` | ✓ | Actions › Find Location on MUD (`#FIND`) | binoculars |
| 4 | `Look1` | | Actions › Look (reload room info) | magnifier |
| 5 | `SetPos1` | | Actions › Set Current Position | globe with a person, with a dropdown |
| 6 | `Properties2` | | Edit › Room Properties | check box |
| 7 | `Fast1` | ✓ | Actions › Speedwalk Mode › Fast | walking man with lines (pressed = the mode) |
| 8 | `Safe1` | | Speedwalk Mode › Safe | walking man with a shield |
| 9 | `Slow1` | | Speedwalk Mode › Slow | walking man |
| 10 | `UpZone1` | ✓ | go to the parent zone (zone tree) | (in the overflow) |
| 11 | `ZoomIn1` | ✓ | View › Zoom In | magnifier + |
| 12 | `ZoomOut1` | | View › Zoom Out | magnifier − |
| 13 | `EditMap1` | ✓ | edit mode (the Draw toolbar's tools) | (in the overflow) |

Zone bar (`ZoneBar`, row 2): `ZoneStatic` ("Zone" label), `ZoneContainer` (the zone list), `LevelContainer` ("Lvl 0" with
▲/▼, submenu `Level` = `LevelRange`, `LevelEdit`; hint of ▲ shown: "View level above").

Tracking bar (`TrackingBar`, bottom): `Hide1` (hint shown: "Show Nearby Pane"; the ◀/▶ that shows or hides the side
panes, also View › Show Panels), `TrackItem` (the tracked character, a dropdown of `TrackList`; hint shown: "Select
tracking location"), `HelpContainer` (the hint text), `ClearQueueItem` (clears the direction queue; "Dir: <none>").
RoomName bar (`RoomNameBar`, bottom): `RoomLbl`, the current room's name.

Draw bar (`MapBarManagerBar4`, hidden, docked left): `dxBarButton2` … `dxBarButton7` (separators before 3 and 7), the
edit-mode drawing tools; their names give no function, and the matching dropdown `dxBarSubItem2` has ten
(`dxBarButton16` … `dxBarButton25`).

Main Menu (`MapBarManagerBar2`): File (`dxBarSubItem1`: `ItemNew1`, `ItemOpen1`, `ItemSaveAs1`, | `Off1`, `Track1`,
`Explore1`, | `ItemPrint`, | `ItemExit1`), Edit (`ItemMove1`, `ItemMoveZone1`, `ItemMerge`, | `ItemDelete`,
`ItemRelink`, | `ItemAddLink`, `ItemAddRoom`, | `ItemFindRoom`, | `ItemPortal`, `Properties2`, `ItemMapProp`), View
(`dxBarToolbarsListItem1`, `ItemGrid` ▸ `ItemGrid1`, `ItemSnap`, `ItemXSpace`, `ItemYSpace`, `Hide1`, `dxBarButton43`,
`Drag1`, | `ZoomIn1`, `ZoomOut1`, `ItemNormal`, | `ItemCenterSel`, `ItemCenter`, | `ItemSpread`), Zone (`ItemNewZone`, |
`ItemRename`, `ItemDeleteZone`, | `zsBarButton1`, `ItemKeyboard`, `ItemRefresh`), Actions (`dxBarSubItem3` ▸ `Fast1`,
`Safe1`, `Slow1`, | `ItemRecall`, `ItemSetLoc`, | `ItemSetRecall`, `ItemSetStart`, `ItemClearStart`, | `ItemLook`,
`ItemFind`), Config (`ItemNewConfig`, `ItemReconfig`, | `ItemImportConfig` ▸ `ItemImportzfg`, `ItemImportText`,
`ItemImportClip`, `ItemExportConfig` ▸ `ItemExportText`, `ItemExportClip`, `dxBarButton45` (probably Save Config; an
`ItemSaveConfig` submenu with `ItemSaveZone` exists but is not linked), | `ItemConfig`), Help (`ItemHelpStart`, `ItemHelpEdit`, `ItemHelpConfig`,
`ItemHelpZone`, `ItemHelpSpeedwalk`). Two menu items are not in azMUD's menu yet: File › Print (`ItemPrint`) and Edit ›
Relink (`ItemRelink`); `ItemXSpace`/`ItemYSpace` are the grid spacing.

- **Importer guidance**: a `.tbz` only says which of cMUD's built-in buttons are shown and where, so there is nothing
  to import into a package; user buttons live in the package (`kind=7`). The tables above are the reference for
  rebuilding the map window's toolbars. azMUD's session-folder import records the session's `.tbz` path
  (`cmud.toolbarFile`) and does not read it.

## 5. `aardwolf.txt`: MUD description

A plain-text blurb about the MUD, shown in the session or MUD-list UI. It comes from the MUD listing ("Established in 1996, Aardwolf has grown to be ..."). It contains no settings. The `.gif` next to it is the session icon.

---

## 6. cMUD XML format (copy/paste, Package Editor File/Export)

cMUD's Package Editor has an **XML** tab for every setting, and File/Export and File/Import use the same format (help, "Editing ..." pages and "Troubleshooting: Cannot open session"). Clipboard copies of settings use it too. It is the main text interchange format between cMUD users, and a large number of scripts on forums and wikis are published this way. **An importer should support it.**

The format below is reconstructed from 38 real exports posted on the Zuggsoft forums (attribute tallies in the research notes). The help does not document it.

### 6.1 Structure

```xml
<cmud>
  <class name="SpellQue" copy="yes">
    <var name="SpellStartedMessages" type="Record" sorted="1" copy="yes">
      <value>Energy crackles through your wand=Lightning bolt|You raise your wand=Lightning bolt</value>
      <json>{"Energy crackles through your wand":"Lightning bolt","You raise your wand":"Lightning bolt"}</json>
    </var>
    <trigger name="Spells" priority="50" copy="yes">
      <pattern>^({@SpellStartedMessages})</pattern>
      <value>alias-spell-started %db(@SpellStartedMessages,%1)</value>
      <trigger>                                   <!-- second state (#COND) -->
        <pattern>^({@SpellDoneMessages})</pattern>
        <value>$value = %db(@SpellDoneMessages,%1)
alias-spell-done $value</value>
      </trigger>
    </trigger>
  </class>
  <trigger type="Command Input" priority="1310" regex="true" copy="yes">
    <pattern>^cityenemies$</pattern>
    <value>city_enemies = %null</value>
    <trigger type="Within Lines" param="5" case="true" regex="true">
      <pattern>^(?:[A-Z][a-z]+, )+(?:[A-Z][a-z]+)(?:,|.) ?$</pattern>
      <value>#t+ parse_city_enemies</value>
    </trigger>
  </trigger>
  <alias name="k" id="31"><value>kill %1</value></alias>
  <macro key="CTRL-KEY8" id="43"><value>north</value></macro>
  <event event="onKilled" priority="150" id="15">
    <value>#ADDKEY myKills $killed 1</value>
    <arglist>$killed</arglist>
  </event>
  <button type="Gauge" variable="HpVar" autosize="false" width="60" height="23" color="red"
          gaugelowcol="red" gaugebackcol="#F0F0F0" priority="260" id="723">
    <caption>Health</caption>
  </button>
  <stat name="PromptValue" priority="10" copy="yes"><value>@promptVar</value></stat>
</cmud>
```

A whole module exports as `<module name="WA"><uid>{GUID}</uid> ...settings... </module>`. Script text containing XML special characters may be wrapped in `<![CDATA[...]]>`.

### 6.2 Elements and attributes (observed)

Element names map to setting kinds as follows: `class` = 1, `alias` = 2, `var` = 3, `trigger` = 5, `macro` = 6, `button` = 7, `stat` = 11, `event` = 12, `func` = function, `module`/`window` = 0. Probably also `path`, `dir`, `menu`, `tab`. Those are UNVERIFIED because no forum sample contains them.

| Element | Attributes seen (in the order cMUD writes them) | Child elements |
|---|---|---|
| `class` | `name`, `enabled="false"`, `id`, `copy` | nested settings |
| `alias` | `name`, `autoappend="true"` (zMUD-compat), `id`, `copy` | `value`, `arglist` (INFERRED from events) |
| `var` | `name`, `type` (`Record`, `StringList`, and probably `Integer`, `Float`, `Literal`, `Expanded`, ...), `sorted="1"`, `usedef="true"`, `id`, `copy` | `value`, `json`, or the value as **direct text content** (seen with `usedef`) |
| `trigger` | `name` (= the trigger ID), `type` (`Command Input`, `Within Lines`, `Alarm`, `Expression`, ...; omitted = Pattern), `param` (numeric parameter of the state type), `priority`, `case`, `repeat`, `regex`, `newline="false"`, `prompt="true"`, `enabled="false"`, `temp="true"`, `saved="false"`, `id`, `copy` | `pattern`, `value`, nested `trigger` = next state |
| `macro` | `key` (key name, e.g. `CTRL-KEY8`, `F1`), `id`, `copy` | `value` |
| `event` | `event` (event name), `priority`, `language="Lua"`, `id` | `value`, `arglist` |
| `func` | `name`, `language`, `id` | `value`, and probably `arglist` |
| `button` | `name`, `type` (`Gauge`, ...; omitted = push), `variable` (gauge variable), `autosize`, `width`, `height`, `toolbar`, `margin`, `inset`, `toolstyle`, `color`, `gaugelowcol`, `gaugebackcol`, `priority`, `id` | `caption`, `value` |
| `stat` | `name`, `priority`, `copy` | `value` |
| `module` | `name` | `uid` |

Conventions:

- Boolean attributes appear only when they differ from the default, written as `"true"` or `"false"`. `copy="yes"` marks clipboard copies; ignore it on import.
- Colours are HTML names (`red`, `lime`, `maroon`) or `#RRGGBB`. `None` means no colour. (The pkg stores BGR integers instead.)
- `id` is the setting id in the source package. On import, ignore it or remap it.
- `language` is omitted for zScript and is `Lua` for Lua scripts.

### 6.3 azMUD mapping

azMUD's reader and writer (`src/AzMud.Import/Xml`) map the XML onto the Core model:

- `saved="false"` → `SettingItem.Transient`. `verbatim`, `trigontrig="false"`/`notrig`, `linecolor` → trigger flags and
  `LineColor`; `type` → `TriggerType` (including `Telnet` and `GMCP`), `param` → `Param`.
- `alias autoappend`, `parsearg`; `var sorted`, `type` (all nine cMUD types), `<json>` (kept in the `cmud.json`
  extension), `<arglist>` → `Parameters` for aliases, variables, events and functions.
- `event`: the `event` attribute is the event name and `name` the handler id.
- `button`: `type`, `variable`, `hint` are first-class; `autosize`, `width`, `height`, `toolbar`, `margin`, `inset`,
  `toolstyle`, `color` and similar attributes are kept as `button.*` extensions; `gaugelowcol`/`gaugebackcol` as
  `gauge.lowColor`/`gauge.backColor`, `gaugelow` as the gauge's low value.
- `func` → `FunctionSetting`, `menu` → `MenuItem` (`id`, `submenu`, `<caption>`), `tab` → `TabWord`, `dir` →
  `DirectionSetting` (`name`, `reverse`, `mapdir`), `module`/`window` → class folders with that object type (`<uid>` is
  the GUID). Class `<onenable>`/`<ondisable>` hold the class scripts. `location` (`name`, `room`, `map`, `color`) is an
  azMUD extension for map markers. These layouts are UNVERIFIED: no cMUD export of them has been seen.
- Unknown attributes and child elements are kept as `xml:@name` / `xml:name` extensions and written back.

## 7. zMUD text script format (future)

zMUD could export settings as text: a sequence of ordinary zScript commands that recreate the settings when read back (`#READ` or the Editor's Parse/Send). cMUD "cannot import any text files exported from zMUD" directly. The help suggests opening the file in the cMUD Editor with Parse enabled and sending it to the command line (help, "Importing zMUD files").

The form is one command per setting, using the normal creation syntax (see `docs/reference/zscript-commands.md`). Class blocks are bracketed with `#CLASS name` ... `#CLASS 0`:

```
#CLASS {autolog}
#TRIGGER {What be thy name, adventurer?} {#CH} "" {prompt|nocr}
#TRIGGER {Password:} {#PW;#T- autolog} "" {prompt|nocr}
#CLASS 0
#ALIAS k {kill %1}
#VAR container {waterskin} {waterskin}
#KEY F1 {cast heal}
#PATH goshop {3n2ws}
#ALARM {-30:00} {save}
#TRIGGER {Zugg} {#CW high,red}
#COND {Hello} {#CW high,blue} {Within|Param=1}
```

The per-command syntax (option lists `{prompt|nocr|case|...}`, `#VAR name value default`, `#COND` state options `{Type|Param=n}`) is the same in cMUD. The zMUD dialect differences listed in `docs/reference/zscript-language.md` apply (`[]`, `<>`, `%%1`, `|`/`&` operators, `./` vs `/` class paths). The exact layout zMUD writes (the order of settings, and quoting of the default and options arguments) is **UNVERIFIED**, because no sample export is available.

The zMUD binary settings file (`*.MUD`) and its inheritance from `DEFAULT.MUD`: cMUD converts a `*.MUD` file to `*.pkg` automatically when it is set as a session's primary file. The zMUD import wizard then enables the "Auto append" option on imported aliases (help, "Aliases (Auto-append)"). The binary layout is in [`zmud-mud-file.md`](zmud-mud-file.md); azMUD reads it (`AzMud.Import/ZMud`) but does not merge `DEFAULT.MUD` in.

## 8. cMUD's data folder (`My Games/CMUD/`)

The files next to the session folders, from the user's 2021 folder `references/new-cmud/CMUD/` (session folder
`Aardwolf/`, shared packages in `Packages/`). No password or key was read for this page: the tables that hold them
are described by their columns only.

| File | Format | What it holds | azMUD |
|---|---|---|---|
| `sessions.db` (and `sessions-works.db`, `sessions-darkside.db`: copies from other machines) | SQLite 3 | **The session list.** `chardb` (one row per session: `RecNum`, `Title`, `CharName`, `MUDType`, `hostid` → `hosts.id`, `pid` → `sessionkeys.db` `userkeys`, `Host`, `Port`, `Filename` = the session package's Windows path, `Password`, `LastTime`, `Packages` = the session's packages as `file.pkg=Name|…`, `cName`, `Notes`, `IconIndex`, `FolderIndex`, `RecKind`, `Layoutname`, `UseLayout`, `Autolog`, `PromptPass`, `Imagefile`, `layout`, `modules` and `hosts` = INI text of per-window settings (`[{window GUID}]` `HostID=-1`, `English Directions.pkg=0` …), `ConnType`, `Flags`, `KeyFile`); `hosts` (the host list: `id`, `host`, `port`, `username`, `password`, `title`); `version`. cMUD 3.34 leaves the session's own `Host`/`Port` empty and points `hostid` at its `hosts` row (`aardmud.org:4000`). | **Read** by the sessions dialog's Import cMUD Sessions and by the session-folder import (`CmudSessionsDb`): one session per `chardb` row, the host from `hosts` when `Host` is empty, and the session folder found next to `sessions.db` when the recorded `C:\…` folder does not exist here, and `PromptPass` (`Y`/`N`) as "Prompt for password". Before October 2026 a heuristic read `hostid` ("5") as the host |
| `sessionkeys.db` | SQLite 3 | Saved credentials: `version` (`master`, `usepass`, `passkey`: the master password option), `userkeys` (`pid`, `username`, `password`), `hostkeys` (`hostid`, `hostname`, `sshkey`). Presumably encrypted with the master key (UNVERIFIED; not inspected). | Not read (azMUD keeps passwords in the system's credential store) |
| `muds.db` | SQLite 3 | The MUD list of the session dialog: `mudlist` (`Title`, `Host`, `Port`, `Kind`, `MXP`/`MSP`/`MCCP`, `Desc`, `URL`, …; empty here), `mudtype` (1 row). | Not read |
| `cmudstartup.ini` | INI | The built-in MUD list entries (`[RetroMUD]`, `[Nodeka]`, `[Shattered Kingdoms]`: `Kind`, `Title`, `Folder`, `HelpStr`, `Host`, `Port`, `Imagefile`, `Filelist`). | Not read |
| `cmud.ini` | INI | Application state: `[Settings]` (theme index, class panel, print and back colours, wizard options, `DefPackages`, debugger styles), `[Init]` (licence number, version), and window placements (`IsMaxed`, `Top`, `Left`, `Width`, `Height`, `OnTop`, `Rollup`, `Scale2`, `Taskbar`, `Alpha`) for `[Char]` (the session dialog, with its sort column), `[SettingEdit]`, `[MainScreen]`, `[MapConfig]`, `[MapProp]`, `[Pref]`, `[RoomProp]`, `[PkgLib]`, `[Library]`, `[Portals]`, `[Choose]`, `[EditSearch]`, `[EditReplace]`, `[EditConfirm]`, `[WalkPath]`, `[MapView]`; `[Server] SyncVersion`. | Not read: azMUD has its own window placement; nothing in it changes a session |
| `styles.ini` | INI | The editor's syntax styles (Preferences › Editor styles): `[General] Version=2`, the command line, status window and text editor styles, then `[Syntax Editor]` and one section per language (`[zScript]`, `[Lua]`, `[SQL]`, `[HTML]`, … 21 languages), each `style.<n>.<Name>=fore:<colour>,back:<colour>,size:<pt>,font:<name>,bold,italic,hotspot` with Delphi colour names (`clBlue`, `clWindowText`) or `#RRGGBB`. zScript's styles: Commands, Functions, Variables, Aliases, Local Variables, Comments, Operators, Delimiters, Numbers, Strings, Escaped char, Bad identifier. | Not read. It is the source for a Preferences › Styles tree and for importing the user's editor colours |
| `languages.ini` | INI | The syntax-highlighting language definitions (keywords per language), shipped with cMUD (2010). | Not read |
| `peter_Spell.cfg`, `peter.adu` | INI; text | The spell checker (Addict 4.0): `peter_Spell.cfg` its options for the user (`_soUpcase`, `_soNumbers`, `_soLiveSpelling`, dictionaries), `peter.adu` the user dictionary ("Addict User Dictionary, Version 4.0" then one word per line). | Not read (azMUD's spell checker has its own dictionary; a user dictionary import is possible) |
| `cmud.img` | binary | cMUD's image list (2006). | Not read |
| `mapper.tbz`, `settings.tbz`, `settings.xly` | §4, §3 | The map window's and the package editor's bars and layout. | §4, §3 |
| `help/cmudhelp.db` | SQLite | The offline help: the same 798 articles as `references/extracted/cmud-help/`. | Used for the reference docs |
| `Packages/*.pkg`, `Packages/pkgcache.db` | SQLite 3 | The shared packages (English Directions, English Keypad, Clickable URLs, default, untitled, and `-darkside`/`-darkside-2`/`-works` copies from other machines) and the package library cache (cmud-package-pkg.md §6; this one is SQLite 3, the 2006 sample SQLite 2). | All import without warnings and rewrite byte for byte (`SamplePackageTests`) |
