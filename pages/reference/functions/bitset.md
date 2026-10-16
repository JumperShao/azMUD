---
summary: Returns a number with one bit turned on or off.
syntax:
  - "%bitset(number, bit [, value])"
categories: [Math]
related: ["%bittest", "%bitand", "%bitor", "%bitnot", "%bitshift"]
---

`%bitset` sets or clears a single bit of a number and gives you the new number. The bits are counted from 1 at the
right, so bit 1 is worth 1, bit 2 is worth 2, bit 3 is worth 4, and so on.

## Parameters

| Parameter | Description |
|---|---|
| `number` | The number to change. |
| `bit` | The bit number, from 1. |
| `value` | Optional. `0` clears the bit; any other value sets it. Without it the bit is set. |

## Details

- Returns the new number. The variable you passed is not changed.
- Bit numbers go from 1 to 64; numbers outside are moved to the nearest end.

## Examples

```
#SHOW %bitset(0,3) %bitset(255,3,0)
```
Shows `4 251`.

```
#VAR flags %bitset(@flags,2)
```
Turns on bit 2 in `@flags`.
