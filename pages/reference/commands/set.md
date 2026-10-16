---
summary: "Sets or clears a condition flag of a trigger state."
syntax:
  - "#SET [id] state [value]"
categories: [Triggers and events]
related: ["#STATE", "#CONDITION", "#TRIGGER"]
---

A trigger can have several states, each with its own condition: wait for one pattern, then another, and so on. A
state of type Manual is moved on by your script instead of by a pattern. `#SET` is how the script says "this condition
is now true" or "now false".

## Parameters

| Parameter | Description |
|---|---|
| `id` | Optional. The trigger, by its name or pattern. Without it, the last trigger that was created or changed. If the first argument is a number, it is the state and there is no id. |
| `state` | The state to change. States are numbered from 0. `-1` means the trigger's current state. Missing means state 0. |
| `value` | Optional. `0` sets the condition to false. Missing or any other value sets it to true. |

## Details

- A warning is shown when no trigger is found.
- [[#STATE]] changes which state a trigger is in, rather than a state's condition.

## Examples

```
#SET 0
```
Sets the first state of the last trigger to true.

```
#SET InvTrig 1 0
```
Sets the second state of the trigger `InvTrig` to false.

## Differences from cMUD

None.
