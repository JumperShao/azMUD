---
summary: Returns the standard deviation of a database column, multiplied by 100.
syntax:
  - "%stdev(column [, view])"
categories: [Database, Records, Math]
related: ["%average", "%sum", "%dbmax", "%dbmin", "%count"]
---

`%stdev` measures how spread out the numbers in one column of a database view are. It belongs with [[%average]] and
[[%sum]].

## Parameters

| Parameter | Description |
|---|---|
| `column` | The name of the column. |
| `view` | Optional. A string list: the name of the view, then, optionally, the name of the database (`Weapons|eq`). Without it, the current database and view are used. |

## Details

- Returns the sample standard deviation (dividing by the number of values minus one) times 100, rounded to a whole number. A
  result of `153` means 1.53.
- Rows whose value is not a number are ignored. With fewer than two numbers the result is `0`.
- Divide by 100 to get the plain value: `%stdev(Hit, Weapons) / 100`.

## Examples

```
#SHOW %stdev(Hit, Weapons)
```
Shows the standard deviation of the `Hit` column of the `Weapons` view, times 100.

## Differences from cMUD

- None. Like `%average`, the result is multiplied by 100, as in cMUD.
