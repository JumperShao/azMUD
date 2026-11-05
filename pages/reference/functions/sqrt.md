---
summary: Returns the square root of a number.
syntax:
  - "%sqrt(number)"
categories: [Math]
related: ["%round", "%int", "%abs", "%exp"]
---

## Parameters

| Parameter | Description |
|---|---|
| `number` | The number to take the square root of. |

## Details

- Returns the root as a floating point number: `%sqrt(16)` is `4`, and a root that is not exact, such as `%sqrt(2)`, has decimals.
- The result is not multiplied by 100. (Old zMUD scripts that multiplied the result back down need to drop that.)
- Use [[%round]] or [[%int]] to get a whole number.

## Examples

```
#SHOW %sqrt(144)
```
Shows `12`.

```
#SHOW %round(%sqrt(50), 2)
```
Shows `7.07`.

## Differences from cMUD

- cMUD's function table still says "multiplied by 100", as zMUD did, but cMUD's help and azMUD return the plain root.
