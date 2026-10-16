---
summary: Returns all the values of a database column as a list.
syntax:
  - "%dblist(column [, view])"
categories: [Database, Lists]
related: ["%count", "%dups", "%dbmax", "%dbmin", "%sum", "%average"]
---

`%dblist` collects the values in a column of a record database into a string list.

## Parameters

| Parameter | Description |
|---|---|
| `column` | The name of the column. |
| `view` | Optional. The view to use, or `View\|Database` to name the database too (by its two-letter code). A view can be given by the start of its name. Without it, the current view of the current database is used. |

## Details

- Returns the list, in record order. Empty values are left out and duplicates are kept. Use [[%dups]] to remove the
  duplicates.
- A view with no records, or a column with no values, gives an empty list.

## Examples

```
#SHOW %dups(%dblist(Race))
```
Shows each race in the current view once.
