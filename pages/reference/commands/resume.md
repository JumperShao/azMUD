---
summary: "Resumes a suspended alarm, wait trigger or thread."
syntax:
  - "#RESUME [id]"
categories: [Triggers and events, Threads]
related: ["#SUSPEND", "#ALARM", "#THREAD", "#WAIT", "#SIGNAL"]
---

`#RESUME` lets something that [[#SUSPEND]] paused carry on: an alarm, a trigger waiting for a time, or a thread.

## Parameters

| Parameter | Description |
|---|---|
| `id` | Optional. The name of the alarm or trigger, or its pattern, or the name or number of a thread. Without it, the last trigger or alarm that was suspended is resumed. |

## Details

- Timing resumes where it stopped, so the time already spent counts.
- If nothing matches `id`, nothing happens.

## Examples

```
#ALARM {+4} {#RESUME ex}
#ALARM "ex" {+5} {#SAY 5 seconds elapsed}
#SUSPEND ex
```
The alarm `ex` is suspended at once and resumed four seconds later, so the message appears after about nine seconds.

## Differences from cMUD

None.
