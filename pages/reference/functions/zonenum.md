---
summary: Returns the number of a zone, given its name.
syntax:
  - "%zonenum([name])"
categories: [Automapper, Rooms]
related: ["%zonename", "%zonevnum", "%numzones", "%roomzone"]
---

Rooms on the map are grouped into zones, each with a number. `%zonenum` finds a zone's number from its name, or gives
the number of the current zone.

## Parameters

| Parameter | Description |
|---|---|
| `name` | Optional. The zone's name, or its number. Empty or `-1` means the current zone, the zone of the current room. |

## Details

- Returns the zone number, or `-1` when no zone has that name.
- A number is checked against the map's zones: a number that is not a zone gives `-1`.
- The name is matched whatever its case.

## Examples

```
#SHOW %zonenum()
```
Shows the number of the current zone.

```
#SHOW %zonenum(Midgaard)
```
Shows the number of the zone Midgaard.

```
#CALL %mapfilter(%concat("ZoneID = ", %zonenum()))
```
Limits the map filter to the current zone.

## Differences from cMUD

- None.
