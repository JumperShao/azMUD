---
summary: "Defines an item of the status bar, or shows the definitions."
syntax:
  - "#STATUS"
  - "#STATUS {text} [class [id]]"
categories: [User interface, Display]
related: ["#STWIN", "#UPDATE", "#GAUGE", "#T+", "#T-", "#VARIABLE"]
---

The status bar sits under the output window and can show anything: variables, the room, the time. `#STATUS` adds an
item to it. The text is a template, and it is worked out again each time the bar is redrawn.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The item. It can hold variables (`@gold`), functions (`%roomname()`), colours (`%ansi(red)`) and MXP tags. Put it in braces: it is stored as written and expanded each time the bar is drawn. |
| `class` | Optional. The class the item is stored in. Without it, the current class is used. Use `""` to leave the class out when you need to give an id. |
| `id` | Optional. A name for the item, so that it can be changed, switched off or removed later. Without an id the item has no name, and a second `#STATUS` without an id replaces the first. |

## Details

- With no arguments, the items are listed as `id: text`.
- The bar is redrawn when a variable changes, and once a second, so an item that shows a clock or the room name keeps
  up too. [[#UPDATE]] redraws it at once.
- Several items are shown side by side.
- To give an item an id you need the class argument too: `#STATUS {value} "" id`. The text must be in braces for the class
  and id to be understood.
- Items can be switched off and on with [[#T-]] and [[#T+]], using their id.
- The status window ([[#STWIN]]) is the multi-line version.

## Examples

```
#STATUS {Gold: @gold  Tank: @tank}
```
Shows two variables in the status bar.

```
#STATUS {Room: %roomname() <color teal>Exits:</color> %expandlist(%roomexit(),", ")}
```
Shows the room name and its exits, with a coloured label.

```
#STATUS {HP: @hp/@maxhp} "" hpitem
```
An item with the id `hpitem`, which can be removed or switched off by that name.

