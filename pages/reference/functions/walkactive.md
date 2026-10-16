---
summary: Returns 1 when a walk is running normally and 0 when it is paused, and can pause or resume it.
syntax:
  - "%walkactive([value])"
categories: [Speedwalking, Automapper]
related: ["#WALK", "#STEP", "#PAUSE", "#STOP", "#OK", "%roompause", "%walkmode", "%walkconfirm"]
---

`%walkactive` tells a script whether speedwalking is running or held up, and lets it stop or restart the walk.

## Parameters

| Parameter | Description |
|---|---|
| `value` | Optional. `0` pauses the walk and `1` lets it go on. Without it the function only reads. |

## Details

- Returns `1` when the walk is running normally. It returns `0` when the walk is paused or stopped
  ([[#PAUSE]], [[#STOP]], or `%walkactive(0)`), when a mapper walk waits in a room marked *Pause when speedwalking*
  ([[%roompause]]), or when it waits at a maze (see [[#WALK]]).
- `%walkactive(1)` resumes a walk, including one that is waiting in a Pause room or at a maze. [[#STEP]] does the same.
- `onWalkPause` is raised when a walk stops at a Pause room and `onWalkResume` when it goes on.

## Examples

```
#IF (!%walkactive()) {#SHOW The walk is waiting}
```
Reports a paused walk.

```
#CALL %walkactive(1)
```
Lets a walk that waited in a Pause room carry on.

## Differences from cMUD

- Waiting in a Pause room or at a maze counts as paused, and `%walkactive(1)` resumes it.
