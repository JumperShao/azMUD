---
summary: "Takes the last step off the path you are recording and walks back one step."
syntax:
  - "#BACKUP"
categories: [Paths, Speedwalking]
related: ["#MARK", "#RETRACE", "#PATH", "#DIRECTION"]
---

While a path is being recorded (started with [[#MARK]]), `#BACKUP` removes the last step from it. If you went north by
mistake, `#BACKUP` forgets that step and sends the opposite move.

## Details

- It does nothing when no path is being recorded.
- The move that goes back is the first command of the reverse direction defined with [[#DIRECTION]] for the step.
  If the step has no reverse direction, the step is only removed from the path and nothing is sent.
- The move that goes back is not recorded.

## Examples

```
#MARK
n
e
#BACKUP
```
Records `n` and `e`, then removes `e` from the path and sends `w`.
