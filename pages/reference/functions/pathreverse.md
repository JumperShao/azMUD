---
summary: Returns the speedwalk path that undoes a path, walking it backwards.
syntax:
  - "%pathreverse(path)"
categories: [Paths, Speedwalking]
related: ["%pathexpand", "%pathcompress", "%reversedir", "%pathfrom"]
---

`%pathreverse` takes a speedwalk path and returns the way back: the steps in the opposite order, each direction turned
into its opposite.

## Parameters

| Parameter | Description |
|---|---|
| `path` | The speedwalk path. A leading `.` is ignored. |

## Details

- Returns the reversed path as a string. Counts stay with their direction.
- The opposite of each direction comes from your direction settings, so `n` becomes `s` and `e` becomes `w`.
- A command in parentheses is kept as it is and is not reversed, only moved.

## Examples

```
#SHOW %pathreverse("3ens")
```
Shows `ns3w`.

```
#SHOW %pathreverse("2s2wn")
```
Shows `s2e2n`.
