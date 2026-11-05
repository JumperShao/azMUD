---
summary: "Creates or moves a named location marker on the map, and lists the markers."
syntax:
  - "#LOCATION [name [room] [color]]"
  - "#LOCATION room"
categories: [Automapper]
related: ["#UNLOC", "#WITHLOC", "#TRACK", "#WALK", "%roomname"]
---

A location marker is a name for a room that scripts can use. You can walk to it with `#WALK :name`, and room functions
accept `:name` wherever they take a room. Markers are saved with the session.

The location you name also becomes the current location that the `%room...` functions and the map commands work on.

## Parameters

| Parameter | Description |
|---|---|
| `name` | Optional. The marker's name. Without any arguments, the markers are listed with their rooms. |
| `room` | Optional. The room to put the marker on, by number or as `:othermarker`. If it is not a number, azMUD takes it as the colour instead. Without it, a new marker starts in the room you are in. |
| `color` | Optional. The colour of the marker on the map. |

## Details

- `#LOCATION 123`, with just a room number that is not the name of a marker, moves the current location to room 123.
- A room that is not on the map is refused with a warning.
- Remove a marker with [[#UNLOC]].

## Examples

```
#LOC Dog 123 red
```
Puts a red marker called `Dog` on room 123.

```
#LOC Dog 456
```
Moves `Dog` to room 456.

```
#LOC Dog
#SHOW %roomname()
```
Makes `Dog` the current location, then shows the name of its room.

```
#WALK :Dog
```
Walks to the marker.
