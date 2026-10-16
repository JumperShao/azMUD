---
summary: Converts a colour number to an HTML #RRGGBB colour.
syntax:
  - "%hexcolor(color)"
categories: [Colour, Conversion]
related: ["%colorname", "%rgb", "%hexnum", "%hexstr"]
---

`%hexcolor` turns a colour value, as [[%colorname]] and [[%rgb]] give it, into the `#RRGGBB` text used on web pages and
in MXP.

## Parameters

| Parameter | Description |
|---|---|
| `color` | A colour number, with red in the lowest byte (the Windows order, blue-green-red). |

## Details

- Returns `#` followed by six capital hex digits.

## Examples

```
#SHOW %hexcolor(%colorname(gold))
```
Shows `#FFD700`.

```
#SHOW %hexcolor(%rgb(255, 0, 0))
```
Shows `#FF0000`.
