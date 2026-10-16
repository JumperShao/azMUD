---
summary: Returns the largest of its arguments.
syntax:
  - "%max(a, b [, c ...])"
categories: [Math, Comparison]
related: ["%min", "%abs", "%round"]
---

`%max` compares numbers and returns the biggest.

## Parameters

| Parameter | Description |
|---|---|
| `a, b, ...` | The values to compare. Each is an expression, so `5+3` works. |

## Details

- Returns the largest value. Without arguments it returns nothing.
- A single argument that holds a list of values separated by commas or `\|` is split into its values, so a list can
  be turned into arguments: `%max(%replace(@prices, "\|", ","))`.

## Examples

```
#SHOW %max(2, 9, 10, 5+3, -6)
```
Shows `10`.
