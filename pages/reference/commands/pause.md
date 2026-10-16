---
summary: "Pauses a slow walk after confirming the last step. Resume it with #STEP."
syntax:
  - "#PAUSE"
categories: [Speedwalking, Automapper]
related: ["#STEP", "#STOP", "#OK", "#SLOW", "#WALK", "%walkactive"]
---

`#PAUSE` stops a slow walk where it is. The step just taken counts as done, so the walk can pick up again from the next
one. It is meant for triggers that notice something on the way, such as a monster, and want to deal with it before
carrying on.

## Details

- The walk waits until you run [[#STEP]]. Typing `#STEP` on its own sends the next step.
- Unlike [[#STOP]], `#PAUSE` confirms the last step, so [[#STEP]] does not repeat it.
- It affects slow walks: [[#SLOW]], and [[#WALK]] when the walk mode is Slow. A walk that the mapper paused by itself
  in a room marked *Pause when speedwalking* is continued with [[#STEP]] in the same way.
- With nothing walking, `#PAUSE` does nothing useful.

## Examples

```
#TRIGGER {A gang member is here} {#PAUSE;kill gang}
```
Stops the walk and attacks. Afterwards `#STEP` carries on.

## Differences from cMUD

- The mapper can also pause a walk in a *Pause when speedwalking* room. That pause is lifted with [[#STEP]], and raises the
  `onWalkPause` and `onWalkResume` events.
