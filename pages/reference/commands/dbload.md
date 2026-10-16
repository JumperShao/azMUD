---
summary: "Opens a database file and makes it the current database."
syntax:
  - "#DBLOAD database-name"
categories: [Database]
related: ["#DBCLOSE", "#DBSAVE", "#NEW", "#VIEW", "#QUERY"]
---

`#DBLOAD` opens a database so that the other `#DB` commands can use it. A database already open is not read again; it
just becomes current.

## Parameters

| Parameter | Description |
|---|---|
| `database-name` | The file name, with or without `.db`. The file must be in the data directory. |

## Details

- A short name finds the first database file that starts with it: `#DBLOAD eq` opens `equip.db` if that is the only
  match.
- Databases are named by the first two characters of the file name, and records are written with them: `8eq`.
- If the file does not exist, a new empty database is made and is written when it is saved.
- Open databases are saved automatically a few minutes after a change, and by [[#DBSAVE]] and [[#DBCLOSE]].

## Examples

```
#DBLOAD eq
```
Opens `eq.db` (or the first `eq...` database) and makes it current.
