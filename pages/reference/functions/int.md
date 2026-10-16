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

- Returns the whole number, cut towards zero: `%int(3.9)` is `3` and `%int(-3.9)` is `-3`.
- Text holding a number is converted: `%int("3.9")` is `3`. Text that is not a number, such as `12 apples`, gives 0.
- [[%trunc]] does the same.

## Examples

```
#SHOW %int(10.0 / 4)
```
Shows `2`.

```
#SHOW %int(@gold / 3.0)
```
Shows a third of your gold, without the fraction.
