---
summary: "Colours part of a line of MUD output."
syntax:
  - "#PCOL color [XStart XEnd YStart YEnd]"
categories: [Display]
related: ["#COLOR", "#CW", "#PSUB", "#STYLE", "#HIGHLIGHT"]
---

`#PCOL` colours a stretch of text in a line, where [[#CW]] colours what a trigger matched and [[#COLOR]] the whole line.
The stretch is given by character positions, which a trigger gets from `%x1`..`%x99`.

## Parameters

| Parameter | Description |
|---|---|
| `color` | The colour: a name (`red`, `high red`), a number, an HTML colour name, `#RRGGBB`, or a style made with [[#STYLE]]. Put `mxp` in front of a name (`mxpred`) to get the HTML colour when the name is also an ANSI colour. |
| `XStart` | Optional. The first character to colour, counted from 1. Missing means the start of the line. |
| `XEnd` | Optional. The last character to colour, included. Missing means the end of the line. |
| `YStart`, `YEnd` | Optional. The lines to colour, relative to the current line: `0` or missing is the current line, `1` the line before, and so on. Without `YEnd` only `YStart` is changed. |

## Details

- In a trigger, `%x1` stands for the start and end positions of the first sub-pattern, so `#PCOL red %x1` colours the
  text that `(...)` matched. `%x2` is the second, up to `%x99`.
- An unknown colour shows a warning and changes nothing.
- Outside a trigger, the current line is the last line shown.

## Examples

```
#TRIGGER {(%w) tells you} {#PCOL red %x1}
```
Colours the name of whoever tells you something.

```
#PCOL blue 1 5
```
Colours the first five characters of the current line.

```
#TRIGGER {current} {#PCOL red 1 5 1}
```
Colours the first five characters of the line before the one that matched.

## Differences from cMUD

None. Positions are counted from 1 and `XEnd` is included.
