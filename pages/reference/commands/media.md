---
summary: "Controls the sound that is playing, to pause, resume or stop it."
syntax:
  - "#MEDIA command"
categories: [Sounds and programs]
related: ["#PLAY", "#BEEP"]
---

`#MEDIA` controls the sounds and music that are playing, usually ones started with [[#PLAY]] or by the MUD.

## Parameters

| Parameter | Description |
|---|---|
| `command` | What to do with the sound. |

The commands that azMUD acts on:

| Command | Effect |
|---|---|
| `pause` | Pauses everything that is playing. |
| `play` or `resume` | Carries on from where it was paused. |
| `stop`, `close` or `off` | Stops all sounds and music. |
| `rewind` | Starts what is playing again from the beginning. |

## Differences from cMUD

- cMUD also takes `back`, `eject`, `next`, `prev` and `step`, for CD and video devices; files have no tracks or frames, so azMUD ignores them.
