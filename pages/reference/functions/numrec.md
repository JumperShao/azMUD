---
summary: Returns the number of records in a database view.
syntax:
  - "%numrec([view])"
categories: [Database, Records]
related: ["%query", "%find", "%viewrec", "%dbget"]
---

`%numrec` counts the records in a database view, that is, the records that pass the view's filter.

## Parameters

| Parameter | Description |
|---|---|
| `view` | Optional. The view and database to count, as a list `view|database`. Without it, the current view and database are used. |

## Details

- Returns the number of records in the view, 0 when it is empty.

## Examples

```
#SHOW %numrec()
```
Shows how many records the current view holds.
