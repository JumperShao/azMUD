---
summary: Adds up the values of a database column, or the numbers of a list.
syntax:
  - "%sum(column [, view])"
  - "%sum(list)"
categories: [Database, Records, Math, Lists]
related: ["%average", "%stdev", "%count", "%dbmax", "%dbmin"]
---

`%sum` totals numbers. With a database open it adds up one column of a view. Given a string list, it adds up the
items.

## Parameters

| Parameter | Description |
|---|---|
| `column` | The name of a database column. |
| `view` | Optional. A string list: the name of the view, then, optionally, the name of the database (`Weapons|eq`). Without it, the current database and view are used. |
| `list` | A string list of numbers, such as `{1|2|3}` or the value of a list variable. |

## Details

- With a database open, a single argument that is a plain name (no `|`, not a number) is read as a column, and two
  arguments are always column and view. Anything else is read as a list.
- Items and values that are not numbers count as 0.
- The result is the exact sum. Unlike [[%average]] and [[%stdev]] it is not multiplied by 100.

## Examples

```
#SHOW %sum(Hit, Weapons)
```
Adds up the `Hit` column of the `Weapons` view.

```
#SHOW %sum({1|2|3})
```
Shows `6`.

```
#SHOW %sum(@damage)
```
Adds up the numbers of the list variable `damage`.

## Differences from cMUD

- Summing a plain list works whether or not a database is open.
