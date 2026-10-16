---
summary: Runs an SQL query on a database and returns a query object positioned on the first row.
syntax:
  - "%sql(database, query)"
categories: [Database, Records]
related: ["%sqldb", "#SQLDB", "#SQLCLOSE", "%db", "#LOOPDB"]
---

`%sql` sends an SQL statement to a database you opened with [[#SQLDB]] or [[%sqldb]], and returns the result as a
*query object*. You read the fields of the current row from it, step through the rows, and (for a simple `SELECT` on one
table) change, add and delete rows.

## Parameters

| Parameter | Description |
|---|---|
| `database` | The name of the database, as given to `#SQLDB` or `%sqldb`, or the object that `%sqldb` returned. |
| `query` | The SQL text, for example `SELECT * FROM chardb ORDER BY Level`. |

## Details

- The database must be open. When it is not, the script stops with an error. `#SQLDB` opens its database, while
  `%sqldb` does not, so call `Open` on its object first.
- The query runs at once and the object sits on the first row. Keep it in a variable: `row = %sql(MyDB, "SELECT ...")`.
- An error in the SQL text stops the script with a message that includes SQLite's own.

**Properties** (read them with `@row.Name`):

| Property | Meaning |
|---|---|
| `Text` | The SQL text. |
| `RecordCount` | The number of rows. |
| `FieldCount` | The number of columns. |
| `Position` | The current row, counting from 1. Assign a number to move to that row. |
| `Item(field)` | The value of a column, by its name or by its position counted from 0. Assigning to it changes the field. |
| `List` | The whole row as a database variable, such as `Title=Zugg\|Level=10`. |
| `Data` | The current row as raw JSON text. |
| `Filter`, `Filtered` | A filter expression for the rows, and `1` to apply it. |
| `Eof`, `Bof` | `1` when you moved past the last row, or before the first row. `Eof` is also `1` after `Last`. `Bof` is `1` after `First`. |

**Methods** (call them with `#CALL @row.Next`): `First`, `Last`, `Next`, `Prior`, `Moveby(n)`, `Edit`, `Post`, `Cancel`,
`Insert`, `Delete` and `Refresh`.

- Changing a field outside Edit mode edits the row and saves it at once. For several changes call `Edit`, set the
  fields, then `Post`. After `Insert`, set the fields, then `Post`.
- Rows can be changed, added and deleted only for a plain `SELECT` from a single table. Other queries are read-only.
- `Refresh` runs the query again.

## Examples

```
#SQLDB sessions
row = %sql(sessions, "SELECT Title, Level FROM chardb ORDER BY Level")
#SHOW @row.RecordCount
#SHOW @row.Item("Title")
```
Opens `sessions.db` in the data directory, queries it, and shows the number of rows and the first title.

```
#WHILE (!@row.Eof) {#SHOW @row.Item("Title");#CALL @row.Next}
```
Shows the title of every row. Without `Next` the loop never ends.

```
row.Item("Level") = 11
```
Changes the Level of the current row and saves it.

## Differences from cMUD

- Only SQLite databases are supported (see [[%sqldb]]).
- `Eof` becomes `1` once you step past the last row, so the loop above works. cMUD's help is vague about this.
