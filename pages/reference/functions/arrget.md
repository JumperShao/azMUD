---
summary: Returns one element of an array.
syntax:
  - "%arrget(array, index)"
categories: [Arrays]
related: ["%array", "%arrset", "%arrhigh", "#SHOWARR"]
---

`%arrget` reads an element of an array stored in a variable, by its position.

## Parameters

| Parameter | Description |
|---|---|
| `array` | The name of the variable that holds the array, without the `@`. |
| `index` | The element number. The first element is 0. |

## Details

- Returns the element.
- Returns an empty string when the index is below 0 or past the last element.

## Examples

```
#VAR a %array(1,"test","hello")
#SHOW %arrget(a,0) %arrget(a,2)
```
Shows `1 hello`.

```
#SHOW [%arrget(a,9)]
```
Shows `[]`: element 9 does not exist.
