---
summary: "Loads a package into the session."
syntax:
  - "#LOAD filename"
categories: [Files, Session]
related: ["#UNLOAD", "#READ", "#MODULE", "%packages"]
---

A package is a file of settings (aliases, triggers, variables and so on) that you share between sessions. `#LOAD` adds one
to the session as a module, and adds it to the session's list of packages, so it loads again next time.

To run a script file instead, use [[#READ]].

## Parameters

| Parameter | Description |
|---|---|
| `filename` | The package file, in the session's data folder. If there is no such file, azMUD loads the package of that name from your library of packages instead. |

## Details

- If the package cannot be loaded, a message says why and the session is unchanged.
- Remove a package again with [[#UNLOAD]].

## Examples

```
#LOAD combat.pkg
```
Loads the package `combat.pkg`.
