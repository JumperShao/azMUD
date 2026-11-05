---
summary: Returns the whole-number part of a number, dropping its decimals.
syntax:
  - "%trunc(number)"
categories: [Math, Conversion]
related: ["%int", "%round", "%float"]
---

`%trunc` cuts off everything after the decimal point without rounding. It is the same as [[%int]], and exists so
that scripts written for zMUD, which had `%trunc`, keep working.

## Parameters

| Parameter | Description |
|---|---|
| `number` | The number to cut. |

## Details

- `%trunc(2.9)` is `2`. Negative numbers are cut toward zero, so `%trunc(-2.9)` is `-2`.
- To round to the nearest whole number use [[%round]].

## Examples

```
#SHOW %trunc(@hp / 10)
```
Shows your health in whole tens.

## Differences from cMUD

- `%trunc` is not in cMUD 3.34. azMUD adds it for compatibility with zMUD scripts.
