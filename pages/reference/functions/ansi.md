---
summary: Returns the ANSI escape code for a colour, to put in text you display.
syntax:
  - "%ansi(colour [, colour, ...])"
  - "%ansi(number [, background])"
categories: [Colour, String]
related: ["%color", "%colorname", "%stripansi", "%colorsyntax", "#COLOR"]
---

`%ansi` builds the escape sequence that makes a terminal, and aMUD's own display, switch to a colour. Put it in front of
text you show with [[#SHOW]], [[#ECHO]] or [[#SAY]] to colour that text.

## Parameters

Arguments are colour words, given in any order and separated by commas.

| Word | Meaning |
|---|---|
| `black`, `blue`, `green`, `cyan`, `red`, `magenta`, `brown`, `gray`, `yellow`, `white` | A colour. The first one is the foreground, the second the background. |
| `high`, `hi`, `bold`, `bright` | Bright foreground (also bold). |
| `blink`, `under`, `rev` | Blinking, underlined, reverse video. |
| `default`, `reset`, `norm`, `def` | Back to the default colour (`ESC[0m`). Must be the only word. |
| `#RRGGBB`, `$RRGGBB` or an HTML name such as `gold` | A 24-bit colour. |

You can also give a number made by [[%color]]: `%ansi(12)` is bright red. With two numbers the second is the
background colour number (0 to 7).

## Details

- Returns the escape sequence as text. With no arguments it returns the reset code, `ESC[0m`.
- A colour number sets the whole colour. Whatever an earlier code switched on, such as bold, is reset first, so
  `%ansi(12)Hello%ansi(4)World` shows `World` in plain red, not bright red.
- A bright colour (`high,red`, `yellow`) is sent as bold plus the normal colour.
- A list in one argument works as well: `%ansi("blue,bold")`.
- If nothing in the arguments is a colour, the result is an empty string.
- To go from escape codes back to text, use [[%stripansi]], or [[%colorsyntax]] to turn them into the MUD's own colour codes.

## Examples

```
#SHOW %ansi(high,red)Hello %ansi(blink,blue,white)World%ansi(reset)
```
Shows `Hello` in bright red, then `World` blinking, blue on white, then returns to the normal colour.

```
#SHOW %ansi(%if(%i\2=0,green,"blue,bold"))Row
```
Chooses a colour by a loop counter.

```
#SHOW %ansi("#FF8000")orange text%ansi(reset)
```
Shows text in a 24-bit orange.
