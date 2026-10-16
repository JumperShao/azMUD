---
summary: Returns the number of the nth zone in the map's list of zones.
syntax:
  - "%zonevnum(n)"
categories: [Automapper, Rooms]
related: ["%zonename", "%zonenum", "%numzones", "%roomzone"]
---

Zone numbers are not always 1, 2, 3...: when zones are created and deleted the numbers have gaps. `%zonevnum` lets a script go
through all the zones by position, counting from 1 to [[%numzones]], and gives the real number of each.

## Parameters

| Parameter | Description |
|---|---|
| `n` | The position of the zone in the list, from 1 to `%numzones`. |

## Details

- Returns the zone's number, or `-1` when `n` is outside the list.

## Examples

```
#LOOP %numzones {#SHOW %zonename(%zonevnum(%i))}
```
Shows the name of every zone.

## Differences from cMUD

- None.
