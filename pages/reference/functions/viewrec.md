---
summary: Returns one record of a database view, counting from 0.
syntax:
  - "%viewrec(n [, view [, format]])"
categories: [Database, Records]
related: ["%numrec", "%db", "%find", "%query", "%dbget"]
---

A database view is a list of records, possibly filtered and sorted. `%viewrec` picks one of them by position, which is how a
script goes through a view one record at a time.

## Parameters

| Parameter | Description |
|---|---|
| `n` | The position of the record in the view. The first record is 0, and the last is `%numrec` minus 1. |
| `view` | Optional. A string list: the view's name, then, optionally, the database's name (`Potions|eq`). Without it, the current database and view are used. |
| `format` | Optional. cMUD uses it to return formatted values. azMUD accepts it and ignores it. |

## Details

- Returns the record, a database variable. Read a field with `.Name`: `%viewrec(0).Name`.
- Returns an empty value when `n` is below 0 or past the end of the view.
- The records come in the view's own order, after its filter and sort.

## Examples

```
#SHOW %viewrec(0).Name
```
Shows the `Name` of the first record of the current view.

```
#LOOP %numrec {#SHOW %viewrec(%i - 1).Name}
```
Shows the name of every record in the current view.

```
#SHOW %viewrec(1, Potions).Name
```
Shows the name of the second record of the `Potions` view.

## Differences from cMUD

- The `format` argument has no effect. Fields are always returned as stored.
