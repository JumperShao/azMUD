---
summary: "Shows the contents of an array variable."
syntax:
  - "#SHOWARR varname"
categories: [Display, Variables]
related: ["#SHOWTABLE", "#SHOWDB", "%array", "%arrget", "%arrset"]
---

`#SHOWARR` prints an array variable on one line, which is handy while writing a script that uses [[%array]].

## Parameters

| Parameter | Description |
|---|---|
| `varname` | The variable that holds the array. Write the name without `@`. |

## Examples

```
Arr = %array("first","second")
#SHOWARR Arr
```
Shows `Arr: <Array: "first", "second">`.

## Differences from cMUD

None.
