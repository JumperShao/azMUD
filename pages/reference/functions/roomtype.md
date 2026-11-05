---
summary: Returns or sets a room's type, by number or by name, without touching its flags.
syntax:
  - "%roomtype([room])"
  - "%roomtype(room, type)"
categories: [Rooms, Room types]
related: ["%roomkind", "%roomkinds", "%roomkindname", "%roomkindnum", "#ROOMKIND", "%roomforceentry", "%roomdonotenter"]
---

A room's type (its *kind*) groups rooms on the map: forest, city, shop, water. Each type has a number, a name and a
colour that fills its rooms. `%roomtype` reads or changes a room's type and nothing else, unlike [[%roomkind]],
which packs the type together with the Force Entry and Do Not Enter flags.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room: its number (a key or a vNum, see [[%roommode]]), its short name or name, or a `:location`. Empty or `-1` means the current room. |
| `type` | Optional. The new type, as its number or its name. A name is matched against the map's types whatever its case, so `Shop` finds `shop`. |

## Details

- Without `type`, returns the room's type number (0 is the default type), or -1 when there is no such room or no map
  is open.
- With `type`, sets it and returns the new number. A type the map does not have is refused: the room is unchanged,
  the function returns -1, and a warning names the type, once for each name (add the type with [[#ROOMKIND]] or
  Edit › Room Types).
- Any of the map's type numbers works, including 64 and above, which `%roomkind` cannot set.
- The room's Force Entry and Do Not Enter flags are never changed.
- Setting a type needs Edit map to be on, like every other change to the map. With Edit map off the change is refused
  and the script stops with an error. Reading works at any time.
- `%roomkindname(%roomtype())` is the current room's type name.

## Examples

```
#SHOW %roomkindname(%roomtype())
```
Shows the name of the current room's type, for example `forest`.

```
#CALL %roomtype($RoomKey, $RoomInfo.terrain)
```
In an `onRoomInfo` event: gives the room the type named after the terrain that GMCP reports.

```
#IF (%roomkindnum($terrain) < 0) {#ROOMKIND $terrain}
#CALL %roomtype(, $terrain)
```
Adds a type for a terrain the map does not have yet, then sets it.

## Differences from cMUD

- `%roomtype` is azMUD's own. In cMUD, `%roomkind` was the only way to set a room's type, and it read numbers of 64
  and above as flags.
