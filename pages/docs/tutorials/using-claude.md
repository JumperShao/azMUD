# Using Claude

azMUD has an assistant built in. You describe what you want in plain words, Claude writes the aliases, triggers or other settings, checks them with azMUD's own compilers, tries them in a sandbox, and proposes them to you. Nothing changes in your session until you say so. In this tutorial you ask for a trigger, read the proposal, add it, and save it.

**You will build:** a trigger written by Claude, reviewed by you, saved in your session.

## What you need

- **Claude Code**, Anthropic's command-line tool, installed on your computer and signed in. azMUD finds it by itself. If it is not installed, the assistant is not shown anywhere in azMUD (no menu item, no button), and `#CLAUDE` says that it is not available.
- A session. The example works in [Loopback Town](index.md#the-practice-world), and the steps are the same on a real MUD.
- Five minutes. Claude may take a minute to think.

!!! note "What Claude can see"
    By default Claude can read your recent scrollback, to learn what your MUD's lines look like, with passwords masked. If you would rather it did not, switch off **Let Claude see the scrollback** in **Preferences › Agents › Claude**, the page where you also choose its model, how hard it thinks, and the language new settings are written in (zScript or Lua).

## Steps

1. Open the assistant: choose **Tools › Claude Assistant**. The Claude pane opens at the right of the session window, with the cursor in its message box.

2. Describe what you want. Say what should happen and when, as you would to a friend. Type this and press Enter:

    ```
    When anyone tells me something, copy the line into a window called Tells and remove it from the main output.
    ```

    Enter sends, Shift+Enter starts a new line. Claude's answer and a short line about what it is doing appear in the pane as it works. It may read the session's settings, look at the scrollback, and test its trigger in a sandbox, a throwaway copy of your session that cannot touch your real one.

3. Read the proposal. When Claude is done, the pane shows a **card** with each setting it wants to make. Each one says **New**, **Change** or **Delete**, and shows its script. For this request you should see a trigger with a pattern much like `^(%w) tells you` and a script that uses [[#CAPTURE]] and [[#GAG]], the same commands as in the [chat window](chat-window.md) tutorial.

    ![A proposal from Claude](../images/shots/tut-claude-proposal.png){ .shot }
    *The Claude pane: the request above, Claude's explanation, and a proposal card with a New trigger, its script, a Class box, and the Add to package and Discard buttons.*

    Check three things:

    - The **pattern** matches the lines your MUD really sends. If you do not know, ask: "does that pattern match `Gandalf tells you, 'hello'`?"
    - The **script** does only what you asked.
    - The **class** it goes in. The Class box on the card can be changed.

    Anything Claude warns about is listed on the card. You can also ask for changes in the message box: "also do it for the Gossip channel", and Claude replies with a new proposal. A conversation goes on until you click the button that starts a new one.

4. Click **Add to package** (the button reads **Apply changes** when the proposal changes or deletes settings). The settings go into the package editor as unsaved drafts, and the editor comes to the front. Nothing is saved yet. Click **Discard** instead to throw the proposal away.

    ![The proposal as a draft in the editor](../images/shots/tut-claude-draft.png){ .shot }
    *The package editor with the new trigger selected and marked ● Modified, the Claude pane docked beside it.*

5. Look at the draft in the editor. It is an ordinary trigger: read the script, try a sample line in the **Test Pattern** tab, change what you like. To undo what you added, use Edit › Undo or **Revert**.

6. Click **Save changes**. The trigger is now part of your session.

7. Test it:

    ```
    #SHOW {Gandalf tells you, 'Have you seen my hat?'}
    ```

    The line appears in a window called Tells, not in the main output. If your pattern needs different words, tell Claude or change it in the editor.

### When Claude wants to act on your session

Writing settings is the main job. Sometimes Claude also wants to do something in the real session: send a command to the MUD, or run a script, to find out how your MUD answers. It cannot do that by itself. A card appears in the pane showing exactly what would be sent or run, with Claude's reason, and **Allow** and **Deny** buttons. **Allow** runs exactly that, once. **Deny**, or starting a new chat, sends nothing. Scripts cannot answer for you: a script that calls [[#CLAUDE]] can only open the conversation.

## Check it works

- The proposal card showed the trigger before anything changed.
- After **Add to package** the trigger was in the editor marked as modified, and after **Save changes** it was not.
- `#SHOW {Gandalf tells you, 'Have you seen my hat?'}` shows the line in the Tells window.

If the pane says Claude Code is not installed, install it, restart azMUD, and the assistant appears. If a proposal does not do what you meant, say what is wrong in the message box: Claude sees its own previous answer and fixes it.

## Other ways in

- **Ask Claude…** in the package editor (its toolbar, the Edit menu, or a setting's right-click menu) opens the pane about the selected class or setting: use it to fix a trigger that does not work, or to explain one.
- `#CLAUDE write a trigger that eats bread when I'm hungry` sends a message from the command line (see [[#CLAUDE]]), and also works from an alias or a button.

## What next

- [Your first trigger](your-first-trigger.md): learn what Claude's patterns mean, so you can check them.
- [Auto-heal](auto-heal.md): a bigger job to ask for, and a good one to compare with.
- The [guides](../guides/index.md) describe the assistant's settings and what it can do.
