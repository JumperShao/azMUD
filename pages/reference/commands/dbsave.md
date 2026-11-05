---
summary: "Saves the open databases, or saves the current one under a new name."
syntax:
  - "#DBSAVE [filename]"
categories: [Database]
related: ["#DBLOAD", "#DBCLOSE"]
---

## Parameters

| Parameter | Description |
|---|---|
| `filename` | Optional. The new file name for the current database. `.db` is added if you give no extension. The file must be inside the data directory. |

## Details

- Without a name, every open database is saved to its own file.
- With a name, the current database is written to that file, and that becomes its name. The new two-letter database
  name is the first two letters of it.
- An existing file that is not an azMUD database is never overwritten.
- Databases are also saved automatically a few minutes after a change.

## Examples

```
#DBSAVE neweq
```
Saves the current database as `neweq.db`; it is now called `ne`.

```
#DBSAVE
```
Saves all open databases.
