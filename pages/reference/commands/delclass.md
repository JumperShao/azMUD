---
summary: "Deletes a class together with everything in it."
syntax:
  - "#DELCLASS classname"
categories: [Removing settings, Settings]
related: ["#UNCLASS", "#CLASS", "#T-"]
---

`#DELCLASS` removes a class and all the aliases, triggers, variables and other settings inside it, including those in
classes nested in it. This cannot be undone. To remove the class and keep its settings, use [[#UNCLASS]]. To switch a
class off without deleting it, use [[#CLASS]] or [[#T-]].

## Parameters

| Parameter | Description |
|---|---|
| `classname` | The class to delete. |

## Details

- A warning is shown if the class does not exist.
- If the class was the current class, there is no current class afterwards.

## Examples

```
#DELCLASS Automapper
```
Deletes the class `Automapper` and every setting in it.
