---
summary: "Moves a multi-state trigger to a given state, or back to its first state."
syntax:
  - "#STATE"
  - "#STATE state"
  - "#STATE id [state]"
categories: [Triggers and events]
related: ["#SET", "#CONDITION", "#TRIGGER"]
---

A trigger can be built from several states (see [[#CONDITION]]): each state waits for its own pattern, and once it has
matched the trigger moves on to the next. `#STATE` moves it from a script, most often to start over.

## Parameters

| Parameter | Description |
|---|---|
| `id` | Optional. The trigger, by its name or pattern. Without it the last trigger that was created or changed is used. |
| `state` | Optional. The state to move to, from 0. Missing or 0 resets the trigger to its first state. With a number alone, the trigger is the last one. |

## Details

- A warning is shown when no trigger is found.
- Use [[#SET]] to set the condition of a state instead of moving to it.

## Examples

```
#STATE 0
```
Resets the last trigger to its initial state.

```
#TEMP {^$} {#STATE InvTrig 0}
```
When an empty line arrives, the trigger `InvTrig` starts over.

## Differences from cMUD

None.
