---
summary: Returns or sets a room's description.
syntax:
  - "%roomdesc([room [, text]])"
categories: [Rooms, Automapper]
related: ["%roomname", "%roomid", "%roomnote", "%roomcom"]
---

`%roomdesc` reads the description the map keeps for a room, or replaces it.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room: its number, short name or name, or a `:location`. Empty means the current room. |
| `text` | Optional. The new description. Without it, the description is only read. |

## Details

- Without `text`, returns the description, or an empty string when there is none or there is no such room.
- With `text`, sets it and returns the text you gave.
- Setting the description changes the map, so Edit map has to be on.

## Examples

```
#SHOW %roomdesc()
```
Shows the current room's description.

```
#CALL %roomdesc(%roomkey(), %clip())
```
Sets the current room's description to the text on the clipboard.
