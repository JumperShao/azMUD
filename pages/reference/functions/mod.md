---
summary: Returns the remainder of a division.
syntax:
  - "%mod(a, b)"
categories: [Math]
related: ["%int", "%round", "%abs"]
---

`%mod` divides `a` by `b` and returns what is left over. It is the same as the `\` operator, so `%mod(%i,2)` and `%i\2`
are the same.

## Parameters

| Parameter | Description |
|---|---|
| `a` | The number to divide. |
| `b` | The number to divide by. |

## Details

- Returns the remainder. It is 0 when `b` divides `a` exactly, so `%mod(%i,2)` is true for odd numbers.

## Examples

```
#SHOW %mod(8, 3) %mod(8, 4)
```
Shows `2 0`.

## Differences from cMUD

- `%mod(a,0)` is an error that stops the script, as dividing by zero is. cMUD 3.34 gives 0 with no message. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **Dividing by zero gives 0** (`CmudDivideByZero`) on, and in a package that runs as cMUD.
