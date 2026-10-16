---
summary: Returns the records of a database view that match an expression.
syntax:
  - "%query(expression [, view])"
categories: [Database, Records]
related: ["%find", "%numrec", "%viewrec", "%dbget"]
---

`%query` tests every record of a database view against an expression and returns the ones for which it is true. Fields
are written with `&` and the field name.

## Parameters

| Parameter | Description |
|---|---|
| `expression` | The test, written with the fields of a record as `&Field`, for example `(&Hit>2)&&(&Dam>2)`. |
| `view` | Optional. The view and database to search, as `view|database`. Without it, the current view and database. |

## Details

- Returns a list of record references (a record number followed by the database code, such as `3eq`), separated by `|`.
  Returns an empty list when no record matches.
- Only the records the view shows are tested.

## Examples

```
#SHOW %query(((&Hit>2)&&(&Dam>2)), Weapons)
```
Shows the records of the `Weapons` view that hit and damage more than 2.
