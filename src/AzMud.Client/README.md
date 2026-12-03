# AzMud.Client

This project is the session engine: the network connection, the telnet protocol, text decoding, MXP, ANSI,
line assembly, triggers, alarms and logging. It implements `AzMud.Core.Scripting.IClientHost` for the script
engines. It uses no UI or platform-specific APIs, so the same code runs on macOS, Windows, Linux and iOS
(`IsAotCompatible` is on, and JSON is written with `Utf8JsonWriter` rather than reflection).

## Pipeline

```
ITransport (TcpTransport [→ proxy handshake] [→ TLS] / InMemoryTransport)
  └─ Connection            background read loop + send queue; Connected/DataReceived/Disconnected
       └─ (posted to the script thread, in pieces of at most Options.ReceiveSliceBytes)
          TelnetSession    sans-IO: IAC, RFC 1143 negotiation, MCCP1/2 inflate, MCCP3, GMCP/MSDP/MSSP,
                           NAWS, TTYPE/MTTS, CHARSET, ECHO, EOR/GA → prompt markers
            └─ IncrementalTextDecoder   bytes → text (split multi-byte chars; invalid UTF-8 → Latin-1)
               └─ AnsiParser            escape sequences, SGR (16/256/truecolor), OSC 8, control chars,
                  │                     VT100 (VtScreen: cursor, erase, scroll region → the status rows)
                  └─ MxpProcessor       (only while MXP is active) tags, entities, line modes
                     └─ LineAssembler   text + (length, style) runs → StyledLine → LineCompleted / partial (prompt) line
                        └─ ClientSession
                             MSP extraction → TriggerProcessor → LineAdded (unless gagged) → InsertAfter lines
```

