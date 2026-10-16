---
summary: Returns or sets the filter that limits which rooms scripts can see.
syntax:
  - "%mapfilter([filter])"
categories: [Automapper]
related: ["%mapquery", "%mapvnum", "%numrooms", "%roomname"]
---

Normally every room of the map is available to scripts, and [[%numrooms]] counts them all. A filter narrows that to the
rooms that match it, so a loop can walk through, say, one zone.

## Parameters

| Parameter | Description |
|---|---|
| `filter` | Optional. A condition in SQL `WHERE` form, for example `ZoneID = 12`. An empty string clears the filter. Without the argument, the filter is only read. |

## Details

- Returns the current filter, after the change if you gave one. An empty string means no filter.
- With a filter set, [[%numrooms]] counts the matching rooms and [[%mapvnum]] turns a number from 1 to that count into
  a room. The other room functions are not limited by the filter.
- The condition is written as for [[%mapquery]]. Do not mix `AND` and `OR` in one filter.
- Returns an empty string when no map is open.

## Examples

```
#CALL %mapfilter(%concat("ZoneID = ", %zonenum()))
#LOOP %numrooms {#SHOW %roomname(%mapvnum(%i))}
#CALL %mapfilter("")
```
Shows the name of every room in the current zone, then clears the filter.
