---
summary: "Renames an alias, a variable or a path."
syntax:
  - "#RENAME oldname newname"
categories: [Settings]
related: ["#ALIAS", "#VARIABLE", "#PATH", "#UNALIAS", "#UNVAR", "#UNPATH"]
---

`#RENAME` gives an existing alias, variable or path a new name and keeps everything else about it.

## Parameters

| Parameter | Description |
|---|---|
| `oldname` | The current name. Write a variable as `@name` and a path as `.name`. Anything else is an alias. |
| `newname` | The new name, written without the `@` or `.`. |

## Details

- If nothing has the old name, a warning is shown.
- Renaming does not change scripts that use the old name. Update those yourself.

## Examples

```
#RENAME drink dr
```
The alias `drink` is now called `dr`.

```
#RENAME @abc a
```
The variable `abc` becomes `a`.

```
#RENAME .magicshop magic
```
The path `magicshop` is now `magic`, so you walk it with `.magic`.

## Differences from cMUD

None.
