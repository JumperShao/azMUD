---
summary: Tests whether a value is a number with decimals.
syntax:
  - "%isfloat(value)"
categories: [Comparison, Conversion]
related: ["%isnumber", "%float", "%int"]
---

`%isfloat` is true for a number written with a decimal part, such as `3.5`.

## Parameters

| Parameter | Description |
|---|---|
| `value` | The value to test. |

## Details

- Returns 1 for a decimal number, otherwise 0. A whole number such as `3` is not a decimal number here (use
  [[%isnumber]] to accept both), and neither is text.

## Examples

```
#SHOW %isfloat(3.5) %isfloat(3) %isfloat(abc)
```
Shows `1 0 0`.
