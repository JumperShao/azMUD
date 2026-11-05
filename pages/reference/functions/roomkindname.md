---
summary: Returns or sets the name of one of the map's room types.
syntax:
  - "%roomkindname(type)"
  - "%roomkindname(type, name)"
categories: [Rooms, Room types]
related: ["%roomkinds", "%roomkindnum", "%roomkindcolor", "%roomkinddesc", "%roomtype", "#ROOMKIND"]
---

Each room type on the map has a number and a name. `%roomkindname` gives the name of a type, which is how you turn
the number from [[%roomtype]] into words, and it renames a type.

## Parameters

| Parameter | Description |
|---|---|
| `type` | The room type, by number or by name (matched whatever its case). |
| `name` | Optional. The new name. |

## Details

- Reading returns the name, or an empty string when the map has no such type.
- A rename is refused when the name is empty or another type already has it (names are compared whatever their case).
  The type keeps its old name and the function returns that name.
- Setting needs Edit map to be on. Reading works at any time.
- Renaming a type does not touch its rooms, which keep the type's number.

## Examples

```
#SHOW %roomkindname(%roomtype())
```
Shows the name of the current room's type.

```
#CALL %roomkindname(64, store)
```
Renames type 64 to `store`.

## Differences from cMUD

- `%roomkindname` is azMUD's own. cMUD could edit the room types only in zMapper.
