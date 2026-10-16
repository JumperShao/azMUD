---
summary: "Selects, changes or creates a view of the record database, or redisplays the current view."
syntax:
  - "#VIEW name [sort [columns [pivot [filter]]]]"
  - "#VIEW [suppress]"
categories: [Database]
related: ["#QUERY", "#FIND", "#LOOPVIEW", "#DBLOAD"]
---

A view shows the records of a database sorted a certain way, with some columns and optionally a filter. `#VIEW` makes a view
the current one, creating or changing it as you describe it, or shows the current one again.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The view's name. A name that does not exist creates a view. To look in another open database, write `name\|database`. |
| `sort` | Optional. A list of columns to sort by. A `-` in front of a column reverses its order. A score formula can be given, as `%literal(&Hit+&Dam)`, best first. A lone `-` removes all sorting. |
| `columns` | Optional. A list of the columns to show. An empty list shows all of them. |
| `pivot` | Optional. A non-zero value turns the pivot display on. |
| `filter` | Optional. A formula; only records for which it is true are in the view. The view called All always shows every record. |

Without a name, the current view is sorted and filtered again and shown. A number there (`#VIEW 1`) does the same but shows nothing when it is not zero.

## Examples

```
#VIEW Weapons {-Hit|Name}
```
Sorts the Weapons view by Hit, highest first, then by Name.

```
#VIEW NewView {Name} {Name|Hit|Dam|Damage}
```
Creates a view with those four columns, sorted by Name.

```
#VIEW Weapons %literal(&Hit+&Dam)
```
Sorts by the sum of Hit and Dam.

```
#VIEW
```
Shows the current view.
