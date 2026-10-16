---
summary: "Deletes a direction."
syntax:
  - "#UNDIR direction [class]"
categories: [Removing settings, Speedwalking]
related: ["#DIRECTION"]
---

Directions are the letters that speedwalking and the mapper understand (`n`, `s`, `e`, `w` and so on). `#UNDIR` removes one.

## Parameters

| Parameter | Description |
|---|---|
| `direction` | The direction character to remove. |
| `class` | Optional. Only a direction in this class is removed. |

## Details

- If you have never defined a direction yourself, the standard English directions are first turned into settings, so
  removing one leaves the others in place.
- A warning says so when there is no such direction.

## Examples

```
#UNDIR n
```
Removes the direction `n`.
