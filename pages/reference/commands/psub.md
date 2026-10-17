---
summary: "Replaces part of a line of MUD output with other text."
syntax:
  - "#PSUB text [XStart XEnd YStart YEnd]"
categories: [Display]
related: ["#SUBSTITUTE", "#PCOL", "#GAG"]
---

`#PSUB` swaps a stretch of characters in a line for new text, where [[#SUBSTITUTE]] swaps what the whole trigger matched.
The stretch is given by character positions, which a trigger gets from `%x1`..`%x99`.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The replacement. An empty `""` deletes the stretch. ANSI codes and MXP tags in it are understood. |
| `XStart` | Optional. The first character to replace, counted from 1. Missing means the start of the line. |
| `XEnd` | Optional. The last character to replace, included. Missing means the end of the line. |
| `YStart`, `YEnd` | Optional. The lines to change, relative to the current line: `0` or missing is the current line, `1` the line before, and so on. |

## Details

- In a trigger, `%x1` stands for the start and end positions of the first sub-pattern, so `#PSUB text %x1` replaces
  the text that `(...)` matched.
- Text substituted this way is not tested by other triggers: later triggers match the line as it was received.

## Examples

```
#TRIGGER {(%w) tells you} {#PSUB {[%1]} %x1}
```
`Someone tells you hi` is shown as `[Someone] tells you hi`.

```
#TRIGGER {current} {#PSUB {[X]} 1 3 0 1}
```
Replaces the first three characters of the current line and of the line before it.

## Differences from cMUD

None. Positions are counted from 1 and `XEnd` is included.
