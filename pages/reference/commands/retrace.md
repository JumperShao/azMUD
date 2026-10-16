---
summary: "Walks a path backwards."
syntax:
  - "#RETRACE [pathname]"
categories: [Paths, Speedwalking]
related: ["#PATH", "#MARK", "#BACKUP", "#SLOW", "#WALK"]
---

`#RETRACE` sends the steps of a path in reverse order, each reversed, to take you back the way you came. Use it with a
path you stored, or with the path you are recording.

## Parameters

| Parameter | Description |
|---|---|
| `pathname` | Optional. A stored path, or a speedwalk. Without it, the path being recorded since [[#MARK]] is used. |

## Details

- `.2s2wn` is walked as `.s2e2n`.
- Reversing only gives the way back where every step has an opposite, which is true in ordinary rooms and not through
  portals or one-way exits. For a route that can be walked both ways, [[#WALK]] with a room is safer.
- The shortcut `..pathname` (two speedwalk characters) does the same.
- With no path being recorded and no name, nothing is sent.

## Examples

```
#RETRACE magic
```
If the path `magic` is `.2s2wn`, this sends `s`, `2e`, `2n`.

```
#MARK
```
Start recording, walk somewhere, then:

```
#RETRACE
```
Walks back to where you started.

## Differences from cMUD

None. cMUD's introduction to paths calls this command `#REVERSE`, which does not exist; the command is `#RETRACE` (or
`#RE`).
