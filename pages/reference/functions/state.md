---
summary: Returns the current state number of a multi-state trigger.
syntax:
  - "%state(trigger)"
categories: [Triggers, Settings]
related: ["#STATE", "%trigger", "#TRIGGER", "%class"]
---

A trigger can have several states, numbered from 0, and move from one to the next as it fires (see [[#STATE]]). `%state`
tells you which one it is in now.

## Parameters

| Parameter | Description |
|---|---|
| `trigger` | The trigger's name (its ID), or its pattern. |

## Details

- Returns the state number, starting at 0.
- Returns `0` when there is no such trigger.
- To change the state use [[#STATE]]. To find out whether the trigger is enabled use [[%trigger]].

## Examples

```
#SHOW %state(InvTrig)
```
Shows the state of the trigger named `InvTrig`.

```
#IF (%state(Wave) = 2) {#SHOW Third wave}
```
Reacts to the trigger's third state.

## Differences from cMUD

- None.
