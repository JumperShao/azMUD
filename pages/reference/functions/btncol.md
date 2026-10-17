---
summary: Returns or sets the colours of a button.
syntax:
  - "%btncol(button [, colour])"
  - "%btncol(button, text, background)"
categories: [Windows, Colour]
related: ["#BUTTON", "%btnenable", "%btnimage", "%color", "%numbuttons"]
---

`%btncol` reads or changes the colours of a button on the button bar.

## Parameters

| Parameter | Description |
|---|---|
| `button` | The button's number (counting from 1 in the order of the button list) or its ID. |
| `colour` | Optional. With one colour, it is the button's background. A colour name (`blue`), a colour number from 0 to 15, or a full colour number made with [[%color]] (text colour plus 16 times the background). |
| `text`, `background` | Optional. With two colours, the first is the text colour and the second the background. |

## Details

- Returns the button's colour as one number: the text colour plus 16 times the background colour, as [[%color]] builds
  it. A button without colours of its own reports `112` (black text on grey).
- Returns an empty string when there is no such button.
- Works on a gauge too, by its name: one colour sets the gauge's background, two set its caption text and background.
- Without colour arguments nothing changes; the call only reads.
- When both colours are given the text colour comes first. A single colour sets the background only.

## Examples

```
#CALL %btncol(1,blue,green)
```
Gives button 1 blue text on a green background.

```
#SHOW %btncol(1)
```
Shows the button's colour number.

```
#VAR newcol %eval(%color(green)+%color(hi)+%color(0,blue))
#CALL %btncol(1,@newcol)
```
Sets text and background from one number: bright green text on blue.

## Differences from cMUD

None.
