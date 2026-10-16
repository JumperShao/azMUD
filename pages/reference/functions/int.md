---
summary: Converts a value to a whole number, dropping any decimals.
syntax:
  - "%int(value)"
categories: [Conversion, Math]
related: ["%float", "%round", "%isnumber"]
---

`%int` turns a value into a whole number. Decimals are cut off, not rounded; use [[%round]] to round.

## Parameters

| Parameter | Description |
|---|---|
| `value` | The value to convert. |

## Details

- Returns the whole number: `%int(3.9)` is `3` and `%int(-3.9)` is `-3`. Text that is not a number gives 0.

## Examples

```
#SHOW %int(7/2)
```
Shows `3`.
