---
summary: Evaluates a string as an expression and returns the result.
syntax:
  - "%eval(expression)"
categories: [Math, Control]
related: ["%expand", "%exec", "%literal", "%exp"]
---

`%eval` computes the value of an expression held in a string. Most scripts do not need it: in cMUD and aMUD you
evaluate an expression by putting it in brackets, `#IF (@a > 1)` or `#MATH x (@a + 1)`, which is faster because it is
read once when the script is loaded. Use `%eval` only when the expression is built while the script runs.

## Parameters

| Parameter | Description |
|---|---|
| `expression` | The expression to compute. A quoted string, or text produced by expanding variables, is evaluated as an expression. |

## Details

- Returns the value of the expression, for example `%eval(10-1)` is `9` and `%eval(10!=1)` is `1`.
- Without an argument it returns nothing.
- A value that is not an expression comes back as it is.

## Examples

```
#SHOW %eval(10-1)
```
Shows `9`.

```
#VAR a 21
#SHOW %eval(@a * 2)
```
Shows `42`.
