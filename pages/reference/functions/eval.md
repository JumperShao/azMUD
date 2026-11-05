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
| `expression` | The expression to compute. Written without quotes, it is evaluated as it stands. Text, from a quoted string or from a variable or function, is read as an expression and evaluated. |

## Details

- Returns the value of the expression: `%eval(10-1)` is `9` and `%eval(10!=1)` is `1`.
- A quoted expression is evaluated too: `%eval("@hp+1")` is one more than `hp`.
- The text that a variable or function returns is evaluated too, as cMUD compiles the argument when the script runs.
  With `#VAR formula {@hp*2}` and `hp` at 50, `formula` holds the text `50*2`, and `%eval(@formula)` is `100`.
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
#VAR hp 50
#VAR formula {@hp*2}
#SHOW %eval(@formula)
```
Shows `100`: the text `50*2` in `formula` is evaluated.

```
#COLOR %eval(%color(hi)+%color(blue))
```
Adds two colour numbers into one for [[#COLOR]].

## Differences from cMUD

- Whole-number results are exact up to 2^63: `9007199254740992+1` is `9007199254740993`. cMUD 3.34 works them out in floating point once they pass 2^53 (`9007199254740992`), gives 0 past 2^63 and prints zeros after the 17th digit. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **Whole numbers beyond 2^53 lose digits** (`CmudBigNumbers`) on, and in a package that runs as cMUD.
