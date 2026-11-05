---
summary: Returns a part of the text matched by the last pattern comparison.
syntax:
  - "%pat(n)"
categories: [String, Extraction]
related: ["%regex", "%match", "%subregex", "#WAITFOR"]
---

When a `=~` comparison matches, the parts of the text caught by the parentheses of the pattern are saved. `%pat` returns
them, so a script can use what the pattern found.

## Parameters

| Parameter | Description |
|---|---|
| `n` | The number of the part: 1 for the first pair of parentheses in the pattern, 2 for the second, and so on. 0 is the whole matched text. |

## Details

- Returns the text of that part, or an empty string when there is no such part.
- The parts are set by the last successful `=~` and by a pattern that [[#WAITFOR]] matched. A comparison that does not
  match leaves the earlier parts alone.
- [[%match]] and [[%regex]] do not set them; give those functions variable names instead.

## Examples

```
#IF ("Zugg is here" =~ "(%w) is here") {#SHOW %pat(1)}
```
Shows `Zugg`.

```
#IF (@line =~ "You hit (%w) for (%d) damage") {#SAY %pat(1) took %pat(2)}
```
Says who was hit and for how much, when the variable `line` holds such a line.

## Differences from cMUD

- zMUD used `%%1` for the same thing; it is gone in cMUD and azMUD.
