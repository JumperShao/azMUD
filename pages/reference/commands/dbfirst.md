---
summary: "Makes the first record of the current view the current record."
syntax:
  - "#DBFIRST"
categories: [Database]
related: ["#DBNEXT", "#DBPREV", "#DBGET", "#LOOPVIEW", "%rec"]
---

`#DBFIRST` moves to the first record of the current view, in the view's sort order. That record is available as `%rec`.

## Details

- If the view has no records, there is no current record.
- A database must be open (see [[#DBLOAD]]).

## Examples

```
#DBFIRST;#WHILE (!%null(%rec)) {#SHOW &Name;#DBNEXT}
```
Shows the `Name` of every record in the view.
