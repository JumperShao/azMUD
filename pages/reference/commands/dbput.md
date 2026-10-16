---
summary: "Writes field values into an existing record."
syntax:
  - "#DBPUT [record] value-list"
categories: [Database]
related: ["#NEW", "#DBGET", "#DBDELETE", "#ADDKEY", "%dbget", "%rec"]
---

`#DBPUT` changes the fields of a record that already exists. Fields you do not mention keep their values. Use [[#NEW]]
to make a new record.

## Parameters

| Parameter | Description |
|---|---|
| `record` | Optional. The record number, with the two-letter database name for another database (`20eq`). Without it, the current record is changed. |
| `value-list` | The new values: a record variable (`@NewItem`, `%rec`, `%dbget(21eq)`), pairs of field name and value, or a list `{Name=Zugg\|Class=Warrior}`. |

## Details

- If the record does not exist, or there is no current record, an error is shown.
- A field set to an empty value is removed from the record.

## Examples

```
#DBPUT 20eq @NewItem
```
Copies the fields of the variable `NewItem` into record 20 of `eq`.

```
#DBPUT 20 Name Zugg Class Warrior
```
Sets two fields of record 20.

```
#DBPUT 20 {Name=Zugg|Class=Warrior}
```
The same, written as a list.
