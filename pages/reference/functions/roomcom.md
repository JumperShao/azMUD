---
summary: Returns or sets the script attached to a room.
syntax:
  - "%roomcom([room [, script]])"
categories: [Rooms, Automapper]
related: ["%roomdesc", "%roomflags", "%roomcontents"]
---

A room can carry a script. `%roomcom` reads it or replaces it.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room: its number, short name or name, or a `:location`. Empty means the current room. |
| `script` | Optional. The new script text. An empty string clears it. Without it, the script is only read. |

## Details

- Returns the room's script text, or an empty string when it has none or there is no such room.
- With `script`, sets it and returns the text you gave.
- Setting the script changes the map, so Edit map has to be on.

## Examples

```
#SHOW %roomcom()
```
Shows the script of the current room.

```
#CALL %roomcom(, "#SAY Mind the step!")
```
Gives the current room a script.
