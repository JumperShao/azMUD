---
summary: Returns the standard deviation of a roll of dice written as xdy+n.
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

- Returns a decimal number rounded to two places. The fixed amount `+n` does not change it.
- Returns 0 when the text is not valid dice notation.

## Examples

```
#SHOW %diceavg(3d8) +/- %dicedev(3d8)
```
Shows the average roll of 3d8 and its spread.

## Differences from cMUD

- aMUD computes the exact standard deviation of the sum of the dice. cMUD's help shows `%dicedev(2d6+2)` as 2.04;
  aMUD gives 2.42 for it.
