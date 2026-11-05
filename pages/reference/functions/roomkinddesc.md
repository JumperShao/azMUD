---
summary: Returns or sets the description of one of the map's room types.
syntax:
  - "%roomkinddesc(type)"
  - "%roomkinddesc(type, text)"
categories: [Rooms, Room types]
related: ["%roomkinds", "%roomkindname", "%roomkindnum", "%roomkindcolor", "#ROOMKIND"]
---

A room type can carry a short description, shown in Edit › Room Types. `%roomkinddesc` reads or changes it.

## Parameters

| Parameter | Description |
|---|---|
| `type` | The room type, by number or by name (matched whatever its case). |
| `text` | Optional. The new description. An empty string clears it. |

## Details

- Reading returns the description, or an empty string when the type has none or the map has no such type.
- Setting returns the description as it now reads. Setting a type that does not exist changes nothing.
- Setting needs Edit map to be on. Reading works at any time.

## Examples

```
#SHOW %roomkinddesc(shop)
```
Shows the description of the `shop` type.

```
#CALL %roomkinddesc(shop, "Rooms where you can buy and sell")
```
Sets it.

## Differences from cMUD

- `%roomkinddesc` is azMUD's own. cMUD could edit the room types only in zMapper.
