---
summary: "Deletes an alias."
syntax:
  - "#UNALIAS name [class]"
categories: [Removing settings]
related: ["#ALIAS", "#T-", "#UNTRIGGER", "#UNVAR"]
---

`#UNALIAS` removes an alias for good. To switch it off without deleting it, use [[#T-]].

## Parameters

| Parameter | Description |
|---|---|
| `name` | The alias to remove. Any parameter list in its definition is not part of the name. |
| `class` | Optional. Only the alias in this class is removed. Without it, all classes are searched and the first alias found is removed. |

## Details

- A warning says so when no alias has that name.

## Examples

```
#UNALIAS kk
```
Deletes the alias `kk`.
