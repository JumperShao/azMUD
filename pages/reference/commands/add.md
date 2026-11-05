---
summary: "Adds a number to a variable, or appends text to it."
syntax:
  - "#ADD varname value"
categories: [Variables, Math]
related: ["#MATH", "#VARIABLE", "#ADDITEM"]
---

`#ADD` adds `value` to a variable. It is kept for old scripts; `varname = @varname + value` does the same.

## Parameters

| Parameter | Description |
|---|---|
| `varname` | The variable to change, without the `@`. A variable that does not exist yet counts as 0. |
| `value` | The amount to add. Use a negative number to subtract. It can be a variable reference. |

## Details

- If the variable and the value are both numbers (or the variable is empty and the value is a number), they are added.
- Otherwise `value` is appended to the end of the variable's text.
- A local variable is written `$name`, a variable in a class `class/name`.

## Examples

```
#ADD moves 1
```
The same as `moves = @moves + 1`.

```
#ACTION {You get (%d) coins} {#ADD gold %1}
```
Totals the coins picked up.

```
#VAR msg Hello;#ADD msg " world";#SHOW @msg
```
Shows `Hello world`.

## Differences from cMUD

- Whole-number results are exact up to 2^63: `9007199254740992+1` is `9007199254740993`. cMUD 3.34 works them out in floating point once they pass 2^53 (`9007199254740992`), gives 0 past 2^63 and prints zeros after the 17th digit. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **Whole numbers beyond 2^53 lose digits** (`CmudBigNumbers`) on, and in a package that runs as cMUD.
