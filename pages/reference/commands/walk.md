---
summary: "Walks to a room on the map along the shortest path, in the mapper's walk mode."
syntax:
  - "#WALK room [zone]"
categories: [Automapper, Speedwalking]
related: ["#RUN", "#SLOW", "#STEP", "#STOP", "#PAUSE", "%walkroom", "%walkmode", "%walkactive", "%destroom"]
---

`#WALK` finds the cheapest path from the room the mapper has you in to another room, and sends the moves to the MUD.
It is what double-clicking a room on the map does, and the usual way for scripts to travel: `#WALK temple`.

## Parameters

| Parameter | Description |
|---|---|
| `room` | The room to walk to: its number, its short name (the room ID set in Room Properties), its name, or a location marker as `:name` (`#WALK :Party`). |
| `zone` | Optional. The zone to look for the room in, by name or number; only that zone is searched. `-1` searches the current zone only. Without it (or with `0`), the whole map is searched and rooms in the current zone are found first. |

## Details

- The walk starts from the mapper's current room. When the room cannot be found, a warning says so. When there is no
  path to it, or the mapper does not know where you are, nothing is sent and the warning says there is no path. When you
  are already in the room, nothing happens.
- A room number is the room's number as scripts see it: its vnum, or its key when the map uses room keys.
- How the moves are sent depends on the walk mode ([[%walkmode]], or Map Preferences › Speedwalking):
    - **Fast** sends every move at once and moves the map to the destination straight away.
    - **Safe** sends the moves and follows the MUD's room output as each one is confirmed.
    - **Slow** sends one move at a time and waits for the MUD to confirm it before sending the next ([[#OK]], [[#STEP]],
      [[#PAUSE]] and [[#STOP]] control it).
- Doors on the way are opened with their link kind's door command (Edit › Link Kinds), and exits with a command of their
  own (`enter portal`) send that command.
- Paths avoid Do Not Enter rooms unless the room is the destination, and avoid maze rooms whenever there is another
  way. A walk through a maze stops there, and goes on once you are out (see [the mapper guide](../../mapper/index.md)).
- A room marked *Pause when speedwalking* on the way pauses the walk until [[#STEP]].
- `onRoomWalk` is raised for each room the walk reaches, and `onWalkEnd` when it arrives.

## Examples

```
#WALK temple
```
Walks to the room whose short name is `temple`.

```
#WALK 1234 "Grand City of Aylor"
```
Walks to room 1234 of that zone.

```
#ALIAS home {#WALK :Home}
```
An alias that walks to the location marker called `Home`.

## Differences from cMUD

- azMUD stops at mazes and in Pause rooms as described above, and raises `onWalkMaze`, `onWalkPause` and
  `onWalkResume`.
- [[#RUN]] walks the same path with the MUD's own speedwalk command (`run 3en`) when one is set.
