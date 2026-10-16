---
summary: "Sends the next step of a slow walk, or sets a new path to walk step by step, and resumes a mapper walk that is waiting."
syntax:
  - "#STEP [path]"
categories: [Speedwalking, Automapper]
related: ["#SLOW", "#STOP", "#PAUSE", "#OK", "#WALK", "%walkactive", "%walkconfirm"]
---

`#STEP` moves a walk on by one step. A slow walk (see [[#SLOW]]) sends one move at a time and waits for the MUD to
confirm it; `#STEP` is how you tell it to continue after you stopped it, or after a trigger found that the move did not
work. It also resumes a mapper walk that has paused.

## Parameters

| Parameter | Description |
|---|---|
| `path` | Optional. A path to walk step by step. The first step is sent now and the rest is kept as the current path, so further `#STEP` commands send the following steps. |

## Details

- With no `path`, `#STEP` first looks for a mapper walk (see [[#WALK]]) that is waiting. A walk paused in a room marked
  *Pause when speedwalking*, or waiting at a maze, goes on to its destination from the room you are in now, and
  `onWalkResume` is raised. `%walkactive(1)` does the same.
- Otherwise it sends the next step of the slow walk. After [[#STOP]] the step that was not confirmed is sent again.

## Examples

```
#STEP
```
Sends the next step of the slow walk, or continues a walk paused in a Pause room.

```
#STEP n2es
```
Sets `n2es` as the path and sends its first step (`n`). Each later `#STEP` sends the next one.

```
#TRIGGER {^The door is closed} {#STOP;open door;#STEP}
```
When a step fails because of a door, stops the walk, opens the door and sends the same step again.

## Differences from cMUD

- `#STEP` also resumes a mapper walk that is paused in a Pause room or waiting at a maze.
