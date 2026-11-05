---
summary: "Finds records in a database view, or, with no arguments, finds your room on the map."
syntax:
  - "#FIND text [view|database [column [suppress]]]"
  - "#FIND"
categories: [Database, Automapper]
related: ["#QUERY", "#VIEW", "#LOOPVIEW", "#LOOK", "%find"]
---

`#FIND` has two uses. With text, it searches the records of a database. With no arguments, it asks the mapper to work
out which room you are in.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to look for. A record matches when the column contains the text. If the column holds numbers, the text must be a number and match exactly. |
| `view\|database` | Optional. The view to search, and after a `\|` the database it belongs to. Without it, the current view and database. |
| `column` | Optional. A column name, or its number counting from 1. Without it, the first column. |
| `suppress` | Optional. A non-zero value stops the matching records being listed. |

## Details

- The matching records are listed in the output window, or `No matching records.` is shown. The first match becomes the
  current record.
- Use [[#LOOPVIEW]] afterwards to go through the records that were found, or [[%find]] to get them as a list.
- With no arguments, azMUD sends the MUD's look command and compares the room that comes back with the map: first by
  room number (vnum), then by a name and description that only one room has, then by a name that only one room has. The
  room it finds becomes the current room. This needs a map; without one, a warning says so.

## Examples

```
#FIND blue Potions
```
Lists the records of the `Potions` view whose first column contains `blue`.

```
#FIND blue Potions Name 1
```
The same search on the `Name` column, without listing the results.

```
#FIND
```
Finds your room on the map.
