---
summary: Returns the speedwalk mode, fast, safe or slow, and can change it.
syntax:
  - "%walkmode([mode])"
categories: [Speedwalking, Automapper]
related: ["#WALK", "#RUN", "#STEP", "%walkactive", "%walkconfirm"]
---

The walk mode sets how [[#WALK]] sends its moves. You also choose it in Map Preferences › Speedwalking.

## Parameters

| Parameter | Description |
|---|---|
| `mode` | Optional. The new mode, as a name (`fast`, `safe`, `slow`) or a number. Without it the function only reads. |

The modes:

| Number | Name | Behaviour |
|---|---|---|
| 0 | fast | Sends every move at once and moves the map to the destination straight away. |
| 1 | safe | Sends the moves and follows the MUD's room output as each one is confirmed. |
| 2 | slow | Sends one move at a time and waits for confirmation before the next. |

## Details

- Returns the mode as a number, after any change you asked for.
- A number outside 0 to 2 is brought into that range.
- Without a map loaded, the mode is remembered and applies when a map is.

## Examples

```
#CALL %walkmode(slow)
#WALK temple
```
Walks to the temple one confirmed step at a time.

```
#SHOW %walkmode()
```
Shows `0`, `1` or `2`.

## Differences from cMUD

- None.
