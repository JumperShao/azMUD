---
summary: "Defines a function stored in a variable, called as @name(arguments)."
syntax:
  - "#VARFUNC name {expression} [class]"
  - "#VARFUNC name($a,$b) {expression} [class]"
categories: [Variables, Functions]
related: ["#VARIABLE", "#FUNCTION", "#ALIAS", "#UNVAR"]
---

A variable function is a variable whose value is an expression that takes arguments. You call it like a function, with an `@`
in front of the name: `@fact(5)`. It is the zMUD `#FUNCTION` command under its cMUD name, so imported zMUD functions arrive as variable functions.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The function's name, without `@`. Add a parameter list in parentheses to give the arguments names, such as `MySum($a,$b)`. |
| `expression` | What the function returns, in braces. Arguments are `%1` to `%99`, or the named parameters. |
| `class` | Optional. The class to create it in. |

## Details

- Arguments are inserted as text before the expression is worked out; they are not calculated first. Use [[%eval]] where
  you need arithmetic on an argument.
- With no arguments, the variable functions are listed.

## Examples

```
#VARFUNC fact {%if(%1<=1,1,%1*@fact(%eval(%1-1)))}
#EVALUATE @fact(5)
```
Defines a recursive factorial; `#EVALUATE` shows 120. `#SHOW @fact(5)` shows `5*4*3*2*1` because arguments are not calculated.

```
#VARFUNC MySum($a,$b) {$a+$b}
#EVALUATE @MySum(2,3)
```
A function with named parameters; shows 5.
