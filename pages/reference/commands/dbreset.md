---
summary: "Clears a #FIND or #QUERY, so the view shows all its records again."
syntax:
  - "#DBRESET [view]"
categories: [Database]
related: ["#FIND", "#QUERY", "#VIEW", "#DBFIRST"]
---

`#FIND` and `#QUERY` narrow a view to the records that match. `#DBRESET` removes that narrowing.

## Parameters

| Parameter | Description |
|---|---|
| `view` | Optional. The view to reset. Left out, the current view of the current database. |

## Details

- When the reset view is the current view, the first record becomes current.

## Examples

```
#QUERY {&Level > 20}
#DBRESET
```
Narrows the view to records above level 20, and then brings back all records.
