---
summary: "Creates or changes a gauge, a bar button that shows a value against its maximum."
syntax:
  - "#GAUGE id caption [value maxvalue lowvalue class normalcolor lowcolor backcolor]"
categories: [User interface, Settings]
related: ["#BUTTON", "#STATUS", "#STWIN"]
---

A gauge is a special button that fills in proportion to a value, such as your hit points. It sits with your buttons.
Give the value and the maximum as expressions and the gauge follows them as they change.

Running `#GAUGE` again with the same `id` changes that gauge.

## Parameters

| Parameter | Description |
|---|---|
| `id` | The gauge's short name. It is not shown. |
| `caption` | The text in the middle of the gauge. It can be empty. |
| `value` | Optional. An expression for the current value, for example `@hp`. |
| `maxvalue` | Optional. An expression for the maximum, for example `@maxhp`. |
| `lowvalue` | Optional. An expression. While the value is below it, the gauge uses the low colour. |
| `class` | Optional. The class to put the gauge in. |
| `normalcolor` | Optional. The colour of the bar. Colour names are the same as for [[%color]]. |
| `lowcolor` | Optional. The colour of the bar while the value is below `lowvalue`. |
| `backcolor` | Optional. The background colour. Silver by default. |

## Details

- The expressions are stored and worked out again whenever the gauge is drawn, so write `@hp`, not its current value.
- Leave an argument empty (`""`) to keep its place and use the default.

## Examples

```
#GAUGE hp "hp" @hp @maxhp (@maxhp/10) "" "blue" "red"
```
A gauge for hit points. It is blue, and turns red below a tenth of the maximum.

```
#GAUGE hp ""
```
Clears the caption of the `hp` gauge.
