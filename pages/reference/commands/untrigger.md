---
summary: "Deletes a trigger."
syntax:
  - "#UNTRIGGER pattern|id [class]"
categories: [Removing settings, Triggers and events]
related: ["#TRIGGER", "#T-", "#TEMP", "#UNALIAS"]
---

`#UNTRIGGER` removes a trigger for good. To switch it off without deleting it, use [[#T-]].

## Parameters

| Parameter | Description |
|---|---|
| `pattern` or `id` | The trigger's id, or its pattern exactly as it was defined. |
| `class` | Optional. Only a trigger in this class is removed. Without it, all classes are searched and the first match is removed. |

## Details

- A warning says so when no trigger matches.

## Examples

```
#UNTRIGGER {tells you}
```
Deletes the trigger whose pattern is `tells you`.

```
#UNTRIGGER heal
```
Deletes the trigger with the id `heal`.
