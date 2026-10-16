---
summary: Returns one parameter passed to the alias or function that is running.
syntax:
  - "%param(n)"
  - "%param($name)"
categories: [Variables, Control]
related: ["%params", "%numparam", "#ALIAS", "#FUNCTION"]
---

`%param` returns the parameter you ask for by number, like `%1` in an alias. It is the way to reach a parameter whose
number you work out in a script, as in a loop.

## Parameters

| Parameter | Description |
|---|---|
| `n` | The parameter number, starting at 1. |
| `$name` | Instead of a number, the name of a named parameter of the function, with its `$`. `%param($arg1)` is the same as `$arg1`. |

## Details

- Returns the parameter as text. A number past the last parameter gives an empty string.
- Words separated by spaces are separate parameters, with any punctuation attached to them. A quoted phrase or a group
  in braces is one parameter.
- [[%numparam]] gives the number of parameters.

## Examples

```
#ALIAS testParam {#LOOP %numparam {#SAY %param(%i)}}
testParam With a rubber duck, one's never alone.
```
Says each word on its own line: `With`, `a`, `rubber`, `duck,`, `one's`, `never`, `alone.`

## Differences from cMUD

- Named parameters (`%param($name)`) are not in zMUD.
