---
summary: Returns the bitwise XOR of two numbers.
syntax:
  - "%bitxor(a, b)"
categories: [Math]
related: ["%bitand", "%bitor", "%bitnot", "%bitset", "%bittest", "%bitshift"]
---

`%bitxor` combines two whole numbers one bit at a time: a bit is 1 when it is 1 in exactly one of the numbers.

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
#SHOW %bitxor(6,3)
```
Shows `5`.

```
#VAR flags %bitxor(@flags,4)
```
Flips the bit worth 4 in `@flags`: on becomes off and off becomes on.
