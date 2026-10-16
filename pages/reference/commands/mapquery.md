---
summary: "Finds map rooms with an SQL WHERE condition and lists them."
syntax:
  - "#MAPQUERY where-clause"
categories: [Automapper, SQL]
related: ["%mapquery", "#FIND", "#LOCATION", "#WALK"]
---

`#MAPQUERY` searches all the rooms of the map with a condition written as the WHERE part of an SQL query, and lists the
rooms that match, each as `number: name`. [[%mapquery]] returns the same rooms as a list, for use in scripts.

## Parameters

| Parameter | Description |
|---|---|
| `where-clause` | The condition. Put it in braces. |

## Details

- The columns you can test are `Name`, `Desc`, `ZoneID`, `ObjID` (the room number), `IDName` (the short name), `Notes` and
  the room's properties by name.
- `Name` must be written in square brackets, because it is a reserved word in SQL: `[Name]`.
- Text is in single quotes, and `%` and `_` are the wildcards of `LIKE`. They are passed to the search as they are.
- `AND`, `OR`, `NOT`, brackets and the comparison operators work.
- If the condition cannot be understood, a warning says so.

## Examples

```
#MAPQUERY {[Name] LIKE '%street%'}
```
Lists the rooms whose name contains `street`.

```
#MAPQUERY {[Name] LIKE 'The West%' AND ZoneID = 1}
```
Lists rooms of zone 1 whose name starts with `The West`.
