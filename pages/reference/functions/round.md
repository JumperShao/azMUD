---
summary: Rounds a number to the nearest whole number, or to a number of decimal places.
syntax:
  - "%round(value [, decimals])"
categories: [Math, Conversion]
related: ["%int", "%trunc", "%float", "%norm", "%format"]
---

`%round` rounds to the nearest value instead of cutting off the decimals the way [[%int]] does.

## Parameters

| Parameter | Description |
|---|---|
| `value` | The number to round. |
| `decimals` | Optional. How many decimal places to keep, from 0 to 15. Without it, the value is rounded to a whole number. |

## Details

- Without `decimals` the result is a whole number: `%round(2.4)` is `2`.
- Halves round away from zero: `%round(2.5)` is `3` and `%round(-2.5)` is `-3`.
- With `decimals` the result keeps that many places: `%round(2.567, 2)` is `2.57`.
- A `decimals` below 0 or above 15 is treated as 0 or 15.
- Text that is not a number gives 0.
- Dividing two whole numbers already gives a whole number (`7 / 2` is `3`), so write one of them with a decimal
  point, as in the examples, to round the exact result.

## Examples

```
#SHOW %round(7.0 / 2)
```
Shows `4`.

```
#SHOW %round(@hp * 100.0 / @maxhp, 1)
```
Shows your health as a percentage with one decimal place.

## Differences from cMUD

- The optional `decimals` argument is in cMUD's function table but not in its help text. azMUD supports it.
