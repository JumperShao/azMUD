---
summary: "Fires an event, running every handler defined for it."
syntax:
  - "#RAISEEVENT name [arguments]"
categories: [Triggers and events]
related: ["#EVENT", "#UNEVENT"]
---

Events let one part of a script announce that something happened and let any number of others react. `#RAISEEVENT` fires
an event by name: both azMUD's own events (`onConnect`, `onWalkEnd`...) and events you make up.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The event to fire. |
| `arguments` | Optional. Values passed to the handlers as `%1`, `%2`... (and as their named parameters). |

## Details

- Every handler of that name runs, whichever package it is in. Event names are not case sensitive. Handlers in a
  disabled class are skipped.
- When a trigger raises the event, the handlers run on the trigger's line, so their [[#SUB]], [[#GAG]] and [[#COLOR]]
  change that line.
- An event with no handler does nothing.

## Examples

```
#RAISEEVENT MyEvent "test"
```
Runs the handlers of `MyEvent` with `%1` set to `test`.

```
#EVENT OnKill {#SAY You killed %1}
#RAISEEVENT OnKill lion
```
Shows `You killed lion`.

```
#TRIGGER {(%d)hp (%d)mana >} {#RAISEEVENT onPrompt %1 %2} "" {prompt}
```
Turns each prompt into an `onPrompt` event carrying hit points and mana.

## Differences from cMUD

None.
