---
summary: Rounds a number to 6 decimal places so values can be compared reliably.
syntax:
  - "%norm(value)"
categories: [Math]
related: ["%round", "%int", "%float"]
---

Calculations with fractions leave tiny errors at the far end of the number, so two results that should be equal can
compare as different. `%norm` rounds the value to 6 decimal places, which removes that noise.

## Parameters

| Parameter | Description |
|---|---|
| `value` | The number or expression to round. |

## Details

- Returns the value rounded to 6 decimal places.
- Whole numbers are returned unchanged. Text that is not a number gives 0.

## Examples

```
#IF (%norm(1.0/3.0) = %norm(4.0/3.0-1.0)) {#SAY Equal}
```
Compares two calculations that differ only by rounding error.

```
#SHOW %norm(2.0/3.0)
```
Shows `0.666667`.
