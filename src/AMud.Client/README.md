# AMud.Client

This project is the session engine: the network connection, the telnet protocol, text decoding, MXP, ANSI,
line assembly, triggers, alarms and logging. It implements `AMud.Core.Scripting.IClientHost` for the script
engines. It uses no UI or platform-specific APIs, so the same code runs on macOS, Windows, Linux and iOS
(`IsAotCompatible` is on, and JSON is written with `Utf8JsonWriter` rather than reflection).

## Pipeline

```
ITransport (TcpTransport / InMemoryTransport)
  └─ Connection            background read loop + send queue; Connected/DataReceived/Disconnected
       └─ (posted to the script thread)
          TelnetSession    sans-IO: IAC, RFC 1143 negotiation, MCCP1/2 inflate, MCCP3, GMCP/MSDP/MSSP,
                           NAWS, TTYPE/MTTS, CHARSET, ECHO, EOR/GA → prompt markers
            └─ IncrementalTextDecoder   bytes → text (split multi-byte chars; invalid UTF-8 → Latin-1)
               └─ AnsiParser            escape sequences, SGR (16/256/truecolor), OSC 8, control chars
                  └─ MxpProcessor       (only while MXP is active) tags, entities, line modes
                     └─ LineAssembler   StyledLine runs → LineCompleted / partial (prompt) line
                        └─ ClientSession
                             MSP extraction → TriggerProcessor → LineAdded (unless gagged) → InsertAfter lines
```

Sending goes the other way: `SubmitInput` → `ICommandProcessor` (zScript: aliases, `#commands`,
speedwalks) → `Send` → OnInput triggers (these can gag or rewrite the command) → local echo →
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
- Exceptions are isolated: a failing script, trigger, alarm or posted action is reported through
  `Error()` (a red "Error: ..." line), and processing continues.

## Lines and prompts (zMUD behaviour)

- A complete line becomes a `LineContext`. MSP `!!SOUND(...)`/`!!MUSIC(...)` triggers are removed
  and raised as `MediaRequested`. Triggers then run and may gag or modify the line. The line is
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

- Patterns are compiled by the injected `IPatternCompiler`. The zScript engine supplies the zMUD
  pattern compiler, and it is adopted automatically when the engine implements the interface.
  Until then, `DefaultPatternCompiler` compiles regex patterns and treats zMUD patterns as literals
  (anchors `^`/`$` still work).
- Compiled regexes are cached by pattern. `NotifySettingsChanged()` refreshes the cache and the
  trigger list.
- Triggers are evaluated in priority order. The flags are OnLine, OnPrompt, OnInput, CaseSensitive,
  RepeatMatches, StopFurther, Temporary and MatchColor. MatchColor triggers match the ANSI text
  produced by `AnsiEncoder`, and positions and captures are mapped back to the plain text.
- The `ScriptContext` passed to a trigger script holds:
  - `Args`: `%0` is the match and `%1..%n` are the numbered groups.
  - `Named`: the named groups.
  - `Line`: the `LineContext`, with `MatchStart` and `MatchLength` set.
  - `Source`: the trigger.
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
  | Reparse | Re-tests the same line, and always advances. |
  | Expression | Fires when the expression is true. It is tested on entry, on each line, and on `NotifySettingsChanged(variable)`. |
  | Manual | Fires only through `SetCondition` or `Fire`. |

  Other entry points: `SetState` (#STATE), and `Suspend`/`Resume` (#SUSPEND/#RESUME).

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

## MXP (`AMud.Client.Mxp`)

- MXP starts on `IAC WILL/DO MXP` or `IAC SB MXP IAC SE`, or manually with `SetMxpEnabled`, and
  stops on `<MXP OFF>`.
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

  Any other value (from OSC 8) is a plain URL.
- `<DEST>` text goes to `WindowLineAdded`. If nothing handles that event, the text is shown in the
  main output.
- Entities marked `PUBLISH`, `<VAR>`, and elements with `FLAG="set x"` are stored as profile
  variables.

## Built-in script events

`RaiseEvent` runs every enabled `EventHandler` setting with that name (case-insensitive) and then
raises `EventRaised`. For handlers, `%0` is all the arguments joined together, `%1..` are the
individual arguments, and `$params` are bound by position. The built-in events are:

| Event | Arguments |
|---|---|
| `onConnect` | profile/window name, host, reconnect flag (`0`/`1`) |
| `onDisconnect` | reason |
| `onGMCP` | package, json |
| `gmcp.<Package>` | package, json |
| `onMSDP` | variable, json |
| `onMSSP` | (none) |

## Testing

`tests/AMud.Client.Tests/Support/SessionHarness` sets up a `ClientSession` with a `ManualDispatcher`,
a `ManualTimeProvider`, an `InMemoryTransport` and a recording `FakeScriptEngine`.
`harness.Receive(...)` feeds server bytes synchronously, and `harness.Advance(...)` moves time forward.
