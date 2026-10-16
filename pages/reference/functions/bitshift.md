---
summary: Returns a number with its bits shifted left or right.
syntax:
  - "%bitshift(number, count)"
categories: [Math]
related: ["%bitand", "%bitor", "%bitset", "%bittest"]
---

`%bitshift` moves the bits of a number along. Shifting left by one doubles it; shifting right by one halves it
(dropping any remainder).

## Parameters

| Parameter | Description |
|---|---|
| `number` | The number to shift. |
| `count` | How many places. Positive shifts left, negative shifts right. |

## Details

- Returns the shifted number, as a 64-bit signed whole number.
- A right shift keeps the sign: a negative number stays negative.
- `count` is limited to -63 to 63.

## Examples

```
#SHOW %bitshift(2,1) %bitshift(2,-1)
```
Shows `4 1`.

```
#SHOW %bitshift(1,4)
```
Shows `16`: the value of bit 5.
