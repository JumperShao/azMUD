---
summary: "Lists, selects, enables or disables classes, and sets their options."
syntax:
  - "#CLASS"
  - "#CLASS classname"
  - "#CLASS classname state"
  - "#CLASS classname {options}"
categories: [Settings]
related: ["#DELCLASS", "#UNCLASS", "#T+", "#T-", "#ALIAS", "#TRIGGER", "%class"]
---

A class is a folder that holds settings: aliases, triggers, variables and so on. Switching a class off switches off
everything in it. `#CLASS` creates classes, switches them on and off, and chooses which class new settings are saved in.

## Parameters

| Parameter | Description |
|---|---|
| `classname` | The class. A nested class is written as a path, `Tells/Darker` (or `Tells\|Darker`). A name without a path finds an existing class of that name anywhere. `0` or an empty name means no class. |
| `state` | `1` enables the class, `0` disables it. Any expression works: a true value enables. |
| `options` | A list in braces, separated by `\|`, that sets the class options below. |

## Details

- With no arguments, all classes are listed with their state and options.
- With a name only, that class becomes the **current class**: settings created without a class go into it. The class is
  created if it does not exist. `#CLASS 0` goes back to no current class.
- With a name and a state, the class is created if needed and enabled or disabled. The current class does not change.
- With a name and options, the class is created if needed and its options are replaced by the ones you list. An empty
  `{}` clears them.

Class options:

| Option | Meaning |
|---|---|
| `enable` | The class is enabled when you connect. |
| `disable` | The class is disabled when you connect. |
| `remove` | Settings inherited into this class are not loaded. azMUD keeps this option when importing and exporting, but does not act on it. |
| `hidden` | The class is not shown in the settings editor's tree, unless the editor is set to show hidden classes. |
| `menu` | The class is a menu class: its items show as a submenu of the menu item that names it, not in the normal right-click menu. |
| `setdef` | A setting created without a class by a trigger, alias or other setting in this class goes into this class, instead of the current class. |

## Examples

```
#CLASS Automapper 1
```
Creates the class `Automapper` if needed, and enables it.

```
#CLASS
```
Lists the classes.

```
#CLASS MyClass
#ALIAS test {this is a test}
#CLASS 0
```
Makes `MyClass` the current class, creates an alias in it, and switches back to no class.

```
#CLASS MyMenu {menu}
```
Creates a menu class.

## Differences from cMUD

- The class character is always `/` in class paths.
