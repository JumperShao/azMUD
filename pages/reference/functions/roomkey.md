---
summary: Returns the map's own key for a room, given its vNum or short name.
syntax:
  - "%roomkey([vnum [, zone]])"
categories: [Rooms, Automapper]
related: ["%roomnum", "%roomvnum", "%roommode", "%zonenum"]
---

Each room on the map has a key, a unique number the map gives it, and may also have a vNum, the number the MUD uses
for the room. Several rooms in different zones can share a vNum, but a key identifies exactly one room. `%roomkey`
turns a vNum or a short name into that key.

## Parameters

| Parameter | Description |
|---|---|
| `vnum` | Optional. The room's vNum, or its short name (the room ID in Room Properties) or name. Empty or `-1` means the current room. A number is always read as a vNum, whatever [[%roommode]] says. |
| `zone` | Optional. The zone to look in, by name or number. `-1` or no value looks in every zone, with the current zone first. `0` means the current zone. |

## Details

- Returns the room's key, or `-1` when no room matches.
- With no arguments it returns the key of the current room (the room of the scripting location, which is the
  mapper's room unless a script moved it with a location marker).
- A map made without vNums can still be searched: a room whose key is the number you give is found when no room has
  that vNum.
- The result is the number you pass to the other room functions when [[%roommode]] is 1.

## Examples

```
#SHOW %roomkey()
```
Shows the key of the current room.

```
#CALL %roommode(1)
#SHOW %roomname(%roomkey(1234, "Grand City of Aylor"))
```
Reads the name of the room with vNum 1234 in that zone, using keys.

## Differences from cMUD

- None.
