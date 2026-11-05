---
summary: "Runs one of azMUD's menu and window actions by name."
syntax:
  - "#CMD command"
categories: [User interface]
related: ["#MENU", "#EDITOR", "#CLAUDE", "#DEBUG"]
---

`#CMD` does what a menu item does, and does not depend on where the item sits in the menus. It is the right way for a
script to open an editor, start a log, show the mapper and so on. The names come from cMUD's internal command list.

## Parameters

| Parameter | Description |
|---|---|
| `command` | The action's name. Case and spaces are ignored, so `Aliases`, `aliases` and `new log` all work. |

## Details

An unknown name shows a warning and does nothing. These names work in azMUD:

| Group | Names |
|---|---|
| Connection | `Reconnect`, `Disconnect`, `Close` (disconnects), `Open`, `NewSession`, `Connect`, `Sessions` (open the session list), `CloseWindow`, `CloseSession`, `CloseAll`, `SaveSession`, `Save` |
| Logging and printing | `Log`, `NewLog`, `AppendLog`, `CloseLog`, `SaveBuffer`, `Print`, `PrintScreen`, `PrintSelected`, `PrintBuffer`, `PrintScrollback`, `PrintColor` |
| Window | `Clear`, `EmptyScrollback`, `ClearWindow`, `Find`, `Search`, `Freeze`, `SplitScreen`, `History`, `CommandHistory`, `Statistics`, `StatusWindow`, `SaveSessionLayout`, `Split`, `LoadLayout`, `SaveLayout`, `LockLayout`, `ResetWindows`, `NextWindow` |
| Setting editors | `Settings`, `AllSettings`, `Classes`, `Aliases`, `Variables`, `Paths`, `Triggers`, `Macros`, `Buttons`, `Menus`, `StatusBars`, `TabCompletion`, `Directions`, `Locations` |
| New settings | `NewClass`, `NewAlias`, `NewVar`, `NewPath`, `NewTrigger`, `NewMacro`, `NewButton`, `NewDir`, `NewMenu`, `NewStatus` (each starts a new setting of that kind) |
| Mapper | `AutoMapper`, `Mapper`, `RoomProperties` |
| Tools | `Debugger`, `ScriptDebugger`, `SpellCheck`, `RecordAlias`, `RecordPath`, `SpeedwalkToPath`, `AddTabWord`, `SyncTimer`, `SendFile`, `ExecuteScript`, `MakeAlias`, `TriggerWizard`, `MakeTrigger`, `DefineMacro`, `MakeButton`, `DefineStatusBar`, `ColorPicker`, `TickTimer` |
| Other | `About`, `Help`, `HelpSearch`, `HelpReference`, `Exit`, `SessionProperties`, `Parse`, `EnableTriggers`, `GettingStarted`, `Reference` |
| Preferences | Any name that starts with `Pref` (`PrefColors`, `PrefSounds`...) opens Preferences. |

The mapper's menus can also be run by path: `#CMD {mapper|file|map}`.

## Examples

```
#CMD aliases
```
Opens the aliases editor.

```
#CMD Exit
```
Quits azMUD, as File › Exit does.

## Differences from cMUD

- Only the names above exist. Others in cMUD's list (for example `Theme` or `InstallPlugin`) report an unknown
  command.
