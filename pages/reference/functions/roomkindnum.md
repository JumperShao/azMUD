---
summary: Returns the number of a room type given its name, or renumbers a type.
syntax:
  - "%roomkindnum(type)"
  - "%roomkindnum(type, number)"
categories: [Rooms, Room types]
related: ["%roomkinds", "%roomkindname", "%roomkindcolor", "%roomkinddesc", "%roomtype", "%roomkind", "#ROOMKIND"]
---

Each room type on the map has a number and a name. `%roomkindnum` gives the number of a type, which is the number you
pass to [[%roomtype]], and it can move a type to another number. It is also the way to test whether the map has a
type: the result is `-1` when it does not.

## Parameters

| Parameter | Description |
|---|---|
| `type` | The room type, by name (matched whatever its case) or by number. |
| `number` | Optional. The new number for the type. |

## Details

- Reading returns the type's number, or `-1` when the map has no such type.
- Renumbering moves the type's rooms with it. It is refused when the number is below 1 or another type already has
  it. The type keeps its old number and the function returns that number.
- Setting needs Edit map to be on. Reading works at any time.
- [[%roomkind]] can only set the numbers 1 to 63, because it reads 64 and 128 as flags. Use [[%roomtype]] for the others.

## Examples

```
#IF (%roomkindnum(forest) < 0) {#ROOMKIND forest}
```
Adds a `forest` type when the map does not have one yet.

```
#CALL %roomkindnum(shop, 70)
```
Renumbers the `shop` type to 70, and its rooms with it.

## Differences from cMUD

- `%roomkindnum` is azMUD's own. cMUD could edit the room types only in zMapper.
