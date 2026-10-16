---
summary: Returns or sets the contents of a room, a list of database records.
syntax:
  - "%roomcontents([room [, list]])"
categories: [Rooms, Automapper, Database]
related: ["%roomdesc", "%roomcom", "%numrec", "%query"]
---

A room's contents are a list of database records, such as the objects and creatures you have recorded there.
`%roomcontents` reads or replaces that list.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room: its number, short name or name, or a `:location`. Empty means the current room. |
| `list` | Optional. The new contents: a list of record references separated by `|`. Without it, the contents are only read. |

## Details

- A record reference is a record number followed by the code of its database. `1eq|3mo` is record 1 of the `eq`
  database and record 3 of the `mo` database.
- Without `list`, returns the contents, or an empty string when there are none or there is no such room.
- With `list`, sets them and returns the list you gave.
- Setting the contents changes the map, so Edit map has to be on.

## Examples

```
#SHOW %roomcontents()
```
Shows the contents of the current room.

```
#CALL %roomcontents(, "1eq|3mo")
```
Sets the current room's contents to those two records.
