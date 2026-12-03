# Preferences

Preferences hold the options for the whole program and for each session: fonts, colours, scripting switches, networking, logging and more. The window follows cMUD's, so cMUD users will find the options in the places they remember, and every option keeps cMUD's `%pref` name where cMUD has one.

Open it with **Options › General…**, or with **Prefs** on the toolbar. On macOS it is also **azMUD › Preferences…** (++cmd+comma++). On Windows and Linux ++ctrl+comma++ opens it too.

![Preferences with the search box](../images/shots/preferences.png){ .shot }

*Preferences: the categories on the left, the pages of the selected category as tabs, and the search box at the top of the list.*

## All sessions or this session

At the top of the window a switch chooses what you are editing:

- **All sessions** changes the default for every session.
- **This session** changes only the session you opened Preferences from. The switch shows the session's name, and the title reads "Preferences for" followed by it.

A session's value falls back to the All sessions value, and that falls back to the built-in default. So set the things you want everywhere under All sessions, and use This session only for the exceptions, such as a bigger font for one character.

In the session view each row shows whether the value is the session's own or inherited, and from where. A session's own values are in bold. The **↺** at the end of a row goes back to the inherited value.

!!! note
    Some options belong to one session only, such as the special characters. They are read-only under All sessions. Others, such as the theme, apply to the whole program.

The menu commands under **Options** (General…, Colours…, Fonts…, Sounds…, Session Properties…) open this window at the right page, already set to the session you are in. Session Properties… opens **Network › Connection**.

## Finding an option

Type in the **search box** at the top of the list. It filters every page by label, help text, `%pref` name, category and page. Clear the box to go back to the pages.

Each row has the option's label, its `%pref` name in small type, a line of help, and the control on the right. Small marks show what has happened to it:

