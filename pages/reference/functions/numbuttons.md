---
summary: Returns how many buttons are defined.
syntax:
  - "%numbuttons()"
categories: [Windows, Misc]
related: ["%btnenable", "%btncol", "#BUTTON"]
---

`%numbuttons` counts the buttons defined in your settings, in every button bar and window, enabled or not.

## Details

- Returns the number of buttons, 0 when there are none.

## Examples

```
#SHOW You have %numbuttons() buttons.
```
Shows the number of buttons.
