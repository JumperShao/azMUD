# The Claude assistant

azMUD can ask **Claude**, Anthropic's AI assistant, to write your scripts. You say what you want in plain words ("when I'm
hungry, eat bread from my bag") and Claude writes the aliases, triggers, macros, variables, event handlers, functions, buttons
or alarms. It checks them with azMUD's own parser, tests them in a sandbox, and shows you the result as a proposal. Nothing
changes in your settings until you click Apply and Save.

cMUD has nothing like it. azMUD only shows the assistant when it can find the Claude Code program on your computer.

![The Claude assistant pane with a proposed trigger](../images/shots/claude.png){ .shot }

*The Claude pane beside the output, with a proposed trigger waiting to be applied.*

## What it can do

- **Write new settings.** Describe the behaviour. Claude chooses the kind of setting (alias, trigger, timer...), writes the
  script, and picks a class for it. You can change the class on the proposal.
- **Change your existing settings.** "My heal alias casts the wrong spell" or "make it eat two". Claude finds the setting and
  proposes a change, shown as before and after.
- **Delete settings** you no longer need, when you ask.
- **Explain.** Ask what a script does, or why a trigger does not fire.
- **Test.** It tries patterns against sample lines, and runs scripts in a throwaway copy of your session against lines it
  pretends came from the MUD.
- **Look at your game, with your permission.** It can run a command in your real session, or find out something from the MUD
  (what is in your inventory, what a prompt looks like) by sending a command and reading the reply. Each time, you click
  Allow or Deny first.

It writes zScript by default. You can switch the default to Lua in the preferences (below), or ask for Lua in a request.

## Getting Claude Code

The assistant runs through **Claude Code**, Anthropic's command-line program (`claude`). You need it installed and logged in.

1. Install Claude Code. Anthropic's Claude Code documentation has the current instructions.
   At the time of writing, on macOS and Linux:

    ```
    curl -fsSL https://claude.ai/install.sh | bash
    ```

    On Windows (PowerShell):

    ```
    irm https://claude.ai/install.ps1 | iex
    ```

    Claude Code can also be installed with npm (`npm install -g @anthropic-ai/claude-code`).

2. Open a terminal, run `claude`, and log in when it asks. Use your Claude account or the access Anthropic has given you.
3. Start azMUD. It looks for `claude` once at startup, in your PATH, in your login shell's PATH and in the places the
   installers use (`~/.local/bin`, `/opt/homebrew/bin`, `/usr/local/bin` and others). It looks again when you open the package
   editor.

