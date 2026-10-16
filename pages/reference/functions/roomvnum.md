---
summary: Returns the number of the nth room of the map filter, or the room with a given short name.
syntax:
  - "%roomvnum(n)"
  - "%roomvnum(short-name)"
categories: [Rooms, Automapper]
related: ["%mapvnum", "%numrooms", "%mapfilter", "%roommode", "%roomkey"]
---

`%roomvnum` is the same function as [[%mapvnum]]. It turns a position in the list of rooms the map filter selects into
a room number, which is how a script goes through every room of a zone or search result. (zMUD's manual spells the
name `roomvum`.)

## Parameters

| Parameter | Description |
|---|---|
| `n` | A position from 1 to [[%numrooms]] in the rooms that the current map filter selects ([[%mapfilter]]). With no filter, it is every room. |
| `short-name` | Instead of a position, a room's short name (the room ID) is turned into its number. |

## Details

- Returns the room's number as [[%roommode]] sets it: the key in mode 1, the vNum in mode 0. Returns `-1` when there
  is no such position or room.

## Examples

```
#CALL %mapfilter(%concat("ZoneID = ", %zonenum()))
#LOOP %numrooms {#SHOW %roomname(%roomvnum(%i))}
#CALL %mapfilter("")
```
Shows the name of every room in the current zone, then clears the filter.

## Differences from cMUD

- None.
