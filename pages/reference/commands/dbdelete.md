---
summary: "Deletes a record from a database."
syntax:
  - "#DBDELETE record"
categories: [Database]
related: ["#DBGET", "#DBPUT", "#DBLOAD"]
---

## Parameters

| Parameter | Description |
|---|---|
| `record` | The record's number, with the two-letter database name after it if it is not in the current database: `20`, `8eq`. |

## Details

- A record that does not exist is an error. If the deleted record was the current one, there is no current record.
- Changes are saved by [[#DBSAVE]] or [[#DBCLOSE]], and automatically a few minutes after a change.

## Examples

```
#DBDELETE 20
```
Deletes record 20 of the current database.

```
#DBDELETE 8eq
```
Deletes record 8 of the `eq` database.
