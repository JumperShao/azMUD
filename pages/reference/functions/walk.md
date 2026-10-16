---
summary: Returns the speedwalk path from the current room to another room, without walking it.
syntax:
  - "%walk(room [, zone])"
categories: [Automapper, Speedwalking, Paths]
related: ["#WALK", "#RUN", "%pathfrom", "%roomcost", "%walkmode"]
---

`%walk` works out the cheapest route from the room the mapper has you in to another room and gives you the path as a
speedwalk string, such as `sw`. Nothing is sent to the MUD. Use it when you want the path in a script, to look at it,
change it or send it your own way. [[#WALK]] is the command that follows the path for you.

## Parameters

| Parameter | Description |
|---|---|
| `room` | The room to go to: its number (a key or a vNum, see [[%roommode]]), its short name or name, or a `:location`. |
| `zone` | Optional. The zone to look for the room in, by name or number. Without it the current zone is searched first. `-1` searches the current zone only. |

## Details

- Returns the path as a speedwalk string, for example `sw`. Exits with a command of their own, such as `enter portal`,
  appear in it as that command.
- Returns an empty string when there is no path, the room is not found, or the mapper does not know where you are.
- The route follows the same rules as [[#WALK]]: room costs ([[%roomcost]]) count, Do Not Enter rooms are avoided
  unless they are the destination, and mazes are avoided when there is another way.
- Use [[%pathfrom]] to start from a room other than the current one.

## Examples

```
#SHOW %walk(temple)
```
Shows the path to the room whose short name is `temple`.

```
#SHOW %walk(1234, "Grand City of Aylor")
```
Shows the path to room 1234 of that zone.

```
#SHOW %walk(:Home)
```
Shows the path to the room the `Home` marker points to.

## Differences from cMUD

- None.
