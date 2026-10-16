---
summary: "Lowers the gag count that #GAGON raised, and stops gagging when it reaches zero."
syntax:
  - "#GAGOFF [value]"
categories: [Display]
related: ["#GAGON", "#GAGBLOCK", "#GAG"]
---

[[#GAGON]] raises a counter and hides all text while it is above zero. `#GAGOFF` lowers it by one. It also ends a
[[#GAGBLOCK]].

## Parameters

| Parameter | Description |
|---|---|
| `value` | Optional. A non-zero value sets the counter to zero at once, however many times `#GAGON` ran. |

## Examples

```
#GAGON;#GAGON
#GAGOFF
```
Text is still hidden: the counter is at 1.

```
#GAGOFF 1
```
Stops gagging whatever the counter was.
