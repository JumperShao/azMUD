---
summary: Returns the Windows colour number of an HTML colour name or #RRGGBB code.
syntax:
  - "%colorname(colour)"
categories: [Colour, Conversion]
related: ["%rgb", "%hexcolor", "%color", "%ansi", "%roomcol"]
---

`%colorname` converts a colour name such as `gold` or a code such as `#FF8000` into a single number in the form
Windows uses (blue, green, red order). That is the form cMUD's colour settings take: for example the room colour of
[[%roomcol]].

## Parameters

| Parameter | Description |
|---|---|
| `colour` | An HTML/CSS colour name (`red`, `gold`, `lightblue`, ... the 140 standard names, in any case; `gray` and `grey` both work), or a six-digit hex code written `#RRGGBB`, `$RRGGBB` or `RRGGBB`. |

## Details

- Returns the colour as a number. The red part is in the lowest byte, so `red` is 255 (`#0000FF` in that order),
  `blue` is 16711680 and `gold` is 55295.
- Returns 536870911 (cMUD's "no colour") when the name is not known.
- The standard names are the ones used by web pages; they are not the same as the 16 names of [[%color]].
- [[%hexcolor]] converts back to `#RRGGBB`.

## Examples

```
#SHOW %colorname(red) %colorname("#FF0000")
```
Shows `255 255`.

```
#SHOW %hexcolor(%colorname(gold))
```
Shows `#FFD700`.

```
#SHOW %colorname(nonsense)
```
Shows `536870911`.
