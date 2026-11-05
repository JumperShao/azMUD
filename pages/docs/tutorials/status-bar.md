# A status bar and gauges

A status bar keeps the numbers you care about in view without scrolling. In this tutorial you make two gauges, for health and mana, and a line of status text, then feed them from your prompt and from GMCP.

**You will build:** HP and Mana gauges that turn a warning colour when you are low, a status line with your moves, and triggers that keep them current.

## What you need

- azMUD open on a connected session. The steps use [Loopback Town](index.md#the-practice-world), whose prompt reads `<100hp 80m 120mv>`.
- Triggers are explained in [your first trigger](your-first-trigger.md); you do not need anything else first.

## Steps

### Variables and gauges

Gauges and status items show the values of variables, so start with some.

1. Click the command line and type:

    ```
    #VAR hp 100;#VAR maxhp 100;#VAR mana 80;#VAR maxmana 80;#VAR moves 120
    ```

    [[#VAR]] creates a variable and gives it a value. Scripts read it as `@hp`.

2. Make the HP gauge:

    ```
    #GAUGE hp {HP} @hp @maxhp {@maxhp/4} "" #2EA043 red #303030
    ```

    [[#GAUGE]] takes an ID, a caption, the value, the maximum, the value below which the gauge uses its warning colour (a quarter of the maximum here), the class (empty), the normal colour, the low colour and the background colour. A thin strip appears under the output with a green gauge in it. The gauge shows its value and maximum (`100/100`) beside the caption by itself, so the caption needs no variables: keep it plain text.

3. Make the Mana gauge:

    ```
    #GAUGE mana {Mana} @mana @maxmana {@maxmana/4} "" #3A7BD5 #D0A020 #303030
    ```

4. Add a line of status text beside the gauges:

    ```
    #STATUS {Moves: @moves}
    ```

    [[#STATUS]] shows text, and everything in it that depends on a variable is refreshed when the variable changes.

    ![Gauges and a status line under the output](../images/shots/tut-status-gauges.png){ .shot }
    *The strip under the output: a full green HP gauge, a full blue Mana gauge and the text Moves: 120.*

5. Try them by hand. Type `#VAR hp 20`. The HP gauge shrinks to a fifth and turns red, because 20 is below a quarter of 100. Type `#VAR hp 100` and it fills up green again.

### Feed them from your prompt

6. Make a trigger that reads the prompt. Type this on one line:

    ```
    #TRIGGER {^<(%d)hp (%d)m (%d)mv>} {#VAR hp %1;#VAR mana %2;#VAR moves %3} "" "prompt|nocr"
    ```

    The pattern has three `(%d)` parts, three numbers, and they arrive as `%1`, `%2` and `%3`. The empty `""` is the class (none), and the options `prompt|nocr` make the trigger fire on prompts only, not on ordinary lines.

7. Test it with [[#SHOWPROMPT]], which shows a prompt as if the MUD had sent it:

    ```
    #SHOWPROMPT {<18hp 40m 90mv>}
    ```

    The HP gauge drops to 18 and turns red, the Mana gauge to 40, and the status text reads `Moves: 90`. The next real prompt from Loopback Town (`<100hp 80m 120mv>`) puts everything back.

    ![The HP gauge in its warning colour](../images/shots/tut-status-low.png){ .shot }
    *The strip after the `#SHOWPROMPT` line: the HP gauge nearly empty and red, Mana half full, Moves: 90.*

    Loopback Town's prompt has no maximum. On your own MUD, many prompts show it (`<100/120hp 80/80m>`): capture it the same way, with `(%d)/(%d)hp`, and set `maxhp` from `%2`.

### Feed them from GMCP

If your MUD sends GMCP vitals, you do not need a prompt pattern at all. Aardwolf sends `char.vitals` with `hp`, `mana` and `moves`, and the maximums in `char.maxstats`. IRE MUDs send both in `Char.Vitals`. A GMCP trigger fires when the message arrives, and [[%gmcp]] reads its data:

```
#TRIGGER {^char\.vitals$} {#VAR hp %gmcp.char.vitals.hp;#VAR mana %gmcp.char.vitals.mana;#VAR moves %gmcp.char.vitals.moves} "" {gmcp|regex}
#TRIGGER {^char\.maxstats$} {#VAR maxhp %gmcp.char.maxstats.maxhp;#VAR maxmana %gmcp.char.maxstats.maxmana} "" {gmcp|regex}
```

Names are not case sensitive, so the same pattern also matches IRE's `Char.Vitals`. To see what your MUD sends, open **Tools › Script Debugger** and its GMCP tab.

There is also a shortcut that needs no script: on **Preferences › Protocols › GMCP**, **Gauges for the vitals** makes a gauge for every value of the **Vitals package** (`Char.Vitals` by default) that comes with a matching maximum, such as `hp` and `maxhp`. Aardwolf sends its maximums in another message, so on Aardwolf use the triggers above.

### Other ways to make the same things

- **Actions › Define Status Bar…** opens the package editor on a new status bar item.
- **View › Status Bars** lists the status items you have, and **View › All Settings** shows the gauges too.
- **Layout › Panels** shows or hides the status strip. Close it there and it stays closed until you open it again.

## Check it works

- Two gauges and the text `Moves: 120` sit under the output.
- `#VAR hp 20` turns the HP gauge red, and `#VAR hp 100` turns it green.
- `#SHOWPROMPT {<18hp 40m 90mv>}` changes all three numbers at once.

If a gauge stays empty, check that its variable has a value (`#SHOW @hp`) and that `@maxhp` is not 0.

## The finished script

```
#VAR hp 100;#VAR maxhp 100;#VAR mana 80;#VAR maxmana 80;#VAR moves 120
#GAUGE hp {HP} @hp @maxhp {@maxhp/4} "" #2EA043 red #303030
#GAUGE mana {Mana} @mana @maxmana {@maxmana/4} "" #3A7BD5 #D0A020 #303030
#STATUS {Moves: @moves}
#TRIGGER {^<(%d)hp (%d)m (%d)mv>} {#VAR hp %1;#VAR mana %2;#VAR moves %3} "" "prompt|nocr"
```

## What next

- [Auto-heal](auto-heal.md): act on the same numbers.
- [A button bar](buttons.md): buttons next to your gauges.
- [[#STWIN]] makes a multi-line status window, and `%gmcp` is described with the other [predefined variables](../reference/index.md).
