---
summary: Returns a colour value made from red, green and blue amounts.
syntax:
  - "%rgb(red, green, blue)"
categories: [Colour, Conversion]
related: ["%colorname", "%hexcolor", "%color", "%roomcol", "#STYLE"]
---

`%rgb` builds a colour value from its three parts. Commands and functions that take a colour value, such as
[[%roomcol]] and the `fore:` part of a [[#STYLE]], accept the result.

## Parameters

| Parameter | Description |
|---|---|
| `red` | The amount of red, 0 to 255. |
| `green` | The amount of green, 0 to 255. |
| `blue` | The amount of blue, 0 to 255. |

## Details

- Returns the colour as one number, `red + green*256 + blue*65536`. Amounts above 255 are cut to their low 8 bits.
- Only some commands and functions take such a colour value. You can use it to make a [[#STYLE]], but not directly
  with `#CW` or `#COLOR`.
- [[%hexcolor]] turns the value back into `#RRGGBB`.

## Examples

```
#STYLE MyStyle fore:%rgb(255,0,0)
```
Makes a style with red text.

```
#CALL %roomcol(1, %rgb(255,0,0))
```
Colours room 1 red on the map.
