---
summary: Returns the keys and values of a record as one list.
syntax:
  - "%dbitems(record)"
categories: [Database, Records, Lists]
related: ["%dbkeys", "%dbvalues", "%dbkey", "%db", "%expanddb", "%numkeys"]
---

`%dbitems` flattens a record into a string list in which each key is followed by its value.

## Parameters

| Parameter | Description |
|---|---|
| `record` | The record: a variable that holds one, or a literal record. |

## Details

- Returns the list `key|value|key|value|...`, in the order the keys were added.
- An empty record gives an empty list.

## Examples

```
#ADDKEY rec Name Zugg
#ADDKEY rec Race Dwarf
#ADDKEY rec Level 10
#SHOW %dbitems(@rec)
```
Shows `Name|Zugg|Race|Dwarf|Level|10`.