| Mark | Meaning |
|---|---|
| Dot, bold label | The value is changed (under All sessions, from the default; in the session view, it is the session's own) |
| Amber dot | You edited it, and OK or Apply has not stored it yet |
| Globe | In the session view: this option applies to all sessions |
| Clock | A change is seen later, for example at the next connection. Hover for when. |
| ↺ | Reset this option |

## Saving and cancelling

Edits are drafts until you commit them.

| Button | What it does |
|---|---|
| **OK** | Stores all your changes and closes the window |
| **Apply** | Stores them and keeps the window open |
| **Cancel** | Throws the changes away. Closing the window does the same. |
| **Reset** | Resets the rows shown (the tab, or the search results) to what they inherit |
| **Set as Default** | In the session view: moves this session's values up to All sessions, so other sessions get them too |
| **Help** | Opens cMUD's help page for the tab you are on, on cMUD's website |

An option with an invalid value shows its error and disables OK and Apply until you fix it.

## The pages

The list on the left has these categories. Each category's pages are the tabs across the top.

| Category | What is in it |
|---|---|
| **User Interface** | Command line (history size, spelling, the smart command line, the clock), Spelling, Window options (theme, whether the sessions list shows at startup, reopening sessions, auto-saving the layout), Buttons, Package editor |
| **Session** | Emulation (telnet switches, terminal type, VT100), Keyboard, Scrollback, Logging, Word wrap, Prompt, Anti spam |
| **Scripting** | General Scripting, Special Characters, Slow walking, Packages (the default packages for new sessions), Tick timer, cMUD Compatibility |
| **Network** | Proxy server, Connection |
| **Styles** | General (the command line and status fonts), Session (the output font, default colours, line spacing), Syntax Editor, Schemes |
| **ANSI Colors** | Attributes, Foreground Colors, Background Colors, Color Syntax |
| **Sounds**, **MSP** | Sound settings and the MUD Sound Protocol |
| **MXP** | MXP and HTML options, elements and tags |
| **Protocols** | GMCP, and GMCP room data (a pointer to Map Preferences) |
| **Agents** | Claude (shown only while Claude Code is installed) |
| **Mapper** | A pointer to Map Preferences |

### Display

The look of the output is spread over a few pages:

- **Styles › Session** has the output font and size, the default text and background colours, the colour for azMUD's own messages, and line spacing.
- **Session › Scrollback** has how many lines to keep, the split scrolling, and timestamps.
- **Session › Word wrap** has automatic wrapping and a fixed wrap column.
- **User Interface › Window options** has the theme: Dark (the default), Light, or Follow the system.

### Colours and the ANSI palette

**ANSI Colors** sets the sixteen foreground and eight background colours the MUD's ANSI codes use. **Styles › Schemes** is azMUD's own page for colour schemes: pick one, or save the colours shown under a name with **Save as Scheme**.

### Command echo style

**Session › Prompt › Command echo format** lets you style the line azMUD echoes when you send a command. Leave it empty for the plain echo (the command in the command colour, after the prompt as usual). Otherwise it is a template:

```
<cyan>></> %command <gray>[%time]</>
```

`%command` is what you typed, `%time` is the current time in the **TimeFormat** format (`hh:nn:ss` by default), and `%%` is a literal `%`. Colour tags apply to the text after them: `<red>`, `<cyan>`, `<white>`, `<yellow>`, `<gray>`, `<brightred>`, `<#RRGGBB>`, `<b>`, `<i>`, `<u>`, `<s>`, `<on blue>`, and `</>` to reset. The example above echoes `> look [12:34:56]` with a cyan `>`, yellow command and gray timestamp. It works both on the prompt line (`<100hp> > look [12:34:56]`) and for a command on its own line.

You can also reference script variables. `%name` reads a cMUD predefined variable and `@name` reads one of your own `#VAR` variables, both re-read on every echo, so the value is current. For example, with the character name set to `Zugg` and a variable `hp` set to `42`:

```
<cyan>%char></> %command <gray>[@hp %time]</>
```

 echoes `Zugg> look [42 12:34:56]`. Names may contain letters, digits, `_` and `.` (so `@rec.key` works). A variable that does not exist — or a session without scripting attached — expands to nothing. Note that `%command` and `%time` are always the echo's own values and are not overridden by script variables of the same name.

### Fonts

The output font is under **Styles › Session**. The command line, the status window and the text editor each have their own font under **Styles › General**. Leave one empty to use the output's font. The quickest way to change the size is **View › Bigger Text** and **Smaller Text**.

### Scripting and special characters

**Scripting › Special Characters** lists the characters that give the command line its meaning, with their defaults: `#` for commands, `;` between commands, `@` for variables, `%` for functions and parameters, `.` for speedwalks, `~` to quote the next character. Change one if a MUD uses it a lot in commands you type.

**General Scripting** has the other switches for the scripting engine, including two for old zMUD scripts: single `|`
and `&` as OR and AND, and zMUD's meaning of `%1` and `%%1` in settings that scripts create.

**cMUD Compatibility** lists cMUD 3.34 behaviours that azMUD does not copy by default, each with a switch to turn the cMUD behaviour on
for this session, for scripts that were written around it. All are off by default. A package loaded from a cMUD file
runs with all of them on until azMUD saves it; its Package Properties can set it to cMUD or azMUD behaviour. See
[Breaking changes](../scripting/breaking-changes.md#by-design) for the list.

### Network

**Network › Connection** has:

- the connect timeout (30 seconds by default);
- **Auto reconnect**, its retry intervals and the number of tries;
- "Connect with TLS (encrypted)";
- on macOS, how azMUD reaches saved passwords in the Keychain.

**Network › Proxy server** sets up a SOCKS4, SOCKS5 or telnet proxy. Its passwords are stored in your system's credential store, like session passwords.

### Logging

**Session › Logging** has what a log contains: commands you typed, ANSI colours, timestamps, gagged lines, and the scrollback written when a log opens. See [Logs](faq.md#how-do-i-log-a-session) for how to start one.

### Mapper

The mapper's options are not in Preferences. **Options › Map Preferences…** opens Map Preferences, which has the map's own settings and the session's mapper options in one place. The **Mapper** category in Preferences only points you there. See the [Mapper](../mapper/index.md) section.

![Preferences, Scripting, Special Characters](../images/shots/preferences-scripting.png){ .shot }

*Preferences › Scripting › Special Characters.*

## Where preferences are stored

Program-wide values are in `azMUD.json` in your settings folder (see [Where your settings live](installing.md#where-your-settings-live)). A session's own values are in its `session.azmud.json`. Scripts can read and change them too, with the [[%pref]] function.

## The splash screen

When azMUD starts, a splash screen shows for 5 seconds, counting down in its corner. Click anywhere on it, or press Escape, to close it sooner. It waits while your pointer is over one of its donate panes. Its two PayPal buttons let you donate to Zuggsoft, who made zMUD and cMUD, or to azMUD's development; after you use one, the splash stays open until you click it away.

There is no setting for it in the Preferences window. To skip it altogether, set the hidden `SkipDonatePrompt` preference to `true` in `azMUD.json` (while azMUD is closed):

```json
{
  "Version": 4,
  "SkipDonatePrompt": true
}
```

Add the `"SkipDonatePrompt": true` line to your existing `azMUD.json`; it is a JSON boolean (not a string, and not under `"Values"`). It is `false` by default, so the splash shows as before until you set it. A script can set it too: `#CALL %pref(SkipDonatePrompt, 1)` (use `0` to show the splash again).

To keep the splash but change how long it stays, in seconds, use `SplashSeconds`; 0 turns it off:

```
#CALL %pref(SplashSeconds, 0)
```

You can also set `"SplashSeconds": "0"` under `"Values"` in `azMUD.json` while azMUD is closed. `SkipDonatePrompt` takes precedence: when it is `true`, the splash does not show whatever `SplashSeconds` says.

## The app icon

The first time azMUD starts, after the splash screen, it asks which icon you want: Classic Refined, Soft Terminal, [az],
Prompt az, azMUD Wave or Terminal Z. Click an icon to try it in the Dock or the taskbar, then choose
**Use This Icon**. **Not Now** keeps Soft Terminal. azMUD asks only once.

To change the icon later, go to **Preferences › User Interface › Window options › App icon** and choose **Choose
Icon…**. The same picker opens: click an icon to try it, then **Use This Icon**. The row then shows your pick, and
**OK** keeps it (**Cancel** keeps the icon you had).

The icon you pick shows in the Dock or the taskbar and on azMUD's windows. On macOS azMUD also puts it on the app in
Finder and Launchpad, so the Dock shows it while azMUD is closed too. This is the same as pasting an icon in Finder's
**Get Info**. An update replaces the app and removes the custom icon, and azMUD puts it back the next time it starts.
Picking Soft Terminal again removes the custom icon. The Dock remembers an app's icon from when the app started, so
after you change the icon, the Dock shows the old one when azMUD quits. The new one appears from the next time you start
azMUD yourself. On Windows and Linux, shortcuts and the Start menu always show
Soft Terminal, because the installed icon is part of the program file.

## Updates

azMUD keeps itself up to date. About 30 seconds after it starts, and every 12 hours while it runs, it checks GitHub for
a newer release. It downloads the release while you play. Nothing runs to update azMUD while azMUD is closed.

**Preferences › User Interface › Updates** chooses what happens once a release has downloaded:

- **Download in the background and install when azMUD quits** (the default): the new version is in place the next
  time you start azMUD.
- **Download in the background and tell me when it is ready**: azMUD asks whether to restart now. If you choose
  **When I Quit**, it installs when you quit, as above.
- **Download in the background and restart to install it straight away**: azMUD closes your sessions, installs the
  new version and starts again. If the package editor has unsaved changes, azMUD asks about them first.
- **Don't check for updates.**

**Help › Check for Updates…** (on macOS, in the azMUD menu) checks straight away, even with updates turned off, and
says what it found.

A failed check (no network, or GitHub unavailable) changes nothing. azMUD tries again at the next check. A download is
checked against GitHub's checksum before it is used.

azMUD can only update itself where it is allowed to write. If it is installed somewhere only an administrator can
change, such as `/opt` or `Program Files`, Check for Updates says so and links to the release to download.
Development builds (versions such as `0.2.16-alpha.0.3`) never update themselves.
