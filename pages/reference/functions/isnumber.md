---
summary: Tests whether a value is a valid number.
syntax:
  - "%isnumber(value)"
categories: [Comparison, Conversion]
related: ["%isfloat", "%int", "%float"]
---

`%isnumber` is true when the text reads as a number, whole or decimal.

## Parameters

| Parameter | Description |
|---|---|
| `value` | The value to test. |

## Details

- Returns 1 for a number and 0 otherwise. An empty value and text such as `3+5` (an expression that has not been
  computed) are not numbers; `-0` and `1.5` are.

## Examples

```
#VAR c {3+5}
#MATH d {3+5}
#SHOW %isnumber(@c) %isnumber(@d)
```
Shows `0 1`: `c` holds the text `3+5` and `d` the number 8.
