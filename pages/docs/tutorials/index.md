# Tutorials

Each tutorial builds one real thing from start to finish: an alias, a trigger that heals you, a chat window, a map of a new area. You type the exact text shown, you see what should happen, and you finish with something you can keep playing with.

You do not need to know zScript or Lua first. Start with the first tutorial and go down the list, or jump to the one that solves your problem. Every tutorial ends with links to the next ones and to the [reference](../reference/index.md).

## Beginner

| Tutorial | You build |
|---|---|
| [Your first alias](your-first-alias.md) | Short words that send several commands, one of them with a parameter |
| [Your first trigger](your-first-trigger.md) | A trigger that colours a line and one that answers it, using the words it captured |
| [A chat window](chat-window.md) | A window that collects tells and channel talk, out of the way of the fight |
| [A button bar](buttons.md) | Buttons to click: push buttons for commands and a toggle for a feature |
| [Using Claude](using-claude.md) | A trigger written for you by the Claude assistant, reviewed by you |

## Intermediate

| Tutorial | You build |
|---|---|
| [A status bar and gauges](status-bar.md) | Health and mana gauges that follow your prompt or GMCP |
| [Auto-heal](auto-heal.md) | A trigger that drinks a potion when your health is low, without spamming |
| [Speedwalking](speedwalking.md) | A recorded path, `.3n2e` typed by hand, and a walk to a room on the map |
| [Mapping a new area](mapping-a-new-area.md) | A new map, drawn as you explore, with the mapper set up for a MUD that has no GMCP |
| [Packages](packages.md) | Your settings in a class folder, exported and loaded into another session |

## Advanced

| Tutorial | You build |
|---|---|
| [Room types from GMCP](room-types-from-gmcp.md) | A map coloured by terrain, filled in as you walk |
| [Portals and mazes](portals-and-mazes.md) | Recall in the path finder, rooms that forbid it, and a walk that stops at a maze |
| [The same auto-heal in Lua](lua-script.md) | The auto-heal trigger rewritten in Lua |

## The practice world

You can follow every tutorial on a real MUD, but most of them also work on **Loopback Town**, a small test world that is built into azMUD. It needs no account and no network, and you cannot hurt anything in it.

Start azMUD from a terminal with the `--loopback` option:

```
azMUD --loopback
```

A session called Loopback Town opens and connects at once. You see a welcome line, then the first room:

```
Welcome to Loopback Town, a test world inside azMUD.
Town Square
A weathered fountain gurgles in the middle of the cobbled square.
[Exits: north east south west]
<100hp 80m 120mv>
```

The town has fifteen rooms. From the Town Square:

- north is the North Road, and north again the Temple of the Dawn;
- east is Market Street, then the Spice Market and the Harbour Walk, with the Docks to the south of the Harbour Walk and the Lighthouse to its north;
- south is the South Road and then the South Gate;
- west is Tavern Lane and then the Prancing Pony.

The Library lies north of Market Street (and east of the North Road), and the Guard Tower west of the South Road, with the Tower Top `u` from it. Move with `n`, `e`, `s`, `w`, `u` and `d`. Every room sends GMCP room data with its number, name, exits and the terrain `city`, and the map that goes with the town opens beside the output with every room already on it.

Loopback Town is small on purpose. It knows `look`, the directions and nothing else: any other command gets the answer `Huh?`, and a move with no exit gets `Alas, you cannot go that way.` `Huh?` is still useful, because it proves that your script sent the command. Its prompt always reads `<100hp 80m 120mv>`.

### Making the MUD say something

Triggers react to what the MUD sends, and Loopback Town never says anything on its own. Two commands let you pretend:

- [[#SHOW]] `{text}` displays the text and runs it through your triggers exactly as if the MUD had sent it.
- [[#SHOWPROMPT]] `{text}` does the same for a prompt, so triggers set to fire on prompts run.

Type, for example, `#SHOW {Gandalf tells you, 'Have you seen my hat?'}` on the command line. The tutorials use these two commands wherever a real MUD would be needed.

!!! note "Where do I type?"
    Every line shown in a code block that starts with `#` goes on the **command line**, the text box at the bottom of the session window. Press Enter after each one. Your settings are saved with the session a moment after each change, so they are still there the next time you open it.

## Where to go from here

- [Getting started](../getting-started/index.md) covers installing azMUD and connecting to your own MUD.
- The [guides](../guides/index.md) explain how each part of azMUD works.
- The [mapper](../mapper/index.md) section describes the map in full.
- [Scripting](../scripting/index.md) teaches zScript and Lua, and the [reference](../reference/index.md) lists every command and function.
