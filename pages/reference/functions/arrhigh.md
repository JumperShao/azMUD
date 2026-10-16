---
summary: Returns the number of the last element of an array.
syntax:
  - "%arrhigh(array)"
categories: [Arrays]
related: ["%array", "%arrget", "%arrset"]
---

`%arrhigh` tells you how far an array goes, which is what you need to loop over it.

## Parameters

| Parameter | Description |
|---|---|
| `array` | The name of the variable that holds the array, without the `@`. |

## Details

- Returns the highest index, which is one less than the number of elements, because the first is 0.
- An array of three elements gives 2. An empty array gives -1.

## Examples

```
#VAR a %array(1,2,3)
#SHOW %arrhigh(a)
```
Shows `2`.

```
#LOOP 0,%arrhigh(a) {#SHOW %arrget(a,%i)}
```
Shows every element of the array.
