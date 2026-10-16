---
summary: Returns the zone number of a room, or moves the room to another zone.
syntax:
  - "%roomzone([room])"
  - "%roomzone(room, zone)"
categories: [Rooms, Automapper]
related: ["%zonename", "%zonenum", "%zonevnum", "%numzones", "%roomname"]
---

Every room on the map belongs to one zone. `%roomzone` tells you which, and can move a room into another zone.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room: its number (a key or a vNum, see [[%roommode]]), its short name or name, or a `:location`. Empty or `-1` means the current room. |
| `zone` | Optional. The zone to move the room to, by number or by name. Without it the function only reads. |

## Details

- Reading returns the zone number, or an empty string when there is no such room.
- Setting moves the room to that zone and returns the value you gave. A zone that does not exist changes nothing.
- Setting changes the map, so Edit map must be on. Reading works at any time.
- [[%zonename]] turns the number into the zone's name.

## Examples

```
#SHOW %roomzone()
```
Shows the zone number of the current room.

```
#CALL %roomzone(, 2)
```
Moves the current room to zone 2.

```
#CALL %roomzone(bank, "Midgaard")
```
Moves the room with the short name `bank` to the zone Midgaard.

## Differences from cMUD

- None.
