---
summary: Returns or sets a room's short name, the ID you can use in place of its number.
syntax:
  - "%roomid([room [, name]])"
categories: [Rooms, Automapper]
related: ["%roomname", "%roomdesc", "%roomkey", "#WALK"]
---

A room's short name (its ID in Room Properties) is a word you choose, such as `temple`, that you can use anywhere a
room is expected: `#WALK temple`. `%roomid` reads or changes it.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room: its number, short name or name, or a `:location`. Empty means the current room. |
| `name` | Optional. The new short name. An empty string clears it. Without it, the name is only read. |

## Details

- Without `name`, returns the short name, or an empty string when the room has none or there is no such room.
- With `name`, sets it and returns the name you gave.
- Setting the name changes the map, so Edit map has to be on.

## Examples

```
#SHOW %roomid()
```
Shows the short name of the current room.

```
#CALL %roomid(, "temple")
```
Names the current room `temple`, so `#WALK temple` goes there.
