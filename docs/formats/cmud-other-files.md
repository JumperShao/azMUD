# Other cMUD session files

This covers the non-package, non-map files in a cMUD session directory, and the two text interchange formats: cMUD XML and the zMUD text script export. The samples are in `references/aardwolf/`.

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

All four samples (`aardmap.zfg`, `Aardwolf.zfg`, `aardmap_bak.zfg`, and `references/aardmap.zfg`) are identical: **61 bytes**, first byte `0xD3` (211), the other 60 bytes zero.

```
00000000: d300 0000 0000 0000 0000 0000 0000 0000  ................
00000010: 0000 0000 0000 0000 0000 0000 0000 0000  ................
00000020: 0000 0000 0000 0000 0000 0000 0000 0000  ................
00000030: 0000 0000 0000 0000 0000 0000 00         .............
```

- Purpose: the mapper configuration that the Mapper Configuration Wizard produces, i.e. how room names, descriptions, exits and the prompt are recognised in MUD output. The `.ini` `[Config]` section lists `.zfg` paths, and the file name follows the map/session name. INFERRED.
- A 2021 install (`references/new-cmud/CMUD/Aardwolf/aardwolf.zfg`, 87 bytes, first byte `0xD6`) is not empty: it holds `exit` (the exit keyword), a one-character `s` and the regular expression `^\[ \w+\: \w+    \]` (a prompt pattern); `exit` and the pattern each follow a 16-bit length, among integer and flag fields. The controls it stores are the Configuration tabs of the Map Preferences window (`docs/reference/cmud-map-preferences-ui.md` §2).
- The zero-filled sample carries no configuration. The Aardwolf setup used here takes room data from the MUD's tags and GMCP/scripts instead: see `Mapper.pkg`, `#TAG name {...}`.
- The structure is **UNVERIFIED**. It is probably a Delphi binary record whose first 4 bytes are a version or size field (`0x000000D3` = 211) followed by zeroed fields. The 2021 sample above is the first non-empty one to decode it from.
- **Importer guidance**: ignore `.zfg`. Rebuild room detection from the new client's own configuration or from GMCP. The wizard settings are documented in the cMUD help ("Manual Mapper configuration": room name, description, exits and prompt options) and are covered in `docs/reference/zmud-mapper.md`.

## 2. `*.ini`: mapper preferences (`AardMap.ini`, `Aardwolf.ini`)

These are plain Windows INI files, CRLF. Both samples have the same keys: `AardMap.ini` is the per-map copy, `Aardwolf.ini` the per-session one.

`[Options]` (booleans are 0/1):

| Key | Sample | Meaning (INFERRED from the name and the mapper UI) |
|---|---|---|
| `DoubleSpeed` | 1 | Speedwalk when double-click on room (INFERRED from the Map Preferences window; read earlier as "fast speedwalk") |
| `AlwaysConnect` | 0 | Always create links when mapping; possibly the window's "Only autoconnect using keypad", inverted |
| `ConnectStub` | 1 | Connect new rooms to existing exit stubs ("Only autoconnect stub exits") |
| `Snap` | 1 | Snap to grid |
| `ShowGrid`, `GridInc`, `GridIncY` | 0 | Grid display and spacing (0 = default 120) |
| `UseRoomName` | 0/1 | Label rooms with their names |
| `AutoCenter` | 0 | Keep the current room centred |
| `AutoDoor` | 1 | Send door-open commands automatically when speedwalking; the Map Preferences window suggests "Auto Door creation" instead |
| `AutoConnect` | 0 | Auto-link adjacent rooms (Auto Connect: with `AutoDiag`, all directions / not diagonals / none) |
| `AutoDiag` | 0 | Auto-create diagonal links |
| `ShowOutput` | 1 | Show the mapper's echo output (probably "Output room info when offline") |
| `PromptStepSafe`, `PromptStepSlow`, `BlankPrompt` | 0,1,1 | Speedwalk step confirmation on the prompt, in safe or slow mode; treat a blank line as a prompt |
| `DrawDoNotEnter` | 1 | Draw a marker on Do-Not-Enter rooms |
| `DrawPaused` | 1 | "Draw symbol in Pause rooms" (rooms flagged to pause a walk) |
| `SaveDoorPath` | 0 | Include door commands in generated paths |
| `WarnWalk` | 1 | Warn before long walks |
| `MapSpeed`, `MaxSteps`, `WalkRefresh` | 1,0,0 | Walk speed, step limit and refresh |
| `LookCommand` | `look` | Command used to re-read the room (`%look`) |
| `ShowPath` | 1 | Highlight the speedwalk path |
| `DefDoor` | `door` | Default door name |
| `FillAbove`, `FillBelow` | 0,1 | Shade rooms on the level above or below |
| `SendDoorDir` | 0 | Send the direction with the open command (probably "Only send door command, do not send direction") |
| `ShowTested` | 0/1 | Show untested links differently (`ExitTbl.Tested`) |
| `ShowRoomNum` | 0 | Show vnums |
| `TrackWindow` | 1 | "Track session window changes" |
| `FontName`, `FontSize`, `FontStyle`, `FontCol` | Segoe UI, 9, 0, 0 | Map label font |
| `SortZone`, `SortFav` | 1 | Sort the zone and favourite lists |
| `ShowNearby2`, `SplitSize`, `TabPage`, `DragSelect` | | UI state |
| `ColorvNum`, `RealCol`, `RoomHint` | 1, 8421504, `<name>\n#<id>` | Color rooms without Real vNum, its colour, the room hint template. Only in the 2021 install's `Aardwolf.ini` (`references/new-cmud/`) |

