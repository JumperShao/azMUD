---
summary: "Removes an expression from the debugger's watch list."
syntax:
  - "#UNWATCH expression"
categories: [Debugger]
related: ["#WATCH", "#DEBUG"]
---

`#UNWATCH` takes an expression off the list that [[#WATCH]] builds.

## Parameters

| Parameter | Description |
|---|---|
| `expression` | The expression exactly as it was given to `#WATCH`. |

## Details

- A warning says so when the expression is not being watched.

## Examples

```
#UNWATCH @hp
```
Stops watching `@hp`.
