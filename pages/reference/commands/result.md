---
summary: "Sets the value a function returns, and carries on running the function."
syntax:
  - "#RESULT value"
categories: [Functions, Control]
related: ["#RETURN", "#FUNCTION"]
---

Inside a [[#FUNCTION]], `#RESULT` decides what the function will return. Unlike [[#RETURN]], the function goes on running
afterwards, so it can set the result early and then do clean-up.

## Parameters

| Parameter | Description |
|---|---|
| `value` | The value to return. It is evaluated as an expression. |

## Details

- If `#RESULT` runs more than once, the last value wins. A later `#RETURN` with no value sets it back to empty.
- A function that never runs `#RESULT` or `#RETURN` returns an empty value.
- Use [[#RETURN]] to set the value and stop the function at the same time.

## Examples

```
#FUNCTION MySum($a,$b) {#RESULT ($a+$b)}
```
`@MySum(2,3)` returns 5.

```
#FUNCTION Example {#RESULT "a value";#SAY "a command"}
```
Returns `a value`, and `#SAY` still runs.
