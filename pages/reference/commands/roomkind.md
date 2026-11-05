---
summary: "Lists the map's room types, adds one, or changes a type's colour or number."
syntax:
  - "#ROOMKIND"
  - "#ROOMKIND name [color] [number]"
categories: [Automapper, Room types]
related: ["#UNROOMKIND", "%roomtype", "%roomkind", "%roomkinds", "%roomkindname", "%roomkindnum", "%roomkindcolor", "%roomkinddesc"]
---

A room type groups rooms on the map (forest, city, shop, water). Each type has a number, a name and the colour that fills
its rooms. `#ROOMKIND` is the scripting form of Edit › Room Types: it lists the types, adds a type, or changes one.

## Parameters

| Parameter | Description |
|---|---|
| `name` | Optional. The type's name. If the map has no type of that name, one is added. If it has, that type is changed. Without a name, the types are listed. |
| `color` | Optional. The fill colour: a colour name, `#RRGGBB` or a number. |
| `number` | Optional. The type's number. A new type without one gets the next free number. On an existing type it renumbers the type, and its rooms move with it. |

## Details

- With no arguments, each type is listed as `number: name`. Type 0 is the default type of every room.
- A number that is already taken, or below 1, is refused with a warning.
- Changing the types needs Edit map to be on, like any other change to the map. Listing works at any time.
- Room types are set on rooms with [[%roomtype]]. Remove a type with [[#UNROOMKIND]].
- Numbers of 64 and more are special to [[%roomkind]], which reads them as flags (see its page).

## Examples

```
#ROOMKIND shop red 64
```
Adds a type called `shop`, filled red, with number 64.

```
#ROOMKIND inside
```
Adds a type `inside` with the next free number.

```
#ROOMKIND shop #FFCC00
```
Changes the colour of the existing `shop` type.

```
#ROOMKIND
```
Lists every room type.

## Differences from cMUD

- `#ROOMKIND` and `#UNROOMKIND` are azMUD's own. cMUD only edited room types in its map window.
