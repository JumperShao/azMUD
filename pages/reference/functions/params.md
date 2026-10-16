---
summary: Returns a parameter passed to an alias or function together with all those after it.
syntax:
  - "%params"
  - "%params(n)"
  - "%params($name)"
categories: [Variables, Control]
related: ["%param", "%numparam", "#ALIAS", "#FUNCTION"]
---

`%params(n)` returns the nth parameter and everything after it, like `%-n` in an alias. Without an argument it returns
all the parameters. It is what an alias uses to pass on what you typed after it.

## Parameters

| Parameter | Description |
|---|---|
| `n` | Optional. The number of the first parameter to return, starting at 1. Without it, all parameters are returned. |
| `$name` | Instead of a number, the name of a named parameter of the function. `%params($arg1)` is the same as `%-1`. |

## Details

- Returns the text as a single string. When there are fewer parameters than `n`, the result is empty.
- In cMUD, an alias no longer adds its parameters to the end of its commands by itself. Write `%params` where you
  want them.

## Examples

```
#ALIAS test {#SHOW %params(2)}
test This is a test
```
Shows `is a test`.

```
#ALIAS k {kill %params}
```
`k big orc` sends `kill big orc`.
