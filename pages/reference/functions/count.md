---
summary: Returns how many records of a database have a value in a column.
syntax:
  - "%count(column [, view])"
categories: [Database]
related: ["%average", "%sum", "%dblist", "%numrec", "%dbmax", "%dbmin"]
---

`%count` counts the values in one column of a record database that are not empty, over the records of a view.

## Parameters

| Parameter | Description |
|---|---|
| `column` | The name of the column. |
| `view` | Optional. The view to use, or `View\|Database` to name the database too (by its two-letter code). A view can be given by the start of its name. Without it, the current view of the current database is used. |

## Details

- Returns the number of records whose value in the column is not empty.
- Returns 0 when the column is empty or the view has no records.
- Duplicates count: three records with `orc` in the column count as three.
- [[%numrec]] counts the records of a view whatever they hold.

## Examples

```
#SHOW %count(Hit,Weapons)
```
Shows how many records in the `Weapons` view have a value in `Hit`.
