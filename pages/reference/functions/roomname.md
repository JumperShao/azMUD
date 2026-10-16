---
summary: Returns or sets a room's long name.
syntax:
  - "%roomname([room])"
  - "%roomname(room, name)"
categories: [Rooms]
related: ["%roomdesc", "%roomid", "%roomnote", "%roommode"]
---

The name of a room is the first line of its room text, as the MUD sends it ("The Temple Square"). `%roomname` reads or
changes the name stored on the map.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room: its number (a key or a vNum, see [[%roommode]]), its short name or name, or a `:location`. Empty or `-1` means the current room. |
| `name` | Optional. The new name. Without it the function only reads. |

## Details

- Reading returns the name, or an empty string when there is no such room or no map is open.
- Setting stores the name and returns it. When there is no such room, nothing changes and the result is empty.
- Setting changes the map, so Edit map must be on. With Edit map off the change is refused and the script stops with
  the error "The map is locked: turn on Edit map to change it." Reading works at any time.
- The name is not the room's short name. That is the room ID, set in Room Properties and read with [[%roomid]].

## Examples

```
#SHOW %roomname()
```
Shows the name of the current room.

```
#LOOP %numrooms {#SHOW %roomname(%mapvnum(%i))}
```
Shows the name of every room in the current map filter.

```
#CALL %roomname(2, "The Bazaar")
```
Renames room 2.
