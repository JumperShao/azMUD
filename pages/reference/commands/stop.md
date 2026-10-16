---
summary: "Stops the slow walk in progress, or stops a thread by name or number."
syntax:
  - "#STOP"
  - "#STOP thread"
categories: [Speedwalking, Threads]
related: ["#STEP", "#SLOW", "#PAUSE", "#WALK", "#THREAD", "#SUSPEND", "#RESUME", "%walkactive"]
---

Without an argument, `#STOP` ends the slow walk that is in progress. With a thread name or number, it terminates that
thread instead.

## Parameters

| Parameter | Description |
|---|---|
| `thread` | Optional. The name or number of a thread started with [[#THREAD]], or of a script that is waiting. `#THREAD` with no arguments lists them. Without it, `#STOP` stops the slow walk. |

## Details

- A slow walk stopped this way keeps its place. The step that was not confirmed is not counted as taken, and
  [[#STEP]] sends it again.
- `#STOP` also makes the mapper forget a walk that is waiting at a maze or paused in a Pause room, so [[#STEP]] no
  longer continues it. Starting a new walk with [[#WALK]] does the same.
- A thread that is stopped runs no more of its script. If the name or number matches no thread, a warning says so.

## Examples

```
#TRIGGER {^The door is closed} {#STOP;open door;#STEP}
```
Stops the walk when a door is in the way, opens it and tries the step again.

```
#STOP 3
```
Terminates thread 3.

```
#STOP healer
```
Terminates the thread named `healer`.
