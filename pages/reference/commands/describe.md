---
summary: "Shows a room's name, description and exits from the map."
syntax:
  - "#DESCRIBE [room [zone]]"
categories: [Automapper]
related: ["#WALK", "#FIND", "#LOOK", "%roomname", "%roomdesc"]
---

`#DESCRIBE` prints what the map knows about a room, without visiting it.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room's number, short name, name or `:location`. Without it, the current room. |
| `zone` | Optional. The zone to look in, by name or number. |

## Details

- The output is the room's name, its description if it has one, a line `Exits:` with the command of each exit, and a line ending `Contents: ...` (the room's [[%roomcontents]]) when the room has contents.
- If the room is not on the map, a warning says so. The mapper must be available in the session.

## Examples

```
#DESCRIBE
```
Describes the room you are in.

```
#DESCRIBE 10
```
Describes room 10 of the current zone.

## Differences from cMUD

None.
