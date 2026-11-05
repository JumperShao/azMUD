---
summary: "Confirms the step of a slow walk, so the next step can be sent."
syntax:
  - "#OK [now]"
categories: [Speedwalking, Automapper]
related: ["#SLOW", "#STEP", "#STOP", "#PAUSE", "#WALK", "%walkconfirm"]
---

In a slow walk ([[#SLOW]], or [[#WALK]] with the walk mode set to Slow) azMUD sends one step and waits for you to say
that it worked. `#OK` says so. Put it in triggers that recognise the MUD's reply to a successful move.

## Parameters

| Parameter | Description |
|---|---|
| `now` | Optional. `1` sends the next step straight away and also resumes a walk that was paused or stopped. Missing or `0` confirms the step and lets the next one go as described below. |

## Details

- When a map is loaded, the next step is sent when the MUD's prompt arrives after the confirmation. Without a map it is
  sent at once. `#OK 1` never waits for the prompt.
- If no slow walk is waiting for a confirmation, `#OK` does nothing.
- If the walk was paused with [[#PAUSE]] or stopped with [[#STOP]], a plain `#OK` confirms the step but does not
  continue. Use `#STEP`, or `#OK 1`.
- `%walkconfirm` tells a script whether the last step has been confirmed.

## Examples

```
#TRIGGER {^Exits} {#OK}
```
Every room description ends with an exits line, so seeing it confirms the move.

```
#TRIGGER {^It is pitch black} {#OK}
```
A dark room shows no exits, but the step worked all the same.

## Differences from cMUD

None.
