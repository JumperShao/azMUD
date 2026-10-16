---
summary: Returns the rooms that match a database-style condition.
syntax:
  - "%mapquery(condition)"
categories: [Automapper]
related: ["%mapfilter", "%mapvnum", "%roomname", "%numrooms"]
---

`%mapquery` searches the whole map. You describe the rooms you want in the `WHERE` part of an SQL query, and it
returns their numbers.

## Parameters

| Parameter | Description |
|---|---|
| `condition` | The condition, in SQL form: `[Name] LIKE '%road%' AND ZoneID = 12`. |

## Details

- Returns a string list of room numbers, `3|45|56|67`. An empty list means no room matches. It also returns an empty
  list when no map is open.
- A column name with spaces goes in square brackets. Text goes in single quotes, and `''` inside the text is one quote.
- Columns: `Name`, `Desc`, `ZoneID`, `ObjID` (the room number), `IDName` (the short name), `Notes`, and the room's other
  properties by name.
- Operators: `=`, `<>`, `<`, `>`, `<=`, `>=`, `LIKE` (`%` matches any text, `_` one character), `NOT`, `AND`, `OR`
  and brackets.
- The `%` in `LIKE '%road%'` is the wildcard and is not read as a function.
- A condition that cannot be read gives a warning and an empty list.
- Spaces in the argument may be lost unless it is quoted, so quote the whole condition.

## Examples

```
#SHOW %mapquery("[Name] LIKE '%road%'")
```
Shows the numbers of the rooms with `road` in their name, such as `3|45|56|67`.

```
#FORALL %mapquery("ZoneID = 12") {#SHOW %roomname(%i)}
```
Shows the name of each room in zone 12.

```
#SHOW %mapquery(%concat("ZoneID = ", %zonenum, " AND Name = 'The West Road'"))
```
Builds the condition from the current zone.
