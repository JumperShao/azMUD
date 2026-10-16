---
summary: Returns an array holding the arguments, to store in a variable.
syntax:
  - "%array(value, ...)"
categories: [Arrays, Variables]
related: ["%arrget", "%arrset", "%arrhigh", "#SHOWARR", "%vartype"]
---

`%array` makes an array: an ordered list of values you reach by number rather than by searching. Store it in a variable
with [[#VARIABLE|#VAR]], then read and change it with [[%arrget]] and [[%arrset]].

## Parameters

| Parameter | Description |
|---|---|
| `value` | Each argument becomes one element. You can give any number, including none, and mix numbers and text. |

## Details

- Returns the array. The first element is number 0.
- An array lives in a variable, so use `#VAR`. Passing it to the array functions by variable name (`%arrget(a,0)`, not
  `@a`) is how you use it afterwards.
- [[%arrhigh]] gives the number of the last element and [[#SHOWARR]] shows an array.

## Examples

```
#VAR a %array(1,"hello",3)
#SHOW %arrget(a,1)
```
Shows `hello`.

```
#VAR empty %array()
#CALL %arrset(empty,2,"x")
```
Starts with an empty array, which `%arrset` then grows.
