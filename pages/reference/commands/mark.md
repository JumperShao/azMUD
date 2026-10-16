---
summary: "Starts recording a path of moves."
syntax:
  - "#MARK"
categories: [Paths, Speedwalking]
related: ["#MAP", "#BACKUP", "#RETRACE", "#SLOW", "#RUN"]
---

`#MARK` clears the recorded path and starts recording. From then on, directions added with [[#MAP]] are added to the path, where
repeats merge (`n` `n` `n` becomes `3n`).

Use [[#RETRACE]] to walk the recorded path back, and [[#BACKUP]] to step back one move.

## Examples

```
#MARK
```
Starts a new path.
