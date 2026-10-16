---
summary: "Deletes a class but keeps the settings in it."
syntax:
  - "#UNCLASS class"
categories: [Removing settings]
related: ["#CLASS", "#DELCLASS", "#T+", "#T-"]
---

`#UNCLASS` removes the class folder. The triggers, aliases and other settings inside it are not deleted: they move up to the
class that contained it (the top level for a class of its own). Use [[#DELCLASS]] to delete the settings along with the class.

## Parameters

| Parameter | Description |
|---|---|
| `class` | The name of the class to delete. |

## Details

- If the class was the current class for new settings, new settings go to the top level afterwards.
- A warning says so when there is no such class.

## Examples

```
#UNCLASS autosplit
```
Deletes the class `autosplit`; its triggers stay, no longer in a class.
