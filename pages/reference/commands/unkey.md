---
summary: "Deletes a keyboard macro."
syntax:
  - "#UNKEY key [class]"
categories: [Removing settings]
related: ["#KEY"]
---

`#UNKEY` removes the macro that is bound to a key.

## Parameters

| Parameter | Description |
|---|---|
| `key` | The key, written as in [[#KEY]]. Angle brackets are allowed. Case does not matter. |
| `class` | Optional. Only a macro in this class is removed. |

## Examples

```
#UNKEY <F1>
```
Removes the macro on F1.
