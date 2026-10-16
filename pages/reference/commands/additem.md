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
| `item` | The item to add. |

## Details

- An item that is already in the list is not added a second time. To allow duplicates, use [[%additem]].
- If the list is kept sorted with [[#SORT]], the item goes in its sorted place. Otherwise it goes at the end.

## Examples

```
#ADDITEM Friends Zugg
```
Adds `Zugg` to the list `Friends`.

```
#ADDITEM Friends Zugg;#SHOW @Friends
```
Shows `Zugg`: the second `#ADDITEM` of the same name would change nothing.
