---
summary: "Deletes a button."
syntax:
  - "#UNBUTTON number|id"
categories: [Removing settings, User interface]
related: ["#BUTTON", "#UPDATE"]
---

`#UNBUTTON` removes a button from the button bar and from your settings.

## Parameters

| Parameter | Description |
|---|---|
| `number` or `id` | The button's position in the list of buttons (counting from 1), or its id or caption. |

## Details

- A warning says so when no button matches.

## Examples

```
#UNBUTTON 2
```
Deletes the second button.

```
#UNBUTTON Heal
```
Deletes the button with the id or caption `Heal`.