Sending goes the other way: `SubmitInput` → `ICommandProcessor` (zScript: aliases, `#commands`,
speedwalks) → `Send` → OnInput triggers (these can rewrite the command; as in cMUD, `LineContext.NoInput` (#NOINPUT)
stops the send, and `LineContext.Gagged` (#GAG) only hides the echo, KB 2739) → local echo →
`TelnetSession.SendData` (IAC escaping, optional MCCP3) → `Connection.Send`.

## Threading model

- All session state belongs to one **script thread**, an `IScriptDispatcher`. Telnet, ANSI, MXP,
  triggers, alarms and script engines only run there, so scripts never run concurrently.
- `ScriptThreadDispatcher` is the default. It is a dedicated background thread with a FIFO queue.
  Its `SynchronizationContext` posts back to that queue, so an `await` inside script code resumes
  on the script thread.
- `ManualDispatcher` runs queued work only when `RunPending()` is called. Tests use it together
  with a fake `TimeProvider` to get deterministic results.
- Network I/O runs on thread-pool tasks. Each network event is posted to the dispatcher in order,
  and `Connected` is always handled before the first data. Timers created by `Schedule`, alarms,
  prompt timeouts and Wait trigger states fire through `TimeProvider` and are also posted to the
  dispatcher.
- **Script thread only:** the `IClientHost` members (`Send`, `Echo`, `Show`, `RaiseEvent`, ...) and
  `ReceiveData`. **Safe from any thread:** `SubmitInput`, `ConnectAsync`/`DisconnectAsync`/`ReconnectAsync`,
  `SetWindowSize` and `Post`.
- **Events are raised on the script thread.** The UI must marshal them to its own thread.
- **MUD text waits for a running script.** cMUD never processes MUD text while a script is executing ("#PRIORITY", KB
  2627); only a thread that suspends itself (#WAIT, #WAITFOR...) lets other work run. A script engine that pauses a
  running script to keep the UI responsive (zScript's time-slice yield) calls `HoldIncomingData()` (`IClientHost`);
  until the last handle is disposed, received data, prompt timeouts and disconnects are queued (`ClientSession.Hold.cs`,
  `IsHoldingIncomingData`, `HeldIncomingCount`) and then processed in order. Typed input, alarms and timers are not
  held. `ReceiveData` (tests, `#READ file raw`) is never held.
- Exceptions are isolated: a failing script, trigger, alarm or posted action is reported through
  `Error()` (a red "Error: ..." line), and processing continues.
- **Runaway nesting is stopped, not overflowed.** A stack overflow cannot be caught in .NET and ends the whole
  application. So every script the session starts (`RunScript`: triggers, events, class and alarm scripts) counts its
  nesting. A script that keeps starting itself through the session (`#RAISE` in its own event handler, `#FIRE` in its
  own trigger, a prompt trigger calling `#SHOWPROMPT`, `#EXEC {#RAISE ...}`) is stopped at `Options.MaxScriptNesting`
  (200), or earlier when the stack runs low (`RuntimeHelpers.TryEnsureSufficientExecutionStack`), with "Script nesting
  too deep in event "x"". Legitimate recursion below the limit runs as before. `ScriptThreadDispatcher` gives its thread
  8 MB of stack, as much as a macOS UI thread has.

## Lines and prompts (zMUD behaviour)

- A complete line becomes a `LineContext`. MSP `!!SOUND(...)`/`!!MUSIC(...)` triggers are removed
  and raised as `MediaRequested` (`Options.InlineMsp` off: only when the line starts with one; `Options.EchoMsp`: the
  trigger text stays in the line). Triggers then run and may gag or modify the line. The line is
  shown through `LineAdded` unless it is gagged, and any `InsertAfter` lines follow it.
- A partial line becomes a **prompt** when `IAC GA` or `IAC EOR` arrives, or after
  `Options.PromptTimeout` (250 ms by default). At that point the OnPrompt triggers fire and
  `PromptUpdated(line)` is raised. The UI shows that line below the output. When the line
  completes, `PromptUpdated(null)` is raised, followed by `LineAdded` with the final line.
  - If the completed line has no new text, triggers that already fired on the prompt do not fire
    again, and any gag or substitution made on the prompt is kept.
- When the user sends a command while a prompt is shown, the echoed command is appended to the
  prompt line ("`<100hp> north`") and that line is finished. The server's next empty line break is
  then dropped (`EchoOnPromptLine`).
- A command sent by a line trigger is echoed after the line that triggered it. A command sent by a
  prompt trigger (auto-login) is echoed on the prompt line.

## Triggers (`TriggerProcessor`)

- Patterns are compiled by the injected `IPatternCompiler` (`CompilePattern`). The zScript engine supplies the zMUD
  pattern compiler, and it is adopted automatically when the engine implements the interface.
  Until then, `DefaultPatternCompiler` compiles regex patterns and treats zMUD patterns as literals
  (anchors `^`/`$` still work). A `Verbatim` trigger's pattern is matched literally without the compiler.
- **`TriggerTester`** (cMUD's Trigger Tester; the package editor's Test Pattern tab and Pattern Wizard use it):
  `Compile` is the processor's own compile step (Verbatim, else the compiler), and `Test(compiler, pattern, type,
  flags, line)` matches a line as a line trigger would (Case sensitive, Verbatim, Repeat within line), returning each
  match's `%0..%n` arguments and `$name` locals (split by the same `Arguments` the processor passes to scripts) and its
  captures (numbered, named, `&var`) with their positions. Plain text only: a MatchColor trigger's ANSI text is not
  there.
- Compiled patterns are cached. `NotifySettingsChanged()` (no item) clears the cache and the trigger list.
  **Variable dependencies**: a `CompiledPattern` lists the `@variables` it embeds (`VariableDependencies`);
  `NotifySettingsChanged(variable)` recompiles exactly the patterns that depend on that variable.
- **Variable captures** (`&var`, `&{var}`, regex `(?var:...)`): the compiler lists them in
  `CompiledPattern.VariableCaptures`. Whenever such a pattern matches, before the script runs (and even when the
  trigger has no script), the processor stores each captured value with `Profile.ResolveVariable(path,
  trigger's class, create: true)`; `name.key` sets a key of a record variable. The variable is then reported with
  `NotifySettingsChanged(variable)`. These groups are not passed in `Named`; they still count as `%1..%n`.
- Triggers are evaluated in priority order. The flags are OnLine, OnPrompt, OnInput, CaseSensitive,
  RepeatMatches, StopFurther, Temporary, MatchColor, Verbatim and NoTriggerOnTrigger. MatchColor triggers match the
  ANSI text produced by `AnsiEncoder`, and positions and captures are mapped back to the plain text.
  - `NoTriggerOnTrigger` (cMUD `notrig`): while the trigger's script runs, no trigger fires on the text it
    generates (`#SHOW`, sent commands).
  - `LineColor` (cMUD `line=color`): the line must start in that colour: a zMUD colour number (0-15, DOS order),
    an ANSI colour name with an optional `high`/`bright` prefix, an HTML colour name or `#rrggbb` (`CmudColors`).
- The `ScriptContext` passed to a trigger script holds:
  - `Args`: `%0` is the match and `%1..%n` are the numbered groups.
  - `Named`: the named groups (except variable captures).
  - `Line`: the `LineContext`, with `MatchStart`, `MatchLength` and `GroupSpans` (the plain-text position of every
    numbered group, for zScript's `%x1..`) set. Commands being sent get a context of kind `LineKind.Input`.
  - `StateCaptures`: the `Args` of every state that fired in the current cycle of a multi-state trigger, by state
    number (zScript's `%t1..`). A new cycle starts empty.
  - `Source`: the trigger.
- `Fired` (trigger, state number, captures) is raised when a state fires, before its script runs; the app's script
  debugger uses it for its trigger trace.
- **State 0** has the trigger's `TriggerType` (and `Param`):

  | Type | Fires on |
  |---|---|
  | Pattern | Matching lines and prompts (per the OnLine/OnPrompt flags) or sent commands (OnInput). |
  | CommandInput | Sent commands only (#ONINPUT). |
  | Expression | Variable changes: fires when the expression becomes true (false → true), tested on `NotifySettingsChanged(variable)`. Not re-tested while the trigger's own script runs, or while its own expression is being evaluated (an expression calling a function that runs `#VAR` would otherwise re-test itself until the stack overflowed). |
  | Mxp | Closed MXP elements (#MXPTRIG): the pattern matches the tag name followed by its attribute values (`send look`); `%0` is the element text. |
  | Gmcp | GMCP messages: the pattern matches the package name (case-insensitive unless CaseSensitive); `%0` is the JSON as received. With OnPrompt ("Trigger on Prompt") it fires before the client acts on the message, otherwise after (see *GMCP*). |
  | Telnet | Telnet subnegotiations of option `Param`: the pattern matches the data. An enabled Telnet trigger (or Telnet condition) also makes the session agree to its option when the server offers it (see *Telnet options*). |
  | loop and other types | As the corresponding state types below. |

- Multi-state triggers follow the cMUD help:

  | State type | Behaviour |
  |---|---|
  | Pattern | Fires on a matching line. |
  | WithinLines(N) | Must match within N lines, otherwise the trigger resets. |
  | NextLine | Same as WithinLines(1). |
  | Skip(N) | Ignores N lines, then waits for the pattern. |
  | Wait(ms) | Ignores lines for the given time, then waits for the pattern. With an empty pattern it fires on the timer. |
  | Duration(ms) | Fires on every match within the time window, then moves on. |
  | LoopPattern(N) | Fires on the next N matches. |
  | LoopLines(N) | Fires on every match within the next N lines, then advances. An empty pattern matches every line. |
  | Reparse | Re-tests the same line, and always advances. |
  | Expression | Fires when the expression is true. It is tested on entry, on each line, and on `NotifySettingsChanged(variable)`. |
  | LoopExpression(N) | Tested on entry and on each line: fires once per line while true, up to N times; advances when false. |
  | Alarm | Fires when its `#ALARM` time pattern is next due after the state became active (`+5`, `*10`, ...). |
  | Manual | Fires only through `SetCondition` or `Fire`. |
  | CommandInput, Mxp, Gmcp, Telnet | As for state 0. |

  Other entry points: `SetState` (#STATE), and `Suspend`/`Resume` (#SUSPEND/#RESUME).
- `ITriggerControl` also has the session-wide switches:
  - `IgnoreTriggers` (#IGNORE): no trigger fires at all; alarms keep running.
  - `GagLevel` (#GAGON/#GAGOFF counter): while above zero, every line and prompt from the MUD is gagged (triggers
    still run).
  - `GagBlock` (#GAGBLOCK): gags the lines after the one that set it, up to a blank line, which is shown and ends
    the block.
- `LineContext.ExcludeFromLog` (#GAGLOG) keeps a displayed line out of the session log; `Options.LogCommands` off
  keeps the command echo out of it (a prompt with the command appended is logged without the command).
  `Options.LogAfterTriggers` off (cMUD's `LogAfterTrig`) logs each line as it was received, before the triggers change
  it (a prompt as received, with the command if commands are logged); a trigger's #GAG then does not keep the line out,
  #GAGLOG does. `Logging.LogReader` reads a log back into coloured lines (ANSI, plain text, or HTML: `LogWriter`'s own
  and `<font color>` logs) for the app's log viewer.
- Anti-spam (cMUD's `SpamLimit`, `SpamLen`, `SpamCommand`: `Options.SpamLimit`, `SpamMinLength`, `SpamCommand`): when the
  same command would be sent more than the limit in a row, the spam command is sent (and echoed) first.
- Colours are resolved when text arrives, with `Options.Ansi` (`AnsiParserOptions`): the palette, `BoldAsBright`, a
  separate `BackgroundPalette` for SGR 40–47, `IgnoreBackground` (cMUD's Lock Background) and `AttributeMap`
  (`AnsiAttributeMap`: cMUD's `ANSIBold`, `ANSIUnderline`, `ANSIBlink`, `ANSIReverse`, `ANSIStrike`, each disabled,
  highlight, highlight and bold, toggle bright/dim, bold, underline, blink, reverse, italic or strikeout; null keeps the
  attributes as sent). All are settable on a running session; set `Triggers.Encoder`'s palettes too, so colour triggers
  keep matching (the encoder writes the attributes back as received, not as remapped).

## Classes

`ClassFolder.OnEnableScript`/`OnDisableScript` run when a class's effective enabled state changes (checked on
`NotifySettingsChanged()` and `NotifySettingsChanged(class)`; the first check only records the states).
`EnableOnConnect`/`DisableOnConnect` classes are switched when the connection opens.

## MUD colour codes

When `Profile.ColorCodes.Enabled` is set (cMUD session preferences 141-155/164/168, imported from packages), received
text is translated before the ANSI parser (`ColorCodeTranslator`): with the escape `@` (the first character of
`Prefix`), `@<letter>` selects one of the 15 colours of `ColorCodes.EffectiveCodes` (Aardwolf: `b g c r m y w D B G C R M
Y W` for DOS colours 1-15), `@x<nnn>` an xterm 256-colour index, and `@@` is a literal `@`. A code split across network
chunks is completed with the next chunk.

## VT100 emulation (`Ansi/VtScreen.cs`)

cMUD's "VT102 emulation" (`DoVT100`, on by default; `AnsiParserOptions.Vt100`). The parser drives a `VtScreen` of the
window's size (`SetWindowSize`, the NAWS size) with every character and sequence: cursor positioning (CUP, HVP, CUU,
CUD, CUF, CUB, CNL, CPL, CHA, HPA, VPA, CR, BS, tabs, HTS, TBC, CBT), save and restore (DECSC/DECRC, `CSI s`/`u`, with
the colours), erase (ED, EL, ECH, the erased cells taking the background colour as xterm does), insert and delete
(ICH, DCH, IL, DL, IRM), the scroll region (DECSTBM) and scrolling (IND, RI, NEL, SU, SD), deferred wrap at the right
margin (DECAWM), origin mode, LNM, the DEC line-drawing and UK character sets (`ESC ( 0`, SO/SI), the alternate screen
(`?47`, `?1047`, `?1049`), the cursor keys and keypad modes (DECCKM, DECKPAM/DECKPNM), and the reports (DSR 5 and 6,
DA). Replies go straight to the server.

The scrollback stays line based:

- Text that lands **in the scroll region** (the whole screen when no region is set) goes on to MXP and line assembly as
  before, so triggers, logs and the scrollback see it. Text written on another row than the line being assembled starts
  a new line; a move to the right pads the line with spaces (tables laid out with CHA or CUF); a move to the left, CR
  and the erase sequences do not change text already in the line.
- Text on a row **outside the region** (a MUD's status bar under `ESC [ 1;22 r`) stays on the screen, as does
  everything on the **alternate screen** (a full-screen program). `ClientSession.ScreenChanged` then reports a
  `VtDisplay`: the rows above and below the region (the blank rows at the screen's edges left out), the whole
  alternate screen with its cursor in reverse video, and the keyboard modes. It is raised after the data that changed
  it, once per chunk, and not for text that only scrolls the region.
- On the main screen a line feed also returns to the first column (`LineFeedIsNewLine`: MUDs send bare LFs); the
  alternate screen gets the VT100's line feed. A new connection resets the screen.
- Not emulated: double-width and double-height lines, East Asian wide characters (each UTF-16 character is one cell),
  the VT52 mode, printing, soft reset (DECSTR), left and right margins, the mouse modes and answerback. Local text
  (`#ECHO`, `ParseLocal`) and logs being read are not a terminal's (`AnsiParser.EmulateVt100 = false`).

## Script engines and the UI

- `RegisterEngine` initializes an engine; `NotifySettingsChanged(item)` also calls every engine's
  `IScriptEngine.SettingsChanged(item)` so it can drop its caches; `AbortScripts()` calls every engine's `Abort()`
  (the ESC key).
- `ClientSession.Ui` (`IClientHost.Ui`) is the `IClientUi` the application implements: named windows, dialogs,
  status bar, gauges and logging for scripts. MXP `<DEST>` text goes to `Ui.WindowText` when it is set, else to the
  `WindowLineAdded` event, else (optionally) to the main output.

## Host services for scripts

`ClientSession` implements these `IClientHost` members for zScript:

| Member | Behaviour |
|---|---|
| `EchoPrompt(line)` | #ECHOPROMPT/#SAYPROMPT: the text is shown as a prompt (`PromptUpdated`) and the next line displayed starts with it; consecutive calls add to it. |
| `ShowPrompt(text)` | #SHOWPROMPT: earlier lines are processed as lines; the last one runs the prompt triggers and is shown as a prompt. |
| `SendSubnegotiation(option, data)` | #SENDSB: `IAC SB option data IAC SE` (data as Latin-1, IAC doubled); false when not connected. |
| `SetDebugFiles(raw, readable)` | #DEBUGFILE: the raw file gets every byte received; the readable file gets `<-`/`->` lines with `<IAC>`, `<SB>`, `<ESC>`, `<CR><LF>`... Both null stops. |

For the script debugger (`ClientSession.Debug.cs`; nothing is formatted while an event has no handler): `RawData`
(every chunk received and sent, as `TelnetText` shows it: `<IAC><WILL><GMCP>`, `<ESC>[1m`, `<CR><LF>`; outgoing bytes that
carry a password, typed while the MUD's echo is off or sent by #PW or MXP `<PASSWORD>`, are reported as
`HiddenPassword` without their data), `TelnetNegotiation` (an option switched on or off, by which side), `CommandSent`
(each command line sent, after the command-input triggers, and #SENDRAW text; a password as `HiddenPassword`) and
`LineChanged` (a line's text before its triggers and the line after them, when they changed its text or colours or
gagged it).

Passive line observers (`ClientSession.Observers.cs`; the Claude assistant's probes): `ObserveLines(observer)` (script
thread) adds an observer and returns a handle whose `Dispose` (script thread) removes it; `LineObserverCount` says how many
are on. An observer is not a setting (not in the profile, not saved, invisible to scripts, fires no event) and cannot gag
or change a line: it gets an `ObservedLine` (a copy of the line as the MUD sent it, taken before the triggers ran;
`IsPrompt`; `PasswordMode`) after the triggers ran on the line, once per line; a prompt once, when detected (not again
when it is completed); never local lines (#SHOW, #ECHO, the echo) or MCP `#$#` lines. One that throws is reported as an
error and skipped. Without observers nothing is copied.
| `ReplayData(bytes)` | #READ file raw: the bytes go through `ReceiveData`. |
| `ControlMedia(command)` | #MEDIA: raises `MediaCommand`. |
| `RecentLines` | The last `Options.RecentLineCount` (1000) lines displayed, oldest first (#CAPTURE n, #SCROLL, %line). |
| `MxpEntities`, `ConnectedAt` | The MXP processor's entities (%mud), the time the connection opened (%ctime). |
| `McpData` | MCP 2.1 (`McpSession`, `Options.EnableMcp`): the server's `#$#mcp` is answered with an authentication key and `mcp-negotiate`; out-of-band `#$#` lines are not displayed, `#$"` lines are shown without the prefix, messages (multi-line values joined with new lines) are kept by name for %mcp, and `mcp-negotiate` has the server's packages under `list`. The client also negotiates `dns-org-mud-moo-simpleedit` 1.0: a `-content` message raises `McpEditRequested` (an `McpEditRequest`: reference, name, type, the lines joined with `\n`; raised on the network thread) and `SendMcpEdit(request, text)` answers with `-set` (a `string` is sent as one line). |

`TriggerProcessor` (`ITriggerControl`) also has `GagNextLines` (#GAG n: the following lines are gagged), `GagBlankLines`
(#GAGSPACE: the blank lines that follow are gagged until a line with text) and `ProcessLine` (#FIRE). An MXP trigger's
script gets the tag's attributes as `ScriptContext.Locals["%mxp"]` (zScript's `%mxp.fore`).

## Alarms (`AlarmScheduler`, `AlarmSchedule`)

cMUD `#ALARM` time patterns:

- The full form is `h:m:s`. Hours and minutes are optional and default to `*`.
- Each field is a number, `*`, or `*N` (matches when the value is divisible by N). Seconds can be
  fractional.
- Examples: `*5` fires every 5 s. `30` fires at :30 past each minute. `*5:00` fires every 5 min.
  `3:00:00` fires daily at 3am.
- A leading `+N` is a one-shot alarm that deletes itself after firing.
- A leading `-30:00` fires every 30 minutes of connection time, and only while connected.
- A repeating alarm fires at most once every 0.5 s.
- `GetRemaining`/`SetRemaining` implement `%alarm`, and `Suspend`/`Resume` pause an alarm.

## MXP (`AzMud.Client.Mxp`)

- MXP starts on `IAC WILL/DO MXP` or `IAC SB MXP IAC SE`, or manually with `SetMxpEnabled`, and
  stops on `<MXP OFF>`.
- **Loose MXP** (`ClientSessionOptions.LooseMxp` → `MxpOptions.Loose`, off by default): for servers that emit MXP
  markup without negotiating the protocol and without entering secure mode (e.g. Chinese MUDs sending raw `<send>` /
  `<H2>`). The interpreter is mounted on connect without a handshake and every known element — including the secure
  ones — is allowed in open mode, so the tags become links/formatting instead of literal text. With it off, secure
  tags outside secure mode are still shown literally as the standard requires.
- **Bypass PKUXKX MXP image** (`ClientSessionOptions.BypassPkuxkxMxpImage` → `MxpOptions.BypassPkuxkxImage`, off by
  default): an `<IMAGE>` whose `url` contains both `fullme` and `zmud` (the PKUXKX fullme captcha pictures) is dropped
  entirely — no inline placeholder, no download, nothing drawn. Other images are unaffected; `#PKU_FULLME` still
  shows its captcha through the normal commands.
- Line modes come from `ESC[n z`:
  - 0, 1, 2: open, secure or locked for the current line.
  - 3: reset.
  - 4: temporary secure mode for the next tag.
  - 5, 6, 7: lock open, secure or locked mode as the new default.
  - 10, 11, 12: room name, description or exits line.
  - 20–99: apply a custom element defined with that `TAG` number.
- Open-mode tags close at the end of the line. Secure tags stay open.
- **Text is never lost.** Unknown or malformed tags, secure tags outside secure mode, and unknown
  entities are shown literally. A line that contains only markup, such as a `<!ELEMENT>`
  definition, does not leave a blank line.
- `Echo`/`Show` also interpret open MXP tags (cMUD `#ECHO <color red>`). `ShowMxp` is cMUD `#MXP`,
  which allows secure tags.
- Links are stored in `TextStyle.Link` in the `MxpLink` encoding. Decode them with
  `MxpLink.Parse(link)`, which gives `Commands`, `Tooltip`, `MenuItems`, `Prompt`, `Expire` and
  `Url`. The two forms are:
  - `mxp:send?cmd=..&cmd=..&hint=..&prompt=1&expire=..`
  - `mxp:url?href=..&hint=..`

  `MxpLink.WithImageMapClick(link, x, y)` is the link of a click on an image map (an `ISMAP` image in the link):
  `?x,y` appended to each command, or to the URL.

  Any other value (from OSC 8) is a plain URL.
- `<DEST>` text goes to `WindowLineAdded`. If nothing handles that event, the text is shown in the
  main output.
- Entities marked `PUBLISH`, `<VAR>`, and elements with `FLAG="set x"` are stored as profile
  variables (and reported with `NotifySettingsChanged(variable)`).
- Closed elements feed MXP triggers (`TriggerConditionType.Mxp`).
- `<FRAME name Action=REDIRECT>` sends the text that follows to that window (through `WindowLine`, as `<DEST>`) until a
  redirect to `_top` (the main output) or `_previous` (the frame before), or until the frame is closed
  (`MxpProcessor.RedirectFrame`); every FRAME is also passed on (`MxpTagReceived`) for the UI to open or close the window.
- `<IMAGE>` puts `InlineImage.Placeholder` (U+FFFC) in the text, with the image (`TextStyle.Image`: `FName`, `URL`, `T`,
  `W`, `H`, `HSpace`, `VSpace`, `Align`, `ISMAP`) in its style and the element styles around it (inside `<SEND>` it is the
  link); the display finds or downloads the file. A deferred link's command and the captures (`<VAR>`, the room tags)
  leave it out. The tag is also passed on (`MxpTagReceived`).
- **Pueblo** (cMUD's emulation, help "Pueblo Emulation"): with `Options.DetectPueblo` (`PuebloDetect`) a line "This world is
  Pueblo … enhanced" is answered with `PUEBLOCLIENT 2.01 md5="…"` (`PuebloReply`) and, with `Options.EnablePueblo`
  (`DoPueblo`) and MXP allowed, turns `MxpProcessor.Pueblo` on (`StartPueblo`, also #PUEBLO; MXP is activated without a
  telnet negotiation). Then `</xch_mudtext>` or `<IMG xch_mode=html>` switch to Pueblo's HTML, read as MXP's secure
  mode, and `<xch_mudtext>` or `xch_mode=text` back to plain text; `<A xch_cmd=.. xch_hint=..>` is a `<SEND>` link,
  `<IMG SRC=.. WIDTH HEIGHT ISMAP>` an `<IMAGE>` (a full URL is split into `URL` and `FName`), `<FONT fgcolor bgcolor>`
  colours, `<xch_pane name action title>` a `<FRAME>` when `Options.PuebloPopups` allows (`PuebloPopup`), and
  `<xch_page>` is ignored. The MUD's new lines stay line breaks (Pueblo's HTML layout is not done) and `xch_sound` is not read.
- `Options.Mxp` (`MxpDisplayOptions`) is the user's MXP preferences, shared by the session's interpreters and read as
  text arrives: `UnderlineLinks` (cMUD's `MXPUnderline`), `ShowTags` (`MXPDebug`: each tag is also shown, in
  `DebugStyle`), the elements switched off (their tags are ignored, their text shown plainly) and the line tags' properties
  (cMUD's Tags page, `MxpLineTagOptions`: gag, colours, a window, or off, which also skips the MUD's element for the tag).
- `DescribeMxpElements` and `DescribeMxpEntities` are cMUD's Elements and Entities pages: the MUD's, the ones #MXP
  defined (User: `ShowMxp` keeps one interpreter, so its `<!ELEMENT>` and `<!ENTITY>` definitions last) and the built-in
  ones; a PRIVATE entity's value is not given.

## Network robustness

- **SIGPIPE** cannot end the process. The .NET runtime ignores SIGPIPE, and a write to a closed or reset socket fails
  with an ordinary `IOException` (EPIPE, connection reset). The write loop turns that into a `Disconnected` with
  `DisconnectReason.Error` ("Connection lost: ..."). `TcpSessionTests` checks this against a real socket reset.
- `Connection` raises its events from its loops through a guard: a handler that throws (during shutdown, what it posts
  to may already be gone) is traced and never faults a loop or leaves a connection half closed. `Disconnected` is still
  raised exactly once. Closing a connection while the read loop is in `ReadAsync` ends that read with a cancellation or
  `ObjectDisposedException`, which counts as the local disconnect.
- A connection that fails to open reports `ConnectFailed` and an "Could not connect to ..." error; nothing is thrown to
  the caller of `Connect`.
- **Auto-reconnect** (`Net/AutoReconnect.cs`, cMUD's "Auto reconnect"): a UI-free scheduler the front end drives.
  `OnDisconnected(unexpected)` starts a series when the drop was unexpected (the owner decides: `RemoteClosed` or
  `Error`, and not right after a quit command) and `ReconnectSettings.Enabled`; it counts down on `TimeProvider` timers
  (`Changed` every second, `Remaining`), raises `Reconnecting` for each try, and after `OnConnectFailed` schedules the
  next: the first 10 tries `FirstInterval` (cMUD's `ConnTime`, 10 s) apart, the rest `SecondInterval` (`ConnTime2`,
  60 s), at most 20 (`MostAttempts`, cMUD's fixed limit), then `GaveUp`. `OnConnected` ends a series and sets
  `Reconnected` when a try made the connection; `Cancel` and `ReconnectNow` are for the countdown's links.
  `ClientSession.LastSentCommand`/`LastSentAt` (the last line sent, after the command-input triggers) let the owner
  recognise a quit.

## Connect timeout and proxies (`Net/TcpTransport.cs`, `Net/ProxySettings.cs`)

- `TcpTransport.ConnectTimeout` (cMUD's "Connect timeout") covers the whole attempt: the TCP connection, the proxy
  handshake and the TLS handshake together. On expiry `ConnectAsync` throws `TimeoutException` ("Timed out connecting
  to host:port", plus "via SOCKS5 proxy host:port" when a proxy is used).
- `TcpTransport.Proxy` (a `ProxySettings`: `Kind`, `Host`, `Port`, `User`, `Password`, `ConnectCommand`) connects to
  the proxy, runs its `IProxyConnector` (`ProxyConnector.For(settings)`) over that stream, and then, for a TLS
  endpoint, runs TLS inside the tunnel with the MUD's host name as the target host. `ProxySettings.None` or a
  setting without host and port (`IsEnabled` false) connects directly. `ToString()` shows the user name, never the
  password.
- Proxy failures throw `ProxyException` (an `IOException`) whose message starts with the proxy, e.g. "SOCKS5 proxy
  127.0.0.1:1080 refused the connection to mud.example:4000: host unreachable", "... rejected the user name or
  password", "Could not reach the SOCKS5 proxy ...".
- **SOCKS4** (`Socks4ProxyConnector`): the MUD host is resolved locally to IPv4; a name that does not resolve is sent
  to the proxy instead (SOCKS4a). `User` is the user id (empty if not set). IPv6 literals are refused (SOCKS4 has no
  IPv6). Reply codes 91-93 get readable messages.
- **SOCKS5** (`Socks5ProxyConnector`, RFC 1928): offers "no authentication", plus user name / password (RFC 1929)
  when `User` is set. The host is sent as a domain name (the proxy resolves it) unless it is an IPv4 or IPv6 literal.
  Reply codes 1-8 become messages ("host unreachable", "connection not allowed by the proxy's rules"...).
- **Telnet proxy** (`TelnetProxyConnector`, cMUD's "Telnet Proxy"): with `User` set it waits for a login prompt
  (`login:`, `username:`...) and sends the user, then for a password prompt and sends `Password` (if set). It then
  waits for the proxy to be ready (a prompt ending in `$`, `#`, `>` or `%`, or no output for `QuietTime`, 500 ms) and
  sends `ConnectCommand` (default `telnet %host %port`; `%host` and `%port` are replaced, case-insensitive) with CR LF.
  Telnet negotiation from the proxy during this phase is refused (DONT/WONT) so a login cannot stall. "Login
  incorrect", "access denied" and similar, or a second login prompt, fail with "... rejected the login". The proxy's
  output before the command is discarded; everything after it belongs to the MUD session: a read still pending when
  the command goes out is handed over, so the first bytes from the MUD are not lost.
- `ClientSessionOptions.ConnectTimeout` (30 s) and `ClientSessionOptions.Proxy` (null) configure the session's default
  transport, which reads them at each attempt: a change applies from the next connect. The status then reads
  "Connecting to host:port via SOCKS5 proxy proxyhost:port...". A session given its own transport factory ignores
  both.

## Telnet options (cMUD's Emulation page)

- `TelnetSessionOptions.EnableNegotiation` (cMUD "Telnet Options", on by default). Off, the session does no option
  negotiation at all: it never requests an option (`RequestOption` returns false) and does not answer WILL, WONT, DO or
  DONT, so NAWS, TTYPE, GMCP and the rest stay off. IAC sequences are still parsed and removed from the text (IAC IAC
  is still a byte 255), subnegotiations still reach GMCP, MSDP and Telnet triggers, and CHARSET requests are not
  answered.
- `TelnetSessionOptions.ExtraOptions` (empty by default): option numbers azMUD has no built-in handling for that it
  agrees to anyway (the server's WILL x is answered DO x, its DO x is answered WILL x), for custom protocols handled by
  Telnet triggers and #SENDSB.
- `TelnetSession.AcceptUnknownOption` (`Func<byte, OptionSide, bool>`) is asked about any other option without
  built-in handling. `ClientSession` sets it to accept an option when an enabled trigger has a Telnet state (the
  trigger's own type or one of its conditions) with that option as `Param`, on both sides. cMUD's ATCP example,
  `#trig {Char.Name (%w)} {#var CharName %1} "" {telnet|param=200}`, therefore answers the server's `IAC WILL 200`
  with `IAC DO 200`, and `IAC SB 200 Char.Name Zugg IAC SE` sets CharName to Zugg.
- Options with built-in handling (`TelnetSession.HasBuiltInHandling`: ECHO, SGA, TTYPE, NAWS, CHARSET, EOR, MCCP1/2/3,
  GMCP, MSDP, MSSP, MSP, MXP) are decided by their own `Enable*` switches on both sides; `ExtraOptions` and the hook do
  not apply to them, so an option switched off stays off and azMUD never agrees to a side it does not implement (such
  as echoing for the server).

## GMCP (`AzMud.Client.Gmcp`, `ClientSession.Gmcp.cs`)

The standard, cMUD's conventions and what is left to users are described in
[docs/reference/gmcp.md](../../docs/reference/gmcp.md). Nothing here is specific to one MUD.

- **Handshake.** When the server sends `IAC WILL GMCP` the client answers `DO` and sends
  `Core.Hello {"client":"azMUD","version":"<assembly version>"}` and `Core.Supports.Set [...]`. The list is
  `GmcpModules.Standard` (`Char`, `Char.Items`, `Char.Skills`, `Comm`, `Comm.Channel`, `Room`, `Group`, `Client.Media`,
  all version 1) with the profile's additions and removals (`GmcpSettings.AddModules`/`RemoveModules`). As in cMUD, a
  GMCP trigger on `core.hello` with "Trigger on Prompt" replaces the handshake (its script sends its own with
  #SENDGMCP); other `core.hello` triggers fire after it, which is where MUD-specific requests belong.
  `TelnetSession.GmcpSupports` follows every Core.Supports.Set/Add/Remove sent, so `ClientSession.GmcpSupports` is what
  the server was told. `SendGmcp` sends a Core.Supports payload that is a bare name or string as a one-element array.
- **Data.** `GmcpStore` keeps one tree per connection (cleared on connect). Each message is merged into the package's
  stored object as cMUD 3.23a+ does: the keys sent replace the stored ones, other keys stay; non-objects replace.
  Package names and keys match case-insensitively and keep the first casing (`char.vitals` and `Char.Vitals` are one
  package). Invalid JSON leaves the tree alone and goes to `Errors` (%gmcp_errors). `GmcpData` (IClientHost) is the
  merged JSON by package; `Gmcp.Get("char.vitals.hp")` walks it; `GmcpUpdated` reports old and new values.
- **Order for one message:** store → GMCP triggers with OnPrompt → the client (standard packages below,
  `GmcpReceived` for the mapper, the `onGMCP` and `gmcp.<Package>` events) → the other GMCP triggers. A GMCP trigger's
  `ScriptContext.Locals["%gmcp"]` holds cMUD's `module`, `package` (sub-package), `message`, `data` (after the merge)
  and `olddata`.
- **Standard packages handled by the client:** `Core.Ping` (with `GmcpSettings.PingSeconds` > 0 the client pings on a
  timer and sends the average round trip in the next ping; a server's own Core.Ping is not answered, which could
  loop); `Core.Goodbye` (the reason is shown); `Client.Media.Default/Load/Play/Stop` (`GmcpMedia` →
  `MediaRequested`, so the App's sound system plays them; `GmcpSettings.Media`, on by default).
- **Opt-in conveniences** (profile options, all off by default): `ChannelWindow` routes standard
  `Comm.Channel.Text {"channel","talker","text"}` to a named window (`{channel}` in the name gives one per channel);
  `VitalsGauges` shows a gauge per `x`/`maxx` pair of `Char.Vitals`; `Gauges` binds gauges to any GMCP paths
  (`HP = char.vitals.hp / char.maxstats.maxhp`). Gauges and status items can also use `%gmcp...` expressions.
- `GmcpSettings` is stored in `Profile.Options` under `azmud.gmcp.*` (`Load`/`Save`; defaults are not written).
  `azmud.gmcp.enabled=0` refuses GMCP for that profile. `ReloadGmcpSettings()` applies changes (the module list from the
  next connection).

## Built-in script events

`RaiseEvent` runs every enabled `EventSetting` whose `EventName` matches (case-insensitive) and then
raises `EventRaised`. For handlers, `%0` is all the arguments joined together, `%1..` are the
individual arguments, and `$params` are bound by position. The built-in events are:

| Event | Arguments |
|---|---|
| `onConnect` | profile/window name, host, reconnect flag (`0`/`1`) |
| `onDisconnect` | reason |
| `onGMCP` | package, json (an azMUD extension: cMUD has no GMCP events, only GMCP triggers) |
| `gmcp.<Package>` | package, json (azMUD extension, Mudlet-style; the name matches case-insensitively) |
| `onMSDP` | variable, json |
| `onMSSP` | (none) |
| `onGA` | (none; raised for IAC GA, not for IAC EOR) |

## Testing

`tests/AzMud.Client.Tests/Support/SessionHarness` sets up a `ClientSession` with a `ManualDispatcher`,
a `ManualTimeProvider`, an `InMemoryTransport` and a recording `FakeScriptEngine`.
`harness.Receive(...)` feeds server bytes synchronously, and `harness.Advance(...)` moves time forward.

`Session/ScriptHoldTests` runs the real zScript engine in a session (the test project references AzMud.ZScript): a long
script's variable updates finish before a trigger on text that arrived meanwhile fires, `#WAIT` and `#WAITFOR` let text
through, ESC releases held text, and a disconnect waits behind held data.

`Net/TcpSessionTests` uses real TCP instead: a local `TcpListener` that offers GMCP and sends GA prompts. It covers a
local disconnect (the server sees the socket close, and `Disconnected` is raised once), the server closing the
connection, a reset (RST) while the client keeps writing (EPIPE without SIGPIPE), a refused connection, and disposing a
session while data streams in (12 rounds, no unobserved task exceptions, no hang). `Net/ProxyTests` runs fake SOCKS4,
SOCKS5 and telnet proxies on local listeners: host names and IP literals, SOCKS4a, user/password and a wrong password,
reply codes, a telnet login with negotiation and the MUD banner right after the connect command, the connect timeout
with a proxy that never answers and with a TLS handshake that never completes, and a `ClientSession` connecting through
`ClientSessionOptions.Proxy`. `Telnet/TelnetEmulationTests` and `Session/TelnetTriggerOptionTests` cover the telnet
switches, extra options and the trigger-driven acceptance (with the real zScript engine for cMUD's ATCP example). `Session/ScriptNestingTests` covers
the nesting limit and the expression re-test guard. `Gmcp/GmcpStoreTests` covers the store (merging, case, errors),
the module lists, the settings and `Client.Media`; `Session/GmcpSessionTests` the handshake (profile modules, refusing
GMCP, the `core.hello` override and after-handshake triggers), trigger phases and variables, runtime Core.Supports,
Core.Ping, Core.Goodbye, Client.Media, channel routing and gauges.

`Ansi/VtScreenTests` drives the VT100 screen through the parser: cursor positioning and its limits, tabs, save and
restore with the colours, erase (and the erased cells' background), insert and delete, deferred wrap and DECAWM, the
scroll region, origin mode, the reports, the alternate screen, resizing and the DEC line-drawing set.
`Ansi/VtLineFlowTests` covers what reaches the lines: a status bar outside the region (painted with save and restore, or
with absolute moves), a prompt kept while it is painted, a top status bar, rows and padding, erase and the alternate
screen kept out of the scrollback, `Vt100` off and switched off, the change reports and split sequences.
`Session/VtSessionTests` runs a fake MUD with a status bar through a `ClientSession`: triggers see the room text and
not the status, the screen follows `SetWindowSize`, a new connection resets it, and DSR 6 is answered.
