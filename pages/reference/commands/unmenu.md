---
summary: "Deletes a speed menu item."
syntax:
  - "#UNMENU menu [class]"
categories: [Removing settings, User interface]
related: ["#MENU"]
---

`#UNMENU` removes an item from the right-click speed menu.

## Parameters

| Parameter | Description |
|---|---|
| `menu` | The item's caption, its id, or its position (counting from 1). |
| `class` | Optional. Only an item in this class is removed. |

## Details

- A warning says so when no item matches.

## Examples

```
#UNMENU Kill
```
Removes the menu item `Kill`.
