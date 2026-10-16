---
summary: "Shows a picture in the session's image pane, or closes it."
syntax:
  - "#IMAGE [filename]"
categories: [Display, User interface]
related: ["#MXP", "#PLAY", "#URL"]
---

`#IMAGE` displays an image file. With no file name, it closes the image pane.

## Parameters

| Parameter | Description |
|---|---|
| `filename` | Optional. An image file in the session's data folder. |

## Details

- The image is loaded in the background and shown when it is ready. A file that is outside the data folder, or that
  cannot be read as an image, is reported and not shown.

## Examples

```
#IMAGE map.gif
```
Shows `map.gif`.

```
#IMAGE
```
Closes the image.
