---
summary: Returns or sets the command the mapper sends to look at a room.
syntax:
  - "%look([command])"
categories: [Automapper, Settings]
related: ["%parsemode"]
---

The mapper sends a look command when it needs the room description, for example in look parse mode. `%look` reads or
changes that command.

## Parameters

| Parameter | Description |
|---|---|
| `command` | Optional. The new look command. Without it, the command is only read. |

## Details

- Returns the look command, after the change if you gave one. The default is `look`.
- Returns an empty string when no map is open.

## Examples

```
#CALL %look("look around")
```
Makes the mapper send `look around`.
