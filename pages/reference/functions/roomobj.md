---
summary: Returns or sets a number of objects for a room, kept only while azMUD runs.
syntax:
  - "%roomobj([room])"
  - "%roomobj(room, count)"
categories: [Rooms]
related: ["%roommob", "%roomint", "%roomcontents"]
---

`%roomobj` comes from zMUD, where it held the number of objects lying in a room. Newer versions of the mapper no
longer store it. azMUD keeps the number for scripts that still use it, but it is not saved with the map.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room: its number (a key or a vNum, see [[%roommode]]), its short name or name, or a `:location`. Empty or `-1` means the current room. |
| `count` | Optional. The number to store. Without it the function only reads. |

## Details

- Reading returns the stored number, 0 when none was set, or an empty string when there is no such room.
- Setting stores the number and returns it. Text that is not a number is stored as 0.
- The numbers are lost when azMUD closes or the map is reloaded.
- To keep a number with a room use [[%roomint]], which the map saves.

## Examples

```
#CALL %roomobj(, 2)
#SHOW %roomobj()
```
Stores 2 for the current room and shows it.

## Differences from cMUD

- cMUD has no storage for this value either (no map file has a column for it). azMUD keeps it in memory so that old
  scripts do not fail.
