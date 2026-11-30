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
| `expression` | What the function returns. Arguments are `%1` to `%99`, or the named parameters. How it is written sets how it is read (see below). |
| `class` | Optional. The class to create it in. |

## Details

- **The delimiters set the variable's type**, as in cMUD:
  - `{...}`: String (expanded). The arguments and `@variables` are put in as text; in an expression (`#EVALUATE`,
    `#IF`, `@name()`) the result is then worked out, in text (`#SHOW`) it is not. Use [[%eval]] inside where you need
    arithmetic in text.
  - `"..."`: a literal, used as written.
  - `(...)`: a number, worked out each time it is read.
  - No delimiter: Auto. A value that looks like an expression (it starts with `@`, `%`, `(` or `-`, or is a number
    followed by an operator, such as `100/@temp`) is worked out each time it is read, so `#VARFUNC B @A+1` reads as 2
    when `@A` is 1.
- With no arguments, the variable functions are listed.
- `%%1` in the expression is the `%1` of the alias or trigger that runs `#VARFUNC`; `%1` belongs to the function.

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

```
#VAR A 1
#VARFUNC B @A+1
#SHOW @B
```
No delimiter, so the value is worked out when it is read: shows 2. With `#VARFUNC B {@A+1}` it would show `1+1`.

## Differences from cMUD

None known. This follows the cMUD source: the delimiter types and the Auto rule are cMUD's.
