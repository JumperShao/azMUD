---
summary: Returns the type of a variable, and can change it.
syntax:
  - "%vartype(variable [, type])"
categories: [Variables, Conversion]
related: ["#VAR", "%isnumber", "%isfloat", "%int", "%float", "%string"]
---

Variables in zScript have a type that decides how a value is handled: a whole number, text that is expanded when it is used,
a list and so on. Most of the time the type follows from what you store. `%vartype` shows it and lets you force a
different one.

## Parameters

| Parameter | Description |
|---|---|
| `variable` | The name of the variable, **without** the `@` (`a`, or `$a` for a local variable). |
| `type` | Optional. The type number to change the variable to. |

The types:

| Number | Type |
|---|---|
| 0 | Auto: the type follows the value. |
| 1 | Integer. |
| 2 | Expanded string, such as `{@a+1}`. |
| 3 | Literal string, such as `"@a+1"`. |
| 4 | String list. |
| 5 | Database variable (a record). |
| 6 | Array. |
| 7 | Floating point number. |
| 8 | Object reference, such as the result of `%sql` or `%url`. |

## Details

- Returns the type the variable had **before** the call, so when you change it the function returns the old type.
- Returns an empty value when there is no such variable.
- An unknown type number sets the variable back to Auto.
- How you assign decides the type: `b = @a+1` is Auto, `b = "@a+1"` is a literal string and `b = {@a+1}` is an expanded
  string. Variables that hold JSON or an expression report 5 and 2.

## Examples

```
a = 1
#CALL %vartype(a, 7)
#SHOW (@a / 2)
```
Makes `a` a floating point number, so the result is `2.5`.

```
#SHOW %vartype(b)
```
Shows the type number of `b`.

## Differences from cMUD

- None.
