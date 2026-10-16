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
