---
summary: "Evaluates an expression and throws the result away, to run a function or object method for what it does."
syntax:
  - "#CALL expression"
categories: [Functions, Control]
related: ["#COM", "#EVALUATE", "#NOOP"]
---

`#CALL` evaluates its argument as an expression and discards the answer. Use it when you want a function or a method
call to run for its effect and have no use for the value.

## Parameters

| Parameter | Description |
|---|---|
| `expression` | The expression or function to evaluate. Several arguments are evaluated in turn. |

## Details

- Unlike [[#NOOP]], the argument is evaluated as an expression, so functions run.
- It is the way to call a method on an object, such as a SQL query: `#CALL @row.Next`.

## Examples

```
#CALL %roomtype(, "forest")
```
Sets the current room's type and ignores the number the function returns.

```
#CALL @row.Next
```
Moves a SQL result to its next row.
