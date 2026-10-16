---
summary: Returns the name of the door in an exit of a room on the map.
syntax:
  - "%doorname([room,] direction)"
categories: [Automapper, Exits]
related: ["%roomexit", "%roomlink", "%roomportal"]
---

`%doorname` returns the name a door has on a room's exit, for example `gate` or `trapdoor`. It is the name the mapper
uses when it opens the door for a speedwalk.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room: its number, short name or name. Without it, the current room is used. |
| `direction` | The exit: a direction (`n`, `up`) or the name of a non-standard exit (`portal`). |

## Details

- Returns the door's name, or an empty string when the exit has no door, the room does not exist, or no map is open.
- With one argument, that argument is the direction and the room is the current room.

## Examples

```
#SHOW %doorname(n)
```
Shows the name of the door to the north of the current room.

```
#SHOW %doorname(265, portal)
```
Shows the door name on the `portal` exit of room 265.
