---
summary: Returns the lowest possible roll of dice written as xdy+n.
syntax:
  - "%dicemin(dice)"
categories: [Dice, Math]
related: ["%dice", "%diceavg", "%dicemax", "%dicedev"]
---

`%dicemin` returns the smallest total the dice can give. The notation is the one [[%dice]] reads.

## Parameters

| Parameter | Description |
|---|---|
| `dice` | The dice, as `xdy`, `xdy+n` or `xdy-n`. |

## Details

- Returns `x`, plus or minus `n` (every die shows 1).
- Returns 0 when the text is not valid dice notation.

## Examples

```
#SHOW %dicemin(2d6+2)
```
Shows `4`.
