---
summary: "Runs commands when the #IF before it, and any #ELSEIF, did not match."
syntax:
  - "#ELSE {commands}"
categories: [Conditionals]
related: ["#IF", "#ELSEIF", "#SWITCH", "#CASE"]
---

`#ELSE` ends an [[#IF]] chain. Put it on the line after an `#IF` (or after an [[#ELSEIF]]). Its commands run only if no
earlier test in the chain was true.

## Parameters

| Parameter | Description |
|---|---|
| `commands` | The commands to run. |

## Details

- It must follow an `#IF` in the same script or block. `#ELSE` on its own, or after an `#IF` that already has a
  second command block, is an error.

## Examples

```
#IF (@hp < 50) {quaff heal}
#ELSE {kill orc}
```
Heals when low, fights otherwise.

```
#IF (@x = 1) {#SHOW one}
#ELSEIF (@x = 2) {#SHOW two}
#ELSE {#SHOW other}
```
A chain of three branches.

## Differences from cMUD

- `#ELSE` is aMUD's own. cMUD has only `#IF (test) {then} {else}`, which also works here.
