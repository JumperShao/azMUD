---
summary: "Returns a value from a function and ends it."
syntax:
  - "#RETURN [value]"
categories: [Functions, Control]
related: ["#RESULT", "#FUNCTION", "#EXIT"]
---

Inside a [[#FUNCTION]], `#RETURN` sets the function's value and stops running it at once.

## Parameters

| Parameter | Description |
|---|---|
| `value` | Optional. The value to return, evaluated as an expression. Without it the function returns nothing (null). |

## Details

- Commands after `#RETURN` do not run.
- Use [[#RESULT]] to set the value but go on running.

## Examples

```
#FUNCTION MySum($a,$b) {#RETURN ($a+$b)}
```
`%MySum(2,3)` returns 5.

```
#FUNCTION AnotherExample($a,$b) {#IF (!$a or !$b) {#RETURN 0};#RETURN 1}
```
Returns 0 when either argument is empty or zero, and 1 otherwise.

## Differences from cMUD

None. `#RET` is the shortest abbreviation of `#RETURN`; `#RETRACE` needs `#RE`.
