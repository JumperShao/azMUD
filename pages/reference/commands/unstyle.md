---
summary: "Deletes a style made with #STYLE."
syntax:
  - "#UNSTYLE name"
categories: [Display, Removing settings]
related: ["#STYLE"]
---

`#UNSTYLE` removes a user-defined style. Things that use the name afterwards no longer find it.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The name of the style. |

## Examples

```
#UNSTYLE MyStyle
```
Deletes the style `MyStyle`.
