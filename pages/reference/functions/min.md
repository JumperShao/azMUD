---
summary: Returns the smallest of its arguments.
syntax:
  - "%min(a, b [, c ...])"
categories: [Math, Comparison]
related: ["%max", "%abs", "%round"]
---

`%min` compares numbers and returns the smallest.

## Parameters

| Parameter | Description |
|---|---|
| `a, b, ...` | The values to compare. Each is an expression, so `7-19` works. |

## Details

- Returns the smallest value. Without arguments it returns nothing.
- A single argument that holds values separated by commas or `\|` is split into its values, as for [[%max]].
- Numbers with leading zeros are read as decimal: `019` is 19.

## Examples

```
#SHOW %min(2, 7-019, -10, -2-14, 99)
```
Shows `-16`.
