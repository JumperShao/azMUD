# The same auto-heal in Lua

azMUD runs two scripting languages side by side: zScript, which cMUD players know, and Lua, a small general-purpose language. Every trigger, alias, alarm, event and button has a **Language** setting, and you can mix them freely in one session. In this tutorial you rewrite the [Auto-heal](auto-heal.md) trigger in Lua, so you can compare the two.

**You will build:** a trigger written in Lua that drinks a potion when your health is low, with the same cool-down and switch as the zScript version.

## What you need

- azMUD open on a connected session. The steps use [Loopback Town](index.md#the-practice-world), as the Auto-heal tutorial does.
- If you made the zScript auto-heal, switch its trigger off first, or the two will both fire: choose **View › Triggers**, and untick the check box next to the trigger whose pattern starts `^<(%d)hp`.
- You do not need to know Lua. Every line is explained.

## The plan

It is the Auto-heal plan: three variables (`healat`, `healwait`, `autoheal`) and one trigger on the prompt. Variables belong to the session, not to a language, so a Lua script reads and writes the same variables that zScript calls `@healat` and `@autoheal`. Anything you built in other tutorials, such as the toggle button, keeps working.

## Steps

1. Click the command line and make the variables. These are ordinary zScript commands, and they work whatever language the trigger uses:

    ```
    #VAR healat 40
    #VAR healwait 0
    #VAR autoheal 1
    ```

2. Choose **View › Triggers**, then click **New ▾** in the editor's toolbar and choose **Trigger**.

3. In the **Pattern** box type the prompt pattern. It is the same pattern as in zScript, because the pattern language is separate from the script language:

    ```
    ^<(%d)hp (%d)m (%d)mv>
    ```

4. Next to the pattern, set the **Language** drop-down to **Lua**.

5. In the options panel at the bottom, untick **Trigger on newline** and tick **Trigger on prompt**. The trigger now fires on prompts and only on prompts, which is what `prompt|nocr` did in the zScript version.

6. Click the **Script Text** tab and type the script:

    ```lua
    local hp = tonumber(matches[1])
    azmud.vars.hp = hp

    local healat = tonumber(azmud.vars.healat) or 40
    local waiting = tonumber(azmud.vars.healwait) or 0
    local enabled = tonumber(azmud.vars.autoheal) or 0

    if hp < healat and waiting == 0 and enabled == 1 then
      azmud.send("quaff red")
      azmud.vars.healwait = 1
      azmud.after(10, function() azmud.vars.healwait = 0 end)
    end
    ```

    ![The Lua trigger in the package editor](../images/shots/tut-lua-trigger.png){ .shot }
    *The package editor with the new trigger: the prompt pattern, Language set to Lua, and the Lua script in Script Text, with Trigger on prompt ticked in the options panel.*

7. Click **Save changes**.

Here is what each part does.

| Lua | Meaning |
|---|---|
| `matches[1]` | the first `( )` part of the pattern, as text: your health. `tonumber` turns text into a number |
| `azmud.vars.hp = hp` | store it in the variable `hp`, the same as `#VAR hp %1` |
| `... or 40` | use 40 when the variable is empty |
| `if ... then ... end` | do the lines between only when the condition is true |
| `azmud.send("quaff red")` | send a command to the MUD |
| `azmud.after(10, function() ... end)` | run the function once, in 10 seconds: the cool-down |

`azmud` is the table of azMUD's own functions, and `matches` holds the trigger's captures. The [Lua guide](../scripting/index.md) lists them all.

## Check it works

1. Type `look` so a normal prompt arrives, then pretend your health is low:

    ```
    #SHOWPROMPT {<35hp 80m 120mv>}
    ```

    `quaff red` is sent. A command a script sends is not shown in the output, but Loopback Town answers `Huh?` to it.

2. Type the same line again at once. Nothing is sent, because `healwait` is 1. Type `#SHOW @healwait` to see `1`. Ten seconds later it is `0` again, and the next low prompt drinks again.

3. `#VAR autoheal 0` stops it.

To try Lua without making a trigger, switch the command line to Lua with **Options › Lua Command Line** (Ctrl+` ). A **Lua** badge shows on the command line, and what you type runs as Lua. Type `azmud.echo("hello", "bold red")` to see a line, or `azmud.vars.hp` to read your health. Switch it off again the same way.

### With GMCP

On a MUD that sends GMCP vitals, the trigger can read them instead of parsing the prompt. azMUD keeps the latest data in a table called `gmcp`, and Aardwolf sends `char.vitals` before each prompt, so on a prompt trigger the table is already up to date. Replace the first two lines with:

```lua
local hp = tonumber(gmcp.char.vitals.hp)
azmud.vars.hp = hp
```

Names are not case sensitive, so the same line works on IRE MUDs, which send `Char.Vitals`. The pattern only has to match your prompt line, however it looks.

## The finished trigger

Pattern: `^<(%d)hp (%d)m (%d)mv>`, Language: Lua, fires on prompt.

```lua
local hp = tonumber(matches[1])
azmud.vars.hp = hp

local healat = tonumber(azmud.vars.healat) or 40
local waiting = tonumber(azmud.vars.healwait) or 0
local enabled = tonumber(azmud.vars.autoheal) or 0

if hp < healat and waiting == 0 and enabled == 1 then
  azmud.send("quaff red")
  azmud.vars.healwait = 1
  azmud.after(10, function() azmud.vars.healwait = 0 end)
end
```

## What next

- [Packages](packages.md): export Lua and zScript settings together.
- [Using Claude](using-claude.md): ask the assistant to write triggers in Lua; it follows the language set in Preferences.
- The [scripting](../scripting/index.md) section covers both languages, and [[#LUA]] runs a line of Lua from zScript.
