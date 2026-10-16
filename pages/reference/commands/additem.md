---
summary: "Adds an item to a string list variable, unless it is already in the list."
syntax:
  - "#ADDITEM listname item"
categories: [Lists, Variables]
related: ["#DELITEM", "#DELNITEM", "#SORT", "%additem", "%delitem"]
---

A string list is a variable whose value is items separated by `|`. `#ADDITEM` adds one item to it.

## Parameters

| Parameter | Description |
|---|---|
| `listname` | The list variable, without the `@`. It is created if it does not exist. |
| `item` | The item to add. Put an item with spaces in quotes: `#ADDITEM Friends "Zugg Smith"`. Only this one argument is added; more words after it are ignored. |

## Details

- An item that is already in the list is not added a second time. The comparison is case sensitive, so `zugg` is added
  next to `Zugg`. To allow duplicates, use [[%additem]].
- If the list is kept sorted with [[#SORT]], the item goes in its sorted place. Otherwise it goes at the end.
- `listname` can also be a local variable: `#ADDITEM $list item`.

## Examples

```
#ADDITEM Friends Zugg
```
Adds `Zugg` to the list `Friends`.

```
#ADDITEM Friends Zugg;#ADDITEM Friends Darker;#ADDITEM Friends Zugg;#SHOW @Friends
```
Shows `Zugg|Darker`: the second `Zugg` changes nothing.
