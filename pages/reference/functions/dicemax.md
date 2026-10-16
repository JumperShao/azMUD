---
summary: Returns the highest possible roll of dice written as xdy+n.
syntax:
  - "%dicemax(dice)"
categories: [Dice, Math]
related: ["%dice", "%diceavg", "%dicemin", "%dicedev"]
---

`%dicemax` returns the largest total the dice can give. The notation is the one [[%dice]] reads.

## Parameters

| Parameter | Description |
|---|---|
| `dice` | The dice, as `xdy`, `xdy+n` or `xdy-n`. |

## Details

- Returns `x * y`, plus or minus `n`.
- Returns 0 when the text is not valid dice notation.

## Examples

```
#SHOW %dicemax(2d6+2)
```
Shows `14`.
