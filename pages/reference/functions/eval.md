---
summary: Evaluates an expression and returns the result.
syntax:
  - "%eval(expression)"
categories: [Math, Control]
related: ["%expand", "%exec", "%literal", "%exp"]
---

`%eval` returns the value of an expression. Most scripts do not need it: you evaluate an expression by putting it in
parentheses, as in `#IF (@a > 1)` or `#MATH x (@a + 1)`. You see `%eval` mostly in scripts written for zMUD, where it
was needed far more often, and where a function argument would otherwise only be expanded, such as adding up
[[%color]] values.

## Parameters

| Parameter | Description |
|---|---|
| `expression` | The expression to compute. Written without quotes, it is evaluated as it stands. A quoted string is read as an expression and evaluated. |

## Details

- Returns the value of the expression: `%eval(10-1)` is `9` and `%eval(10!=1)` is `1`.
- A quoted expression is evaluated too: `%eval("@hp+1")` is one more than `hp`.
- The text that a variable or function returns is not evaluated again. With `#VAR formula {@hp*2}` and `hp` at 50,
  `%eval(@formula)` returns the text `50*2`, not `100`.
- A word that is not an expression comes back as it is: `%eval(hello)` is `hello`. Without an argument the result is
  empty.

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

```
#COLOR %eval(%color(hi)+%color(blue))
```
Adds two colour numbers into one for [[#COLOR]].

## Differences from cMUD

- cMUD compiles the text of its argument when the script runs, so `%eval(@formula)` computes a formula stored in a
  variable. aMUD returns that text unchanged; only an expression written in the call itself is evaluated.
