---
summary: Returns or sets which parts of a room the mapper reloads the next time you enter it.
syntax:
  - "%roomload([room])"
  - "%roomload(room, flags)"
categories: [Rooms, Automapper]
related: ["%roomname", "%roomdesc", "%roomexit", "%roomint"]
---

When the mapper follows you into a room that is already on the map it normally keeps what it has. The reload flags
tell it to read some parts again from the room text the next time you enter the room, for instance after a room
description changed. `%roomload` reads or sets those flags.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room: its number (a key or a vNum, see [[%roommode]]), its short name or name, or a `:location`. Empty or `-1` means the current room. |
| `flags` | Optional. The new flags, a number made by adding the values below. Without it the function only reads. |

The flag values:

| Value | Meaning |
|---|---|
| 1 | Reload the name. |
| 2 | Reload the description. |
| 4 | Reload the exits (7 reloads all three). |
| 8 | The room has a real vNum, saved from the MUD's GMCP data. |

## Details

- Reading returns the flags as a number, 0 when none are set, or an empty string when there is no such room.
- Setting stores the number and returns it. Text that is not a number is stored as 0.
- Setting changes the map, so Edit map must be on. Reading works at any time.

## Examples

```
#CALL %roomload(, 2)
```
Reloads the current room's description the next time you enter it.

```
#CALL %roomload(, 7)
```
Reloads its name, description and exits.

## Differences from cMUD

- None.