If you do not have Claude Code, azMUD shows no Claude button, no menu item and no Agents preferences page, and [[#CLAUDE]]
tells you it is not available.

!!! note "Claude Code is Anthropic's program"
    Using it is covered by Anthropic's terms and your own account with them. azMUD only starts it and talks to it.

## Using the assistant

Open the pane in any of these ways:

- **Tools > Claude Assistant** opens it in the session window.
- In the package editor, click **✦ Ask Claude...**, or choose Edit > Ask Claude..., or right-click in the tree. The pane
  opens beside the editor and Claude knows which class and setting you had selected. "About: alias eb (Food)" is shown above
  the message box.
- Type [[#CLAUDE]] on the command line, or `#CLAUDE make an alias that eats bread` to open it and send the message.

Type your request and press Enter. Shift+Enter starts a new line. Claude's answer comes in as it works, with a line showing
what it is doing.

Things to ask:

```
when I see "You are hungry", eat bread from my bag
my heal alias casts the wrong spell
colour my friends' names green in the output
every 30 minutes, save
what does my "flee" trigger do?
find out what my gear is and put it in a variable
```

The more exactly you describe the lines the MUD sends and what you want, the better. Paste a line of output if it helps, or
let Claude read the scrollback (see Privacy below).

### Proposals

When Claude has a result, it shows a **proposal card** that lists each setting with its action:

- **New**: a setting to add, with its script.
- **Change**: an existing setting, with the fields before and after and the script line by line.
- **Delete**: a setting to remove.

Tick the ones you want and click **Apply changes** (or **Add to package** when it only adds). The settings go into the package
editor as **unsaved drafts**, as one step you can Undo. **Save** keeps them. **Revert** or Undo takes them back. **Discard**
drops the proposal. Nothing changes before you click.

### Conversations

A conversation goes on across messages until you start a new one, so "make it eat two" refers to what Claude just wrote. The title at
the top lists this session's conversations (the most recent first) so you can go back to an earlier one, start a new one with
the bubble button, or delete one. azMUD keeps up to 30 per session. The **...** menu sets the model and effort for the
current chat, and the line under the message box names the ones in use. **Cancel** stops Claude.

## Letting Claude look at your game

Claude works safely by default: it can read and test, and it can only act on your real session when you say yes.

| Claude can... | Without asking |
|---|---|
| read azMUD's command reference and the Lua API | yes |
| read your settings, with their scripts | yes |
| read your variables (names and values) | yes |
| read the recent output | yes, unless you turn it off |
| check a script or a pattern with azMUD's parser | yes |
| test settings in a sandbox | yes. Nothing reaches your session or the MUD. |
| send a line to the MUD | **no: you click Allow each time** |
| run an alias, macro, button, event, function or script in your session | **no: you click Allow each time** |
| find something out from the MUD (a "probe") | **no: you click Allow once for the whole probe** |

The sandbox is a copy of your settings, including unsaved drafts, with its own engines and a fake connection. It never has
your saved password or auto-login. The pane shows what it displayed and what it *would* have sent.

When Claude wants to act in your session, an **Allow / Deny** card shows exactly what will run, in order, and Claude's reason.
Claude waits for your click.

- Allow runs exactly those actions, writes them in your output as `✦ Claude, allowed by you: ...`, and gives Claude what
  the session showed in the next second or two.
- Deny, New chat or Cancel runs nothing.
- There is no "always allow".
- A script cannot answer for you. `#CLAUDE` only posts a message to the pane: only the buttons on the card approve.
- If the session is not connected, or the MUD is asking for a password, the request is refused at once.

A **probe** is how Claude learns what the MUD says. For "what is in my inventory?" it sends `inventory`, watches the reply with
temporary watchers, and reads what matched. The card shows the commands and what will be watched. The watchers are not
settings: nothing is added to your profile, and they cannot change or hide a line. They are removed when the probe ends.

## Preferences

**Preferences > Agents > Claude** appears only when Claude Code is installed. Each setting has an All sessions value, and a
session can have its own.

| Setting | What it does |
|---|---|
| Model | Which Claude model to use: Default, or one of the model names Claude Code lists (opus, sonnet and so on), or Other with a model ID. |
| Effort | How hard Claude thinks: Default, low, medium, high, xhigh or max. More effort is slower. |
| Language of new settings | zScript (the default) or Lua. zScript keeps new settings consistent with cMUD and your existing packages. Lua may suit a harder script. Changes to an existing setting keep its language unless you ask to convert it. |
| Let Claude see the scrollback | On by default. Turn it off to keep your output to yourself. |
| Stop Claude after | Minutes of silence before a stuck Claude is stopped. 3 by default. The time you take to answer Allow or Deny does not count. |

The same settings are available to scripts as `%pref(ClaudeModel)`, `%pref(ClaudeEffort)`, `%pref(ClaudeLanguage)`,
`%pref(ClaudeScrollback)` and `%pref(ClaudeTimeout)`.

## Privacy

Using the assistant sends information to Anthropic, through Claude Code. Read this before you turn it on.

**What Claude can see, and so what is sent when it reads it:**

- Your messages.
- Your settings: names, patterns and scripts, when Claude asks for them.
- Your variables: names and values, when Claude asks. The value of a variable whose name contains `pass`, `pwd`, `secret` or
  `token` is shown as `(hidden)`.
- The session's recent output (at most 1000 lines), when Claude asks, **unless** you turn off *Let Claude see the scrollback*.
- Anything a probe or an allowed action returns from the MUD.

**What is kept out:**

- Lines shown while the MUD had input hidden (a password prompt) are replaced by a note. Text after `Password:` and your own
  typed line right after it are masked, and your saved password is masked wherever it appears, in the output and in
  simulations.
- Claude has no shell, no file access and no web access. azMUD starts it in an empty folder of its own (`~/.azMUD/claude`) with
  only azMUD's tools, so none of your files, projects or other Claude settings are used.
- It talks to azMUD over a private connection that only the program azMUD started can use.

Turn off the scrollback if your output holds things you do not want to share, such as private tells. Your own variables may hold
names and details too: ask Claude for what it needs and nothing more.

Anthropic's own policies apply to what reaches it. See Anthropic's documentation for how Claude Code handles your data.

## Limits and tips

- A turn is stopped after the timeout without a sign of life. Claude answers with at most 60 tool calls per message.
- Ask for one thing at a time. Claude does well with "write a trigger for this line of output" and less well with a whole
  system in one message.
- Review each proposal's script before you apply it. Claude checks the syntax with azMUD's parser, but you know your MUD.
- It tests with sample lines it makes up or reads from the scrollback. If a pattern depends on something odd, give it a real
  line.
- For a large profile, Claude searches before it reads. If it seems to miss a setting, name the class or the setting.

See [Debugging](debugging.md) for checking a script yourself, and [[#CLAUDE]] for the command.
