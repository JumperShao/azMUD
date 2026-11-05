---
summary: "Sounds the bell."
syntax:
  - "#BEEP [value]"
categories: [Sounds and programs]
related: ["#PLAY", "#ALARM"]
---

`#BEEP` plays azMUD's beep sound.

## Parameters

| Parameter | Description |
|---|---|
| `value` | Optional. A number plays that Windows event sound instead, as MessageBeep numbers them (16 critical stop, 32 question, 48 exclamation, 64 asterisk); 0 or no number plays the beep sound. |

## Details

- The command does not wait, so two `#BEEP`s in a row sound as one. To space them, use an alarm.

## Examples

```
#BEEP
```
Plays the beep.

```
#BEEP 16
```
Plays the critical stop sound.

```
#BEEP;#ALARM {+.5} {#BEEP}
```
Beeps, and again half a second later.

## Differences from cMUD

- Windows event sounds exist only on Windows; on macOS and Linux a number plays the normal beep.
