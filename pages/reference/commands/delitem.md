---
summary: "Deletes an item from a string list variable."
syntax:
  - "#DELITEM listname item"
categories: [Lists, Removing settings]
related: ["#ADDITEM", "#DELNITEM", "%delitem"]
---

`#DELITEM` removes an item from a string list variable, the opposite of [[#ADDITEM]].

## Parameters

| Parameter | Description |
|---|---|
| `listname` | The list variable, without the `@`. |
| `item` | The item to remove. Case is ignored. |

## Details

- Every copy of the item is removed. To remove only the first, use [[%delitem]].
- If the item is not in the list, nothing changes.
- `listname` can also be a local variable: `#DELITEM $list item`.

## Examples

```
#DELITEM Friends Zugg
```
Removes `Zugg` from the list `Friends`.
