---
summary: Returns the speedwalk path from the current room to another room, without walking it.
syntax:
  - "%walk(room [, zone])"
categories: [Automapper, Speedwalking, Paths]
related: ["#WALK", "#RUN", "%pathfrom", "%roomcost", "%walkmode"]
---

`%walk` works out the cheapest route from the room the mapper has you in to another room and gives you the path as a
speedwalk string, such as `.2n3e`. Nothing is sent to the MUD. Use it when you want the path in a script, to look at it,
change it or send it your own way. [[#WALK]] is the command that follows the path for you.

## Parameters

| Parameter | Description |
|---|---|
| `room` | The room to go to: its number (a key or a vNum, see [[%roommode]]), its short name or name, or a `:location`. |
| `zone` | Optional. The zone to look for the room in, by name or number: only rooms of that zone are found. `-1` means the current zone only, and `0` looks in the current zone first and then the others. Without it the current zone is searched first, as with `0`. With a zone, a room number is read as a vNum. |

## Details

- Returns the path as a speedwalk string that starts with your speedwalk character (`.` unless you changed it), for
  example `.2n3e`. Exits with a command of their own, such as `enter portal`, appear in parentheses:
  `.2n(enter portal)e`. When door commands are saved in paths (a map preference), they appear in parentheses too.
- When you are already in the room, the result is the speedwalk character alone.
- Returns an empty string when there is no path, the room or zone is not found, no map is open, or the mapper does not
  know where you are.
- The route follows the same rules as [[#WALK]]: room costs ([[%roomcost]]) count, and a path goes through a Do Not Enter room
  or a maze only when there is no other way.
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

```
#FORALL %pathexpand(%walk(temple)) {#SHOW %i}
```
Shows the moves of the path one per line, using [[%pathexpand]].
