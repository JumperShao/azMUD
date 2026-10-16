---
summary: Returns or sets the picture on a button.
syntax:
  - "%btnimage(button [, filename])"
categories: [Windows]
related: ["#BUTTON", "%btncol", "%btnenable"]
---

`%btnimage` reads or changes the image file shown on a button.

## Parameters

| Parameter | Description |
|---|---|
| `button` | The button's number (counting from 1) or its ID. |
| `filename` | Optional. The image file to show. An empty string removes the image. Without it the call only reads. |

## Details

- Returns the file name now on the button, or an empty string when it has none.
- Returns an empty string when there is no such button.

## Examples

```
#CALL %btnimage(1,"protect.bmp")
```
Puts `protect.bmp` on button 1.

```
#CALL %btnimage(1,"")
```
Removes the image from button 1.
