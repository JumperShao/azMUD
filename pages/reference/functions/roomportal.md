---
summary: Returns or sets a room's non-standard exit, one that is used by typing a command such as "enter portal".
syntax:
  - "%roomportal(room, exit-name)"
  - "%roomportal(room, exit-name, destination [, zone])"
categories: [Rooms, Exits, Automapper]
related: ["%roomlink", "%portal", "%portalenabled", "#PORTAL"]
---

Most exits are directions. A non-standard exit is one you use with a command of its own: `enter portal`, `climb
tree`, `say open sesame`. The map stores it as an exit with that command, and speedwalks send the command when they
use it. `%roomportal` reads and creates these exits one room at a time. (For portals that work from anywhere, such as
recall, see [[%portal]] and [[#PORTAL]].)

## Parameters

| Parameter | Description |
|---|---|
| `room` | The room the exit is in: its number (a key or a vNum, see [[%roommode]]), its short name or name, or a `:location`. Leave it empty for the current room. |
| `exit-name` | The exit's command, exactly as you type it. |
| `destination` | Optional. The room the exit leads to: its number, short name or name. Without it the function only reads. |
| `zone` | Optional. The zone to look for the destination in, by name or number. Without it the current zone is searched first. |

## Details

- Reading returns the exit name and the destination as a list: `home|1234`. When the room has no exit of that name the result
  is an empty string.
- Setting creates the exit, or points an existing one at the new destination, and returns the same list. The link is one
  way.
- When the destination cannot be found, nothing changes and the result is an empty string.
- Setting changes the map, so Edit map must be on. Reading works at any time.
- The destination number follows [[%roommode]].

## Examples

```
#CALL %roomportal(, "home", "recall")
```
Gives the current room an exit `home` that leads to the room whose short name is `recall`.

```
#SHOW %roomportal(, "home")
```
Shows `home|1234`, where 1234 is that room's number.

```
#CALL %roomportal(1, "example", 3, "Town")
```
Points the `example` exit of room 1 at room 3 of the zone `Town`.

## Differences from cMUD

- None.
