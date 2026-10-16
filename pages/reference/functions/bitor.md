---
summary: Returns the bitwise OR of two numbers.
syntax:
  - "%bitor(a, b)"
categories: [Math]
related: ["%bitand", "%bitxor", "%bitnot", "%bitset", "%bittest", "%bitshift"]
---

`%bitor` combines two whole numbers one bit at a time: a bit is 1 when it is 1 in either number.

## Parameters

| Parameter | Description |
|---|---|
| `a`, `b` | The two numbers. They are used as whole numbers (64 bits, signed). |

## Details

- Returns the combined number.
- This is not the logical `AND`, `OR` and `XOR` of expressions, which only ask whether each side is true:
  `(2 AND 4)` is true, but `%bitand(2,4)` is 0.

## Examples

```
#SHOW %bitor(1,2)
```
Shows `3`.

```
#VAR flags %bitor(@flags,4)
```
Turns on the bit worth 4 in `@flags`.
