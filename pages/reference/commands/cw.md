---
summary: "Colours the words matched by a trigger, or makes a trigger that does."
syntax:
  - "#CW color"
  - "#CW pattern color"
categories: [Display, Triggers and events]
related: ["#COLOR", "#HIGHLIGHT", "#PCOL", "#SUBSTITUTE", "#STYLE", "%color", "%colorname"]
---

`#CW` (colour word) colours only the text the trigger matched, and leaves the rest of the line alone. [[#COLOR]] colours
the whole line.

## Parameters

| Parameter | Description |
|---|---|
| `pattern` | Optional. With it, `#CW` makes a trigger that colours every match of the pattern. |
| `color` | The colour. A name or names (`red`, `bold,red`, `white,blue` for a background), `$RRGGBB`, a text-attribute number, or a [[#STYLE]] name. [[#COLOR]] describes them all. |

## Details

- Without a pattern, it works inside a trigger, on the phrase that trigger matched. Outside a trigger nothing is coloured.
- An unknown colour shows a warning.

## Examples

```
#TRIGGER {Zugg} {#CW red}
```
Shows the word `Zugg` in red wherever it appears.

```
#CW Zugg red
```
Makes the same trigger in one command.
