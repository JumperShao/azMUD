---
summary: "Closes a database, saving it first unless told not to."
syntax:
  - "#DBCLOSE [database-name [nosave]]"
categories: [Database]
related: ["#DBLOAD", "#DBSAVE", "#DBGET", "#DBOFFLINE"]
---

`#DBCLOSE` saves a database to its file and removes it from memory.

## Parameters

| Parameter | Description |
|---|---|
| `database-name` | Optional. The database to close: its name, or the two letters its records use (`eq`). Left out, the current database is closed. |
| `nosave` | Optional. If it is not zero, the database is closed without saving. |

## Details

- A database is named by the first two characters of its file name. `20eq` is record 20 of the database whose name starts with `eq`.
- A warning is shown if the database is not open. If you close the current database, another open one becomes current.

## Examples

```
#DBCLOSE eq
```
Saves and closes the `eq` database.

```
#DBCLOSE eq 1
```
Closes it and drops the changes made since the last save.
