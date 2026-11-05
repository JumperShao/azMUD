# Logging

A log is a file that keeps a copy of what a session shows. Use one to keep a record of a quest, a conversation or a fight,
or to find out later what a trigger did.

## Start and stop a log

Use the **File** menu:

| Menu item | What it does |
|---|---|
| **New Log…** | Asks for a file name and starts logging to it. |
| **Append Log…** | Asks for a file name and adds to the end of it. |
| **Log** | Switches the session's default log on or off (++cmd+shift+l++ on macOS, ++ctrl+shift+l++ elsewhere). |
| **Close Log** | Stops logging. |
| **View Log…** | Opens a log file to read, with its colours. |
| **Save Buffer…** | Writes what is in the scrollback to a file, once. |

From a script or the command line, [[#LOG]] does the same:

```
#LOG                       toggle logging, to a dated file
#LOG test.txt              log to test.txt, adding to it if it exists
#LOG session.html new      start a fresh HTML log
```

With no file name azMUD makes a dated file name. A relative name is in the session's `logs` folder,
`sessions/<session>/logs/` in your settings folder (`~/.azMUD` on macOS, `%USERPROFILE%\.azMUD` on Windows,
`~/.local/share/azmud` on Linux). An absolute path goes where you say. If the file
cannot be opened, an error says so and nothing is logged.

To add text of your own to a log, use [[#WRITELOG]]. To keep one line out of the log, use [[#GAGLOG]] in a trigger.

## Formats

The format follows the file's extension.

| Extension | Format |
|---|---|
| `.htm`, `.html` | HTML, with the colours. |
| `.ans`, `.ansi` | Plain text with the ANSI colour codes kept. |
| anything else | Plain text, or ANSI if you turned on **Log ANSI color** in the preferences. |

**File › Save Buffer…** (++cmd+shift+s++ on macOS, ++ctrl+shift+s++ elsewhere) writes the scrollback as text, HTML or ANSI by the same rule.

## What goes in the log

**Preferences › Session › Logging** decides, per session with an All sessions default:

| Preference | Effect |
|---|---|
| **Log Commands** | Includes the commands you sent, as echoed. Passwords are never logged. On by default. |
| **Log ANSI color** | Writes ANSI codes to plain-text logs. Off by default. |
| **Log timestamps** | Starts each line with the time, in the format set on **Preferences › Session › Scrollback** (`hh:nn:ss` by default). |
| **Save scrollback buffer to log when log opened** | The log starts with what is already in the output. |
| **Log gagged lines** | Lines your triggers hid with [[#GAG]] are logged anyway. |
| **Log after triggers are executed** | On by default: the log has each line as your triggers left it. Off, it has each line as the MUD sent it, before a trigger changes or gags it. |

A log is written line by line and flushed at once, so a crash does not lose it.

## Read a log

**File › View Log…** opens a `.log`, `.txt`, `.ans` or `.htm`/`.html` file read only, with its colours, links that open in
the browser, and Find (++cmd+f++ or ++ctrl+f++). It reads azMUD's logs, and the HTML logs of cMUD and zMUD.

## Examples

Start logging as soon as you connect. Without `new`, text is added to the end of the file, so one file keeps every session:

```
#EVENT onConnect {#LOG sessions.html}
```

Or toggle logging with a key:

```
#KEY F12 {#LOG}
```

Write a note into the log when something happens:

```
#TRIGGER {^You have reached level (%d)} {#WRITELOG *** Level %1 at %time ***}
```
