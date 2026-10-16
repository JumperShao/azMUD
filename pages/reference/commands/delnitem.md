---
summary: "Deletes the numbered item from a string list variable."
syntax:
  - "#DELNITEM listname n"
categories: [Lists, Removing settings]
related: ["#DELITEM", "#ADDITEM", "%delnitem"]
---

## Parameters

| Parameter | Description |
|---|---|
| `listname` | The list variable, without the `@`. |
| `n` | The position of the item, counting from 1. A number outside the list does nothing. |

## Examples

```
#VAR Friends {Zugg|Darker|Mara};#DELNITEM Friends 2;#SHOW @Friends
```
Shows `Zugg|Mara`.
