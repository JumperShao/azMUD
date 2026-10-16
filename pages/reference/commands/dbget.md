---
summary: "Makes a record the current record."
syntax:
  - "#DBGET record"
categories: [Database]
related: ["#DBPUT", "#DBFIRST", "#DBNEXT", "%dbget", "%rec"]
---

`#DBGET` selects a record. It becomes the current record, available as `%rec`, with its fields as `&Name`-style
references.

## Parameters

| Parameter | Description |
|---|---|
| `record` | The record number, with the two-letter database name after it for another database: `20`, `8eq`. |

## Details

- A record that does not exist is an error.

## Examples

```
#DBGET 20
```
Makes record 20 the current record.

```
#DBGET 8eq
```
Makes record 8 of the `eq` database current.
