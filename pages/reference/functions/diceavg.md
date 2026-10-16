---
summary: Returns the average roll of dice written as xdy+n.
syntax:
  - "%diceavg(dice)"
categories: [Dice, Math]
related: ["%dice", "%dicemin", "%dicemax", "%dicedev"]
---

`%diceavg` returns the average total you would get from rolling the dice many times. The notation is the one
[[%dice]] reads.

## Parameters

| Parameter | Description |
|---|---|
| `dice` | The dice, as `xdy`, `xdy+n` or `xdy-n`. |

## Details

- Returns a decimal number: `x * (y + 1) / 2`, plus or minus `n`.
- Returns 0 when the text is not valid dice notation.

## Examples

```
#SHOW %diceavg(2d6+2)
```
Shows `9`.
