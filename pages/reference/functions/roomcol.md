---
summary: Returns or sets the colour of a room on the map.
syntax:
  - "%roomcol([room [, color]])"
categories: [Rooms, Automapper, Colour]
related: ["%rgb", "%colorname", "%hexcolor", "%roomtype", "%roomkindcolor"]
---

`%roomcol` reads the colour a room is drawn with on the map, or gives it a new one. A room without a colour of its own
uses the colour of its room type.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room: its number, short name or name, or a `:location`. Empty means the current room. |
| `color` | Optional. The new colour: a name such as `red` or `blue`, `#RRGGBB` or `$RRGGBB` in hexadecimal (`$FF0000` is all red), or a colour number such as [[%rgb]] or [[%colorname]] returns. `none` removes the room's own colour. Without it, the colour is only read. |

## Details

- Without `color`, returns the room's colour as a number (a Windows colour value, as [[%rgb]] makes). 536870911 means the
  room has no colour of its own. Returns an empty string when there is no such room.
- With `color`, sets it and returns the value you gave. A colour that cannot be understood changes nothing.
- Setting a colour changes the map, so Edit map has to be on.

## Examples

```
#CALL %roomcol(,blue)
```
Colours the current room blue.

```
#CALL %roomcol(1234, "#FF8000")
```
Colours room 1234 orange.

```
#CALL %roomcol(1, %colorname(#FF0000))
```
Colours room 1 red with a colour number.
