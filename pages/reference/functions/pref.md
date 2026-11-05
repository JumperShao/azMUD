---
summary: Reads or changes a preference by its name, returning the previous value.
syntax:
  - "%pref(name [, value])"
categories: [Settings, System]
related: ["#DEFAULT", "%getglobal", "%setglobal"]
---

`%pref` reads or sets one of the client's preferences by name. It is an advanced function: it reaches settings that
you would normally change in the Preferences window, so use it with care.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The preference's name, for example `Clock`, `HistoryNum` or `TickTime`. The case does not matter. |
| `value` | Optional. The new value. Without it, the preference is only read. |

## Details

- Returns the value the preference had before the call. When you set a value, the result is therefore the old one;
  call `%pref(name)` again to read the new one.
- Preferences the Preferences window has are read and changed there, so a new value takes effect at once. A value that
  is not valid for the preference changes nothing. A preference of the application as a whole is changed for every
  session; any other is kept with the current session and applied again when it opens.
- The special-character preferences (`iComChar`, `iSepChar`, `iVarChar`, `iParamChar`, `iMoveChar`, `iQuoteChar`, `iClassChar`,
  `iHistChar`, `iFocusChar`, `iMapDirChar`), the tick timer (`TickOn`, `TickTime`, `TickMargin`, `TickCommand`,
  `TickMess`), word wrap (`WordWrap`, `AutoWrap`, `WrapCol`), `HistoryNum`, `DoParse` and `zMUDCompat` are always
  available.
- Any other name is only stored with the session under that name and read back. It does not change how azMUD behaves.
  Many names come from zMUD and have no use in cMUD or azMUD.
- Yes/no preferences are 1 and 0.

## Examples

```
#CALL %pref(clock, 0)
```
Turns the clock off.

```
#SHOW %pref(HistoryNum)
```
Shows how many commands the command history keeps.

```
#VAR old %pref(TickTime, 60)
```
Sets the tick time to 60 seconds and keeps the old one.

## Differences from cMUD

- The names are cMUD's. A name azMUD has no setting for is stored and read back, but does nothing.
