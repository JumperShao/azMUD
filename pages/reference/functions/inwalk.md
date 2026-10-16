---
summary: Tells whether a speedwalk is still under way.
syntax:
  - "%inwalk"
categories: [Automapper, Speedwalking]
related: ["#WALK", "#RUN", "%destroom", "%walkactive", "%lastdir"]
---

`%inwalk` is true while the mapper still has moves to send for a speedwalk. Use it to wait for a walk to finish.

## Details

- Returns 1 while a walk is going on (a slow walk, a walk with a destination, or moves still queued), otherwise 0.

## Examples

```
#IF (%inwalk) {#SHOW still walking} {#SHOW arrived}
```
Shows whether the walk has finished.
