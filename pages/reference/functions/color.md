---
summary: Returns the number that stands for a colour.
syntax:
  - "%color(foreground [, background])"
categories: [Colour, Conversion]
related: ["%ansi", "%colorname", "%rgb", "%hexcolor", "#COLOR", "%btncol"]
---

`%color` turns a colour description into the single number that cMUD uses for colours: the foreground colour plus 16
times the background colour, with extra values for bright, bold, underline, blink and reverse. Commands and functions that take
a colour, such as [[#COLOR]], [[%ansi]] and [[%btncol]], accept the number.

## Parameters

| Parameter | Description |
|---|---|
| `foreground` | The foreground colour name or number (0 to 15), with any of `hi`, `high` or `bright` (bright), `bold`, `blink`, `rev` or `reverse`, and `under` or `underline`. Several words go in one argument, separated by spaces, or by commas inside quotes: `%color(hi red)` or `%color("hi,red")`. |
| `background` | Optional. A background colour name or number (0 to 7). Without it, the background is 0. |

The colour names and numbers are:

| Number | Name | Number | Name |
|---|---|---|---|
| 0 | `black` | 4 | `red` |
| 1 | `blue` | 5 | `magenta` |
| 2 | `green` | 6 | `brown` |
| 3 | `cyan` | 7 | `gray` (`grey`, `silver`) |

`yellow` is bright brown (14) and `white` is bright gray (15). Bright colours are the same numbers plus 8.

## Details

- Returns the number. The flags add to it: bright (`hi`) +8, bold +128, underline (`under`) +256, blink +512 and reverse (`rev`) +1024.
- `%color(bold)` is 128, not the same as `hi` (8).
- `%color(red,magenta)` is 4 + 16 x 5, which is 84.
- `%color(hi,red)` is two arguments: `hi` as the foreground and `red` as the background, which gives 72. Write
  `%color(hi red)` for bright red (12).
- A foreground of `0` is black, so `%color(0,blue)` is black on a blue background (16).
- Words that are not colours or flags are ignored.
- To combine several colours into one number, add them with [[%eval]], as in the second example.
- [[%ansi]] uses all of a number: colours, bold, underline, blink and reverse.
- The background cannot be bright: only 0 to 7 count, so `%color(red,yellow)` has a brown background (100).

## Examples

```
#SHOW %color(red,magenta) %color(hi red) %color(0,blue)
```
Shows `84 12 16`.

```
#COLOR %eval(%color(hi)+%color(blink)+%color(rev)+%color(blue,grey))
```
Adds a bright, blinking, reversed blue-on-grey colour together into one number (1657) for [[#COLOR]].
