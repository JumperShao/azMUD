---
summary: "Removes a room type from the map."
syntax:
  - "#UNROOMKIND type"
categories: [Automapper, Removing settings]
related: ["#ROOMKIND", "%roomkinds", "%roomkindname", "%roomkindnum", "%roomtype"]
---

Removes one of the map's room types (the list in Edit › Room Types). Every room that had the type becomes type 0, the
default.

## Parameters

| Parameter | Description |
|---|---|
| `type` | The type to remove, by number or by name. |

## Details

- Type 0 cannot be removed. Asking for an unknown type, or 0, gives a warning.
- It changes the map, so Edit map must be on.

## Examples

```
#UNROOMKIND shop
```
Removes the type `shop`; its rooms become type 0.

## Differences from cMUD

- `#UNROOMKIND` is azMUD's own, the counterpart of [[#ROOMKIND]].
