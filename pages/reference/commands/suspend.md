---
summary: "Suspends a thread, an alarm or a trigger so it stops running until #RESUME."
syntax:
  - "#SUSPEND [id]"
categories: [Threads, Control]
related: ["#RESUME", "#THREAD", "#WAITTHREAD", "#WAIT", "#ALARM", "#T-"]
---

`#SUSPEND` pauses something that runs by itself: a script thread, a timed alarm, or a trigger that is waiting. Whatever it
paused carries on from where it was when you call [[#RESUME]].

## Parameters

| Parameter | Description |
|---|---|
| `id` | Optional. The name or number of a thread, or the name (or pattern) of an alarm or trigger. Without it, the trigger created last is suspended. |

## Details

- A thread is looked up first, then alarms and triggers.
- A suspended thread stops at its next wait (`#WAIT` and the like) and stays there until it is resumed.
- If nothing has the name, a warning says so.
- [[#WAITTHREAD]] with `suspend` waits for a thread to be suspended.

## Examples

```
#THREAD worker {#LOOP 100 {#SAY %i;#WAIT 1000}}
#SUSPEND worker
#RESUME worker
```
Starts a counting thread, pauses it, and lets it carry on.

```
#ALARM tick {+10} {#SAY tick}
#SUSPEND tick
```
Pauses the alarm named `tick`.
