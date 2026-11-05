# Guides

These guides cover the things you build to play a MUD your way: aliases, triggers, keys, buttons, variables, paths,
timers, extra windows and logs. Each guide shows how to make the setting in the package editor and how the same thing is
written as a script, so you can use whichever you like.

New to azMUD? Start with [Getting started](../getting-started/index.md), then come back here. If you are bringing
settings over from cMUD or zMUD, they arrive as ordinary settings you can open in the [package editor](package-editor.md).
For the language itself, see [Scripting](../scripting/index.md); for every command and function, the
[Reference](../reference/index.md).

<div class="grid cards" markdown>

-   **[The package editor](package-editor.md)**

    The one place where every setting lives: the tree, classes, packages, search, the XML view and saving.

-   **[Aliases](aliases.md)**

    Short names for long commands, with parameters.

-   **[Triggers](triggers.md)**

    React to text from the MUD: patterns, colours, gags, substitutions and multi-state triggers.

-   **[Macros and keys](macros.md)**

    Put commands on F-keys and key combinations, and walk with the keypad.

-   **[Variables](variables.md)**

    Strings, numbers, lists and records, and the local variables of a script.

-   **[Events](events.md)**

    Run a script when you connect, enter a room, finish a walk, or when your own scripts say so.

-   **[Buttons](buttons.md)**

    Clickable buttons, toggles, multi-state buttons and gauges on the button bars.

-   **[Paths and speedwalking](paths.md)**

    Record a route, give it a name, and walk it with `.3n2e`, `#SLOW` or `#RUN`.

-   **[Alarms and the tick timer](timers.md)**

    Do something at a time of day, every so often, or just before the MUD's tick.

-   **[Windows, status bar and gauges](windows.md)**

    Send chat to its own window and show your hit points where you can see them.

-   **[Logging](logging.md)**

    Keep a record of a session as text, ANSI or HTML.

-   **[Protocols](protocols.md)**

    GMCP, MXP, MSDP, MSP and the other things a MUD can negotiate, and how scripts read them.

-   **[Several characters at once](multiple-sessions.md)**

    Session tabs, sending commands between sessions and `#ALL`.

</div>

## How settings fit together

Everything in these guides is a **setting**: an alias, a trigger, a macro, a variable and so on. Settings sit in
**classes**, which are folders you can switch on and off together, and classes sit in your session or in a **package**
you can share between sessions. The [package editor](package-editor.md) shows all of it as a tree.

You can make a setting three ways, and they end up the same:

- In the package editor, by filling in a form.
- From the command line or a script, for example `#ALIAS fs {fill waterskin statue}` or `#TRIGGER {chats} {#COLOR red}`.
- From the output: right-click a line and choose **Create Trigger from Selection…**.

![The package editor with a trigger selected](../images/shots/package-editor.png){ .shot }

*The package editor: the tree on the left, the selected setting on the right.*
