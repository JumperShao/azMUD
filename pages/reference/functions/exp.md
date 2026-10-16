---
summary: Returns the value of a sub-expression of the expression just evaluated.
syntax:
  - "%exp([n [, level]])"
categories: [Math, Control]
related: ["%eval", "%if"]
---

Inside an `#IF` or other expression, each pair of brackets is a sub-expression. `%exp(n)` gives you the value that
the nth one had, so you can use it in the command that follows without computing it again.

## Parameters

| Parameter | Description |
|---|---|
| `n` | Optional. The sub-expression: 0 is the whole expression, 1 the first bracket opened, 2 the second, and so on. Without it, 0. |
| `level` | Optional. How far back to look: 0 (the default) is the expression being run now, 1 the expression one level out, 2 the one before that. |

## Details

- Returns the value, or nothing when there is no such sub-expression.
- `AND` and `OR` stop as soon as the result is known, so sub-expressions after that point were not evaluated and
  have no value. After `(@a) OR (@b)` with `@a` true, `%exp(2)` is empty.

## Examples

```
#VAR a 123
#VAR b 999
#IF ((@a) AND (@b)) {#SHOW %exp %exp(1) %exp(2)}
```
Shows `1 123 999`.
