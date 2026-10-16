---
summary: Returns the average of a column of a database, times 100.
syntax:
  - "%average(column [, view])"
categories: [Database]
related: ["%count", "%stdev", "%sum", "%dbmax", "%dbmin", "%dblist"]
---

`%average` works out the mean of the numbers in one column of a record database, over the records of a view.

## Parameters

| Parameter | Description |
|---|---|
| `column` | The name of the column. |
| `view` | Optional. The view to use, or `View\|Database` to name the database as well (its two-letter code). Without it, the current view of the current database is used. |

## Details

- Returns the average multiplied by 100 and rounded to a whole number, so an average of 12.5 is returned as 1250. This
  keeps the result an integer; divide by 100 to get the real average.
- Values that are empty or not numbers are left out.
- Returns 0 when the column has no numbers.

## Examples

```
#SHOW %average(Hit,Weapons)
```
Shows the average of the `Hit` column over the `Weapons` view, times 100.

```
#VAR avg %eval(%average(Hit) / 100)
```
Gets the real average of the `Hit` column in the current view.
