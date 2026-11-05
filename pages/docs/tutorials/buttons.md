# A button bar

Buttons put commands one click away. A push button runs its commands when you click it. A toggle button stays down: one click turns something on, the next turns it off, and the button remembers which. In this tutorial you make four push buttons for walking and looking, and a toggle that switches a feature on and off.

**You will build:** Look, N, S, E and W buttons on the top button bar, and an Auto-heal toggle that keeps its state in a variable.

## What you need

- azMUD open on a connected session. The steps use [Loopback Town](index.md#the-practice-world).
- The same ten minutes as the other beginner tutorials. The toggle is used again in [Auto-heal](auto-heal.md).

## Steps

### Push buttons

1. Click the command line and type:

    ```
    #BUTTON look {Look} {look}
    ```

    [[#BUTTON]] takes an ID (here `look`), the caption on the button, and the commands to run. A button bar opens at the top of the session window, with one button on it.

2. Add four more:

    ```
    #BUTTON north {N} {n}
    #BUTTON south {S} {s}
    #BUTTON east {E} {e}
    #BUTTON west {W} {w}
    ```

    ![The button bar](../images/shots/tut-buttons-bar.png){ .shot }
    *The top of the session window: the button bar with Look, N, S, E and W, and the Auto-heal toggle, here switched on.*

3. Click **E** twice. You walk east to Market Street and the Spice Market, and the map follows. Click **Look** to see the room again, then **W** twice to come back.

### A toggle button

A toggle has two captions and two sets of commands: what it does when it turns on, and what it does when it turns off. It also keeps its state, 1 for on and 0 for off, in a variable you name.

4. Type this on one line:

    ```
    #BUTTON autoheal {Auto-heal: off} {#SAY Auto-heal is on} {Auto-heal: on} {#SAY Auto-heal is off} {} autoheal
    ```

    In order, the pieces are the ID, the caption while the button is off, the commands to run when it turns on, the caption while it is on, the commands to run when it turns off, an empty starting state (`{}`), and the variable `autoheal`.

5. Click the **Auto-heal: off** button. The caption changes to **Auto-heal: on**, the line `Auto-heal is on` appears in the output, and the variable `autoheal` is now 1. Click it again and everything reverses.

6. Check the variable. Type `#SHOW @autoheal` while the button is on: the line `1` appears. Turn the button off and it shows `0`. Any trigger can read `@autoheal`, which is how [Auto-heal](auto-heal.md) uses it.

### The same toggle in the package editor

The editor has a field for every part of the toggle, which is easier to read than the long command.

7. Choose **View › Buttons**, and click the button called `autoheal` (or choose **Actions › Make Button…** to start a new one).

8. Look at the fields. **Type** is Toggle. **Caption when on** holds `Auto-heal: on`, and **Variable** holds `autoheal`. The Script Text tab holds the commands that run when the button turns on, and **Script when turned off** below it holds the others. **Caption**, in the top row, is the caption while the button is off.

    ![A toggle button in the package editor](../images/shots/tut-buttons-editor.png){ .shot }
    *View › Buttons with the autoheal button selected: Type Toggle, the two captions, the Variable box, the on and off scripts.*

9. Change the **Toolbar** number to 2 and click **Save changes**. The button moves to the second bar, which sits at the bottom of the window by default. Change it back to 1 to keep everything together. A Toolbar of 0 floats the button over the output.

### Move buttons by hand

Choose **Layout › Lock Buttons** to unlock them. Now a click does not press a button; dragging moves it to a bar or over the text. Choose Lock Buttons again to lock them.

## Check it works

- The five push buttons walk you around Loopback Town and look.
- The toggle changes its caption on each click and `#SHOW @autoheal` follows it.
- **View › Buttons** lists all six buttons, and closing and reopening the session keeps them.

## The finished buttons

```
#BUTTON look {Look} {look}
#BUTTON north {N} {n}
#BUTTON south {S} {s}
#BUTTON east {E} {e}
#BUTTON west {W} {w}
#BUTTON autoheal {Auto-heal: off} {#SAY Auto-heal is on} {Auto-heal: on} {#SAY Auto-heal is off} {} autoheal
```

## What next

- [Auto-heal](auto-heal.md): a trigger that honours your toggle.
- [A status bar and gauges](status-bar.md): show values instead of buttons.
- [[#BUTTON]] can also make multi-state buttons and gauge buttons, and the [guides](../guides/index.md) describe the button bars.
