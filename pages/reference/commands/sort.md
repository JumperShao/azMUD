---
summary: "Sorts a string list variable, and keeps it sorted."
syntax:
  - "#SORT listname [flag]"
categories: [Lists, Variables]
related: ["#ADDITEM", "#DELITEM", "%ismember"]
---

`#SORT` puts the items of a list variable in alphabetical order and marks the variable as sorted. From then on,
[[#ADDITEM]] inserts new items in their place, so the list stays in order.

## Parameters

| Parameter | Description |
|---|---|
| `listname` | The list variable, written without `@`. |
| `flag` | Optional. `0` stops the list being kept sorted: its order stays as it is, and new items are added at the end. Missing or non-zero sorts. |

## Details

- Upper and lower case are treated alike when sorting.
- A sorted list makes [[%ismember]] much faster on large lists.

## Examples

```
List = {Zugg|Darker|Chiara}
#SORT List
```
`List` is now `Chiara|Darker|Zugg`.

```
#ADDITEM List Fang
```
`List` is now `Chiara|Darker|Fang|Zugg`.

```
#SORT List 0
#ADDITEM List ABC
```
The list is no longer kept sorted, so `ABC` goes at the end: `Chiara|Darker|Fang|Zugg|ABC`.

## Differences from cMUD

None. `#SORT` was added in cMUD.
