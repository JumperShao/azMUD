---
summary: Returns or sets a room's user-defined integer value.
syntax:
  - "%roomint([room])"
  - "%roomint(room, value)"
categories: [Rooms]
related: ["%roomnote", "%roomflags", "%roomcost", "%roommode"]
---

Every room has one whole number that belongs to your scripts: the map does nothing with it. Use it for a count, a
score, a visit marker or anything else you want to remember about a room.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room: its number (a key or a vNum, see [[%roommode]]), its short name or name, or a `:location`. Empty or `-1` means the current room. |
| `value` | Optional. The new integer. Without it the function only reads. |

## Details

- Reading returns the stored number, 0 for a room that never had one, or an empty string when there is no such room.
- Setting stores the value and returns it. Text that is not a number is stored as 0.
- Setting changes the map, so Edit map must be on. Reading works at any time.

## Examples

```
#CALL %roomint(, %roomint() + 1)
```
Counts one more visit to the current room.

```
#IF (%roomint(:Home) = 0) {#SHOW Never been home}
```
Tests the value of the room that the location marker `Home` points to.

## Differences from cMUD

- None. `%roomint` is new in cMUD 3, and azMUD keeps it in the map as cMUD does.
