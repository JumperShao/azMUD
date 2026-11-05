# Buttons

Buttons are clickable controls on the button bars around the output. They run commands when clicked, and they can show
state: a toggle that stays pressed, a button that cycles through several states, or a gauge that fills with your hit points.

## Make a button

The quickest way: **Actions › Make Button…** (++cmd+b++ on macOS, ++ctrl+b++ on Windows and Linux).

In the [package editor](package-editor.md), choose **New ▾ › Button**. The fields are:

| Field | Meaning |
|---|---|
| **Caption** | The text on the button. For a toggle, the text while it is off. It can hold variables and functions, and the button shows their current values. |
| **Type** | Push, Toggle, MultiState, Gauge, Separator or Menu. |
| **Caption when on** | A toggle's text while it is on. |
| **Variable** | A variable that receives the button's state. Changing the variable changes the button. |
| **Value** | An expression that sets the state each time your values change (0 is off, anything else is on). |
| **Tooltip** | The hover text. |
| **Toolbar** | The bar the button is on: 1 to 4, or 0 for a floating button. |
| **Auto position**, **Left**, **Top** | Leave Auto position on, or place the button at a position on its bar. |
| **Script Text** | What the button runs when clicked. |
| **Script when turned off** | What a toggle runs when it is clicked off. |

![A button in the package editor and the button bar](../images/shots/editor-button.png){ .shot }

*A button and its options.*

From a script, use [[#BUTTON]]:

```
#BUTTON test {Test Button} {look}
#BUTTON 0 {Heal} {cast heal}
#BUTTON 0 "HP @hp" {score}
```

In a script, put a caption with variables in quotes (`"HP @hp"`) to keep it as written, so the button shows the current
value. In braces the variables are replaced once, when the button is defined.

The first argument is the button's ID, or its position on the bar; `0` adds a new button after the last. A button with a
number or ID that exists is changed. [[#UNBUTTON]] removes one. `#BUTTON 2` with no more arguments runs the second
button's commands, which is a way to press buttons from a trigger or a macro. It does not change a toggle's state.

![Buttons on the session's button bar](../images/shots/button-bar.png){ .shot }

*Buttons on the top bar.*

## Button bars

There are four bars. A button goes on the bar its **Toolbar** field names, and on bar 1 when none is named. By default the
bars are at the top, bottom, left and right of the output; **Preferences › User Interface › Buttons** sets where each
bar goes (or hides it) and the default button size. A bar shows only while it has buttons.

A button's **Toolbar** can also be `0`. The button then floats over the output at its **Left** and **Top**, and the text
under it still takes the mouse.

A button can be a **Separator** (a gap between buttons), or a **Menu** button, which lists the menu items of a class and
opens them as a menu.

### Move buttons around

Buttons are locked when azMUD starts. Switch off **Layout › Lock Buttons** and the buttons get an outline and a move
cursor. Drag a button to another bar, or onto the output, and drop it: the button is saved there at once. Press ++esc++
or drop it elsewhere to cancel. Switch **Lock Buttons** on again to click normally.

### Look

A button can have colours (off and on, and a text colour), a fixed size or auto size, and an image: a file in the
session folder or its `images` folder, placed left of or above the caption. Buttons imported from cMUD keep these.

## Toggle buttons

A toggle has two states. It shows **Caption** while off and **Caption when on** while on; clicking it flips the state
and runs the **Script Text** when it turns on, and **Script when turned off** when it turns off.

```
#BUTTON rest {Rest} {rest} {Stand} {stand}
```

This button shows `Rest` and sends `rest`. Once on, it shows `Stand` and sends `stand` when clicked again.

Set **Variable** to a variable name, and the button's state goes into that variable (0 for off, 1 for on). A script that
changes the variable changes the button, so a toggle can show whether `@autoloot` is on, whoever turned it on:

```
#BUTTON loot {Loot off} {autoloot = 1} {Loot on} {autoloot = 0} 0 autoloot
```

## Multi-state buttons

A multi-state button cycles through several states. States are numbered: 0 is the master state, and 1 and up are the
entries of the "on caption", "off command" and on-colour lists. The button shows the current state's caption and colour. A
click goes to the next state and runs that state's command. Its menu lets you pick a state directly. The state number goes
to the **Variable**, and a script that sets the variable moves the button to that state. Use **Value** to compute the state
from your values: it is worked out each time the status bar refreshes.

## Gauges on buttons

A gauge is a button that fills in proportion to a value. It is the usual way to see hit points.

From a script, [[#GAUGE]] makes one:

```
#GAUGE hp "hp" @hp @maxhp (@maxhp/10) "" "blue" "red"
```

The arguments are the ID, the caption, the value, the maximum, a low threshold, the class, the colour of the bar and its
colour while the value is under the threshold. The value and maximum are expressions, so the gauge follows them as they
change. A gauge made in the editor has **Maximum**, **Low value** and **Colour** fields.

A gauge whose **Toolbar** names a bar is drawn on that bar. Without a bar, it goes on the status bar under the output. See
[windows and gauges](windows.md) for the status bar, `#STATUS` and MXP gauges. The `Gauge` button type is also in the
[[#BUTTON]] command, as `Gauge|colour|low colour|max|low`.

A click on a gauge button runs its command.

## Menu buttons and menus

A **Menu** button's command is the name of a menu class. The class's menu items become the button's menu, with sub-menus
for items in sub-menu classes. The same menu items appear in the output's right-click menu and in the **Scripts** menu
(see [[#MENU]]).

## Examples

A fighter's bar:

```
#BUTTON 0 {Flee} {flee}
#BUTTON 0 {Bash} {bash @target}
#BUTTON 0 {Rest} {rest} {Stand} {stand}
```

A gauge pair for hit points and mana:

```
#GAUGE hp "HP" @hp @maxhp (@maxhp/5) "" "green" "red"
#GAUGE mana "MP" @mana @maxmana "" "" "blue"
```

## If a button does not appear

- A button on a bar that is hidden does not show. Check the bar's edge under **Preferences › User Interface › Buttons**.
- A button in a disabled class is disabled.
- An imported button whose cMUD option "Show on session toolbar" is off stays off the bars.
