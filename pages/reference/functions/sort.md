---
summary: Returns a string list sorted in alphabetical order, ascending or descending.
syntax:
  - "%sort(list [, descending])"
categories: [Lists]
related: ["#SORT", "%dups", "%countlist", "%item", "%numitems"]
---

`%sort` sorts the items of a string list (items separated by `|`) and returns the new list. The original is not
changed. To keep a list variable sorted, use [[#SORT]] instead.

## Parameters

| Parameter | Description |
|---|---|
| `list` | The string list to sort, such as `{b|a|c}` or the value of a variable. |
| `descending` | Optional. `0` or missing sorts from A to Z. Any other value sorts from Z to A. |

## Details

- The sort is alphabetical by text, not numeric: `9` comes after `45` and `008` before `123`. The items `10|9|100` sort to
  `10|100|9`.
- The case of letters is ignored when comparing: `ab` comes before `ABC` and `ABC` before `def`. Items that differ only in
  case keep the order they had in the list when sorting ascending.
- Spaces count as characters, and sort before letters and digits: `ab cd` comes before `abc`.
- The result is a string list. An empty list gives an empty list.

## Examples

```
#SHOW %sort({123|ab|45|008|789|ABC|ab cd|def|9})
```
Shows `008|123|45|789|9|ab|ab cd|ABC|def`.

```
#SHOW %sort({123|ab|45|008|789|ABC|ab cd|def|9}, 1)
```
Shows `def|ABC|ab cd|ab|9|789|45|123|008`.

```
#VAR names {Zugg|bob|Alice}
#SHOW %sort(@names)
```
Shows `Alice|bob|Zugg`.

## Differences from cMUD

- None. cMUD's release notes mention numeric sorting options, but the `%sort` help describes none, and azMUD sorts by
  text only.
