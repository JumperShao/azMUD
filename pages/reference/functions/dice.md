---
summary: Rolls dice written as xdy+n and returns the total.
syntax:
  - "%dice(dice)"
categories: [Dice, Math]
related: ["%diceavg", "%dicemin", "%dicemax", "%dicedev", "%random"]
---

`%dice` rolls dice in the usual notation: `xdy` is `x` rolls of a die with `y` sides, and an optional `+n` or `-n`
adds or subtracts a fixed amount. `%dice(2d6+2)` rolls two six-sided dice and adds 2. It is the short form of adding
up `%random(1,6)` twice.

## Parameters

| Parameter | Description |
|---|---|
| `dice` | The dice, as `xdy`, `xdy+n` or `xdy-n`. Leaving out `x` rolls one die (`d20`). Spaces are ignored. |

## Details

- Returns the total of the rolls plus or minus the fixed amount.
- Returns 0 when the text is not valid dice notation.
- The argument is read as text, not as arithmetic: `%dice(2d6+2)` works, `%dice(2d6+@bonus)` does not.
- At most 10,000 dice are rolled.

## Examples

```
#SHOW %dice(2d6+2)
```
Shows a number from 4 to 14.

```
#SHOW %dice(d20)
```
Rolls a single twenty-sided die.
