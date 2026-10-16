---
summary: "Starts, stops or toggles the tick timer, and sets what it does shortly before the tick."
syntax:
  - "#TIMER [state [{commands} [message] [margin]]]"
categories: [Tick timer]
related: ["#TSET", "#TZERO", "#T?"]
---

Many MUDs have a regular "tick" (a heal, a day change, a spawn). The tick timer counts down to it so you can see it coming
and react: warn you, cast a spell, start a script. `#TIMER` switches it on and off and sets what happens just before the
tick.

## Parameters

| Parameter | Description |
|---|---|
| `state` | Optional. `1` (or any non-zero value) starts the timer, `0` stops it. Without it, the timer is toggled. |
| `commands` | Optional. Commands run when the warning is due, `margin` seconds before the tick. |
| `message` | Optional. `0` stops the `TICK IN 5 SECONDS.` message from being shown; any other value shows it (the default). |
| `margin` | Optional. How many seconds before the tick the message and the commands come. The default is 5; the lowest value is 1. |

## Details

- The interval is 60 seconds until you change it with [[#TSET]]. `#TZERO` restarts the countdown.
- The warning is shown as `TICK IN 5 SECONDS.` (with your margin), and triggers can match it. The `onTickWarning` event is raised
  at that moment, and `onTick` when the tick itself arrives, whether or not you use the commands.
- Turning the timer on when it is running already leaves the countdown as it is.
- [[#T?]] and `%tick` give the seconds left.

## Examples

```
#TIMER 1
```
Starts the tick timer.

```
#TIMER 1 {#SAY tick soon!} 1 10
```
Starts it and, 10 seconds before each tick, says `tick soon!` and shows the message.

```
#TIMER 0
```
Stops the timer.
