---
summary: "Moves to the previous record in the current view."
syntax:
  - "#DBPREV"
categories: [Database]
related: ["#DBFIRST", "#DBNEXT", "#DBGET", "%rec"]
---

`#DBPREV` makes the previous record of the current view the current record. Before the first record, `%rec` is empty.

## Examples

```
#DBPREV
```
Goes back one record.
