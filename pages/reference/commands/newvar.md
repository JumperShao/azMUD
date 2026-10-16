---
summary: "Creates a variable in the current class without looking for an existing one in other classes."
syntax:
  - "#NEWVAR variable value [default]"
categories: [Variables]
related: ["#VAR", "#TEMPVAR", "#LOCAL", "#CLASS"]
---

[[#VAR]] changes a variable of that name if one exists in any class. `#NEWVAR` always makes the variable in the current class,
even when another class already has one with the same name. It is the same as `#VAR ./variable value`, and faster.

## Parameters

| Parameter | Description |
|---|---|
| `variable` | The variable's name. |
| `value` | Its value. |
| `default` | Optional. The default value. |

## Examples

```
#CLASS 0;#VAR A 1;#CLASS NewClass;#NEWVAR A 123;#CLASS 0
```
Makes a second variable `A` in `NewClass`, and leaves the first alone.
