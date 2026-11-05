---
summary: Returns the value of a key in a record.
syntax:
  - "%db(record, key)"
  - "%db(, key)"
categories: [Database, Records]
related: ["%dbget", "%dbkeys", "%dbvalues", "%dbitems", "%addkey", "%delkey", "%iskey", "%rec"]
---

`%db` looks up one key in a record: a database variable of `key=value` pairs, or a record of a database that is open.
It is the function form of `@record.key`, and the one to use when the key itself is in a variable.

## Parameters

| Parameter | Description |
|---|---|
| `record` | The record. It can be a variable that holds a record (`@MyChar`), a literal record in quotes, an object, or the number of a record of the open database such as `20eq` (the number, then the database's two-letter code). Leave it empty, `%db(,Name)`, for the current record. |
| `key` | The key (the column name) to look up. Keys are not case sensitive. |

## Details

- Returns the value of the key, or an empty string when the record has no such key.
- For the current record, these are the same: `%db(%rec,Name)`, `%rec.Name`, `&Name`.
- `@VarName.@FieldName` does not work. Use `%db(@VarName,@FieldName)` when the key is held in a variable. A local
  variable does work after the dot: `@MyChar.$key`.
- When `record` is an object (such as a row from [[%sql]]), `%db` reads its property of that name.

## Examples

```
#ADDKEY MyChar Name Zugg
#SHOW %db(@MyChar,Name)
```
Shows `Zugg`.

```
#SHOW %db("Name=Zugg|Level=10",Level)
```
Shows `10`.

```
#SHOW %db(,Name)
```
Shows the `Name` of the current database record.

## Differences from cMUD

- cMUD takes a third argument that chooses between raw and formatted values. azMUD accepts it, and ignores it.
