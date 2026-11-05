---
summary: "Creates or changes a gauge, a bar button that shows a value against its maximum."
syntax:
  - "#GAUGE id caption [value maxvalue lowvalue class normalcolor lowcolor backcolor]"
categories: [User interface, Settings]
related: ["#BUTTON", "#STATUS", "#STWIN"]
---

A gauge is a bar that fills in proportion to a value, such as your hit points. Gauges are shown in the status strip
under the output window, or on a button bar when the gauge's settings put it on one. Give the value and the maximum as
expressions and the gauge follows them as they change.

Running `#GAUGE` again with the same `id` changes that gauge.

## Parameters

| Parameter | Description |
|---|---|
| `id` | The gauge's name. It is not shown, and identifies the gauge when you change it later. |
| `caption` | The text in the middle of the gauge. It can hold variables and functions (see Details). It can be empty. |
| `value` | Optional. An expression for the current value, for example `@hp`. |
| `maxvalue` | Optional. An expression for the maximum, for example `@maxhp`. When it is missing or not above 0, the maximum is 100. |
| `lowvalue` | Optional. An expression. While the value is at or below it, the gauge uses the low colour. |
| `class` | Optional. The class to put the gauge in. Without it, the current class is used. |
| `normalcolor` | Optional. The colour of the bar: a colour name such as `blue` or `navy`, or `#RRGGBB`. Green by default. |
| `lowcolor` | Optional. The colour of the bar while the value is at or below `lowvalue`. Red by default. |
| `backcolor` | Optional. The colour of the empty part of the bar. Dark grey by default. |

## Details

- Write the caption in quotes to keep variables in it (`#GAUGE hp "HP @hp" ...` shows the current value each time it is drawn); in braces or bare, variables are replaced once when `#GAUGE` runs, as in cMUD.
- The expressions are stored and worked out again whenever the gauge is drawn, so write `@hp`, not its current value.
- Leave an argument empty (`""`) to keep its place and use the default.
- Arguments you leave off the end keep what the gauge already had, so `#GAUGE hp "HP"` changes only the caption.

## Examples

```
#GAUGE hp "hp" @hp @maxhp (@maxhp/10) "" "blue" "red"
```
A gauge for hit points. It is blue, and turns red at a tenth of the maximum or less.

```
#GAUGE hp ""
```
Clears the caption of the `hp` gauge.

## Differences from cMUD

- cMUD's gauges are buttons on the button bar, with a silver background. azMUD shows them in the status strip by default,
  with a dark grey background.
