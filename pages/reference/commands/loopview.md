---
summary: "Runs commands for each record of a database view."
syntax:
  - "#LOOPVIEW [view[|database]] {commands}"
categories: [Loops, Database]
related: ["#FIND", "#VIEW", "#QUERY", "#FORALL", "%rec"]
---

`#LOOPVIEW` goes through the records of a view. For each one, that record is the current record, so its fields can be read
with `&Field`.

## Parameters

| Parameter | Description |
|---|---|
| `view` | Optional. The view to go through. Add `\|` and a database name to use a view of another database. Without it, the current view. |
| `commands` | The commands to run for each record. |

## Details

- The records come in the order of the view, and only those the view lets through.
- `%i` holds the record's reference, such as `8eq`.
- The current record that you had before the loop is not restored afterwards.

## Examples

```
#LOOPVIEW {#SHOW &Name}
```
Shows the `Name` of every record in the current view.

```
#LOOPVIEW Weapons {#SHOW &Name,&Hit,&Dam}
```
Shows three fields of each record in the `Weapons` view.
