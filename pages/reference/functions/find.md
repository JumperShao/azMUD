---
summary: Returns the records of a database view whose column contains some text.
syntax:
  - "%find(text [, view [, column]])"
categories: [Database]
related: ["#FIND", "%query", "%numrec", "%viewrec"]
---

`%find` searches the records of an open database. It is the function form of [[#FIND]].

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to look for. |
| `view` | Optional. A list: the view's name, then optionally the database's name (`Potions\|inv`). Without it, the current view of the current database. |
| `column` | Optional. The column to search, by name or number. Without it, the first column. |

## Details

- Returns a string list of record references: the record number with the database name attached, such as `8eq|20eq`.
- A record matches when the column contains the text, ignoring case. When `text` is a number and the column holds a
  number, they must be equal.
- Searching a view or database that is not open raises an error.

## Examples

```
#SHOW %find("blue", Potions)
```
Shows the records of the `Potions` view whose first column contains `blue`.
