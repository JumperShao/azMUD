---
summary: "Closes an SQL database connection opened with #SQLDB."
syntax:
  - "#SQLCLOSE name"
categories: [SQL, Database]
related: ["#SQLDB", "%sql", "%sqldb"]
---

`#SQLCLOSE` closes a connection that [[#SQLDB]] opened, releasing its file.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The name of the connection, as given to (or made from the file name by) [[#SQLDB]]. |

## Details

- If no connection has that name, a warning is shown.
- The connection object's own `Close` method does the same.

## Examples

```
#SQLCLOSE sessions
```
Closes the connection called `sessions`.

## Differences from cMUD

None.
