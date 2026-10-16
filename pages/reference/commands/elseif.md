---
summary: "Tests another condition when the #IF before it did not match."
syntax:
  - "#ELSEIF (condition) {commands}"
categories: [Conditionals]
related: ["#IF", "#ELSE", "#SWITCH", "#CASE"]
---

`#ELSEIF` adds a further test to an [[#IF]]. Put it after the `#IF` (or after another `#ELSEIF`). It runs its commands
if no earlier test was true and its own condition is.

## Parameters

| Parameter | Description |
|---|---|
| `condition` | An expression in parentheses. |
| `commands` | The commands to run when it is true. |

## Details

- It must follow an `#IF` in the same script or block. Without one it is an error.
- Finish the chain with [[#ELSE]] if you want a default branch.

## Examples

```
#IF (@x = 1) {#SHOW one}
#ELSEIF (@x = 2) {#SHOW two}
#ELSE {#SHOW other}
```
Shows `one`, `two` or `other`.

## Differences from cMUD

- `#ELSEIF` is aMUD's own. In cMUD, nest `#IF` or use `#SWITCH`.