`[Startup]`: `StartRoom`, `DoStart`, `PrevRoom`, `RecallRoom`. These are the room keys for the start position and the "recall" room (`#RECALL`). All 0.

`[Colors]`: `TColor` integers in BGR; negative values are Windows system colours (`0xFF0000nn`). Keys: `MapHue` (-1 or hue), `Color` (background), `RoomCol`, `LineCol`, `SelectCol` (255 = red), `AboveCol`, `BelowCol`, `GridCol`, `HighlightColor`, `DimColor`.

`[Config]`: a list of `.zfg` paths used with this map, each followed by `=`.

## 3. `*.xly`: docking layout

This is XML (`<?xml version="1.0"?>`) written by the Developer Express docking library (`TdxDockingManager`). Root element: `<Docking Version="8" FormPlacementInfo.*=...>`, then `<Sites><Site TypeId Key HasMainItem><Control ...>` nested as a tree. Each `Control` has these attributes:

`TypeId`, `Key` (GUID), `ScreenRect` (`l;t;r;b`), `Caption`, `Alignment`, `ShowCaption`, `AHOrientation`, `AHSite`, `AHContainer`, `PlacementInfo.Position/Size/FloatPosition/FloatSize/State/ContainerId/Order/ParentKey/TabOrientation/Alignment/HideSize`, `ChildrenCount`, `CurrentTab`, `Orientation`.

Other elements: `Left`, `Right`, `Top`, `Bottom`, `Controls`, `Tabs`.

- `Key` values equal the window GUIDs in the package (`settings.userval` of `kind=0` rows). For example `{690BC1EB-...}` = window "Clan", and `{E69A4DB3-...}` = the main "Aardwolf" window.
- Captions in the sample: Clan, Ftalk, Group, Personal, Helper, Aardwolf, AardMap Map, Status Window, Reference, Editor, TempDock.
- Importer guidance: optional. Use it to recreate which windows are docked and tabbed together, and their pixel sizes.

## 4. `*.tbz`: toolbar and menu layout

This is an INI file written by the Developer Express bar manager (`TdxBarManager`), 1764 lines.

- `[ParentForm.BarManager.Main]` holds global menu options (`MenusShowRecentItemsFirst`, `ShowFullMenusAfterDelay`, `LargeIcons`, `MenuAnimations`, `ShowHint`, `ShowShortCutInHint`, `BarCount=9`).
- `[ParentForm.BarManager.BarN]`: `Name`, `Caption`, `DockedDockingStyle`, `DockedLeft`, `DockedTop`, `OneOnRow`, `Row`, `FloatLeft/Top/ClientWidth/ClientHeight`, `DockingStyle`, `Visible`, `ItemLinkCount`.
- `[ParentForm.BarManager.BarN.ItemLinkM]`: `ItemName` (internal action name, e.g. `File2`, `Edit1`, `Settings1`, `View1`, `Actions1`), `Deleted`, `BeginGroup`, `UserDefine`, `Visible`.
- Importer guidance: ignore. It is UI chrome only, and user buttons live in the package (`kind=7`).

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

### 6.3 aMUD mapping

aMUD's reader and writer (`src/AMud.Import/Xml`) map the XML onto the Core model:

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
  aMUD extension for map markers. These layouts are UNVERIFIED: no cMUD export of them has been seen.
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

The zMUD binary settings file (`*.MUD`) and its inheritance from `DEFAULT.MUD` (**future**): cMUD converts a `*.MUD` file to `*.pkg` automatically when it is set as a session's primary file. The zMUD import wizard then enables the "Auto append" option on imported aliases (help, "Aliases (Auto-append)"). The binary layout is not documented here.
