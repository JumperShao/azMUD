---
summary: Turns a speedwalk path into a list of single moves.
syntax:
  - "%pathexpand(path)"
categories: [Paths, Speedwalking]
related: ["%pathcompress", "%pathreverse", "%pathfrom", "%walk", "#PATH"]
---

`%pathexpand` takes a speedwalk path such as `3nwe` and returns every move on its own. Use it to look at the moves of a
path or to send them one at a time.

## Parameters

| Parameter | Description |
|---|---|
| `path` | The path to expand. Leading `.` characters are ignored, so the result of [[%walk]] can be passed as it is. |

## Details

- Returns a list of moves separated by `|`.
- A speedwalk is directions with an optional count in front (`3n`, up to 999), and commands in parentheses
  (`(open door)`, with `;` between several). A count in front of parentheses repeats the commands: `2(knock)` is
  `knock|knock`. Spaces between the moves are ignored. Each direction becomes its command, so a direction defined
  with a long command gives that.
- Outside parentheses, `;` separates parts. A part that is not a speedwalk (it holds anything other than directions,
  counts and parentheses) is kept whole as one move, so `open door` stays `open door`.
- Empty parts are dropped. An empty path gives an empty list.

## Examples

```
#SHOW %pathexpand("3nwe;open door;n")
```
Shows `n|n|n|w|e|open door|n`.

```
#SHOW %pathexpand("2s(open gate;enter)")
```
Shows `s|s|open gate|enter`.

```
#FORALL %pathexpand(%walk(temple)) {#SAY step %i}
```
Says every move of the path to the room `temple`.
