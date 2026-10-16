---
summary: "Walks a path one step at a time, waiting for each step to be confirmed."
syntax:
  - "#SLOW path"
categories: [Speedwalking, Paths]
related: ["#OK", "#STEP", "#STOP", "#PAUSE", "#WALK", "#PATH", "%walkconfirm"]
---

A normal speedwalk sends all its steps at once, which can go wrong when something stops you part-way (a closed door, a
monster). A slow walk sends one step, waits until it is confirmed by [[#OK]], and then sends the next.

## Parameters

| Parameter | Description |
|---|---|
| `path` | A speedwalk (`n2es`) or the name of a stored path (see [[#PATH]]). A leading speedwalk character (`.n2es`) is allowed. |

## Details

- The first step is sent at once. Each [[#OK]] confirms the pending step, and the next goes out. Without a map that is
  at once. With a map loaded, it goes out when the MUD's prompt arrives (`#OK 1` sends it at once).
- A new `#SLOW` replaces the slow walk in progress.
- [[#STOP]] aborts the walk without confirming the step. [[#STEP]] resumes and repeats that step.
- [[#PAUSE]] confirms the step and stops. [[#STEP]] resumes with the next one.
- When the last step has been confirmed, `onWalkEnd` is raised.
- Triggers on the MUD's replies are how steps get confirmed. See [[#OK]] for examples.

## Examples

```
#SLOW .n2es
```
Walks north, east twice, then south, one step at a time.

```
#TRIGGER {^The door is closed} {#STOP;open door;#STEP}
```
If a door blocks the way, stop, open it and repeat the step.

