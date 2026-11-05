---
summary: Creates a named SQL database connection, or returns one that exists.
syntax:
  - "%sqldb(name)"
  - "%sqldb(name, database [, protocol, server, port, username, password])"
categories: [Database, Records]
related: ["%sql", "#SQLDB", "#SQLCLOSE"]
---

`%sqldb` creates a connection to a database and returns it as an object. It does not open the connection. Use it when you
want control over opening and closing, transactions or read-only access. For the common case of one file,
[[#SQLDB]] defines and opens it in one step.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The name of the connection. Pass it to [[%sql]], or keep the returned object. With no other argument, the function returns the connection of that name. |
| `database` | The database file. A name without an extension gets `.db`. |
| `protocol` | Optional. `sqlite3` (the default) or `sqlite`. |
| `server`, `port`, `username`, `password` | Optional. Kept on the object but not used by SQLite. |

## Details

- With only a name, returns the existing connection, or an empty value and a warning when there is none.
- With a database it creates the connection, replacing (and closing) one of the same name.
- Only SQLite is supported. Other protocols give an error when you open the connection. Database files must be inside
  azMUD's data directory.
- `%sqldb` does not open the file, and the file is created when the connection is opened.

**Properties:** `Filename`, `Database`, `Server`, `Port`, `Username`, `Password`, `LoginPrompt`, `ConnectionString`, `ReadOnly`,
`Connected` (read it, or set it to `1` or `0` to open or close) and `InTransaction`.

**Methods:** `Open`, `Close`, `StartTransaction`, `Commit`, `Rollback` and `Execute(sql)`, which runs a statement that
returns no rows (`INSERT`, `UPDATE`, `CREATE TABLE`).

## Examples

```
db = %sqldb("MyDB", "mydata")
#CALL @db.Open
#CALL @db.Execute("CREATE TABLE IF NOT EXISTS kills (mob TEXT, n INTEGER)")
row = %sql(MyDB, "SELECT * FROM kills")
```
Creates `mydata.db`, opens it, makes a table and queries it.

## Differences from cMUD

- cMUD needed CMUDPro for any database other than SQLite. azMUD supports SQLite only.
