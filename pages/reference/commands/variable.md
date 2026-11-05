---
summary: "Creates a variable or changes its value, or shows variables."
syntax:
  - "#VARIABLE"
  - "#VARIABLE name"
  - "#VARIABLE name value [default] [class]"
  - "name = value"
categories: [Variables]
related: ["#TEMPVAR", "#UNVAR", "#VARFUNC", "#ADD", "#MATH", "#RESET", "%vartype"]
---

Variables hold numbers, text, lists and records that your scripts use again later. `#VARIABLE` sets one. The short form
`name = value` does the same. In expressions and commands you read a variable by putting `@` in front of its name.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The variable's name, without `@`. See below for class paths and for variables whose name is in another variable. |
| `value` | The new value, in one of the forms below. |
| `default` | Optional. The value the variable goes back to when you use [[#RESET]] (and when your settings load, if the variable's *Use default* option is on in the settings editor). Leave it out, or use `_nodef` or `""`, for no default. |
| `class` | Optional. The class to create the variable in, created if it is missing. Give a `default` (`""` for none) before it. |

With no arguments all variables are listed; with just a name, that variable's value is shown (lists and records are shown as JSON).

## How the value is read

`#VARIABLE b @a+1` with `@a` holding 2:

| You write | Stored |
|---|---|
| `#VAR b @a+1` | 3. A bare value is calculated as an expression. |
| `#VAR b (@a+1)` | 3. |
| `#VAR b {@a+1}` | The text `2+1`. The variables are replaced and nothing is calculated. A list in braces such as `{a\|b\|c}` becomes a list. |
| `#VAR b "@a+1"` | The literal text `@a+1`. |

A bare word is text, not a constant: `#VAR autoloot on` stores `on`.

## Details

- If a variable of that name exists already, it is changed, wherever it is. To create a new one in the current class
  even when one exists, use `#VAR ./name value` or [[#NEWVAR]].
- A class can be part of the name: `combat/hp` is the variable `hp` in the class `combat`, `./hp` the current class and
  `/hp` the top level.
- A name that starts with `@` is expanded first: `#VAR @simple def` sets the variable whose name is the value of `@simple`.
- A name that starts with `$` is a local variable of the running script: `#VAR $name cool`.
- Variables can be integers, floating-point numbers, text, string lists, records, arrays and other types. The type is
  chosen from the value, and [[%vartype]] changes it.

## Examples

```
#VARIABLE coins 1000
coins = 1000
```
Both set `@coins` to 1000.

```
#VAR people john mary joseph
```
Sets `@people` to `john`, with default `mary`, in the class `joseph`.

```
#VAR people {john mary joseph}
```
Sets `@people` to the single value `john mary joseph`.

```
#VAR @slot gold
```
With `@slot` holding `x`, sets the variable `x` to `gold`.

## Differences from cMUD

- `@name = value` is not valid; leave the `@` off.
- zMUD did not calculate `#VAR b @a+1`; it stored the text `2+1`. Scripts that relied on that need braces.
- In class paths `/name` is the top level and `./name` the current class. This is the reverse of zMUD.
- A braced value that lists a key or item reference only builds the list: `{X|@t.hp}` is `X|50`. In cMUD 3.34 it also adds the other items to that member, so `t.hp` becomes `50|X` and so does the list. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **{X|@t.hp} changes @t.hp** (`CmudListInPlace`) on, and in a package that runs as cMUD.
- A value that is a function call is stored as the function returned it: `#VAR zr %upper("@zv")` stores `@ZV`. cMUD 3.34 expands the result again and trims its end, so it stores `@zv`'s value, and `%upper("%1")` stores nothing. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **Stored function results are expanded again** (`CmudReexpandResults`) on, and in a package that runs as cMUD. The same applies to `name = %func(...)`.
