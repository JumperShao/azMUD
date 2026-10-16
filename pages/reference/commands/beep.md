---
summary: "Sounds the bell."
syntax:
  - "#BEEP [value]"
categories: [Sounds and programs]
related: ["#PLAY", "#ALARM"]
---

`#BEEP` plays aMUD's beep sound.

## Parameters

| Parameter | Description |
|---|---|
| `value` | Optional. Accepted for compatibility and ignored. |

## Details

- The command does not wait, so two `#BEEP`s in a row sound as one. To space them, use an alarm.

## Examples

```
#BEEP
```
Plays the beep.

```
#BEEP;#ALARM {+.5} {#BEEP}
```
Beeps, and again half a second later.

## Differences from cMUD

- cMUD's number picks a Windows event sound. aMUD always plays its own beep, whatever the number.
