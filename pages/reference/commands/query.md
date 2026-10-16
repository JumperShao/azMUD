---
summary: "Filters a database view to the records that match an expression and shows them."
syntax:
  - "#QUERY (expression) [view [suppress]]"
categories: [Database]
related: ["#FIND", "#VIEW", "#DBRESET", "#LOOPVIEW", "#DBLOAD"]
---

`#QUERY` narrows a view of a record database to the records for which an expression is true, and lists them. Fields of
a record are written `&Field` in the expression.

## Parameters

| Parameter | Description |
|---|---|
| `expression` | The test, with the whole of it in parentheses. Quote it, or use braces, so that `&Field` is not expanded before the query runs. |
| `view` | Optional. The view, as `View|Database`. Without it, the current view of the current database. |
| `suppress` | Optional. A non-zero value stops the matching records being displayed. |

## Details

- The view then holds only the matches, until [[#DBRESET]] clears the filter. [[#LOOPVIEW]] and the other view commands
  see only those records.
- Without `suppress`, the matches are shown as a table. If there are none, `No matching records.` is shown.
- An empty expression is an error.

## Examples

```
#QUERY "((&Hit>2) && (&Dam > 2))" Weapons
```
Shows the records of the `Weapons` view whose `Hit` and `Dam` are both above 2.

```
#QUERY "(&Level > 10)" "" 1
#LOOPVIEW {#SAY &Name}
```
Filters the current view silently, then walks through the matches.

## Differences from cMUD

None.
