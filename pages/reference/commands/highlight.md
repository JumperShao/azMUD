---
summary: "Makes a line bold and bright, or creates a trigger that does so for matching lines."
syntax:
  - "#HIGHLIGHT"
  - "#HIGHLIGHT pattern"
categories: [Display, Triggers and events]
related: ["#COLOR", "#CW", "#GAG", "#SUB", "#TRIGGER"]
---

`#HIGHLIGHT` turns on the bold attribute of a line and brightens its colours, as the ANSI highlight does.

## Parameters

| Parameter | Description |
|---|---|
| `pattern` | Optional. A trigger pattern. azMUD creates a trigger that highlights every line that matches, the same as `#TRIGGER pattern {#HIGHLIGHT}`. |

## Details

- With no pattern, it highlights the current line. In a trigger that is the line that triggered it.
- Colours of the eight basic ANSI colours become their bright versions. Other colours keep their value.
- For a particular colour, use [[#COLOR]].

## Examples

```
#HI Zugg
```
Highlights every line that contains `Zugg`.

```
#TRIGGER {tells you} {#HIGHLIGHT}
```
The same as a trigger you write out yourself.
