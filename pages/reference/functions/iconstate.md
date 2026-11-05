---
summary: Returns or sets the colour state of the application icon.
syntax:
  - "%iconstate([state])"
categories: [Windows, Misc]
related: ["%window"]
---

The application icon can show a coloured mark, so a script can signal something (a tell, a fight, a lost
connection) while azMUD is in the background.

## Parameters

| Parameter | Description |
|---|---|
| `state` | Optional. The new state: 1 normal, 2 green, 3 red, 4 yellow, 5 connecting. Without it, the state is only read. |

## Details

- Returns the current state, after the change if you gave one. The state starts at 1.
- The coloured mark shows for states 2, 3 and 4.

## Examples

```
#TRIGGER {tells you} {#CALL %iconstate(3)}
```
Marks the icon red when somebody tells you something.

```
#CALL %iconstate(1)
```
Puts the icon back to normal.
