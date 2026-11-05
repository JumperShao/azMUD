---
summary: Returns the map's room types as a database variable of number=name pairs.
syntax:
  - "%roomkinds()"
categories: [Rooms, Room types]
related: ["%roomtype", "%roomkind", "%roomkindname", "%roomkindnum", "%roomkindcolor", "%roomkinddesc", "#ROOMKIND", "#UNROOMKIND", "#LOOPDB"]
---

The room types of a map (forest, city, shop...) are listed and edited in Edit › Room Types. `%roomkinds` gives the
whole list to a script, so you can look types up or go through them all. Each entry is a type's number and its name.

## Details

- Takes no arguments and returns a database variable (a record) whose keys are the type numbers and whose values are
  the names, in number order.
- Reading works at any time. It does not need Edit map.
- `%db(%roomkinds(), 64)` is the name of type 64, and `#LOOPDB %roomkinds() {...}` goes through every type.
- To read or change one type, use [[%roomkindname]], [[%roomkindnum]], [[%roomkindcolor]] and [[%roomkinddesc]]. To add a
  type use [[#ROOMKIND]], and to remove one use [[#UNROOMKIND]]. Both, like every change to the types, need Edit map.

## Examples

```
#SHOW %db(%roomkinds(), 64)
```
Shows the name of type 64.

```
#LOOPDB %roomkinds() {#SHOW %key = %val}
```
Shows every room type as `number = name`.

## Differences from cMUD

- `%roomkinds` is azMUD's own. cMUD could edit the room types only in zMapper.
