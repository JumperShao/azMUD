---
summary: Returns the keys of a record as a list.
syntax:
  - "%dbkeys(record)"
categories: [Database, Records, Lists]
related: ["%dbvalues", "%dbitems", "%dbkey", "%numkeys", "%iskey"]
---

`%dbkeys` lists the keys of a record.

## Parameters

| Parameter | Description |
|---|---|
| `record` | The record: a variable that holds one, or a literal record. |

## Details

- Returns the keys as a string list, in the order they were added. An empty record gives an empty list.

## Examples

```
#SHOW %dbkeys("Name=Zugg|Race=Dwarf|Level=10")
```
Shows `Name|Race|Level`.

```
#FORALL %dbkeys(@rec) {#SHOW %i: %db(@rec,%i)}
```
Shows every key of a record with its value.
