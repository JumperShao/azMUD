---
summary: Converts a value to a decimal number.
syntax:
  - "%float(value)"
categories: [Conversion, Math]
related: ["%int", "%isfloat", "%isnumber", "%format"]
---

`%float` turns a value into a floating-point number, which forces decimal arithmetic.

## Parameters

| Parameter | Description |
|---|---|
| `value` | The value to convert. |

## Details

- Returns the number as a decimal. Text that is not a number gives 0.

## Examples

```
#SHOW %float(7)/2
```
Shows `3.5`.
