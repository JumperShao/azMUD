---
summary: Stores a text value under a name that is shared by every profile and survives restarts.
syntax:
  - "%setglobal(name, value)"
categories: [Variables, Settings]
related: ["%getglobal", "#VAR"]
---

Global values belong to aMUD, not to a profile or a package. Every character and every session sees the same ones,
and they are still there after a restart. Use them for things such as a preferred colour, a counter shared by all
your characters or a note to yourself. They are not related to ordinary variables, and the only way to read one is
[[%getglobal]].

## Parameters

| Parameter | Description |
|---|---|
| `name` | The name of the value. Names are not case-sensitive. |
| `value` | The text to store. Numbers are stored as text. |

## Details

- Returns the value that was stored.
- The value is written to aMUD's globals file (an INI file with a `[User]` section, like cMUD's `CMUD.INI`) as soon as
  it is set, so it is not lost if aMUD stops unexpectedly.
- Setting a name that already exists replaces its value. There is no way to remove a name, but storing an empty
  string makes [[%getglobal]] return an empty string for it.

## Examples

```
#CALL %setglobal(lastzone, %zonename())
```
Remembers the name of the current zone.

```
#SHOW %getglobal(lastzone)
```
Shows it again, even in another session or after a restart.

## Differences from cMUD

- cMUD keeps the values in memory and writes the file only when it exits (or on `#SAVE`). aMUD writes at every change.
