---
summary: "Defines and opens an SQL database connection (SQLite)."
syntax:
  - "#SQLDB"
  - "#SQLDB filename"
  - "#SQLDB name dbname protocol server port user password"
categories: [SQL, Database]
related: ["#SQLCLOSE", "%sql", "%sqldb"]
---

`#SQLDB` creates a connection to an SQL database and opens it. You then query it with [[%sql]], which returns rows you
can step through. In azMUD the database is a SQLite file.

## Parameters

| Parameter | Description |
|---|---|
| `filename` | The one-argument form. A SQLite file in your data folder. The connection is named after the file without its extension, and `.db` is added to a name without one. A file that does not exist is created. |
| `name` | The full form: a unique name for the connection. |
| `dbname` | The database: the file name for SQLite. |
| `protocol` | The driver. Missing or `sqlite`, `sqlite3` or `sqlite-3` mean SQLite. Other protocols are refused (see below). |
| `server`, `port`, `user`, `password` | For remote databases. They are stored but SQLite does not use them. |

## Details

- With no arguments, `#SQLDB` lists the connections with their file, protocol and whether each is open.
- Database files must be in the data folder. A path outside it is an error, and queries cannot attach other files.
- A query is made with `%sql(name, "SELECT ...")`. The result has `Eof()`, `Next`, `Item("field")`, `Edit`, `Post` and
  `List`.

## Examples

```
#SQLDB sessions.db
```
Opens (or creates) `sessions.db` as the connection `sessions`.

```
#SQLDB mydb mydata.db sqlite
```
The full form, with a name of your own.

```
#SQLDB
```
Lists the connections.

## Differences from cMUD

- Only SQLite works. cMUD Pro could also connect to MySQL, PostgreSQL, MS SQL, Firebird, Oracle and other databases, and
  to ADO sources; azMUD reports that those protocols are not supported and does not open them.
