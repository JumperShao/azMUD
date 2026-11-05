---
summary: "Shows the lines of the scrollback that match a pattern."
syntax:
  - "#SCROLL pattern [lines [direction]]"
categories: [Display]
related: ["#CAPTURE", "#CLR", "%line"]
---

`#SCROLL` searches the lines already on your screen for a pattern and shows the matches again, so you can find what was
said without scrolling.

## Parameters

| Parameter | Description |
|---|---|
| `pattern` | The text to find, written as a trigger pattern (`*`, `%w`...). Upper and lower case do not matter. |
| `lines` | Optional. How many matches to show. `0` or missing shows all of them. |
| `direction` | Optional. `0` or missing starts at the oldest line. Any other value starts at the newest line and goes backwards. |

## Details

- Matches are shown as new lines at the bottom of the output, as copies. The scrollback is not changed.
- Only the newest 1000 lines or so are searched.

## Examples

```
#SCROLL Zugg
```
Shows every line that mentions `Zugg`.

```
#SCROLL Zugg 4
```
Shows the first four.

```
#SCROLL Zugg 4 1
```
Shows the four most recent.

## Differences from cMUD

- The search covers the lines azMUD keeps for scripts (1000 by default), not the whole scrollback buffer.
