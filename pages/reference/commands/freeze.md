---
summary: "Freezes or unfreezes the output window so it stops scrolling."
syntax:
  - "#FREEZE [value]"
categories: [Display, User interface]
related: ["#SCROLL", "#WRAP", "#CLR"]
---

While the output is frozen it does not scroll, so you can read earlier text. The MUD's text is still received and
triggers still run.

## Parameters

| Parameter | Description |
|---|---|
| `value` | Optional. `0` unfreezes, any other value freezes. Without it, the state is toggled. |

## Examples

```
#FREEZE 1
```
Freezes the output.

```
#FREEZE
```
Toggles between frozen and not frozen.
