---
summary: "Shows a list or table variable with one item per line, including nested lists."
syntax:
  - "#SHOWTABLE value"
categories: [Display, Lists]
related: ["#SHOWDB", "#SHOWARR", "#ADDKEY"]
---

`#SHOWTABLE` prints a string list or a table (a variable of named fields) in an indented layout, one item per line, with
nested lists written as arrays. It is the quickest way to look at a complex variable.

## Parameters

| Parameter | Description |
|---|---|
| `value` | The list or table to show, usually a variable written with `@`. |

## Details

- The output looks like JSON: braces around fields, `"name": value` lines, and `[ ... ]` for lists.

## Examples

```
#ADDKEY dbvar Attr {20|15|6}
#SHOWTABLE @dbvar
```
Shows the field `Attr` with its three values.

## Differences from cMUD

None. `#SHOWTABLE` was added in cMUD 3.
