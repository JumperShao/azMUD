---
summary: Returns or sets whether a button is enabled.
syntax:
  - "%btnenable(button [, value])"
categories: [Windows]
related: ["#BUTTON", "%btncol", "%btnimage", "%class", "%numbuttons"]
---

`%btnenable` reads or changes whether a single button is enabled. A disabled button is greyed out and does nothing
when clicked. It is not the same as disabling the class the button is in, which hides the button.

## Parameters

| Parameter | Description |
|---|---|
| `button` | The button's number (counting from 1) or its ID. |
| `value` | Optional. `0` disables the button, any other value enables it. Without it the state is only read. |

## Details

- Returns 1 when the button is enabled and 0 when it is disabled, after any change.
- Returns 0 when there is no such button.

## Examples

```
#CALL %btnenable(1,0)
```
Disables button 1.

```
#ECHO %btnenable(North)
```
Shows 1 or 0 for the button whose ID is `North`.
