---
summary: "Saves the path you are recording, or a path you give, under a name you can run later."
syntax:
  - "#PATH"
  - "#PATH name"
  - "#PATH name path"
categories: [Paths, Speedwalking]
related: ["#MARK", "#BACKUP", "#RETRACE", "#UNPATH", "#SLOW", "#RUN", "#PATHHIGH", "#RENAME"]
---

A path is a speedwalk stored under a name: `.3n2e` means "three steps north, then two east". Once stored as `forest`,
typing `.forest` walks it. `#PATH` stores a path. It is the usual end of a recording: start with [[#MARK]], walk to where
you are going, then save the route with `#PATH name`.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The name to store the path under. It is run by typing `.name` (and in reverse with `..name`, see [[#RETRACE]]). Names are not case sensitive. A path with that name is replaced. |
| `path` | Optional. The path to store, instead of the recorded one. A leading `.` is dropped. |

## Details

- With no arguments, `#PATH` shows the path being recorded (`Current path: .3n2e`), or says that none is being
  recorded.
- With only a name, the recorded path is stored under it (an empty path when nothing is being recorded). The
  recording itself goes on until you start another with [[#MARK]].
- The path is stored in the current class.
- A path is a string of directions, each with an optional count in front: `3n2ws`. Any command can be put in
  parentheses and is sent where it stands: `.3n2w(unlock door;open door)s`.
- Directions follow your direction settings, so a path can use `u`, `d` and the directions you have defined with
  [[#DIRECTION]].
- A stored path runs by name with the speedwalk character (`.magic`), and with [[#SLOW]], [[#RUN]] and [[#RETRACE]].
  [[#PATHHIGH]] shows it on the map.
- Remove a path with [[#UNPATH]].

## Examples

```
#MARK
```
Starts recording. Walk the route, then:

```
#PATH magic
```
Stores what you walked as the path `magic`. Typing `.magic` walks it again.

```
#PATH forest .3n2e
```
Stores a path you typed yourself.

```
#PATH goshop {.3n2ws}
```
The same with braces, which also lets the path hold spaces and semicolons.

