# Auto-heal

When your health drops below a threshold, drink a potion. It sounds like one line, and it nearly is. The part that takes care is not drinking again and again while the first potion takes effect. In this tutorial you build the trigger, then add a cool-down so it cannot spam, and a switch to turn it off.

**You will build:** a trigger that reads your health from the prompt, drinks `quaff red` when it falls below 40, then waits ten seconds before it can drink again.

## What you need

- azMUD open on a connected session. The steps use [Loopback Town](index.md#the-practice-world): its prompt is `<100hp 80m 120mv>`, and it answers `Huh?` to `quaff red`, which is how you can see the command was sent.
- On your own MUD, replace `quaff red` with the real command, and the prompt pattern with your prompt's shape (see the end of the tutorial).
- [Your first trigger](your-first-trigger.md) first, if triggers are new to you.

## The plan

Three variables hold the settings, and one trigger does the work:

| Variable | Meaning |
|---|---|
| `healat` | drink when health falls below this number |
| `healwait` | 1 while the cool-down runs, 0 when drinking is allowed |
| `autoheal` | 1 when auto-heal is switched on |

On every prompt the trigger stores your health in `hp` and checks three things: health is low, no cool-down is running, and the switch is on. When all three are true it drinks, sets `healwait` to 1, and starts a one-shot [[#ALARM]] that sets it back to 0 after ten seconds. An alarm is the right tool for the delay: it does not stop anything else from running while it waits.

## Steps

1. Click the command line and set up the variables:

    ```
    #VAR healat 40
    #VAR healwait 0
    #VAR autoheal 1
    ```

    If you made the toggle in [A button bar](buttons.md), it already keeps `autoheal` for you, and clicking it switches auto-heal on and off.

2. Make the trigger. Type it on one line:

    ```
    #TRIGGER {^<(%d)hp (%d)m (%d)mv>} {#VAR hp %1;#IF (@hp < @healat and @healwait = 0 and @autoheal = 1) {quaff red;#VAR healwait 1;#ALARM {+10} {#VAR healwait 0}}} "" "prompt|nocr"
    ```

    The pattern captures the three numbers of the prompt, and `%1` is the first, your health. [[#IF]] runs its block only when the condition is true. The `+10` in the alarm means once, in ten seconds. The empty `""` is the class (none), and the options `prompt|nocr` make the trigger fire on prompts, and only on prompts.

3. See the trigger laid out. Choose **View › Triggers** and click it. In the editor choose **Editor › Reformat script** and the one line is laid out over several lines, along these lines (the script does exactly the same):

    ```
    #VAR hp %1
    #IF (@hp < @healat and @healwait = 0 and @autoheal = 1) {
      quaff red
      #VAR healwait 1
      #ALARM {+10} {#VAR healwait 0}
    }
    ```

    ![The auto-heal trigger in the editor](../images/shots/tut-auto-heal-trigger.png){ .shot }
    *View › Triggers with the prompt trigger selected and its script reformatted over several lines, the options panel showing Trigger on prompt ticked and Trigger on newline not ticked.*

4. Try it. First make a normal prompt arrive by typing `look`. Then pretend your health is low with [[#SHOWPROMPT]]:

    ```
    #SHOWPROMPT {<35hp 80m 120mv>}
    ```

    `quaff red` is sent to the MUD. azMUD does not show the commands a trigger sends in the output, so you see no `quaff red` line, but Loopback Town answers `Huh?`, and that answer is the proof.

    ![The MUD's answer to quaff red](../images/shots/tut-auto-heal-output.png){ .shot }
    *The output after the `#SHOWPROMPT`: the low prompt, the Huh? that answers the quaff red the trigger sent, and the normal prompt.*

5. Now check that it does not spam. Type the same line again straight away:

    ```
    #SHOWPROMPT {<30hp 80m 120mv>}
    ```

    Nothing is sent, so no `Huh?` comes back: the cool-down is running. Check the flag with `#SHOW @healwait`, which shows `1`.

6. Wait ten seconds and type it once more. `quaff red` is sent again (another `Huh?`), and the cool-down starts over.

7. Switch auto-heal off with `#VAR autoheal 0` (or click the toggle button). Pretend a low prompt again: nothing is sent, and no `Huh?` arrives. Switch it on with `#VAR autoheal 1`.

### If your MUD sends GMCP vitals

You do not need a prompt pattern on a MUD with GMCP. A GMCP trigger runs whenever `char.vitals` arrives, and `%gmcp` holds the data:

```
#TRIGGER {^char\.vitals$} {#VAR hp %gmcp.char.vitals.hp;#IF (@hp < @healat and @healwait = 0 and @autoheal = 1) {quaff red;#VAR healwait 1;#ALARM {+10} {#VAR healwait 0}}} "" {gmcp|regex}
```

Aardwolf sends `char.vitals` and IRE MUDs `Char.Vitals`; the pattern matches both. Some MUDs send only the values that changed, so the trigger can fire on a message that carries mana but not hp: `%gmcp.char.vitals.hp` still holds the last health, because azMUD keeps the merged data.

### Make it fit your MUD

- **A prompt like `<120/150hp 80m>`**: use `^<(%d)/(%d)hp` and `#VAR hp %1;#VAR maxhp %2`. Then drink below a percentage with `@hp < @maxhp * @healat / 100`, and set `healat` to 30.
- **Different potion or spell**: replace `quaff red`. Several commands separated by `;` are fine.
- **A longer or shorter cool-down**: change `+10` (seconds).
- **Not while fighting, or only when something is true**: add more `and` conditions.

## Check it works

- `#SHOWPROMPT {<35hp 80m 120mv>}` sends `quaff red` once: one `Huh?` comes back.
- The same line again within ten seconds sends nothing, and after ten seconds sends it again.
- With `autoheal` at 0 nothing is ever sent.
- Real prompts from the MUD keep `@hp` current: `#SHOW @hp` shows your health.

If it never fires, test the pattern on a real prompt line with the trigger's **Test Pattern** tab: a prompt that ends differently from yours is the usual cause. If it fires on every prompt, check the `healwait = 0` part and that the alarm text is exactly as shown.

## The finished script

```
#VAR healat 40
#VAR healwait 0
#VAR autoheal 1
#TRIGGER {^<(%d)hp (%d)m (%d)mv>} {#VAR hp %1;#IF (@hp < @healat and @healwait = 0 and @autoheal = 1) {quaff red;#VAR healwait 1;#ALARM {+10} {#VAR healwait 0}}} "" "prompt|nocr"
```

## What next

- [The same auto-heal in Lua](lua-script.md): the same logic in the other language.
- [A status bar and gauges](status-bar.md): watch the health fall.
- [Packages](packages.md): put auto-heal in a class and share it.
- [[#WAIT]] is the other way to delay, and [[#CLASS]] lets you switch groups of triggers on and off.
