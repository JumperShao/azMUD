---
summary: "Calculates an expression and shows the result."
syntax:
  - "#EVALUATE expression"
categories: [Math, Display]
related: ["#SHOW", "#ECHO", "#MATH", "#CALL"]
---

`#EVALUATE` works out its argument as an expression, and shows the answer. [[#SHOW]], by comparison, only replaces
variables and does not calculate.

## Parameters

| Parameter | Description |
|---|---|
| `expression` | The expression to work out. If you give several arguments, the results are shown on one line separated by spaces. |

## Examples

```
#EVALUATE 100/4
```
Shows `25`.

```
#VAR a 100;#EVALUATE @a+1
```
Shows `101`.
