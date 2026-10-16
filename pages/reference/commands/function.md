---
summary: "Defines a script function that you call as @name(arguments) and that returns a value."
syntax:
  - "#FUNCTION [name[(param, ...)] [{script} [class]]]"
categories: [Functions]
related: ["#VARFUNC", "#RETURN", "#RESULT", "#CALL", "#VAR"]
---

A function is a script that you call by name from inside an expression, with `@name(arguments)`, and that gives back a
value. Use it for calculations or text that you want in more than one place.

With no arguments, `#FUNCTION` lists your functions. With only a name, it shows that function's definition.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The function name. Add a parameter list in parentheses to name the arguments: `MySum($a,$b)`. |
| `script` | The commands to run. They give the function its value with [[#RETURN]] or [[#RESULT]]; without either, the function returns an empty value. |
| `class` | Optional. The class to put the function in; it is created if it does not exist. Without it, an existing function of that name is replaced where it is, and a new one goes in the current default class. |

## Details

- Call it as `@name(arguments)`. The arguments are in `%1`, `%2` and so on, [[%param]]`(n)` and [[%numparam]], and in
  the named parameters. A named parameter with no argument for it is empty.
- [[#RETURN]] sets the value and leaves the function. [[#RESULT]] sets the value and carries on, so a later
  `#RESULT` or `#RETURN` changes it.
- Defining a function again with the same name replaces it.

## Examples

```
#FUNCTION MySum($a,$b) {#RETURN ($a+$b)}
#SHOW @MySum(1,3)
```
Shows 4.

```
#FUNCTION MySum {$val=0;#LOOP %numparam {$val = $val + %param(%i)};#RETURN $val}
#SHOW @MySum(1,2,3)
```
Adds any number of arguments. Shows 6.

## Differences from cMUD

- As in cMUD 2.0 and later, `#FUNCTION` makes a script function. In zMUD it made an inline expression, which is now
  [[#VARFUNC]].
