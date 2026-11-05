---
summary: "Adds an item to the right-click menu of the output window, or runs a menu command."
syntax:
  - "#MENU [id|number] caption {commands} [class [submenu-class]]"
  - "#MENU command"
categories: [User interface, Settings]
related: ["#UNMENU", "#CMD", "#CLASS", "#BUTTON", "#KEY"]
---

A speed menu item is an entry in the menu that opens when you right-click in the output window. Its commands run when
you pick it. `#MENU` with several arguments defines one. With one argument, it runs a menu command as if you had chosen it.

With no arguments, `#MENU` lists the items you have defined.

## Parameters (defining an item)

| Parameter | Description |
|---|---|
| `id` or `number` | Optional. A name for the item, or a position among the class's items. Without it, the item goes at the end. |
| `caption` | The text of the item. A caption of `-` makes a separator line. |
| `commands` | The commands to run when the item is picked. |
| `class` | Optional. The class to put the item in. |
| `submenu-class` | Optional. The name of a menu class whose items become a submenu of this item. |

## Details

- Captions and commands are expanded when the menu is shown or an item is used, not when you define it. `%selword`, the
  word under the mouse or selected, is therefore the word you pointed at.
- Redefining an item with the same caption (or id) replaces it. Remove one with [[#UNMENU]] by caption, number or id.
- To make a submenu, put its items in a class made with `#CLASS name {menu}`, then give that class's name as the
  last argument of the parent item.
- With one argument, the command runs a user interface command by its name, the same as [[#CMD]]. A name with `|` in it,
  starting with `Mapper`, chooses an item in the mapper window's menus: `#MENU {Mapper|File|Map Creation Mode}`. An unknown
  command gives a warning.

## Examples

```
#MENU Kill {kill %selword}
```
Adds `Kill` to the right-click menu; it kills the word you selected.

```
#CLASS MySubMenu {menu}
#MENU "Eat bread" {eat bread}
#MENU "Drink water" {drink water}
#CLASS 0
#MENU "Eat or drink" {} "" "MySubMenu"
```
Makes a menu item `Eat or drink` that opens a submenu of two items.

```
#MENU {Mapper|File|Map Creation Mode}
```
Chooses an item in the mapper window's menus.

## Differences from cMUD

- `#MENU {File|Exit}` runs the item of azMUD's menu bar at that path (case, spaces and `...` ignored); when there is no such item, the last caption is tried as a [[#CMD]] name. azMUD's menus differ from cMUD's, so some zMUD/cMUD paths still do nothing.
