---
summary: "Adds a new record to a database view and makes it the current record."
syntax:
  - "#NEW view values"
categories: [Database]
related: ["#DBPUT", "#DBGET", "#FIND", "#VIEW", "#LOOPVIEW"]
---

`#NEW` creates a record in a database. The values fill the record's fields.

## Parameters

| Parameter | Description |
|---|---|
| `view` | The view whose database gets the record. Add `\|` and a database name to name the database. An empty string means the current view and database. |
| `values` | The field values, in any of these forms: a database variable holding fields; pairs of a field name and a value; `Name=Value` arguments; or one list `{Name1=Value1\|Name2=Value2}`. |

## Details

- The new record becomes the current record.
- If the view is not found, a warning is shown and the record is made in the database without the view's defaults.

## Examples

```
#NEW Weapon @Item
```
Adds a record to `Weapon` from the fields of the variable `Item`.

```
#NEW "" %rec
```
Adds a copy of the current record to the current view.

```
#NEW Potion Name=Blue Spell=Heal
```
Adds a record with two fields set.

```
#NEW Potion {Name=Blue|Spell=Heal}
```
The same, as one list.
