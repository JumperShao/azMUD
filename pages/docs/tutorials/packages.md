# Packages

A package is a file of settings: aliases, triggers, variables and the rest. You keep related settings together in a **class**, a folder in the package editor, and you can turn the whole class on and off, export it, send the file to a friend, and load it into another session. In this tutorial you put an auto-heal into a class, export it, and load it into a second session.

**You will build:** a class called Healing, a `healing.pkg` file, and the same class loaded into another session.

## What you need

- azMUD open on a session, and a second session to load the package into. Any two sessions will do: a second character, or the same MUD under another name (**File › Open Session…** lists them, **File › New Connection…** makes one).
- Nothing else is required. If you did the [Auto-heal](auto-heal.md) tutorial, you will move its settings into the class instead of making new ones.

## Steps

### Put the settings in a class

1. Click the command line in the first session and type this. Everything made between `#CLASS Healing` and `#CLASS 0` goes into the Healing class:

    ```
    #CLASS Healing
    #VAR healat 40
    #VAR healwait 0
    #VAR autoheal 1
    #TRIGGER {^<(%d)hp (%d)m (%d)mv>} {#VAR hp %1;#IF (@hp < @healat and @healwait = 0 and @autoheal = 1) {quaff red;#VAR healwait 1;#ALARM {+10} {#VAR healwait 0}}} "" "prompt|nocr"
    #CLASS 0
    ```

    [[#CLASS]] with a name makes the class if it does not exist and sets it as the default for new settings. `#CLASS 0` goes back to no default class.

    If you already have the auto-heal settings outside a class, do the next two steps instead of typing the lines above.

2. Choose **View › All Settings**. The package editor opens with the tree of your settings.

    ![The Healing class in the package editor](../images/shots/tut-packages-class.png){ .shot }
    *The package editor tree with a Healing class folder holding three variables and a trigger.*

3. (Only if the settings were outside a class.) Click **New ▾** in the toolbar and choose **Class folder**. Type `Healing` in the Name box, and click **Save changes**. Then drag each setting you made in the Auto-heal tutorial onto the Healing folder: the three variables and the trigger. Dragging with **Shift** held copies instead of moving.

4. Click the Healing folder. Its **Scripts** tab holds two scripts that run when the class is switched on and off, and the options panel has the class's check boxes. **Enable on connect** and **Disable on connect** set what the class does each time the session connects, **Hidden** keeps it out of the tree unless **Show hidden** is ticked, and the class's own on/off check box in the tree switches everything inside it. From the command line, `#CLASS Healing 0` switches it off and `#CLASS Healing 1` on.

### Export it

5. With the Healing folder selected, click **Packages ▾** in the editor's toolbar and choose **Export…**.

    ![The Packages menu with Export](../images/shots/tut-packages-export.png){ .shot }
    *The package editor with the Healing class selected and the Packages ▾ menu open: Load Package…, New Package…, Library, Unload, Export….*

6. Choose `.pkg` as the file type, name the file `healing.pkg` and save it somewhere you can find again. The file holds the class and everything in it. cMUD can read the same file, and so can azMUD on any other machine.

    The same menu exports cMUD XML or azMUD's own JSON. To export all your settings and your loaded packages at once, use **File › Export Settings…**, which lets you tick what to include.

### Load it into another session

7. Open the second session (**File › Open Session…**) and choose **View › All Settings**.

8. Click **Packages ▾** and **Load Package…**, and pick `healing.pkg`. azMUD copies the file into your package library and loads it. The **Package:** drop-down in the editor now lists `healing` beside **All**. Choose it to see only the package: the Healing class and its settings. A yellow banner says that this is a shared package and that **Save** writes it back to its file.

    ![The package loaded into another session](../images/shots/tut-packages-loaded.png){ .shot }
    *The second session's package editor showing the healing package (Package: healing), the shared-package banner, the Healing class open and its trigger selected.*

9. Check it. In the second session type `#SHOW @healat`. The line `40` appears: the variable came with the package. If the second session is connected to Loopback Town, type `#SHOWPROMPT {<35hp 80m 120mv>}`: `quaff red` goes out and `Huh?` comes back, as in the first session.

### Share it and take it away

- A loaded package is shared: **Save changes** writes an edited package back to the library, and other sessions that load it get the change the next time they load it. Before azMUD first overwrites a package file it copies the old one beside it, as `<name>_bak.pkg`.
- To stop using it in a session, choose it in the **Package:** drop-down and click **Packages ▾ › Unload**. The class goes away from that session, and the file stays in the library.
- To use a package someone sent you, **Load Package…** again. A cMUD or zMUD package file, session file or settings export can also be brought in with **File › Import from zMUD or cMUD…**, which asks what to do with what it finds.

## Check it works

- **View › All Settings** shows a Healing folder with the variables and the trigger inside.
- `healing.pkg` exists on disk.
- In the second session, the **Package:** drop-down lists `healing`, and the trigger fires.
- `#CLASS Healing 0` in either session stops the trigger.

If **Export…** has nothing to export, select a class or a setting in the tree first; it exports what is selected.

## The finished script

```
#CLASS Healing
#VAR healat 40
#VAR healwait 0
#VAR autoheal 1
#TRIGGER {^<(%d)hp (%d)m (%d)mv>} {#VAR hp %1;#IF (@hp < @healat and @healwait = 0 and @autoheal = 1) {quaff red;#VAR healwait 1;#ALARM {+10} {#VAR healwait 0}}} "" "prompt|nocr"
#CLASS 0
```

## What next

- [The same auto-heal in Lua](lua-script.md): a class can hold Lua and zScript side by side.
- [[#LOAD]] and [[#UNLOAD]] load and remove a package from a script, and [[%packages]] lists what is loaded.
- The [guides](../guides/index.md) cover importing from cMUD and zMUD.
