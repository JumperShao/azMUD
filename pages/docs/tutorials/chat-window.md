# A chat window

In a busy fight, tells and channel talk scroll your room descriptions away. A named window gives them a place of their own. In this tutorial you make a window called Chat and two triggers that copy tells and Gossip lines into it.

**You will build:** a Chat window docked below the output, fed by triggers, with the lines removed from the main output.

## What you need

- azMUD open on a connected session. The tutorial uses [Loopback Town](index.md#the-practice-world) and [[#SHOW]] to make the MUD "send" chat. On a real MUD, your channels will do it for you.
- Having made [your first trigger](your-first-trigger.md) helps, but is not required.

## Steps

1. Open the window first, so you can see where it goes. Type:

    ```
    #WINDOW Chat
    ```

    [[#WINDOW]] with only a name opens the window and puts nothing in it. A new tool called Chat appears docked below the output.

2. Make the trigger for tells. Type:

    ```
    #TRIGGER {^(%w) tells you,} {#CAPTURE Chat;#GAG} Channels
    ```

    When a line starts with a word followed by ` tells you,`, [[#CAPTURE]] copies the line, colours included, into the window called Chat, and [[#GAG]] removes it from the main output. The last word, `Channels`, is the class the trigger goes in. Putting related settings in a class lets you switch them all off at once.

3. Make the trigger for the Gossip channel. The `[` character has a meaning in patterns, so it is written `~[`:

    ```
    #TRIGGER {^~[Gossip~]} {#CAPTURE Chat;#GAG} Channels
    ```

    Add more triggers like it for other channels, changing the word `Gossip`.

4. Test them. Type these two lines:

    ```
    #SHOW {Gandalf tells you, 'Have you seen my hat?'}
    #SHOW {[Gossip] Aragorn: anyone want to group for the dragon?}
    ```

    Neither line appears in the main output. Both appear in the Chat window.

    ![The Chat window docked below the output](../images/shots/tut-chat-window-docked.png){ .shot }
    *The session window with the Chat window docked under the output, holding the tell and the Gossip line, while the main output shows only room text.*

5. Check that other lines still stay where they are. Type `look`: the room description appears in the main output, not in Chat.

### Put the window where you want it

A named window is a tool like the map. Drag its header onto an edge of the session window to dock it there, or onto another tool to share a tab. The header's **▾** menu has **Float**, to make it a window of its own, and **Dock At** to send it to the top, right or bottom. **Layout › Panels** lists every open window and closes or reopens it; text sent to the window again opens it. The [guides](../guides/index.md) cover layouts in full.

### If your MUD sends GMCP channel messages

Some MUDs, Aardwolf among them, also send channel talk as GMCP data. A GMCP trigger can show it in the window. Aardwolf's channel message is `comm.channel`, and its text is in `msg`:

```
#TRIGGER {^comm\.channel$} {#WINDOW Chat %gmcp.comm.channel.msg} Channels {gmcp|regex}
```

The `{gmcp|regex}` option makes the pattern match the name of the GMCP message, as a regular expression. Keep the text triggers if you want the ordinary lines too, and remove [[#GAG]] from them if you want a copy in the main output as well.

## Check it works

- The Chat window shows the tell and the Gossip line after the two `#SHOW` commands, and the main output does not.
- `#CLASS Channels 0` switches the triggers off: a new `#SHOW` of the tell appears in the main output again. `#CLASS Channels 1` switches them back on. See [[#CLASS]].

If a line lands in the main output instead of the window, check its start: tells need the word before ` tells you,` at the very start of the line, and your MUD's channel format may differ. Use [your first trigger](your-first-trigger.md)'s Test Pattern tab to try a pattern against a real line.

## The finished script

```
#WINDOW Chat
#TRIGGER {^(%w) tells you,} {#CAPTURE Chat;#GAG} Channels
#TRIGGER {^~[Gossip~]} {#CAPTURE Chat;#GAG} Channels
```

## What next

- [A status bar and gauges](status-bar.md): another tool around the output.
- [Packages](packages.md): put the Channels class in a package and share it.
- [[#MAKEWINDOW]] opens windows with options such as a title and where they dock; [[#CAPTURE]] can also take a number of lines.
