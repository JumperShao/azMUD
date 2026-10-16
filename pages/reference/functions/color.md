---
summary: Returns the number that stands for a colour.
syntax:
  - "%color(foreground [, background])"
categories: [Colour, Conversion]
related: ["%ansi", "%colorname", "%rgb", "%hexcolor", "#COLOR", "%btncol"]
---

`%color` turns a colour description into the single number that cMUD uses for colours: the foreground colour plus 16
times the background colour, with extra values for bright, blink, reverse and underline. Commands and functions that take
a colour, such as [[#COLOR]], [[%ansi]] and [[%btncol]], accept the number.

## Parameters

| Parameter | Description |
|---|---|
| `foreground` | The foreground colour name or number (0 to 15), with any of `hi`, `high`, `bold` or `bright` (bright), `blink`, `rev` (reverse) and `under` (underline). Several words can be given, separated by commas or spaces. |
| `background` | Optional. A background colour name or number (0 to 7). |

The colour names and numbers are:

| Number | Name | Number | Name |
|---|---|---|---|
| 0 | `black` | 4 | `red` |
| 1 | `blue` | 5 | `magenta` |
| 2 | `green` | 6 | `brown` |
| 3 | `cyan` | 7 | `gray` (`grey`, `silver`) |

`yellow` is bright brown (14) and `white` is bright gray (15). Bright colours are the same numbers plus 8.

## Details

- Returns the number. The flags add to it: bright is +8, blink +128, reverse +256 and underline +512.
- `%color(red,magenta)` is 4 + 16 x 5, which is 84.
- A foreground of `0` gives no foreground, so `%color(0,blue)` is a blue background only (16).
- To combine several colours into one number, add them with `%eval`, as in the second example.
- The background cannot be bright: only 0 to 7 count.

## Examples

```
#SHOW %color(red,magenta) %color(hi,red) %color(0,blue)
```
Shows `84 12 16`.

```
#COLOR %eval(%color(hi)+%color(blink)+%color(rev)+%color(blue,grey))
```
Adds a bright, blinking, reversed blue-on-grey colour together into one number for [[#COLOR]].
