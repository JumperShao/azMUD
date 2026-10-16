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
