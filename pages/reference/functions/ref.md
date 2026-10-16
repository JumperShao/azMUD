---
summary: Returns a live reference to a variable instead of a copy of its value.
syntax:
  - "%ref(variable)"
categories: [Variables]
related: ["#VARIABLE", "%vartype"]
---

Normally assigning a variable copies it. `%ref` makes the new variable another name for the same one, so a change to one
shows in the other. With large arrays or tables, that also saves the cost of copying.

## Parameters

| Parameter | Description |
|---|---|
| `variable` | The name of the variable, without the `@`. |

## Details

- Returns a reference to the variable. Assign it to another variable to link the two.
- Returns an empty value when the variable does not exist.

## Examples

```
a = 123
b = %ref(a)
b = 999
#SHOW @a
```
Shows `999`: `b` is another name for `a`.
