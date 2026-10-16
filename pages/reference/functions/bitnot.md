---
summary: Returns the bitwise inverse of a number.
syntax:
  - "%bitnot(number)"
categories: [Math]
related: ["%bitand", "%bitor", "%bitxor", "%bitset", "%bittest"]
---

`%bitnot` flips every bit of a whole number.

## Parameters

| Parameter | Description |
|---|---|
| `number` | The number. It is used as a 64-bit signed whole number. |

## Details

- Returns the inverted number. Because numbers are signed, the result is the number negated, minus one:
  `%bitnot(0)` is -1 and `%bitnot(5)` is -6.
- To keep only some bits afterwards, combine the result with [[%bitand]].

## Examples

```
#SHOW %bitnot(0) %bitnot(5)
```
Shows `-1 -6`.

```
#VAR flags %bitand(@flags, %bitnot(4))
```
Clears bit 3 in `@flags` (what `%bitset(@flags,3,0)` does).
