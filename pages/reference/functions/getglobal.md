---
summary: Returns a global value saved with %setglobal.
syntax:
  - "%getglobal(name)"
categories: [Settings, Variables]
related: ["%setglobal"]
---

A global is a value stored in azMUD's globals file, outside any profile, so every profile and session can read it. It is
a different thing from a variable: it has nothing to do with the variables in your classes and packages, and only
[[%setglobal]] changes it.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The name of the global. |

## Details

- Returns the stored text, or an empty string when there is no global of that name.

## Examples

```
#CALL %setglobal(lastzone, "Aylor")
#SHOW %getglobal(lastzone)
```
Stores a value and reads it back; it is still there after you restart azMUD.

## Differences from cMUD

- cMUD keeps globals in `CMUD.INI`. azMUD keeps them in `globals.ini` in azMUD's data folder.
