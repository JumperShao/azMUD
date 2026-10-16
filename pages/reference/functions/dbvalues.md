---
summary: Returns the values of a record as a list.
syntax:
  - "%dbvalues(record)"
categories: [Database, Records, Lists]
related: ["%dbkeys", "%dbitems", "%item", "%numkeys", "%db"]
---

`%dbvalues` lists the values of a record, without the keys.

## Parameters

| Parameter | Description |
|---|---|
| `record` | The record: a variable that holds one, or a literal record. |

## Details

- Returns the values as a string list, in the order the keys were added. An empty record gives an empty list.

## Examples

```
#SHOW %dbvalues("Name=Zugg|Race=Dwarf|Level=10")
```
Shows `Zugg|Dwarf|10`.
