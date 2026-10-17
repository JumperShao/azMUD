---
summary: "Defines a named colour and font style for #COLOR, #CW and #PCOL, or changes one of the built-in text styles."
syntax:
  - "#STYLE name definition"
categories: [Display, Settings]
related: ["#UNSTYLE", "#COLOR", "#CW", "#PCOL", "#HIGHLIGHT"]
---

A style is a name for a combination of colours and text attributes. Define it once with `#STYLE`, then use the name
wherever a colour is accepted.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The name of the style. A number from 0 to 4 does not create a style: it changes a built-in one (see below). |
| `definition` | Comma-separated phrases, with no spaces needed: `fore:colour`, `back:colour`, `bold`, `italic`, `underlined`. `font:name`, `size:n` and `eolfilled` are also accepted (see Details). Colours are `#RRGGBB` or a colour name. |

The built-in styles you can change by number:

| Number | Style |
|---|---|
| 0 | Normal text |
| 1 | Information messages |
| 2 | Command echo |
| 3 | Timestamps |
| 4 | URLs |

## Details

- A user style applies colours and the bold, italic and underlined attributes. `font` and `size` are only used for the
  built-in styles (numbers 0 to 4): a line of text has no font of its own, so a user style cannot change it.
- `eolfilled` makes the background run on to the right edge when the style ends the line.
- A style can be used with [[#COLOR]], [[#CW]] and [[#PCOL]] anywhere you would give a colour name.
- Defining a name again replaces the style. [[#UNSTYLE]] removes it.

## Examples

```
#STYLE MyStyle fore:white,back:blue,italic
#TRIGGER {Status:} {#COLOR MyStyle}
```
Defines a style and uses it to colour lines that contain `Status:`.

```
#STYLE 0 back:red;#WAIT 100;#STYLE 0 back:black
```
Flashes the background of normal text red for a tenth of a second.

## Differences from cMUD

- `font:` and `size:` have no effect on user styles; they work for the built-in styles.
