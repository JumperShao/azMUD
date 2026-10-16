---
summary: Returns the nth key of a record.
syntax:
  - "%dbkey(record, n)"
categories: [Database, Records]
related: ["%dbkeys", "%dbvalues", "%item", "%iskey", "%numkeys", "%db"]
---

`%dbkey` gives the name of a record's nth key. [[%item]] gives the matching value.

## Parameters

| Parameter | Description |
|---|---|
| `record` | The record: a variable that holds one, or a literal record. |
| `n` | The position of the key. The first key is 1. |

## Details

- Returns the key, or an empty string when `n` is below 1 or past the last key.
- Keys are in the order they were added.

## Examples

```
#SHOW %dbkey("Name=Zugg|Race=Dwarf",1)
```
Shows `Name`.

```
#LOOP %numkeys(@rec) {#SHOW %dbkey(@rec,%i) = %item(@rec,%i)}
```
Shows every key and value of a record.
