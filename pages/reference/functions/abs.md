---
summary: Returns the absolute value of a number.
syntax:
  - "%abs(number)"
categories: [Math]
related: ["%round", "%int", "%min", "%max"]
---

`%abs` drops the sign of a number: a negative number becomes positive and a positive one stays as it is.

## Parameters

| Parameter | Description |
|---|---|
| `number` | The number, or an expression that gives one. |

## Details

- Returns the absolute value. A whole number gives a whole number and a decimal number gives a decimal number.
- The argument is evaluated as an expression, so `%abs(3-7)` is 4.

## Examples

```
#SHOW %abs(7-3) equals %abs(3-7)
```
Shows `4 equals 4`.

```
#IF (%abs(@hp - @lasthp) > 50) {#SHOW Big change}
```
Reacts to a change of more than 50 hit points in either direction.
