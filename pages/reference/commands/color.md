---
summary: "Colours the last line, or makes a trigger that colours the text it matches."
syntax:
  - "#COLOR color"
  - "#COLOR pattern color"
categories: [Display, Triggers and events]
related: ["#CW", "#HIGHLIGHT", "#SUBSTITUTE", "#GAG", "#STYLE", "%color", "%colorname"]
---

`#COLOR` changes colours of text from the MUD. Used inside a trigger it colours the whole line that fired it. Given a
pattern as well, it creates a trigger that colours what the pattern matches.

## Parameters

| Parameter | Description |
|---|---|
| `pattern` | Optional. The text to look for. This creates a trigger. |
| `color` | The colour. See below. |

## Details

A colour can be written as:

- Names separated by commas: `red`, `bold,red`, `high,blue`. A second colour is the background: `white,blue`.
  `bold`, `high` and `bright` make the colour bright. `blink`, `underline`, `reverse`, `italic` and `default` are also understood.
- A hexadecimal colour, `$FF8000`.
- A web colour name.
- A number: a text-attribute value such as `159` (bold white on blue), as given by [[%color]].
- A style made with [[#STYLE]].

Other points:

- Without a pattern, `#COLOR` colours the current line. Outside a trigger there is no line to colour and nothing
  happens. An unknown colour gives a warning.
- With a pattern, `#COLOR` makes a trigger that runs [[#CW]] for the match, so only the matched words are coloured, not
  the whole line. `#COLOR {tells the group} red` equals `#TRIGGER {tells the group} {#CW red}`. For a whole-line
  colour, write `#TRIGGER {tells the group} {#COLOR red}`.

## Examples

```
#TRIGGER {You are hungry} {#COLOR bold,red}
```
Shows the whole line in bright red.

```
#COLOR {tells the group} red
```
Colours the words `tells the group` red wherever they appear.

```
#TRIGGER {Zugg} {#COLOR 159}
```
Colours the line bold white on blue.
