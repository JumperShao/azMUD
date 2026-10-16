---
summary: Tests whether one bit of a number is set.
syntax:
  - "%bittest(number, bit)"
categories: [Math]
related: ["%bitset", "%bitand", "%bitor", "%bitshift"]
---

`%bittest` is true when a given bit of a number is on. The bits are counted from 1 at the right, so bit 3 of 4 is on.

## Parameters

| Parameter | Description |
|---|---|
| `number` | The number to look at. |
| `bit` | The bit number, from 1. |

## Details

- Returns 1 when the bit is set and 0 when it is not.
- Bit numbers go from 1 to 64; numbers outside are moved to the nearest end.

## Examples

```
#SHOW %bittest(4,3) %bittest(0,3)
```
Shows `1 0`.

```
#IF %bittest(@flags,2) {#SHOW bit 2 is set}
```
Tests a flag in a number made of flags.
