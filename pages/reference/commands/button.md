---
summary: "Clicks a button, or defines one with a caption, commands and many display options."
syntax:
  - "#BUTTON id|number"
  - "#BUTTON id|number caption {commands}"
  - "#BUTTON id|number caption {commands} on-caption off-command value variable ..."
categories: [User interface, Settings]
related: ["#UNBUTTON", "#GAUGE", "#CLASS", "#STATUS"]
---

Buttons are the clickable controls on the button bar. `#BUTTON` with only an id or number clicks one, which runs its
commands. With a caption and commands, it creates or changes a button.

## Parameters

| Parameter | Description |
|---|---|
| `id\|number` | A button's ID, or its position on the button bar (starting at 1). A number of `0` adds a new button after the last. A number can come from a variable. |
| `caption` | The text on the button (for a toggle button, the text while it is off). Put a caption with variables or functions in quotes, `"HP @hp"`: it is kept as written and the button shows the current values. In braces they are replaced once, when the button is defined. |
| `commands` | What the button runs when clicked (for a Menu button, the name of the menu class). |
| `on-caption` | A toggle button's text while it is on. Giving it, or the next one, makes the button a toggle. |
| `off-command` | The commands a toggle button runs when it is turned off. |
| `value` | The state: 0 off, 1 on, a state number for a multi-state button, or a gauge's value. |
| `variable` | A variable that receives the state. Changing the variable changes the button. |
| `bitmap` | The file name of the button's icon. |
| `autosize`, `width`, `height` | Size in pixels. A blank `autosize` sizes the button to fit. |
| `autopos`, `top`, `left` | Position in pixels. A blank `autopos` places it automatically. |
| `off-color`, `on-color` | Button colours (for a gauge, its background). A multi-state button takes a list of colours. |
| `kind` | `Separ` for a separator, `Menu` for a menu button, `Toggle`, `Multi` (several states), or `Gauge`. A gauge is `Gauge\|normal color\|low color\|max expression\|low expression`. |
| `margin` | Space between icon and caption. |
| `class` | The class to create the button in. |
| `options` | A list of `explore`, `inset`, `stack`, `top` (icon above the caption) and `right`. |
| `tooltip` | The hover text. |
| `id` | An ID name for the button, when the first argument is a number. |
| `panel` | The button bar, 1 to 4. |

The positional order is: `id|number`, `caption`, `commands`, `on-caption`, `off-command`, `value`, `variable`,
`bitmap`, `autosize`, `width`, `height`, `autopos`, `top`, `left`, `off-color`, `on-color`, `kind`, `margin`, `class`,
`options`, `tooltip`, `id`, `panel`. This is the form azMUD writes when it exports settings.

## Details

- `#BUTTON id|number` clicks the button: a toggle runs its On-command and turns on, or runs its Off-command and turns off, and its variable gets 1 or 0. `#BUTTON n 0` turns a toggle off and `#BUTTON n 1` turns it on, running that command only when the state changes.
  A button that does not exist gives a warning.
- Without a number, a new button is named by the id you give. Using an existing id or number changes that button.
- Buttons can be edited in the settings editor as well; the script form is what import and export use.

## Examples

```
#BUTTON 1
```
Clicks the first button.

```
#BUTTON 3 0
```
Turns toggle button 3 off, running its Off-command if it was on.

```
#BUTTON test {Test Button} {look}
```
Creates a button with the id `test` that sends `look`.

```
#BUTTON 0 {Heal} {cast heal}
```
Adds a button after the last one.

```
#BUTTON rest {Rest} {rest} {Stand} {stand}
```
A toggle button. It shows `Rest` and sends `rest`; once on it shows `Stand` and sends `stand` when clicked again.

## Differences from cMUD

None.
