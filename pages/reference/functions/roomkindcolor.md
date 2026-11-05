---
summary: Returns or sets the fill colour of one of the map's room types.
syntax:
  - "%roomkindcolor(type)"
  - "%roomkindcolor(type, color)"
categories: [Rooms, Room types]
related: ["%roomkinds", "%roomkindname", "%roomkindnum", "%roomkinddesc", "%roomtype", "#ROOMKIND"]
---

Each room type has a colour that fills its rooms on the map (Edit › Room Types shows it in a dialog).
`%roomkindcolor` reads or changes it.

## Parameters

| Parameter | Description |
|---|---|
| `type` | The room type, by number or by name (matched whatever its case). |
| `color` | Optional. The new colour: a colour name, `#RRGGBB`, or a colour number. An empty string removes the colour, so the type has no fill. |

## Details

- Reading returns the colour as a number, the same kind of number as [[%colorname]] returns. `536870911` means no colour.
  [[%hexcolor]] turns the number into `#RRGGBB`.
- When the map has no such type, reading returns an empty string.
- Setting returns the colour as it reads back. A colour the function cannot read leaves the old one in place.
- Setting needs Edit map to be on. Reading works at any time.

## Examples

```
#SHOW %hexcolor(%roomkindcolor(forest))
```
Shows the colour of the `forest` type, for example `#228B22`.

```
#CALL %roomkindcolor(forest, "#2E8B57")
```
Gives the forest type a new fill colour.

```
#CALL %roomkindcolor(64, "")
```
Removes the fill colour of type 64.

## Differences from cMUD

- `%roomkindcolor` is azMUD's own. cMUD could edit the room types only in zMapper.
