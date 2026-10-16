---
summary: Sets one element of an array, growing the array when needed.
syntax:
  - "%arrset(array, index, value)"
categories: [Arrays]
related: ["%array", "%arrget", "%arrhigh", "#VARIABLE"]
---

`%arrset` stores a value in an array held by a variable. Use it with [[#CALL]] when you do not want the result.

## Parameters

| Parameter | Description |
|---|---|
| `array` | The name of the variable that holds the array, without the `@`. |
| `index` | The element number. The first element is 0. |
| `value` | The value to store. |

## Details

- If the element does not exist yet, the array grows to reach it and the elements in between are empty.
- The variable is changed in place. If it did not hold an array it becomes one.
- Returns the value that was stored.
- A negative index is treated as 0.

## Examples

```
#VAR a %array(1,"test","hello")
#CALL %arrset(a,5,"new")
#VAR a
```
Shows `a   <Array: 1, "test", "hello", "", "", "new">`.
