---
summary: "Walks to a room like #WALK, but sends the route in the MUD's own speedwalk command."
syntax:
  - "#RUN room [zone]"
  - "#RUN path"
categories: [Automapper, Speedwalking]
related: ["#WALK", "#SLOW", "#PATH", "%walkmode"]
---

Many MUDs have a command that walks several steps at once, such as `run 3en`. `#RUN` uses it: it finds the path as
[[#WALK]] does, but sends it as that command, so a long route is a handful of lines instead of one line per step.

## Parameters

| Parameter | Description |
|---|---|
| `room` | The room to walk to, as for [[#WALK]]: a number, a short name, a name or a `:location`. |
| `zone` | Optional. The zone to look for the room in. |
| `path` | Instead of a room: a speedwalk (`2n3s6e`, a leading `.` is allowed) or the name of a stored path. The text is taken as a room when a map is loaded and it names a room on it, and as a path otherwise. |

## Details

- The run command is set in Map Preferences › Speedwalking, in the mapper configuration wizard, or in Preferences ›
  Scripting › General Scripting › Speedwalk run command. With `run` set, `#RUN temple` sends `run 3en`.
- `%1` in the run command marks where the path goes: `#%1` sends `#3en`. Without `%1`, the path follows a space.
- Two or more directions in a row go as one command. Doors, portals and other commands on the route are sent between them
  as themselves.
- Without a run command, `#RUN` is the same as [[#WALK]] (for a path, a plain speedwalk with a line per step).
- The mapper follows every step as it does for `#WALK`. A maze on the way stops the run, and `#RUN` goes on once you are
  out.
- In Slow walk mode, `#RUN` walks as a Safe walk when a run command is set, because the MUD walks the whole run at once.
- `#WALK` and speedwalks such as `.2n3e` never use the run command.

## Examples

```
#RUN temple
```
Walks to the room `temple` using the run command.

```
#RUN 2n3s6e
```
Sends the path `2n3s6e` with the run command.

## Differences from cMUD

- `#RUN` is azMUD's own.
