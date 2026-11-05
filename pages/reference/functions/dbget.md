---
summary: Returns a whole record of a database.
syntax:
  - "%dbget([record [, format]])"
categories: [Database, Records]
related: ["%db", "%dbkeys", "%dbvalues", "%dbitems", "#DBGET", "#DBPUT", "#SHOWDB"]
---

`%dbget` returns a record of an open database, with all its keys and values. You can store it in a variable, show it
with [[#SHOWDB]], or copy it into another record with [[#DBPUT]].

## Parameters

| Parameter | Description |
|---|---|
| `record` | Optional. The record number, followed by the database's two-letter code if more than one database is open (`20eq`). Without it, the current record. |
| `format` | Optional. cMUD uses it to ask for formatted instead of raw values. azMUD accepts it and ignores it. |

## Details

- Returns the record. If there is no such record, it returns an empty value.

## Examples

```
#SHOWDB %dbget(20eq)
```
Shows record 20 of the `eq` database.

```
#DBPUT 20eq %dbget(21eq)
```
Copies record 21 into record 20.
