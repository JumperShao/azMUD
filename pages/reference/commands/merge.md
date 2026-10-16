---
summary: "Merges the rooms stacked on top of the current room into it."
syntax:
  - "#MERGE"
categories: [Automapper]
related: ["#MAKEROOM", "#MOVE", "#LOOK"]
---

Sometimes two rooms end up at the same place on the map, one on top of the other. `#MERGE` joins the rooms stacked at the
current room's position into the current room, so the room keeps one set of exits.

Like every change to the map, it needs Edit map to be on.

## Examples

```
#MERGE
```
Merges the rooms stacked on the current room.
