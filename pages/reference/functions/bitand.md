---
summary: Returns the bitwise AND of two numbers.
syntax:
  - "%bitand(a, b)"
categories: [Math]
related: ["%bitor", "%bitxor", "%bitnot", "%bitset", "%bittest", "%bitshift"]
---

`%bitand` combines two whole numbers one bit at a time: a bit is 1 only when it is 1 in both numbers.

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
#SHOW %bitand(7,1)
```
Shows `1`.

```
#IF (%bitand(@flags,4)) {#SHOW bit 3 is set}
```
Tests a flag in a number made of flags.
