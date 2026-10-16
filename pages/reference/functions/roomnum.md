---
summary: Returns or sets a room's vNum, whatever the room mode is.
syntax:
  - "%roomnum([room])"
  - "%roomnum(room, vnum)"
categories: [Rooms, Automapper]
related: ["%roomkey", "%roomvnum", "%roommode", "%roomid"]
---

The vNum (virtual number) of a room is the number the MUD may use for it. It need not be unique on the map: rooms in
different zones can share one. `%roomnum` reads or changes it.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room: its number (a key or a vNum, see [[%roommode]]), its short name or name, or a `:location`. Empty or `-1` means the current room. |
| `vnum` | Optional. The new vNum. Without it the function only reads. |

## Details

- Reading returns the vNum, or `-1` when there is no such room. Unlike most room functions it returns the vNum
  whatever [[%roommode]] says. [[%roomkey]] does the reverse and gives the key.
- Setting stores the vNum and returns it. Text that is not a number is stored as 0.
- Setting changes the map, so Edit map must be on. Reading works at any time.

## Examples

```
#SHOW %roomnum()
```
Shows the vNum of the current room.

```
#CALL %roomnum(, 1234)
```
Gives the current room the vNum 1234.

## Differences from cMUD

- None.
