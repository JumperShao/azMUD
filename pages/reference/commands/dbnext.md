---
summary: "Moves to the next record in the current view."
syntax:
  - "#DBNEXT"
categories: [Database]
related: ["#DBFIRST", "#DBPREV", "#DBGET", "%rec"]
---

`#DBNEXT` makes the next record of the current view the current record. Past the last record, `%rec` is empty.

## Examples

```
#DBFIRST;#WHILE (!%null(%rec)) {#SHOW &Name;#DBNEXT}
```
Walks through all records of the view.
