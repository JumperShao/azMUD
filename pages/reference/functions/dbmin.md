---
summary: Returns the smallest value of a database column, and moves to that record.
syntax:
  - "%dbmin(column [, view])"
categories: [Database]
related: ["%dbmax", "%count", "%average", "%dblist", "%rec", "%sum"]
---

`%dbmin` finds the record with the smallest value in one column of a record database and returns that value. The record it found
becomes the current record, so you can read its other keys at once.

## Parameters

| Parameter | Description |
|---|---|
| `column` | The name of the column. |
| `view` | Optional. The view to use, or `View\|Database` to name the database too (by its two-letter code). A view can be given by the start of its name. Without it, the current view of the current database is used. |

## Details

- Returns the smallest value. Numbers are compared as numbers, so 9 is smaller than 10.
- Records with an empty value in the column are skipped.
- Sets the current record (`%rec`) to the record that holds the value. If two records tie, the first one wins.
- Returns an empty value when no record has a value in the column.

## Examples

```
#SHOW %dbmin(Level) &Name
```
Shows the smallest level, and the name from the same record.
