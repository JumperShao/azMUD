---
summary: Returns the spread of a roll of dice written as xdy+n, by cMUD's formula.
syntax:
  - "%dicedev(dice)"
categories: [Dice, Math]
related: ["%dice", "%diceavg", "%dicemin", "%dicemax"]
---

`%dicedev` returns how far a roll typically strays from the average ([[%diceavg]]). About two rolls in three fall
within the average plus or minus this value. The notation is the one [[%dice]] reads.

## Parameters

| Parameter | Description |
|---|---|
| `dice` | The dice, as `xdy`, `xdy+n` or `xdy-n`. |

## Details

- Returns a decimal number rounded to two places, by cMUD's formula sqrt(x*(y-1)^2/12), which is not the exact standard deviation: `%dicedev(2d6+2)` is 2.04. The fixed amount `+n` does not change it.
- Returns 0 when the text is not valid dice notation.

## Examples

```
#SHOW %diceavg(3d8) +/- %dicedev(3d8)
```
Shows the average roll of 3d8 and its spread.

## Differences from cMUD

None.
