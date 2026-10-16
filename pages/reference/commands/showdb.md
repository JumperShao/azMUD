---
summary: "Shows the fields of a record, one per line."
syntax:
  - "#SHOWDB record"
categories: [Display, Records]
related: ["#SHOWTABLE", "#SHOWARR", "#LOOPDB", "#DBGET"]
---

`#SHOWDB` prints a record, a variable holding named fields, with one `Key: Value` per line.

## Parameters

| Parameter | Description |
|---|---|
| `record` | A record variable, written **with** the `@` (`@db`), or a record of a loaded database by its reference, such as `20eq`. |

## Details

- Unlike most commands, the variable is written with `@`, because the command shows the value, not the variable.
- For nested lists and records use [[#SHOWTABLE]].

## Examples

```
#SHOWDB @db
```
Shows every field of the record in `@db`.

## Differences from cMUD

None.
