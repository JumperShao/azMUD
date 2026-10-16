---
summary: "Sets the length of the tick timer's interval, or tells it that a tick has just arrived."
syntax:
  - "#TSET [seconds]"
categories: [Tick timer]
related: ["#TIMER", "#TZERO", "#T?"]
---

Use `#TSET` to teach the tick timer the MUD's tick. Set the length if you know it, or send `#TSET` with no value at the moment a
tick happens and let the timer measure it.

## Parameters

| Parameter | Description |
|---|---|
| `seconds` | Optional. The interval in seconds (at least 1). The countdown starts again from the full interval. Without it, the timer is synchronised to a tick that has just arrived. |

## Details

- With no value, the time since the last `#TSET` becomes the interval, provided it is between 1 second and an hour.
  Otherwise the countdown simply restarts (and the timer starts, if it was off).
- Run it from a trigger on the MUD's tick message, and the timer improves itself every tick.
- Five seconds before zero, `TICK IN 5 SECONDS.` is shown; see [[#TIMER]] to change that.

## Examples

```
#TSET 60
```
Sets a 60-second tick.

```
#TRIGGER {^You feel a surge of energy} {#TSET}
```
Re-synchronises the timer every time the MUD's tick message appears.
