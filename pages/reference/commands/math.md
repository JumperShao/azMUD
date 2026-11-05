---
summary: "Works out an expression and stores the result in a variable."
syntax:
  - "#MATH variable expression [class]"
categories: [Math, Variables]
related: ["#VAR", "#ADD", "#EVALUATE", "#CALL"]
---

`#MATH` evaluates an expression, which can use numbers, text, variables and functions, and assigns the result to a variable.

## Parameters

| Parameter | Description |
|---|---|
| `variable` | The variable's name, without `@`. |
| `expression` | The expression to work out. |
| `class` | Optional. The class that holds or receives the variable. |

## Details

- [[#VAR]] works out expressions as well. `#MATH` stays for scripts that came from zMUD, where `#VAR` did not.

## Examples

```
#MATH test (1+3)*4
```
Sets `test` to 16.

```
#MATH test2 @test-4
```
Sets `test2` to 12.

```
#ALIAS add {#MATH value %1+%2}
```
An alias that adds its two arguments into `value`.

## Differences from cMUD

- Whole-number results are exact up to 2^63: `9007199254740992+1` is `9007199254740993`. cMUD 3.34 works them out in floating point once they pass 2^53 (`9007199254740992`), gives 0 past 2^63 and prints zeros after the 17th digit. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **Whole numbers beyond 2^53 lose digits** (`CmudBigNumbers`) on, and in a package that runs as cMUD.
