---
summary: "Plays a sound file, or stops the sounds started with #PLAY."
syntax:
  - "#PLAY filename"
  - "#PLAY off"
categories: [Sounds and programs]
related: ["#BEEP", "#MEDIA"]
---

`#PLAY` plays an audio file. It does not wait for the sound to finish, and several files can play at once.

## Parameters

| Parameter | Description |
|---|---|
| `filename` | The file to play. A full path is used as given. A short name is looked for in azMUD's sounds folder and in your profile's folder. |
| `off` | Stops every sound started by `#PLAY`. |

## Details

- If the file cannot be found, a message says so and nothing plays.
- Sound can be muted from azMUD's sound settings, in which case `#PLAY` is silent.
- Which formats play depends on the sound player of your system.

## Examples

```
#PLAY start.wav
```
Plays `start.wav` from the sounds folder.

```
#TRIGGER {hits you} {#PLAY @sound}
```
Plays whatever file name `@sound` holds when something hits you.

```
#PLAY off
```
Stops all sounds started with `#PLAY`.

## Differences from cMUD

- Audio CDs (`#PLAY D:`) and MCI devices are not available.
