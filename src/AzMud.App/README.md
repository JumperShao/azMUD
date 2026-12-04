# AzMud.App — desktop UI

Avalonia 12 / .NET 10 front-end for azMUD. MVVM with CommunityToolkit.Mvvm, compiled bindings everywhere
(`AvaloniaUseCompiledBindingsByDefault`), code-behind limited to view glue (key routing, focus, clipboard).

```
dotnet run --project src/AzMud.App              # shows the sessions list on startup
dotnet run --project src/AzMud.App -- --demo    # connects straight to the built-in fake MUD
dotnet run --project src/AzMud.App -- --connect "Profile name"
dotnet run --project src/AzMud.App -- --loopback   # real client session + mapper against an in-process GMCP test MUD
AZMUD_SCREENSHOT_DIR=/tmp/shots dotnet run --project src/AzMud.App -- --demo   # renders each screen to PNG and exits
AZMUD_LOG=1 dotnet run --project src/AzMud.App -- --loopback   # Avalonia warnings (binding errors) on stderr
AZMUD_DEVCONTROL_DIR=/tmp/demo dotnet run --project src/AzMud.App   # scripted, recorded demo (see DevControl below)
dotnet test tests/AzMud.App.Tests                  # headless (Avalonia.Headless.XUnit, xunit v3)
```

The app references AzMud.Core, AzMud.Client, AzMud.Import, AzMud.Mapper, AzMud.Mapper.UI, AzMud.ZScript and AzMud.Lua. Every
client session gets both script engines (see *Scripting* below).

## Layout

| Folder | Contents |
| --- | --- |
| `Session/` | `IMudSession` (UI-facing session adapter), `ISessionFactory`, `ClientMudSession` + `ClientSessionFactory` (real AzMud.Client sessions), `AutoLog` + `AutoLogDetector` (cMUD's AutoLog class and login detection), `AvaloniaScriptDispatcher` (UI thread = script thread), `LoopbackMud` (in-process scripted GMCP MUD + matching map, for `--loopback`, tests and the tour), `DemoSession` (fake MUD) + `DemoAnsi` |
| `Sound/` | `ISoundPlayer` / `ISoundPlayback` with `MacSoundPlayer` (`afplay`, `NSBeep`), `WindowsSoundPlayer` (winmm MCI, `MessageBeep`), `LinuxSoundPlayer` (`ffplay`/`paplay`/`pw-play`/`aplay`) and `NullSoundPlayer`; `SoundManager` (MSP/MXP rules, #PLAY, #BEEP, #MEDIA, downloads); `SoundList` (cMUD's MSP Sounds list) |
| `Spelling/` | `ISpellChecker` with `MacSpellChecker` (`NSSpellChecker` through the Objective-C runtime) and `HunspellSpellChecker` (WeCantSpell.Hunspell, the bundled en_US dictionary in `Dictionaries/`, SCOWL's permissive licence beside it); `CommandLineSpelling` (cMUD's command-line rules and Auto Correct); `AutoCorrectList` (the auto-correct list and its defaults); `ScriptSpellingRenderer` (the script editor's underlines) |
| `Preferences/` | the preferences registry: `PreferenceDefinition` (id, category, page, kind, default, scope, storage, target, timing), `PreferenceCatalog` (every preference, under cMUD's `%pref` IDs), `PreferenceService` (values, the session → All sessions → default fallback, change notification, `%pref`, profile migration), `ColorSchemes` (`ColorScheme`, `ColorSchemeLibrary`: the built-in and saved colour schemes), `PreferenceSecrets` (secret preferences in the credential store: the proxy passwords), `ConnectionPreferences` (the proxy preferences as the client's `ProxySettings`); see *Preferences* |
| `Scripting/` | `SessionScripting` (a session's zScript + Lua engines, per-profile folders), `ZScriptBridge` (Lua's `IZScriptBridge` over `ZScriptEngine`), `ScriptAssistance` (the script editor's code completion, hints and F1 topic; + `ScriptLinks.cs`: the links from names to settings), `ScriptText` (code and string/comment masks, foldable blocks, indentation guides, brace matching), `ScriptFormatter` (Reformat script, with `ScriptFormatOptions`: cMUD's `pp…` preferences) |
| `Mapping/` | `SessionMapper`: one session ↔ its map (open/create/save, GMCP/MXP/text room data, failure messages, movement, mapper events, Fast/Safe/Slow walking, per-profile `MapperSettings`) |
| `Output/` | `OutputBuffer` — ring-buffer scrollback addressed by absolute line index, plus the prompt/partial line (lines already shown can be replaced and removed); `OutputFormatter` (text, ANSI and HTML for copying and saving); `OutputTimestamps` (the timestamp column's text: `%time` format or delta); `OutputUrls` (web addresses in plain text, link segments, link tooltips) |
| `Input/` | `KeyNames` (Avalonia key → zMUD notation), `IKeyMacroHandler` + `ProfileKeyMacroHandler` (macro Send/Append/Daisy chain), `CommandHistory`, `WordCompletionIndex`, `ICommandLineController` / `ICommandLineEditor` / `ICommandLineText` |
| `Controls/` | `ButtonCanvas` (buttons at their Left and Top: Auto Position off, floating buttons), `MudTextView` (virtualized output renderer), `MudOutputView` (scroll bar, split-screen scrollback, "more below" indicator, NAWS size, the VT100 status panes and full screen), `CommandTextBox`, `ScriptEditor` (AvaloniaEdit wrapper: highlighting with the editor colour preferences, error underlines, caret, completion, the hint line, folding with indentation guides, brace matching, F1), `StyledTextBlock` (a `StyledLine` in a `TextBlock` with clickable MXP links: status items, the status window), `KeyCaptureBox` (the map control is `AzMud.Mapper.UI.MapView`) |
| `ViewModels/` | `MainWindowViewModel` (the window: session tabs, menu commands), `SessionViewModel` (+ `SessionViewModel.Features.cs`, `SessionViewModel.AutoLog.cs`, `SessionViewModel.Preferences.cs`, `SessionViewModel.Reconnect.cs` (auto-reconnect), `SessionViewModel.Output.cs` (timestamps, links, the output's right-click menu), `SessionViewModel.CommandLine.cs` (the parse toggle, F1, Ctrl+K, the history and window Tab expansions), `SessionViewModel.Debugger.cs` (the debugger's sources), `SessionViewModel.Layouts.cs` (Load/Save Layout), `SessionViewModel.Windows.cs` (#MAKEWINDOW, a capture window's command line and status bar), `SessionViewModel.QuickCreate.cs` (a trigger or alias from the selection, Define Macro, Record Path): one tab), `DefineMacroViewModel`, `CommandLineClock` (the command line's clock and the column number), `ExportSettingsViewModel` (File › Export Settings), `ScriptCheck` + `ScriptCheckViewModel` (the syntax check and the Syntax and Compatibility Report; + `SettingsEditorViewModel.SyntaxCheck.cs`: Ctrl-K in the editor), `DisplaySettings`, `FindViewModel`, `DebuggerViewModel`, `HelpViewModel`, `CommandInputViewModel`, `SessionsViewModel`/`ProfileItemViewModel`, `AutoLogWizardViewModel` (+ `IAutoLogDialogs`), `SettingsEditorViewModel` (+ `.Panels.cs`: tabs, filters, packages, XML; `.Undo.cs`: Undo and Redo; `.TreeMenu.cs`: the tree's right-click menu, with `DestinationPickerViewModel` for its Copy to / Move to) + `SettingNodes.cs` (one node VM per `SettingKind`, drafts) + `SettingTreeRows` (the tree flattened into the rows the window lists) + `SettingEditorSupport.cs` (`SettingFactory`, `SettingSnapshot`), `CompiledCode.cs` (`ScriptAnalysis`, `LuaSyntax`, `AstPrinter`), `PatternWizardViewModel`, `TriggerTesterViewModel` (+ `PatternTesting`: the Test Pattern tab), `ScriptWizardViewModel` (+ the step view models), `MapperViewModel` (wraps Mapper.UI's `MapViewModel`; + `.Features.cs`: location markers, Merge Rooms, favourites, room and zone scripts, image export; + `.Menu.cs`: the map panel's cMUD menus), `MapperWindows.cs` (`MapPropertiesViewModel`, `PortalsViewModel`, `RoomListViewModel`: Map Properties, Portals, the spreadsheet view), `MapperDialogs.cs` (`IMapperDialogs`, `ZonePropertiesViewModel`, `MoveRoomsViewModel`, search/zone-list/colour items), `RoomPropertiesViewModel`, `ReportViewModel` (a text report to copy or save: the Compatibility Report), `PreferencesViewModel` (+ `PreferenceItems.cs`: one editor view model per kind of value, the category nodes), `ButtonBarItemViewModel` (+ `ButtonMenuItemViewModel`, `ButtonStateViewModel`), `ButtonBarViewModel` (one of the four bars; + `ButtonStackViewModel`, `ButtonBarGaugeViewModel`, `ButtonAppearance`: cMUD's button options), `SessionUi` (the `IClientUi`), `NamedWindowViewModel`, `StatusStripViewModel` (+ `GaugeViewModel`, `StatusItemViewModel`, `StatusWindowViewModel`), `SessionViewModel.StatusBar.cs` (MXP gauges and stats, the timers, the button bars, the named windows' display) |
| `Docking/` | `SessionLayout` (a tab's dock layout: the output document and the tools around it), `SessionTools` (the dockables: `OutputDocument`, `MapTool`, `NamedWindowTool`, `StatusStripTool`, `StatusWindowTool`, four `ButtonBarTool`s, `DebuggerTool`; tool and dock ids), `SessionDockFactory` (Dock's factory per tab), `LayoutState` (the saved layout, `ILayoutStore`, `FileLayoutStore`, `MemoryLayoutStore`, source-generated JSON; named layouts and the default layout), `MakeWindowOptions` (#MAKEWINDOW's options and coordinates), `CmudLayoutImport` (cMUD `.xly` files), `DockSetup` (app-wide Dock settings) |
| `Views/` | `SessionView` (one tab's content: a `DockControl`), `OutputDocumentView` (find bar, output, #MESSAGE, #IMAGE, command line), the tool views (`NamedWindowView`, `StatusStripView`, `StatusWindowView`, `ButtonBarView`, `DebuggerView`; the map is `MapPanel`), `DockViewLocator` (builds them), `ToolHostWindow` (a floating tool's window), windows (`MainWindow`, `SessionsWindow`, `AutoLogWindow`, `HelpWindow`, `SettingsEditorView` (the package editor's pane: the session's Package Editor tool, and `SettingsEditorWindow`'s content, a window of its own for the tests; + `SettingEditorTemplates.axaml`, `NodeTemplateSelector`, `PatternWizardView`, `TriggerTesterView`, `ScriptWizardView`, `PackageEditorTreeMenu` and `SettingDestinationPicker`: the tree's right-click menu), `RoomPropertiesWindow`, `ZonePropertiesWindow`, `MoveRoomsWindow`, `MapPropertiesWindow`, `PortalsWindow`, `RoomListWindow`, `PreferencesWindow`, `ReportWindow`, `ExportSettingsWindow`, `ScriptCheckWindow`, `McpEditorWindow`, `DefineMacroWindow`, `WindowOptionsWindow`), `MapPanel` (mapper menu bar, main toolbar, zone row, Draw toolbar, nearby pane, room search, map, status bar with the tracker, hints and direction queue; docked or floating), `MainMenu` and `PackageEditorMenu` (the NativeMenu builders of the session window and the package editor; + `ScriptMenuBar`: the session window's Scripts menu; `NativeMenuMirror`: the map panel's menu copied to a floating map window's macOS menu bar; `PaneMenuItems`: the package editor's menus as its own row; `FocusedPaneMenuBar`: the docked editor's menus as the session window's macOS menu bar while it has the keyboard), `WindowService` (implements `IWindowService`, `IScriptDialogService` and, in `WindowService.Mapper.cs` and `WindowService.AutoLog.cs`, `IMapperDialogs` and `IAutoLogDialogs`), `ScriptDialogs` (the #PROMPT/#PICK/#YESNO windows), converters, `DevScreenshotTour` |
| `Claude/` | the Claude assistant (see *The Claude assistant*): `ClaudeLocator` + `ClaudeIntegration` (finding `claude`), `ClaudeArguments` (the command line), `ClaudeRunner` (`IClaudeRunner`, `ClaudeProcessRunner`: stream-json), `McpBridge` + `McpBridgeHost` (the relay and its Unix domain socket), `AzMudMcpServer` (the tools), `ClaudeContext` (the snapshot, `ScrollbackMasker`), `ClaudeReference` (the documentation), `ClaudeProposals` (proposals to settings), `ClaudeSimulator` (the sandbox), `ClaudeLiveSession` (Allow / Deny for the live session), `ClaudeProbe` (probes: watchers, the collector, the per-conversation results), `ClaudePrompts` |
| `Services/` | `IProfileStore` + `NativeProfileStore` (session folders, AzMud.Import native JSON), `CredentialProfileStore` + `ICredentialStore` (`KeychainCredentialStore`, `WindowsCredentialStore`, `SecretToolCredentialStore`), `ProfileLibrary` (the single in-memory set of profiles), `PackageLoader` (#LOAD, the profile's packages), `CmudSessionList` (cMUD's `sessions.db`), `HelpLibrary` (the embedded `docs/reference`), `ImageLoader`, `ProgramLauncher` (#LAUNCH), `IClipboardService`, `AppPreferences` + `JsonPreferencesStore`, `IWindowService`, `IScriptDialogService`, `IImportService` + `CmudImportService`, `AppPaths`/`SessionPaths`/`SessionFolders` (where data lives), `AppDataMigration` (the old app-data folder), `PackageLibrary` (shared packages), `PackageExport` (writing a package back, exports), `PlatformInfo`, `AppInfo` (version for the About box, from the assembly's informational version), `SampleProfiles`, `CrashReporter` (crash and error logs, the abnormal-exit notice), `BackgroundActivity` (no App Nap while connected), `CmudConfigColors` (an imported package's window colours from its `config` rows) |
| `Styles/` | `Theme.axaml` — **every** colour/brush, per theme variant (Light/Dark), the dock chrome's `Dock*` tokens included; `Controls.axaml` — control styles referencing those resources; `Dock.axaml` — the dock chrome (tool menu, document tabs, floating windows, splitters); `ToolbarIcons.axaml` — the main toolbar's icons; `EditorIcons.axaml` — the package editor's setting-kind, toolbar and right-click menu icons |
| `Assets/` | `Highlighting/ZScript.xshd`, `Highlighting/Lua.xshd` for the script editor; `AppIcons/<id>.ico` and `<id>.png`, the app icons to choose from (written by `build/icon/IconRender`; see App icon) |

`App.axaml.cs` is the composition root.

## The session adapter: `IMudSession`

```csharp
public interface IMudSession : IDisposable
{
    Profile Profile { get; }
    bool IsConnected { get; }

    event EventHandler<StyledLine>? LineAdded;       // completed line, after triggers (gagged lines: not raised)
    event EventHandler<StyledLine?>? PromptUpdated;  // current partial/prompt line; null clears it
    event EventHandler? OutputCleared;               // #CLR
    event EventHandler? Connected;
    event EventHandler<string?>? Disconnected;       // optional reason
    event EventHandler<bool>? EchoModeChanged;       // true = server echo on (password): mask input, skip history
    event EventHandler<string>? StatusChanged;       // status bar text

    void Connect(string host, int port);
    void Disconnect();
    void SubmitInput(string text);                   // command line text (may contain '\n' from Shift+Enter)
    void RunScript(string code, ScriptLanguage language);   // macros, buttons
    void SetWindowSize(int columns, int rows);       // NAWS, debounced by the UI
    void NotifySettingsChanged(SettingItem? item = null);   // from the settings editor
    void AbortScripts() { }                          // ESC
}

public interface ISessionFactory { IMudSession Create(Profile profile); }
```

Contract details:

* **Threading** — events may be raised on any thread (real sessions raise them on the UI thread, see below).
  `SessionViewModel` queues them and applies them on the UI thread in order, batching consecutive `LineAdded` into
  one buffer append (so floods are cheap). Methods are called on the UI thread and must not block.
* **Prompt model** — `PromptUpdated` sets the line shown after the last completed line (replaced in place on each
  update). `LineAdded` implicitly clears it; if the prompt should stay in the scrollback (typical MUD behaviour),
  the session raises `LineAdded` with it before the next output. Don't mutate a `StyledLine` after raising it —
  the UI caches a layout per line instance (clone instead).
* **Local echo** of typed commands is the session's job (it knows aliases/#commands/password mode).
* **Links** — runs whose `TextStyle.Link` is set are underlined and clickable. `http(s)`/`mailto` links open in
  the browser; anything else is sent through `SubmitInput` (MXP `<send>` semantics).

### Real sessions and threading

`App.SessionFactory` is a `ClientSessionFactory`: every non-demo profile gets an AzMud.Client `ClientSession` wrapped in
`ClientMudSession`, plus a `SessionMapper`. `Configure` hooks run for each new `ClientSession`; the factory's own hook
attaches the script engines (`new ClientSessionFactory(scripting: false)` leaves them out). Profiles whose host is `loopback.azmud.invalid` connect to the in-process `LoopbackMud`.

**The UI thread is the script thread** (cMUD's model): sessions are created with `AvaloniaScriptDispatcher`, so the
telnet/ANSI/MXP pipeline, triggers, scripts, the mapper and the UI share one thread and the single-threaded map model
is rendered without locking. Network I/O stays on background tasks, and `ClientSession` posts each network event to the
dispatcher in order. The dispatcher posts at `DispatcherPriority.Background` (below input and rendering), and
`SessionViewModel.Flush` works in 8 ms slices and re-posts itself, so a flood cannot starve the UI. Measured with
`tests/AzMud.App.Tests` (`Flood_ThroughClientSession_…`: 40 000 lines through `ReceiveData`) and the screenshot tour
(50 000 lines through the loopback transport): about 55–70 k lines/s, lines complete and in order, appended in batches
of about 2 000, and input-priority work waits ~2 ms on average. The longest stalls (up to ~120 ms) are GC pauses:
our own jobs stay at about 10–25 ms.

A read from the network (up to 16 KB, a hundred and more lines of a fight) is processed in pieces of
`ClientSessionOptions.ReceiveSliceBytes` (2 KB), each a job of its own posted in order, so keys and frames get the UI
thread between them. `OutputFloodBenchmarkTests` measures the whole pipeline with an Aardwolf-like profile (gags,
`#CAPTURE` to named windows, `#CW`, `#SUB`, a prompt trigger feeding `#STATUS` and a gauge, the window rendered at ~60
frames a second) and what a scrollback line costs. On an M-series Mac under load, against the code before these
measurements: input waits 2–3 ms on average instead of 8–10 ms, 4.2 KB allocated per line instead of 10.7 KB (half
the collections and GC pause time), and a scrollback line takes 341 bytes instead of 831 (66 characters of text).
Lines are stored compactly (`StyledLine`: the text as one string and 16 bytes per run, with the styles shared by all
lines), so a line's `Text` costs nothing, and a copy (`Clone`, #CAPTURE) shares the text. An output view keeps the
layouts of a few screens of lines (about 13 KB each), not of every line a flood scrolled past.

## Scripting

`ClientSessionFactory` attaches a `SessionScripting` to every client session (a `Configure` hook):

* A `ZScriptEngine` is registered first, so it becomes the session's `ICommandProcessor` (typed input: aliases,
  `#commands`, speedwalks) and `IPatternCompiler` (zMUD trigger patterns). A `LuaScriptEngine` is registered next.
  `#LUA`, Lua-language settings (triggers, aliases, events, macros, buttons) and Lua `#FUNCTION` bodies called from
  zScript (`@f()`) reach the Lua engine through `IClientHost.RunScript`/`GetEngine(Lua).Run`; zScript functions called
  from Lua (`zs.execfunc`) go back through the bridge.
* `ZScriptBridge` implements Lua's `IZScriptBridge` over zScript's public API: `zs.cmd.*` (`ExecuteCommandAsync`;
  names and abbreviations resolved through `Parse`; setting commands return the created/changed setting),
  `zs.func.*` (`CallFunction`), `zs.sys.*` (`GetPredefined`), `zs.execfunc` (`CallUserFunction`) and
  `zs.eval`/`azmud.eval` (`EvaluateExpression`). Lists and records cross as .NET lists and dictionaries.
* Session folders: `~/.azMUD/sessions/<session>/` (see *Where azMUD keeps your data*). `data/` in it is zScript's
  `DataDirectory` (`#FILE`, `#READ`, `#SQLDB`, record databases, `%getglobal`, `#LOAD`, `#IMAGE`), `scripts/` is Lua's
  `ScriptsDirectory` (`require`, `dofile`), `logs/` holds logs and `sounds/` sounds. `SessionScripting.Attach` creates
  them and marks the folder in use (`SessionFolders.Use`), so renaming the session does not move it under the engines.
  Lua also searches the data root's `common/` folder after the session's own scripts, so one copy of a library can serve
  every session. `ClientSessionFactory.DataDirectory` changes the root (the tests use a temp folder).
* Events: `onLoad` is raised once before the first connect, `onConnect`/`onDisconnect` by the client session and
  `onExit` when the session closes; handlers in either language run. Settings-editor edits call
  `NotifySettingsChanged`, which drops the engines' caches (`IScriptEngine.SettingsChanged`).
* Disposal: `ClientMudSession.Dispose` aborts running scripts, disposes the Lua engine (removing its callback
  settings), saves the map and clears `ClientSession.Ui`.
* Movement: zScript reports every sent command to `IMapService.NotifyMove`, so `SessionMapper`'s typed-line fallback
  switches itself off (no double moves; see *Mapper*).

### The UI for scripts (`SessionUi : IClientUi`)

`SessionViewModel.ConnectTo` sets `ClientSession.Ui` to a `SessionUi` for the session. It implements every `IClientUi`
member; only `LockAsync` (#AFK) keeps the interface's default, a password prompt repeated until the password matches,
which is already a real dialog here.

| Member | What the app does |
|---|---|
| `WindowText`, `OpenWindow`, `CloseWindow`, `ClearWindow` (#WIN/#WINDOW, #CAPTURE, #MAKEWINDOW, #CLOSE, MXP `<DEST>`) | `NamedWindows`: created on first text, each a dock tool (a `MudOutputView`), docked below the output by default and tabbed with the other windows there; it can be moved, floated or pinned like any tool (see *Dock layout*), and its × closes it. #MAKEWINDOW's options place it (see *#MAKEWINDOW* under *Dock layout*). |
| `RedirectOutput` (#MAKEWINDOW name redirect) | MUD lines go to that named window until `_top`/`_previous`. |
| `WindowNames` | this session's window name, the other sessions' and this session's named windows. |
| `ExecuteInWindow` (#EXECWIN, `name:cmd`, `:name:cmd`) | the session whose window name (or profile name) matches runs the commands as though typed; with the focus its tab becomes the active one. Other names are named windows of this session (the engine handles them). |
| `ExecuteInAllSessions` (#ALL) | every open session runs the commands (this one too); false with one session. |
| `OpenSession` (#SESSION) | a saved session by name or character, or a new session to host and port, in a new tab. |
| `RenameWindow` (#NAME), `FocusWindow` (`::cmd`), `ActiveWindow` (%curwin), `SessionNumber` (%sessionnum, %windowid) | the tab's window name (the tab shows `name (profile)`), activating tabs, the active tab's name (null for this one), the tab's number. |
| `AutoHide` (%autohide) | a named window's tool (0 hides it, 1 shows it where it was, -1 shows it for 3 s; a floating one stays) or the map panel (`mapper`/`map`: closes and opens it); null for other windows. |
| `ShowMessage` (#MESSAGE), `SetCommandLine` (#INPUT), `OpenUrl` (#URL) | a popup over the output; `CommandInputViewModel.SetText`; the browser (`http://` is added when there is no scheme). |
| `ExecuteCommand` (#CMD) | cMUD internal command names (Reconnect, Disconnect, CloseWindow, Log, NewLog, CloseLog, Clear, Find, Freeze, Debugger, Aliases/Triggers/… → settings editor, Pref… → preferences, AutoMapper, SaveSession, About, Help, Exit…); unknown names return false. |
| `PromptAsync`, `PickAsync`, `YesNoAsync` | real modal dialogs (`ScriptDialogs`, shown by `WindowService` as `IScriptDialogService`); the zScript interpreter awaits them without blocking the UI thread. |
| `SetStatusItem`, `UpdateGauge` (#STATUS, #STWIN, #GAUGE, GMCP gauges) | the status strip under the output: a bar per `Gauge` setting and gauge button (value/max evaluated with zScript, low colour at or below the low value, the caption expanded, `@who HP`; a click runs a gauge button's command) and a text per `StatusBarItem` in its `%ansi` and MXP colours (a click on an MXP link runs it); #STWIN items go to the status window tool. It refreshes when the session reports a settings change and every second. A failing expression is reported once and skipped until it changes. MXP `<GAUGE>` and `<STAT>` add gauges and items that follow the MUD's entities (`MXPGauges`, `MXPStatbar`). |
| `IsLogging`, `StartLog`, `StopLog`, `WriteLog` (#LOG, #WRITELOG) | `ClientSession.StartLog`/`Log`; relative names go to the profile's `logs/`; `.html` → HTML, `.ans` → ANSI, else text. |
| `SaveSettings` (#SAVE) | saves the profile through the `ProfileLibrary`. |
| `ReplaceLine`, `RemoveLines` (#PSUB/#PCOL with YStart/YEnd, #GAG -n) | the line of `RecentLines` takes the edit in place (so a second edit and %line see it) and the output redraws it; #GAG -n removes the lines from the output. Both are queued behind the session's pending output, so they find lines shown a moment ago. |
| `SetFrozen` (#FREEZE, View › Freeze Output) | the output stops scrolling (the split pane shows the live text, the indicator says "❄ Frozen", the status bar FROZEN); sending a command does not unfreeze it, scrolling to the end does. |
| `SetWordWrap` (#WRAP [col]) | word wrap off (long lines scroll sideways) or at a column, per session. |
| `ShowImage` (#IMAGE) | cMUD's popup: an image pane at the top right of the output (× closes it). `ImageLoader` loads local files and http(s) URLs in the background, at most 16 MB and 8192 px a side. MXP `<IMAGE>` is drawn in the line instead (see Output). |
| `SetIconState` (%iconstate) | a coloured dot on the tab and a badge on the window icon (2 green, 3 red, 4 yellow; macOS shows the Dock icon from the bundle, so there only the tab shows it; the Dock's badge is `Activity`'s, see Sessions and tabs). |
| `ClipboardText` (%clip) | the Avalonia clipboard; reading waits (a nested dispatcher frame, at most 1 s) because the clipboard API is asynchronous. |
| `LaunchProgram` (#LAUNCH) | never runs a program: the command line is searched for a URL, a folder or a document (absolute or relative to the profile folder) that is not an executable type and has no execute bit, which the system's default handler opens (`#LAUNCH "notepad.exe notes.txt"` opens notes.txt). Otherwise false. |
| `EditSetting` (#EDITOR) | the settings editor with the item selected (hidden classes are shown when it is in one). |
| `ShowHelp` (#HELP) | the command reference window (see *Help*). |
| `Preference` (%pref) | the preferences registry (`PreferenceService.Script`, see *Preferences*): cMUD's IDs and azMUD's own, stored where cMUD keeps them (app-wide ones in `azMUD.json`, the others in the session) and applied at once; null for ids the registry does not know (the engine handles those, else keeps them as `pref.<id>`). |
| `SetSystemStyle` (#STYLE 0-4) | 0: the output's colours, font and size (this session); 1: azMUD's information messages; 2: the command echo (`LocalEchoStyle`); 3: the timestamp column's colour; 4: link colour (MXP links and web addresses). |
| `SelectedText`, `ClickedLine`, `ClickedWord`, `ClickedColumn`, `MenuCaption` (%selected, %selline, %selword, %selpos, %caption) | the command line's or output's selection; the last right-click in the output (`MudTextView.LastClick`, which also has the link under the pointer); the caption of the button-menu item, output-menu item or link whose command runs. |
| `LoadPackage`, `UnloadPackage`, `GetPackages`, `SetPackages` (#LOAD, #UNLOAD, %packages) | see *Packages*. |
| `ShowDebugger`, `DebugMessage` (#DEBUG, #WATCH) | see *Script debugger*. |

## Mapper

`SessionMapper` (`Mapping/`) connects a session to its map:

* **Opening.** When a session starts and `Profile.MapFile` exists, the map is loaded on a worker thread and attached
  on the UI thread: `ClientSession.Map` is set and `MapService.ApplyProfile(Profile)` merges the profile's enabled
  direction settings (`Profile.Active<DirectionSetting>()`) over the map's DirTbl and loads the enabled location markers
  (`LocationSetting`s); the map's `.ini` preferences are applied; the speedwalk character comes from `Profile.Syntax`.
  A missing file is reported, and the panel offers Open Map… / New Map….
* **Where maps live.** New Map creates `map.dbm` (then `map (2).dbm`…) in the session folder, without a file dialog.
  Open Map uses the chosen file **in place**, because several sessions may deliberately share one map. Import Map asks:
  **Copy into Session** (the default, also when the dialog is dismissed) copies the map and its `.ini` into the session
  folder (`SessionMaps.CopyIntoSession`: a copy with the same contents is reused, an edited one is never overwritten)
  and opens the copy, so the original cMUD file is never written; **Use Original File** opens it in place. Importing a
  cMUD session folder copies its map the same way. `Profile.MapFile` is saved relative when the map is inside the
  session folder and absolute otherwise.
* **Remembered location.** Each session keeps its last known room in its own profile, not in the map: a location
  marker (`LocationSetting`, cMUD's kind 14) named `lastroom` with the room key in `RoomId` and the map's identity in
  `MapGuid` (a `.dbm` has no GUID, so it is the map's canonical path), plus the room's vnum (`azmud.mapper.roomVnum`).
  It is updated on every room change, on disconnect and when the map closes, and the profile is saved in the
  background a few seconds later (`ProfileLibrary.MarkDirty`). When the map opens, the room is restored before any
  room data arrives, so a MUD that sends no GMCP or MXP still shows the character where they were: the marker's room
  when it belongs to this map and still exists, else the room with the remembered vnum (a rebuilt or different map of
  the same MUD), else the room key of older versions (`azmud.mapper.room`), else the profile's first other location
  marker. GMCP `Room.Info` or MXP room tags, when they arrive, override it (also the cached GMCP `Room.Info` when the map
  finishes loading after the MUD has already sent it).
* **Shared maps.** Sessions of one process that open the same `.dbm` share one in-memory `MapDatabase`
  (`SharedMapRegistry`, keyed by the canonical path, reference counted): an edit or an automapped room made by one shows
  at once in the other's view. Each session still has its own `MapService` on it, so its own tracker (current room),
  walker, undo history and view state. Saves go through the registry one at a time and only write when there are
  changes; the map is saved and dropped when the last session closes it. While a map is open, `<map>.azmud-lock` next
  to it names the process. When another running azMUD holds the map, it opens read-only with a warning in the status
  bar instead of two processes overwriting each other; a lock left by a process that no longer runs is taken over.
* **Room data.** Where rooms come from is the profile's capture method (Map Preferences › Configuration › Room data, `MapperSettings`): **Auto**
  (the default) uses GMCP `Room.Info` when the MUD sends it, else MXP room tags, else the plain-text capture; **Gmcp**,
  **Mxp**, **Text** and **Scripts** (`#TAG` only) force one. GMCP `Room.Info` → `MapService.OnGmcp` path (tracker). MXP
  room tags (`<RName>`/`<RDesc>`/`<RExits>`/`<RNum>`, and elements with `FLAG="RoomName"`…) are accumulated with
  `RoomTagAccumulator` and completed on the prompt (or when the next room name starts). Once a connection has sent GMCP
  room data, MXP tags and text are ignored; once it has sent MXP room tags, text is. The **text capture**
  (`ParagraphRoomCapture`, attached to the tracker so `#NOMAP` lines reach it) reads every displayed line with its colours
  and the prompts, configured as cMUD's mapper is: room-name colour (`bold yellow`, `#RRGGBB`, a zMUD colour number,
  resolved with the session's ANSI palette), line in the paragraph or pattern, match after a prompt, Parse vNUM,
  description on/off, exit-line pattern, exits first, prompt pattern/char/auto-detect, blank lines. It reports rooms
  without a queued move too, so `look` and the first room after connecting locate the player (the tracker only
  relocates on a unique name and description). `#TAG` (`IMapService.TagRoom`) rooms are completed on the prompt
  (`MapService.CompleteTaggedRoom`).
* **Failed moves.** Every line from the MUD is checked against the profile's failure patterns ("Alas, you cannot go that
  way", "You can't go that direction", "There is no exit in that direction", "The door is closed" by default): a match
  while moves are queued cancels the last one, like a `#NODIR` trigger, so Map mode does not create a room and tracking
  stays in sync.
* **Room scripts.** cMUD 3 room folders (`RoomFolders` in AzMud.Mapper): on every room change the folder of the room
  left is disabled (OnDisable) and the folder of the room entered enabled (OnEnable), before `onRoomEnter`. When the map
  is attached, legacy `All` room scripts of the map are copied into new room folders (the profile is then saved), and the
  other rooms' folders are switched off. A legacy script added to the map later, with no folder, still runs on entry.
  `ExecuteRoomScript(room)` is Execute Room Script (disable, then enable).
* **Events.** `onRoomEnter` (after the room scripts), `onRoomCreate`,
  `onRoomWalk` (walking through a room on the path) and `onWalkEnd`. `%1` is the room (key or vnum per room mode).
  cMUD passes no arguments, so this is an addition.
* **Map mode** creates rooms through the tracker. In an empty map, the first observed room is created at 0,0.
* **Saving.** The map is saved on disconnect, when the last session using it closes, and every minute when it has
  changes (`AutoSaveInterval`). Tools › Map › Save Map saves it on demand.
* **Walking** (double-click, "Speedwalk to room", the search results): computes the path (door commands included per
  AutoDoor) and walks it with a `MapWalker` in the walk mode (toolbar or Map Preferences › Speedwalking; stored per profile and
  mirrored to `%walkmode`, else the map's `MapSpeed`, Safe by default). **Fast** and **Safe** send every step at once: with a
  command processor as one speedwalk string (`.3en`) through the session input, so aliases and speedwalk processing
  apply; without one each command is reported to the tracker and sent. Fast then jumps the marker to the destination;
  Safe lets the MUD's room data move it. **Slow** sends one step and waits for the room to be confirmed (room data or
  `#OK`) before the next; a failure message pauses the walk (▶ resends the step, cMUD `#STEP`), as does a step not
  confirmed within the slow-walk timeout (or the step is confirmed, per the preferences). With the map's Wait for prompt
  in SLOW (SAFE) speedwalking, the next step (burst) goes on the prompt after the room is confirmed (`SessionMapper`
  reports prompts, prompt lines and, with Allow blank line…, blank lines to `MapWalker.OnPrompt`; no prompt within the
  timeout, it goes anyway). Automatic step confirmation (`MapStepConfirm`) decides what confirms a Safe or Slow step:
  the room's name, the first line of its description, or only `#OK`. A walk longer than the map's `WarnWalkSteps`
  asks first (Warn about long speedwalks; `SessionMapper.ConfirmLongWalk`, `WalkResult.Confirming`). The path is
  highlighted until you arrive, teleport or leave it (Highlight speedwalk path, `ShowPath`); `#PATHHIGH` highlights are
  shown when no walk is running. With Update map on each step off (cMUD's default) the view does not scroll during a
  Safe or Slow walk and goes to the marker at its end (`MapViewModel.HoldFollow`).

`MapperViewModel` wraps Mapper.UI's `MapViewModel`. `MapPanel` hosts the Mapper.UI `MapView` with:

* a **menu bar** laid out as cMUD's AutoMapper window menus (`MapperViewModel.Menu.cs`). It is an Avalonia `Menu` inside
  the panel, so it is there whether the map is docked, tabbed or floating; except in a floating window on macOS, where
  the menus are in the menu bar at the top of the screen while that window is the key window, followed by a Window menu
  (Minimize ⌘M, Zoom, Main Window), and the panel's row hides (`ToolHostWindow.UpdateMenuBar`; the application menu,
  azMUD › About, Preferences, Quit, stays). That native copy is made from the panel's menu (`NativeMenuMirror`: the one
  definition stays in `MapPanel.axaml`, hidden but in the tree, so its bindings stay live): each native item runs its
  panel item as `#MENU` does, and its enabled state (the item's, its submenu's, its command's CanExecute), check or
  radio mark, visibility and tooltip follow the panel item. The Ctrl shortcuts are not menu key equivalents there (the
  panel handles them, after the macros, as docked). A floating window showing another tool in front of the map (a
  tabbed dock) has the session's menu bar. Toggles are check items and choices radio items, their marks following the
  view model:
  * **File**: New, Open…, Save As… (saves the map, copies it with its `.ini` and switches this session to the copy;
    sessions sharing the old file keep it), Off / Follow / Map (the mapper mode), Exit (closes the panel; the map stays
    open for the session);
  * **Edit**: Move… (the Move dialog for the selection), Move Rooms to Zone… (a list of the zones, New Zone… first),
    Merge Rooms, Delete, Add Link (links the two selected rooms both ways), Add Room (edit mode with the Room tool), Find
    Room (the room search field over the map), Portals… (the map's `PortalTbl`: rename, cost, type, on/off for pathing, remove, add one to the
    selected or current room; OK applies it as one undo step. The **Type** is Portal (not used from No Portal rooms) or Recall (not
    used from No Recall rooms; a new `recall` or `home` starts as Recall), kept in azMUD's bit of `PortalTbl.Flags` only where the
    command alone would not give it; the **Cost** is what the path finder counts for it, at least 1: give `recall` a high one), Room Properties…, Map Properties… (Map Preferences at
    Appearance, below);
  * **View**: Toolbars ▸ (cMUD's bars: Main Toolbar; Draw, the drawing tools while the map is edited; Tracking, the
    status bar's tracked location; Room Name, the current room in the status bar; Zone, the zone row; hidden ones are
    kept per session in `azmud.mapper.toolbars`), Grid ▸ (Grid, Snap to Grid: the map's `ShowGrid` and `Snap`), Show
    Panels (the nearby pane), Drag to Select Rooms (`DragSelect`: off, a drag on empty space
    in edit mode scrolls the map), Zoom In, Zoom Out, Normal Size (100%), Center on Selected Room, Center on Current
    Room, Spreadsheet View… (the rooms of the zone, or of every zone, sorted by any column and filtered; double-click a
    room for Room Properties, Show on Map centres it; in Map mode or with Edit map on, the vnum, name, short name,
    level and position cells are edited as drafts that Save Changes writes as one undo step, Revert drops, and closing
    asks about). cMUD's X spacing and Y spacing are text boxes inside its Grid
    menu; here they are in Map Preferences › Interface, and they set the displayed zone's grid (cMUD 3 keeps the grid per zone);
  * **Zone**: New Zone…, Rename…, Delete Zone… (asks first; the zone's rooms and labels go, child zones move up, links
    from other zones become unexplored exits; one undo step), Zone Script…, Keyboard Creation (Map mode, then the keypad's
    eight compass keys, with the map focused, follow a link or make a linked room in that direction; nothing is sent to
    the MUD), Refresh;
  * **Actions**: Speedwalk Mode ▸ Fast / Safe / Slow (the walk mode, per session), Recall (the marker goes to the recall
    location, else the start location, as `#RECALL` does; nothing is sent, the MUD's recall command is the user's alias
    or portal), Set Current Position (the selected room), Set Recall Location and Set Start Location (the selected room,
    else the current one: the map's `[Startup] RecallRoom`, and `StartRoom` with `DoStart`), Clear Start Location, Look
    (Reload Room Info) and Find Location on MUD (send the map's look command, `look` unless `%look` or Map Preferences'
    Look Command change it, and re-read the room or locate it on the map, as `#LOOK` and `#FIND`);
  * **Config**: New Configuration… and Reconfigure…, the configuration wizard (`MapperConfigWizardViewModel`,
    `Views/MapperConfigWizardWindow.axaml`; cMUD's help topics 2772 and 2773), in three steps. *Room text*: Send and
    Capture sends the move typed (`south`, cMUD's default, then the last one used, `azmud.mapper.wizard.command`) to the
    MUD once, with `ClientSession.Send` (no aliases), and `MapperConfigCapture` records the MUD's lines until the prompt
    (GA/EOR, or a prompt-like line after the exits) or until the wait runs out (5 s); the mapper is told about the move
    only in Follow mode, so in Map mode no room is made from it. Offline (cMUD's offline mode, with or without a
    connection) the text is pasted (ANSI codes in it become colours) or Load Log File… reads a log's last 300 lines
    (`LogReader`). Detect: room name, description. *Mark the room*: the lines in their colours, the proposed name,
    description, exits and prompt highlighted (`MapperConfigurator.Propose`; Reconfigure proposes what the current
    settings find), and buttons to mark the selected line. *Settings*: the settings derived from the marking
    (`MapperConfigurator.Derive`: the name colour named in the session's palette, else its line; the vnum, exit and
    prompt patterns; the description, exits-first and blank-line switches), before and after, and a test run of the
    capture on the text (`MapperConfigurator.Check`). Finish stores them as the session's `MapperSettings` and saves
    the profile; Cancel changes nothing. Import Config ▸ (From zfg File…, From txt File…, From Clipboard), Export Config ▸ (To txt File…, To
    Clipboard), Save Config (saves the session's profile, where the configuration lives) and Configuration Settings…
    (Map Preferences at Configuration › Room Name). The configuration is the session's `MapperSettings` (room capture, failure
    messages, walking) as text: a `[Mapper]` section with the `azmud.mapper.*` keys without the prefix, one `failure=`
    line per message (`MapperSettings.ToConfigText`/`FromConfigText`; cMUD's own export format is not documented). A
    binary cMUD `.zfg` is read with `CmudMapperConfigFile` (docs/formats/cmud-other-files.md §1): of its partly decoded
    layout the prompt trigger pattern is imported (converted to a regex unless its PERL flag is set); a blank one
    (cMUD's defaults) or one in an unknown layout imports nothing and says why. A text `.zfg` is read as above, and its
    `[Options]` keys are applied to the open map as `#CONFIG` does;
  * **Help**: Getting Started with the Mapper, Editing the Map, Configuring the Mapper, Using Zones and Speedwalking with
    the Map open topics of the mapper reference (`docs/reference/zmud-mapper.md`) in the help window;
  * cMUD's mapper keys work with the map focused, with Ctrl on every platform (as in cMUD, so they do not clash with
    Cmd on macOS): Ctrl-F find, Ctrl-G merge, Ctrl-M move, Ctrl-O map properties, Ctrl-P room properties, Ctrl-Q centre
    on the selected room, Ctrl-W centre on the current room. Ctrl-Z stays Undo (Move Rooms to Zone has no key).

  File › Print prints the shown zone and level through the system print dialog (the image Export Map Image writes, on a
  page with the zone and level, through `IWindowService.PrintHtmlAsync`). Left out rather than shown disabled: View ›
  Toolbars › Customize and View › Lock Toolbars (the toolbars are fixed). Relink Link (Ctrl-R) is on the link menu,
  cMUD's (right-click a link or a stub: Delete link, Relink Link | One way, Door | Add bend, Delete bend | Properties,
  then azMUD's Edit submenu): the next room clicked becomes the link's destination, a stub becoming a two-way link; Escape
  cancels (INFERRED: cMUD's help does not say what it does). Properties opens the room's Exits page on that link. Edit › Link Kinds (azMUD's; cMUD made
  them in zMapper) edits the map's custom exit types, and Edit › Room Types (azMUD's too) the room types (`KindTbl`):
  each type's number (what `%roomkind` sets; a new number moves its rooms with it, and two types can swap), name,
  description and fill colour; removing one makes its rooms type 0 (`RoomKindsViewModel`). Keyboard Creation has no keys for up and down (cMUD's help does
  not say which it uses). The map's `.ini` preferences one session applies reach the other sessions sharing the map at
  once;
* the **room menu** (right-click a room) is cMUD's, in its order: Set Current Position, Center; Cut, Copy, Paste;
  Speedwalk to room, Save path to room (a `#PATH`), Highlight path; Add to favorites, Set portal, Merge rooms, Execute
  Room Script, Delete Room; Label ▸ (None, the eight sides, Middle); azMUD's editing items in an Edit submenu
  (Colour, Kind, Link from, Unlink, Move to Zone, Move…, the **No Portal**, **No Recall** and **Maze** check items, Edit
  Room Script…); Edit map; and Properties last, as in cMUD (`MapPanel.RoomItems`, `MapperViewModel.RoomMenu.cs`). No Portal /
  No Recall / Maze apply to the selection when the room is in it (ticked when every room has the flag; then they clear it), as
  one undo step; clearing a bracketed form (`NoPortal(home)`) asks first, as its command may be used by scripts; like
  the other editing items they need Edit map;
* the **Room Properties pane** (Tools › Room Properties Pane, View › Room Properties Pane; `RoomPaneTool`): the current
  room's Description page with cMUD 3's compass, whose buttons send the moves (`SessionMapper.SendMove`);
* the **main toolbar**, cMUD's in the order of its `mapper.tbz` (docs/formats/cmud-other-files.md §4; | is a separator):
  icon buttons (`Styles/ToolbarIcons.axaml`, `MapIcon*`: single-colour silhouettes in `ToolbarIconBrush`, the pressed
  one tinted in `ToolbarActiveBrush`), each with cMUD's hint as its tooltip:
  **Mapper off**, **Mapper follow mode**, **Mapper map mode** (radio buttons, the mode's pressed) | **Search map for
  room** (the room search over the map, Ctrl-F; cMUD's `#FIND` is Actions › Find Location on MUD), **Refresh current
  room** (`#LOOK`; with Edit map off it only locates the room), **Set
  current location** ▾ (moves the tracker chosen in its drop-down, this session by default, to the selected room: this
  session is Set Current Position, another session sharing the map moves in its own map, a `#LOCATION` marker moves as
  `#LOCATION name room` moves it), **Room properties** (the selected room's, else the current room's; disabled with
  neither) | **Fast**, **Safe**, **Slow** speedwalk mode (radio buttons) | **Up zone** (the parent zone) | **Zoom in**,
  **Zoom out** ▾ (Zoom In and Out step through cMUD's sizes; the drop-down lists them, 16% to 4800%, with the current
  one checked; a current zoom that is none of them, after Zoom to Fit or the mouse wheel, is put among them in order and
  checked, as cMUD's list showed 3243%; then Zoom to Fit and Zone Overview) | **Edit map** (a toggle: the map unlocked,
  with the Draw toolbar; Map mode turns it on). The groups wrap as a whole when the panel is narrower than the ~380
  pixels the toolbar needs (the docked map fits it on one row);
* the **zone row** (cMUD's Zone bar): "Zone", the zone drop-down (its hint is the zone's parents, level and room count),
  "Lvl 0" with ▲ (View level above) and ▼ (View level below), and ⋯: azMUD's view options without a cMUD button (Find
  Room, Centre on My Location, Keep My Location Centred, Zone Properties…, Map Preferences…);
* the **Draw toolbar** while the map is edited: the Select, Room and Text tools, undo, redo and delete;
* the **nearby pane** at the left (cMUD's side panes; View › Show Panels, the status bar's ◀ / ▶, ‹ in its header; the
  splitter sets its width): **Nearby** (the rooms up to six steps from the current room by the links, nearest first,
  with the steps, the moves there and another zone's name; click shows one, double-click walks there), **Zones** (by
  name, with room counts; selecting one shows it) and **Favorites** (below);
* the **room search** over the map (Edit › Find Room, Ctrl-F, ⋯ › Find Room): a field and the rooms matching by name,
  vnum, key or short name, each with Show (switch zone and level, centre, select) and Walk; Enter shows the first, Escape
  closes;
* the **status bar** (cMUD's Tracking and Room Name bars): ◀ / ▶ (Show nearby pane), the **tracked location** ("Select
  tracking location": the same choice as Set current location's drop-down; choosing another tracker shows its room),
  the **hint** of the control under the pointer (cMUD shows hints there; otherwise the room name · vnum · zone), and the
  **direction queue**, "Dir: <none>" or the moves waiting for the MUD (and the steps of a Slow walk not sent yet, in
  parentheses), with the walk (target, mode, progress, pause reason), pause/resume and ✕ (clears the queue and stops the
  walk);
* a right-click menu: Speedwalk to room, Set Current Position (teleport), Room Properties…, Add to Favourites…, Execute Room
  Script, Delete Room, Undo/Redo (MapEditor), Centre, Zoom to Fit, Zone Overview, Edit Mode. In edit mode it depends on
  what is under the pointer: for a room (or the selection) Colour ▸, Kind ▸, Link from *the selected room*, Unlink ▸,
  Move to Zone ▸ (existing zones or New Zone…), Move… (the Move dialog), **Merge Rooms** (cMUD's Ctrl-G: the selected
  rooms into this one, or else the rooms stacked on its place; links, notes and favourites move to it; one undo step),
  Add to Favourites…, Edit Room Script…, Execute Room Script and Delete; for a link One Way (either direction), Two Way,
  Door ▸ (No Door / Door / Locked Door), Door Name…, Add Bend Here (Remove Bend on a bend handle), Straighten Link and
  Delete Link; for a label Edit Text… and Delete Label; for empty space Add Room Here, Add Label Here…, Zone Properties…
  and Zone Script…;
* **location markers**: every enabled `#LOCATION` marker of the session is drawn on its room in its colour (cMUD's blue by
  default), except the session's own remembered location and the `#TRACK`ed marker, which are the current room
  (`MapperViewModel.RefreshLocations`, Mapper.UI's `MapLocationMarker`);
* **favourites** (the nearby pane's Favorites tab; cMUD's favourites list, `FavTbl`): the favourite rooms, folders with
  their rooms indented below them; click shows one, double-click walks there, right-click has Show on Map, Walk To Room,
  Rename… and Remove (a folder's Rename Folder… and Remove Folder), and the tab's Add My Location… and New Folder…; Add
  to Favourites… in the room menu asks for the name (the room's by default). Saved in the map, undoable;
* **zone scripts** (cMUD 3.10): Zone Script… opens the zone's class folder in the map object in the package editor (made,
  disabled, when missing; `ZoneFolders`). Entering the zone enables it (OnEnable, and its settings are active), leaving it
  disables it, and `onZoneEnter` is raised with the new and the previous zone's names; on a move into another zone the
  order is: the room's folder off, the zone's scripts, onZoneEnter, the new room's folder on, onRoomEnter. Edit Room
  Script… opens the room's folder the same way; Execute Room Script runs it without entering the room;
* File › **Export Map Image…**: the shown zone and level as a PNG, in the view's colours, with the current room and the
  location markers (`MapImageExporter.RenderZoneToPng(MapViewModel, …)`).

**Edit mode** is cMUD's unlocked map: it is `!%maplocked`, so switching the mapper to Map mode unlocks it and Follow mode
locks it, as in cMUD, and the toolbar's Edit map (or Tools › Map › Map Edit Mode) sets it in any mode. It is the master
switch for every change to the map (the user's rule): with it off the session's map editor refuses every edit
(`MapService.EnforceLock`, `MapLockedException`), undo does nothing, Map mode makes no rooms, `#LOOK` only finds the room,
scripts get "The map is locked" (but for their portal state: `%portalenable`, `#PORTAL` and `#UNPORTAL` work with Edit map
off, so aliases can switch portals as you play, `MapService.ScriptEdits`), and every command that would change the map is greyed out with that hint. Drag rooms (snapped to the zone grid; the
whole selection moves), drag from a room's edge to another room to link them, drag labels, drag on empty space to
select, use the Room and Text tools, double-click a room or label to edit it, Delete to delete. A selected link shows
handles: double-click a link (or Add Bend Here) to add a bend, drag a bend to move it (snapped to half the grid), click
a bend and press Delete (or Remove Bend) to remove it, Straighten Link to remove them all. Bends are stored as cMUD
stores them, one `MetaTbl` row shared by both halves of the link (see the Mapper README). Drag the square at an end of a
selected link onto another room to move that end there: the link keeps its direction at the other end, its kind and
door, and the reverse half of a two-way link moves with it; it attaches on the edge it is dropped on, or keeps its side
when dropped inside the room. Dropped on empty space (or on the room at its other end) nothing changes: cMUD's docs do
not describe turning it into a stub, so azMUD does not. **Move…** in a room's menu opens the Move dialog for the room or
the selection (with its selected labels): dX, dY and dZ (the compass buttons add a step; Use grid or Absolute map units); Apply moves now and Undo takes it back; the view then shows the level moved to. Links to rooms left behind become cross-level stubs. Every
edit goes through the map's `MapEditor` as one undo step (a whole drag, a whole move), so scripts and the UI share one
undo stack; Cmd+Z / Shift+Cmd+Z in the map view (and the toolbar and menu) undo and redo.

**Location after reconnecting.** The session remembers where the character was and restores it on connect; GMCP or
MXP room data then corrects it. azMUD does not send MUD-specific requests itself: a MUD that needs one (Aardwolf's GMCP
`request room`, for example) is handled with the user's own GMCP trigger; see *Doing the MUD-specific parts yourself* in
[docs/reference/gmcp.md](../../docs/reference/gmcp.md). (`onConnect` is too early: GMCP is not negotiated yet and the
character is not logged in.)

**Map Preferences** (`MapPreferencesWindow`, `MapPreferencesViewModel`, laid out by `MapPreferenceCatalog`; see
[docs/reference/cmud-map-preferences-ui.md](../../docs/reference/cmud-map-preferences-ui.md)) is cMUD's mapper
preferences window: Appearance (General, Colors), Configuration (Room Name, Room Description, Room Exits, MUD Prompt,
and azMUD's Room data and Failed moves), Interface, Strings and Doors and Speedwalking, with the Preferences window's
look, search and OK / Apply / Cancel. Edit › Map Properties… opens it at Appearance, Config › Configuration Settings… at
Configuration › Room Name, ⋯ › Map Preferences… and Options › Map Preferences… at Appearance; the Preferences window's
Mapper category and GMCP room data are pages whose button opens it. It holds the map's options (the `.ini`'s: room
names and numbers, tested links, Do Not Enter marks, level shading, the grid, Snap, Drag to Select, ConnectStub,
AlwaysConnect, AutoDoor, SaveDoorPath and the look command; since October 2026 the map's colours, Set Map Font, Color
rooms without Real vNum, the prompt waits and the speedwalking switches, all redrawn at once through
`MapService.PreferencesChanged`; of which OK or Apply writes only the changed keys,
`MapPreferences.SaveChanges`; and the displayed zone's X and Y spacing, one undo step) and the session's (per profile,
in `Profile.Options` as `azmud.mapper.*` and `azmud.gmcp.room.*`, `%pref` as before, which `SessionMapper.ReloadSettings`
reads again after a change): the room capture method and cMUD's text-capture configuration (with "Use the last room's
colour" for the name colour), the GMCP room paths, the failure messages (one pattern per line), the walk mode, the
automatic step confirmation, the Safe burst, vnum matching and recording, the slow-walk timeout (`WalkTimeout`) and "a timeout aborts the walk"
(`AbortWalk`), both also on Preferences › Scripting › Slow walking, and **use cMUD colours**. Each tab says at the top
whether it is saved in the map's `.ini` (every session that uses the map) or with the session. **Zone Properties** edit the name, parent zone (Up zone and
cMUD's zone tree), background colour and grid spacing/colour as one undo step.
**Room Properties** (`RoomPropertiesWindow`, `RoomPropertiesViewModel`, `RoomExitItem`) follows cMUD 3's window: six
pages behind icon tabs down the right (`Styles/RoomPropertiesIcons.axaml`, drawn in the toolbar icons' style), the page and
the room in the header (the title bar on macOS, as in Preferences), and a status bar with the map object's name, the hint
of the control under the pointer (`StatusHint.Text` on the controls, cMUD's hints) and Close.
**Description**: name, short name (`IDName`: the label and an ID for `#WALK`), description, notes, the room key, and
cMUD's compass: its arrows (and up/down) show the neighbouring room's properties, the rose the room you are in.
**Exits**: From/To, the links in cMUD's columns (To, Dir, DirTo, Name) with Go To Room, Add (an unexplored exit) and
Delete (both halves); for the selected link cMUD's two compasses (`DirectionPicker`: the side it leaves by, the side of
the other room it arrives at, which the other half follows), Normal/One-way, Door, Draw Link, Door Locked, Tested, Name
(the command, cMUD's Other Com), Label, Door (the door's name) and Kind; the kind, door name, label and Draw Link are set
on both halves as the link menu does. **Appearance**: room type (kind), width and height (`Dx`/`Dy`, 0 = the zone's
size), fill colour (cMUD's standard swatches or `#RRGGBB`), label position (the rose: no label). **Other**: VNum,
UserInt (`%roomint`), Cost, Do Not Enter, UserStr (`%roomflags`) with the **No Portal** and **No Recall** check boxes beside
it (words in UserStr, so cMUD and scripts see them: ticking adds `NoPortal` / `NoRecall` and keeps the rest; unticking
removes the word, asking first for a bracketed form such as `NoPortal(home)`; written at once like the other check boxes,
disabled while the map is locked; the path finder then uses no portal items, or no recall and home, from the room), Hint,
the **reload** flags name/description/exits (Map
mode applies them on the next entry, then clears them), **MUD Room Number** (`RoomFlags.RealVnum`, bit 1024: the vnum is
the MUD's own) and **Force Entry**. **Contents**: the Database-module records of `%roomcontents` (`ObjectTbl.Content`,
kept verbatim), listed by their reference with Delete and Move Up/Down; Add is off, as there is no Database module yet.
**Script**: the room folder's OnEnable script, read only as in cMUD 3, with the room key and Edit Scripts for This Room,
which closes the window and opens the folder in the settings editor.
As in cMUD, each change is **written to the map as it is made** (no OK, Apply or Cancel; the map's Undo takes it back):
a typed field `RoomPropertiesViewModel.CommitDelay` (350 ms) after the last keystroke, so that a word is one undo step, and
a pick (a check box, the room type, a compass, a swatch, a link added or deleted) at once, as is anything pending before
another room is shown and when the window closes; each write is **one undo step** ("Room properties"). While a field is
invalid (a vnum that is not a number) nothing is written and the status bar says why; moving on drops it. While the map
is locked the window is read only. The window is **not modal**, one per mapper (`MapperViewModel.EditRoomAsync` brings it
to the front and shows the room asked for): clicking a room on the map (or a link: its room's Exits page) shows it in the
window, and the room the window moves to (the compass, Go To Room) is selected on the map. A change made elsewhere (a
script, the map, Undo) is shown at once, except in a field typed here and not written yet; the room deleted closes it. Shown disabled, as their storage in
cMUD's map is not known: Null Link, Generate Name from Desc and Room Name at beginning/end of line (Pause when speedwalking is live: a walk that reaches the room pauses there); left out: the room border (brush and width) and a link's Offset, and cMUD's Exits tools `#` and the line.
`MoveRoomsWindow` (Move…, cMUD's Move Selection) takes dX, dY and dZ (the compass buttons add a step; Use grid or Absolute map units); Apply moves now and Undo takes it back, each move one undo step.

**Colours.** The map follows the app theme (light or dark): `MapPanel` reads the `Map*Brush` resources of
`Styles/Theme.axaml` into a `MapTheme` when the theme changes. cMUD's own colours are used instead when the profile's
"use cMUD colours" is on, when the map's `.ini` sets a background colour (the user's whole cMUD scheme), for other
`.ini` colours changed from cMUD's defaults, and for zones with their own background (see the Mapper README). The view
state (zone, level, zoom, scroll, follow) is stored per profile in `Profile.Options["azmud.mapper.view"]`, and the mapper
mode in `azmud.mapper.mode`.

The panel is the Map tool of the tab's dock layout (see *Dock layout*): docked at the right of the output by default
(Tools › AutoMapper, ⇧⌘M, the Map toggle in the title bar open and close it), floated into its own window with Tools › AutoMapper
Window (⌥⌘M) or its header's ▾ › Float, and docked anywhere else by dragging its header (or with ▾ › Dock At › Top,
Right or Bottom; Tools › Map › Dock at Top docks it above the output). **Stay on Top** (cMUD's window Stay on Top) keeps
the floating map above azMUD's other windows while you play (not above other applications): the pin in the floating window's header,
the map's View › Stay on Top or Tools › Map › Stay on Top; on a docked map the menu items float it first, on top. It is
kept with the window's bounds, so the map floats on top again after it was docked, closed or the session reconnected
(see *Dock layout*). File menu: Open Map…, New Map…, Save Map, and Import Map…, which
attaches the map to the profile and opens it right away for the running session. With no session, a map opens
standalone (viewing and editing only).

## Features

**Sessions and tabs** — every session opens in a tab of the main window with its own output, command line (and
history), named windows, status strip, button bar, mapper, find bar and debugger. The tab strip under the title bar
shows each session's connection dot, %iconstate and window name; × closes the tab, which disconnects the session
(the last tab leaves an empty one). File › Open Session… opens the sessions list and connects in a new tab (the welcome
tab is reused for the first session); connecting from the list closes it. When no session is left open after a tab is
closed, the list opens again, as at startup (Preferences › User Interface › Window options, "Show the sessions list on startup and when the last session is
closed"; `MainWindowViewModel.ShowSessionsAsync` never opens it twice). A session the MUD disconnected keeps its tab, so
the output can still be read and the session reconnected: that does not open the list, and while such a tab is open
closing the others does not either. Closing a tab whose package editor has unsaved edits asks Save / Discard / Cancel
first (in the editor's window when it is open; Cancel keeps the tab, and the editor closes with the tab); so does
quitting (File › Quit, ⌘Q, the window's close button), tab by tab, each shown while it asks. File › Close Window (⌘W); Window › Next/Previous Session and Ctrl+Tab /
Ctrl+Shift+Tab switch tabs. Menu commands act on the active tab. Each tab keeps its own view (scroll position, command
line text); only the active one is shown. `MainWindowViewModel` forwards the active tab's members (`Output`, `Input`,
`Mapper`...) and raises their change notifications when the tab changes. The display settings (fonts, split scrollback,
the wrap column) are shared (`DisplaySettings`); each tab has its own dock layout.

**Offline, composite and restored sessions** (`MainWindowViewModel.Sessions.cs`) — the sessions dialog's **Open Offline**
(cMUD's "Open session offline") opens a session without connecting: `SessionViewModel.ConnectTo(profile, connect: false)`
creates the session with its settings, packages, map and script engines and calls `IMudSession.OpenOffline`
(`ClientMudSession` raises onLoad), the output says so and the status bar says Offline (`IsOffline`); File › Reconnect
connects it. The dialog returns a `SessionChoice` (the profile and offline or not) through `IWindowService.ChooseSessionAsync`.
**File › Save Session As…** is cMUD's composite session: the open tabs are saved as one entry of the sessions list
(`azmud.composite`: the members' names, one per line, `\toffline` after one that was not connected), which the list shows
as "Opens A, B (offline)"; connecting it opens each member in its own tab with its own saved layout. **Restoring**: as azMUD
closes (`PrepareForShutdown`, else `Dispose`) the open tabs and the active one are kept in `azMUD.json`
(`AppPreferences.OpenSessions`, `ActiveSession`); with azMUD's `RestoreSessions` (User Interface › Window options, off by default: cMUD
shows the sessions list) the next start opens them again, connected ones connected and the others offline. The main
window's position and size (cMUD's `WindowLeft`, `WindowTop`, `WindowWidth`, `WindowHeight`, and the maximised state) are
saved as it closes and applied before it opens (`Views/WindowPlacement`, `RestoreWindow`, on by default); a position no
screen shows any more is not used.

**Activity on the tabs** (`SessionViewModel.Activity.cs`; cMUD's tab icons) — the dot is brighter and the caption bold
while the MUD has sent text you have not seen (the tab was not shown, or azMUD was not in front: `AppActivation`; local
lines do not count), red when the connection is gone, yellow after an automatic reconnect, and a bolt while a connection
is being made; its hint says which. cMUD's "Update main icon with status" (`Activity`, User Interface › Window options, on
by default) puts it on the app's icon: the macOS Dock icon's badge counts the sessions with new text
(`MainWindowViewModel.DockBadgeText`, `Views/DockBadge` with `MacWindows.SetDockBadge`, `[[NSApp dockTile]
setBadgeLabel:]`; only the real app sets the host, not the tests), and elsewhere the window icon has the shown tab's state
(`SessionViewModel.EffectiveIconState`: a script's %iconstate first, then green new text, red disconnected, yellow
reconnected).

**Output (`MudTextView`)** — renders `StyledLine` runs with fg/bg, bold, italic, underline, strikethrough, reverse,
faint and blink (hidden every other 500 ms, `BlinkInterval`, while a blinking line is on screen; the timer stops when
none is); default fg/bg come from the theme. MXP `<IMAGE>` is an inline image: the MXP processor puts U+FFFC in the
line with the image in its style (`TextStyle.Image`, `InlineImage`: `FName`, `URL`, `T`, `W`, `H`, `HSpace`, `VSpace`,
`Align`, `ISMAP`), and a line with images is laid out from a text source (`LineSource`) that gives a `DrawableTextRun`
(`ImageRun`) for each, at `W`×`H` (one of them keeps the aspect ratio; neither: the image's size; made smaller to fit a
wrapped line), on the baseline or as `Align` says. The images come from `Output/InlineImages.cs`: `SessionImages` finds
the file in the session folder's `images/` (the `T` subfolder first) or the folder, else (with `DownloadImage`) the URL
(`URL` + `T` + `FName`), and `InlineImageCache.Shared` reads each once through `ImageLoader` (its 16 MB and 8192 px
limits), keeps 256 images or 32M pixels (least recently used out) and does not retry a failed one; a line is laid out
again when its image arrives. An `ISMAP` image inside a link is an image map: a click on it sends the link with the
click's coordinates on the image appended (`?X,Y`, `MxpLink.WithImageMapClick`; in the image's pixels at the size MXP
asked for, so a shrunk image gives the same numbers). Copying leaves the image out; the line's text (triggers, logs) has U+FFFC. With word wrap
off the long lines scroll sideways (`ScrollHorizontally`; `MudOutputView`'s horizontal scroll bar shows while a line on
screen is wider than the view; Shift and the wheel or a sideways swipe), the timestamp column staying put. Only visible lines are laid out (bottom-up from an
anchor line); one `TextLayout` is cached per line for the current wrap width and pruned when stale. Word wrap at
the control width or a fixed column. Scrollback capacity is configurable (default 20 000 lines). Auto-scroll at
the bottom; scrolling up locks the view (row-accurate), shows a "▼ N new lines below" button and, zMUD-style, a
split pane with the live output at the bottom (resizable, toggle in Layout › Split Window). Mouse selection (drag, Shift+click
extend, double-click word, triple-click line), Copy via ⌘C/Ctrl+C or context menu, clickable links (hand cursor).
PageUp/PageDown scroll, ⌘/Ctrl+Home/End jump. Columns×rows are reported for NAWS on resize. cMUD's line spacing
(`VerticalAdjust`, Styles › Session: pixels added to every row) and wrap indent (`WrapIndent`, Session › Word wrap, 3
columns by default: a wrapped line is laid out as its first row and the rest, which starts the indent further in and
wraps that much narrower; `MudTextView.WrappedText` maps hit tests, selection and backgrounds across both) apply to the
output (per session) and the named windows (the All sessions values, `DisplaySettings`); `MXPUnderline` off leaves links
without their underline.
**VT100 status bars and full-screen programs** (cMUD's "VT102 emulation", `DoVT100`, Session › Emulation, on;
`SessionViewModel.Vt100.cs`, `MudOutputView`): AzMud.Client's VT100 screen (see its README) reports the rows a MUD keeps
outside its scroll region; they are fixed panes above (`StatusTopRows`) and below (`StatusBottomRows`) the scrollback,
exactly their rows tall, in the output's font and colours and separated by a thin line, updated in place as the MUD
repaints them. The scroll region's text goes to the scrollback and the triggers as before. The panes take their rows from
the scrollback, not from the size reported by NAWS, which stays the whole output's (the MUD's screen is its region and its
status rows together). A full-screen program's alternate screen (vi, less; `ScreenRows`) covers the output, top-aligned,
with its cursor in reverse video, until it ends. File › Print › Screen prints the panes with the visible lines, or the
full screen. The screen changes are queued with the lines (`Enqueue`), so a status bar painted after a room shows with it.
**Timestamps** (cMUD's, Preferences › Session › Scrollback: `ShowTime`, `DeltaTime` and azMUD's `TimeFormat`, per session
with an All sessions default; View › Timestamps ⌥⌘T switches the session's): a column left of the text with the time
each line arrived in the `%time` format (`hh:nn:ss` by default; `AzMud.ZScript.ZTime`), or with delta timestamps the time
since the previous line in seconds to a microsecond (`+0.004125`), coloured by #STYLE 3 (else the text colour, dimmed).
It is drawn only for the visible lines (each line's stamp is laid out once, with the line), so a 20 000-line scrollback
costs nothing extra; the text wraps in the width left, which is what NAWS reports. Logs with timestamps use the same
format, as cMUD's help says. **Copy with Timestamps** (Edit menu, context menu) copies each selected line with its stamp,
whether the column is shown or not. **Links**: MXP links show their hint as the mouse-over text; a click on a `<send>`
link runs its first command, and with `prompt` puts it on the command line instead; a right-click shows the link's
commands (the hints as captions) in place of the context menu, cMUD's `buy|examine|steal` menu. Web addresses in plain
text (`http://`, `https://`, `www.`; azMUD's `UrlLinks`, Styles › Session, on by default) are links in the link colour
and open in the browser; the right-click menu offers Open Link and Copy Link Address. **#MENU items** (cMUD's Menus):
the session's enabled menu items head the output's context menu, by priority, their captions expanded when it opens
(`#MENU kill {kill %selword}` kills the right-clicked word), with `-` separators and sub-menus from a menu item's
sub-menu class; items in a sub-menu class, or in a class with a menu button, appear only there
(`SessionViewModel.MenuFor`, through `MudOutputView.MenuProvider`). The same items are on the menu bar's **Scripts**
menu (see the menu bar below).
**Find** (Edit › Find…, ⌘F, the title bar's Find, the output's context menu): a bar above the output searches the
scrollback as you type, highlights every visible match and the current one, Enter / ⌘G goes to the next (newer) match
and Shift+Enter / ⇧⌘G to the previous one (wrapping), with Aa (match case) and .* (regular expression) toggles and a
"3 of 17" count; Esc closes it. **Copy** as plain text (⌘C), as HTML (⇧⌘C: the platform's HTML clipboard format plus
the plain text) or with ANSI colour codes. **File › Save Buffer…** (⇧⌘S) writes the scrollback as text, HTML or
ANSI by extension; **Clear Output** (⌘K). The context menu has all of these.

**Quick-create commands** (cMUD's Ctrl-Y make trigger, Ctrl-T trigger wizard, Ctrl-A make alias, Ctrl-K define macro,
Ctrl-E record path; `SessionViewModel.QuickCreate.cs`). Plain Ctrl letters belong to macros on macOS, so these are menu
commands. The output's right-click menu ends with **Create Trigger from Selection…** and **Create Alias from
Selection…** (with nothing selected, **Create Trigger from This Line…**): the package editor opens on a new trigger with
the Pattern Wizard showing the line as its sample and pattern, ready to mark the parts that change, or on a new alias
whose script is the text; nothing is saved until the editor's Save. Actions has **Make Trigger…** (the last
line from the MUD without a selection), **Make Alias…** (the command line's text), **Define Macro Key…** (`DefineMacroWindow`:
press the key, the dialog says whether it has a macro and shows its command, type the command, Save or Cancel; Open in
Package Editor saves and shows the macro with its options) and **Record Path**: the first time it starts recording the
directions walked (#MARK; "Recording path: .3n2e" in the status bar, also after a script's #MARK), the second asks for
the name and saves them as a path (#PATH; `.name` walks it); cancelling the name keeps recording, and nothing walked
saves nothing.

**Lua command line** — Ctrl+` (Options › Lua Command Line) switches the command line to Lua, as cMUD's Ctrl-` does: a
blue "Lua" badge, a blue border and LUA in the status bar show it; Enter runs the line through
`LuaScriptEngine.ExecuteCommandLine` (an expression prints its value) after echoing `lua> text`. Ctrl+` again returns
to zScript.

**Command line (`CommandTextBox` + `CommandInputViewModel`)** — Enter sends, Shift+Enter inserts a newline (grows up
to 8 lines), Up/Down history (deduplicated, configurable size, draft restored), ⌘/Ctrl+Up/Down prefix search. As in
cMUD (help, "Basic usage" and "Tab Completion"): with text typed, **Up recalls the last command starting with it** ("Enter
the first few letters of a previous command and press the Up-Arrow key"; Up again goes further back, Down comes back to
the typed text; azMUD's `HistoryPrefix`, Preferences › User Interface › Command line, on by default; an empty or multi-line text walks the
whole history), and **Down on a typed line keeps it in the history without sending it** and clears the line (cMUD's
"store the command in the command history without sending it"; Alt+Down does it at any time), so a long message can wait
while something urgent is sent. **F1** opens the command reference at the word at the caret (`#al`, `%len`, else the
line's first word; `CommandInputViewModel.HelpTopicAtCaret`); a macro on F1 wins. **Ctrl+R** toggles parsing (cMUD's
"toggle parsing", also Options › Parse, `#VERBATIM`, `%pref(DoParse)`): with parsing off the line goes to the MUD
as typed, a "No parse" badge sits left of the command line, its border turns amber and the status bar says NO PARSE
(`SessionViewModel.IsParsing` follows `ZScriptEngine.ParsingChanged`). The **Smart command line** (cMUD's `SmartCom`,
Preferences › User Interface › Command line, per session, on; `ZScriptEngine.SmartCommandLine`): a line that does not
compile and whose first word is neither a #command nor an alias goes to the MUD as typed instead of reporting the error
(cMUD 3's change log), and `name:` sends to a window only while one of that name is open; off, the line is always
parsed as a script. Spaces, quotes and `&xxx` in MUD text are kept either way. **Ctrl+K** checks the line's syntax with the
parser (the session's special characters; Lua in the Lua command line): the status bar shows the first problem and the
caret goes to it. cMUD's **clock** is at the right of the command line (`Clock`, on by default; `TwentyFourhr`, off: a
12-hour clock with am/pm; `CommandLineClock`), the status bar shows the caret's **column** (`ColumnNum`, off by default),
and **`BellColumn`** beeps once when typing reaches that column (-1, the default, is off). **The command line is a
toolbar**, as cMUD's: docked at the bottom of the output by default, or at the top (azMUD's `CommandLinePosition`,
Preferences › User Interface › Command line, per session with an All sessions default); drag its grip (the dots at its
left) into the top or the bottom half of the window, right-click its buttons (Command Line at Top / at Bottom, Command
History…) or use Layout › Command Line at Top (`SessionViewModel.SetCommandLinePosition`, `OutputDocumentView`). Its own
buttons sit at the right, before the clock, as cMUD's do (the user's screenshot of cMUD's command line row): ▾ lists the
last 20 commands sent (one picked goes on the line; Command History… is the full pick list), the computer icon is
parsing (Ctrl+R; dimmed while off, "Lua" in the Lua command line, as cMUD swaps its icon) and the bolt is Enable Triggers
(#IGNORE; dimmed while off). cMUD's toolbar customising (moving the clock or the buttons to other toolbars, docking the
command line at the window's left or right or floating it) is not there. Tab completion as in cMUD (help, "Tab Completion" and "Tab completion changes"): Tab completes the word before the
caret from the profile's tab words (#TAB, `TabWord`) first, then from words seen in recent MUD output; Shift+Tab uses the
MUD output only; repeated presses cycle forwards. A whole tab word expands to its Value (`z` → `Zugg` → `tell zugg`), and
with cMUD's "Expand Aliases with tab completion" (azMUD's `TabExpandAliases`, off by default as in cMUD) a command line
that is just an alias name expands to the alias's script unless a tab word has that name
(`CommandInputViewModel.Complete`, the profile from `ProfileSource`). `!k` + Tab puts the last command starting with k
on the line for editing (`!3` the third, `!!` the last; the engine's `!` history), and `name:` + Tab (the focus
character) focuses the session called name and clears the line (cMUD: "Typing zugg: and pressing TAB will give the zugg
window focus"). Esc clears (and aborts running scripts, see
below), Ctrl+Backspace clears (cMUD's "clear command"), password masking + no history while the server has echo off,
optional zMUD "keep text selected after send". `WrapCommand` (on) wraps long lines; off, the line scrolls sideways.
**Ctrl+Shift+Enter** (⌘⇧↩ too on macOS) opens cMUD's **command editor** on the line (`CommandEditorViewModel`,
`CommandEditorWindow`): Enter makes lines, Send or Ctrl+Shift+Enter / ⌘⇧↩ sends them through the command line (a line
per command, into the history) and closes, Cancel or Esc keeps the command line as it was.

**Keyboard (`SessionViewModel.CharMode.cs`, `CharacterModeKeys`)** — cMUD's **character mode** (`CharMode`, Preferences ›
Session › Keyboard, off): a click on the output makes it the typing target ("Char mode" badge); each key goes to the MUD
as it is pressed (`IMudSession.SendKeys`, `ClientSession.SendKeys`: nothing added, not reported as a command). Typed
text as typed, Enter CR LF, Backspace DEL, Esc, Tab, the arrows ESC[A–D (ESC O A–D once the MUD sets the VT100 cursor
key mode, DECCKM), Home ESC[1~, End ESC[4~, Ins ESC[2~, Del ESC[3~,
F1–F12 ESC[nn~, Ctrl+letters (and Ctrl+[ \ ] ^ _) their control codes. PageUp/PageDown still scroll (cMUD's
Keyboard page ticks them as keys that do not send). In the VT100 keypad mode (DECKPAM, `ESC =`), whose list cMUD leaves
empty, PageUp/PageDown send ESC[5~/ESC[6~ and the numeric keypad its application codes ESC O p–y (before its walks,
`KeypadNav`). ⌘ keys stay shortcuts, Ctrl+Tab switches windows, Shift+Tab moves
between the output and the command line, and Paste sends the clipboard. `LocalEcho` shows the typed line; `CharMacros`
(on) lets macros on Ctrl-keys run instead of their codes. **`CtrlAlt`** (off): Ctrl+Alt+key — ⌃⌥+key on a Mac, where
Control is cMUD's Ctrl and plain ⌃-keys stay macros — sends Ctrl+key's control code at once from anywhere. **`AnyMacro`**
(off): macros on typing keys (letters, digits, punctuation, Space) run only when it is on
(`ProfileKeyMacroHandler.AllowAnyKey`).
Text sent to the MUD expands `@variables` that exist, also inside words (the cMUD help's `%expand` example:
`zugg@zuggsoft`), and keeps an `@name` that is no variable, as cMUD does: `say someone@example.com` sends just that.
A #command's arguments still expand an undefined variable to nothing; `~@` always sends a literal `@`.
Typing anywhere in the window focuses it. The view model tracks the text (`Text`) and can replace it (`SetText`, #INPUT).

**Spelling, fonts and colour syntax on the command line** — cMUD's as-you-type spell checking (User Interface ›
Spelling, `SpellCheck`, on by default): `CommandTextBox.Spelling.cs` checks the text in the background after each change
(`CommandLineSpelling`: #commands, %functions, @variables, $locals, speedwalks, numbers, addresses and paths are not
words; `SpellCommands`, `SpellFunctions`, `SpellVars` and `SpellAliases` check those against what exists instead;
`IgnoreFirst` skips the first word; a password is never checked) and draws a wavy underline in its adorner layer; a
right-click on a marked word offers the suggestions, Learn (the personal dictionary: macOS's own, or `~/.azMUD/
dictionary.txt` with Hunspell) and Ignore. The checker is macOS's `NSSpellChecker` (`MacSpellChecker`, P/Invoke to the
Objective-C runtime: the user's languages and learned words), elsewhere Hunspell with the bundled en_US dictionary
(`HunspellSpellChecker`, embedded; loaded when first needed). `SpellCheckEditor` (off by default) underlines misspelled
words in the script editor's quoted text and comments (`ScriptSpellingRenderer`, an AvaloniaEdit background renderer).
Auto Correct (`AutoCorrect`, off by default as in cMUD) replaces a word of the auto-correct list as the space or
punctuation after it is typed (`OnTextInput`) and the last word at Enter, in the case it was typed (Teh → The, TEH → THE),
skipping script syntax as the checker does and the first word with `IgnoreFirst`. The list is the `AutoCorrectList`
preference (one `typo=correction` per line, on the Spelling page; `AutoCorrectList.DefaultText` is the common slips azMUD
starts with), and a misspelled word's Auto-Correct submenu replaces it and adds the pair to the list.
The command line has its own font (cMUD's `InputFontName`/`InputFontSize`; empty: the output's) and the status window
too (`StatusFontName`/`StatusFontSize`), and so do the script editors (cMUD's Text Editor style, `EditorFontName`/
`EditorFontSize`: the package editor's script boxes, its XML view and the other `ScriptEditor`s, through the app resources
`Controls/ScriptEditorFont` sets; empty or 0: the monospace font at 14). Pasting text that was copied from the output (`OutputClipboard` keeps its
colours while the clipboard holds it) with the session's colour syntax on (`ColorSyntax`, ANSI Colors › Color Syntax, with
the codes `colstxFore0..15`/`colstxBack0..7` and the commands `colsyxFore`/`colsyxBack`/`colsyxReset`) inserts the MUD's
colour codes where its colours change (`SessionViewModel.ColorSyntaxPaste`, `ColorSyntaxEncoder.EncodePasted`, the encoder of
`%colorsyntax`): the colour the copied text starts in gets no code, so text copied in one colour pastes as it is, and a
colour carried from one line to the next is not repeated. Shift with the paste (Ctrl+Shift+V, ⌘⇧V; Edit › Paste without
Colour Codes, `CommandTextBox.PastePlain`) pastes the clipboard's text without any codes. cMUD's anti-spam (Session › Anti spam: `SpamLimit`, `SpamLen`, `SpamCommand`) sends the chain-breaking
command when the same command would go out more than the limit in a row (AzMud.Client, `ClientSession.AntiSpamBreak`).

**Key macros** — `MainWindow` (and every floating dock window, `ToolHostWindow`) tunnels every KeyDown through `KeyNames` (`F1`, `CTRL-A`, `ALT-F2`, `SHIFT-F5`,
`KEY_PAD8`, `KEY_PAD+`, `PGUP`, `META-X`, …) to `IKeyMacroHandler` *before* the command line sees it (macros imported
from cMUD packages name the keypad `KEY8`, `ADD`, `SUB`, `MUL`, `DIV`, `DEC`; they match the same keys).
`ProfileKeyMacroHandler` runs matching enabled `Macro` settings with cMUD's options: **Send** executes the script,
**Append** appends the script text to the command line, **Daisy chain** appends it and sends the whole line when the
command line ends with a space (F5 = `go `, chained KEY_PAD8 = `north` sends `go north`), otherwise the Send/Append
options apply. Then it falls back to keypad navigation (`north`, `south`…), submitted like typed input so it goes through
the command processor (aliases, the mapper). **ESC** calls `IMudSession.AbortScripts` (every engine's `Abort`: loops,
`#WAIT`, dialogs) and ends a map walk; the key still clears the command line. A script loop without waits runs on the
UI thread, so the key cannot interrupt it (zScript's iteration guard does); `AbortScripts` itself is safe from any thread.
In a floating window (a floating map or capture window) keys take the same way (`MainWindow.RouteFloatingKey`): macros,
ESC, Ctrl+`, Ctrl+Tab; typing (and Enter, Backspace, the arrows) goes to the main window's command line, which is
activated, unless a text box of the floating window (the map's search) or a tool with its own keys (the map) has the
focus there (`RouteFloatingText` forwards the typed text).

**Main window** — the session tabs (a tab can be torn off into a window of its own, see *Session windows* under *Dock
layout*); per tab a dock layout (see *Dock layout*) with the output and command line in the
middle and, as tools around it, the named windows, the map, the script status strip, the status window (#STWIN), the
four button bars (see *Button bars* below), command line, status bar (FROZEN and LUA badges too)
(connection, status text, password-mode badge, the tick timer and the connection timer, NAWS size), the main toolbar as cMUD's (Sessions ▾ with the saved sessions, Reconnect and Disconnect; Settings; Library (cMUD's community package library: disabled until azMUD has one); Aliases,
Variables, Paths, Triggers, Macros and Buttons, each the package editor on that kind; Prefs; Map), minimal icons
(`Styles/ToolbarIcons.axaml`, `PathIcon`s in the theme's `ToolbarIconBrush`) over captions, hidden by Layout › Main
Toolbar (`%pref(Toolbar)`), in the unified title bar (`ExtendClientAreaToDecorationsHint`
on macOS). Native menu (macOS global menu bar; rendered in-window via `NativeMenuBar` elsewhere), laid out as cMUD's session
window menus (`MainMenu.BuildWindowMenu`; commands in `MainWindowViewModel.Menus.cs` and `SessionViewModel.Menus.cs`): app
menu (About, Preferences… ⌘,); File (New Connection…, Open Session…, Save Session As…, Reconnect, Disconnect, Close
Window, Close All, Import from zMUD or cMUD…, Import from PuTTY… (`PuttySessions`: the registry on Windows,
`~/.putty/sessions` elsewhere; telnet and raw sessions only), Import cMUD Layout…, Export Settings…, New Log…, Append
Log…, Log (the default log, on or off), Close Log, Save Buffer…, View Log…, Print ▸ (Screen…, Selection…, Scrollback…,
Colour; see *Printing*), and Exit on Windows/Linux — on macOS Quit is in the app menu); Edit (Cut, Copy, Paste, Copy Special ▸, Select All, Clear, Spell Check (each misspelt word of the command
line with the dictionary's suggestions), Find…, Find Next/Previous); View (All Settings, Library (disabled, as on the toolbar), then the package editor
filtered to Classes, Aliases, Variables, Paths, Triggers, Macro Keys, Buttons, Menus, Status Bars, Tab Completion,
Directions or Locations (`SettingsEditorViewModel.ShowOnly`), Timestamps, Freeze Output, Sounds, Scroll Up/Down One
Line (cMUD's Ctrl-Up/Ctrl-Down, which scroll the output one line while the command line is empty; with text typed they
search the history by it), text size); Options
(General…, Colours…, Fonts…, Sounds… — the Preferences window at that page —, Theme ▸ Dark/Light/Follow the System,
Parse (Ctrl+R), Lua Command Line, Enable Triggers (#IGNORE), Session Properties…, Map Preferences…, Set Up
Auto-Login…, MSP Sounds…); Actions (Make Alias…, Record Alias (#RECORD), Record Path, Speedwalk to Path… (cMUD's Ctrl-S:
⌘S / Ctrl+S), Simple Trigger Wizard…, Make Trigger…, Define Macro Key…, Make Button… (cMUD's Ctrl-B: ⌘B / Ctrl+B), Add Tab Word…, Pick Colour… (cMUD's Ctrl-I "pick color": ⌘I / Ctrl+I; `ColorPickerViewModel`: zMUD's sixteen colours, the HTML names and sliders; a named colour is inserted at the caret as its name, any other as `$RRGGBB`; the package editor's Edit › Insert Colour… does the same in a script), Define Status Bar…, Tick Timer… (its
preferences), Sync Timer (#TS), Send File To Server… (the lines sent as they are), Execute Script… (a zScript or `.lua`
file run in the session)); Tools (AutoMapper, Map ▸ (Mapper Window, Stay on Top, Dock at Top, Map Edit Mode, Open/New/Save/Import Map, Export Map
Image), Room Properties…, Command History… (cMUD's Ctrl-H; ⌘Y on macOS, where ⌘H hides the application), Script Debugger, Status Window, Statistics… (`SessionStatistics`:
bytes over the wire and as text, the MCCP saving, lines, gags, commands, connections, the scrollback and the settings
by kind), Check Scripts…); Layout (Auto-save Layout, Lock Layout (`SessionLayout.IsLocked`: no dragging, floating or
pinning), Lock Buttons (off: buttons are dragged to a bar or over the text, see *Button bars*), Panels ▸, Float Panel ▸, Dock Floating Panels, Split Window, Clear Window (a blank screen; the scrollback
stays), Empty Scrollback, Save Session Layout, Save Layout As…, Load Layout…, Save Layout as Default, Reset Layout);
Window (Minimize and Zoom on macOS, Stay on Top and Transparency ▸ (cMUD's system menu, for the main window; see
*Stay on Top and Transparency*), Next/Previous Window, Move to New Window or Merge into Main Window (see *Session
windows*), Status Window, Reference, Script Debugger, Mapper Window, then the
sessions numbered, the active one checked); Help (Contents, Search…, Language Reference, Mapper
Reference, Commands and Functions (F1), cMUD Online Help). **Scripts**, before Window, while the active session has #MENU
items (`ScriptMenuBar`, from `SessionViewModel.ScriptMenuBarEntries`): cMUD places menu objects and menu classes on its
main menu and toolbars by customising them (drag and drop in Customize), which azMUD does not have, so they get a menu of
their own: the items of the output's right-click menu (with their sub-menus), then each menu class they do not already
show (a class with the sub-menu option, `#CLASS name {menu}`, or the class of a menu button) as a sub-menu named after
the class. Choosing an item runs its script as the right-click menu does (%caption is its caption). The menu follows the
active tab and is rebuilt when its menus, classes or buttons change (`MainWindowViewModel.ScriptMenusChanged`) and as
it opens, so captions such as `HP @hp` show the values then. cMUD items azMUD does not have are left out rather than shown
disabled (Print Setup, the thesaurus, the database, FTP, the Editor (cMUD's plain file editor), the
message log, Windows themes, the licence and update items). Check marks are refreshed as a menu opens. On Windows and Linux, where the menu shortcuts use Ctrl,
cMUD's Ctrl+R and Ctrl+K belong to the command line, so Reconnect is Ctrl+Shift+R and Empty Scrollback is Ctrl+J (cMUD's
"clear window"). The window icon is
the picked app icon (see App icon below).

**Sessions dialog** — profile list with name/address, New/Duplicate/Delete, editable name/host/port/encoding/
character/password/map file, "Save the password in the macOS Keychain" (or the platform's store), "Log in
automatically" (with what AutoLog will do for the session and, while the character and password are blank, Detect My
Next Login, which also undoes "Never"; see *AutoLog*), the packages the session loads (a summary: they are managed in the package editor), Connect (double-click works
too). The details are a **draft** (`ProfileItemViewModel`): nothing changes until **Save** (⌘S / Ctrl+S; enabled once
something differs from the saved values, so changing a field back leaves nothing to save; the list marks the session
"● unsaved"), and **Revert** throws the edits away. Selecting another session, Close (or the window's close button) and
Connect with unsaved edits ask Save / Discard / Cancel in an in-app dialog (`ScriptDialogs.CreateYesNo`, owned by the
sessions window); Cancel keeps the edited session selected. New and Duplicate create a draft that joins the list of
saved sessions only when saved (Revert or Discard drops it; connecting to it asks to save it first); Delete asks for
confirmation (a never-saved draft is just dropped). Only the fields that were edited are written on Save, so changes a
running session made meanwhile (AutoLog filling in the character) are kept. **Import cMUD
Sessions…** reads cMUD's global session list (`sessions.db`, `CmudSessionList` over AzMud.Import's `CmudSessionsDb`):
cMUD 3.x's `chardb` sessions with their host from the `hosts` table when their own is empty (as cMUD 3.34 stores
them), the session folder found next to `sessions.db` when the recorded Windows folder is not on this machine, and a
heuristic (every table with a host column) for other files; sessions whose name is already in the list are
skipped, passwords go to the credential store. Persisted via `IProfileStore` → `NativeProfileStore`, one session folder
per profile (`~/.azMUD/sessions/<session>/session.azmud.json`, see *Where azMUD keeps your data*). A "Demo World" profile
is created on first run. **Prompt for password** (cMUD's Edit Session › Character option; `SessionProtection`, the profile's
`azmud.promptPassword`, imported from `sessions.db`'s `PromptPass`): a checkbox under the password, a draft like the other
fields and only with a password. A protected session's properties are hidden behind Unlock… in the list, and Connect,
Open Offline, Duplicate and Delete ask first (once while the list is open); File › Open Recent, the Dock menu, `#SESSION`,
`--connect`, `RestoreSessions` and a composite's members ask too (`MainWindowViewModel.ConfirmSessionAccessAsync`). The
check is Touch ID or the Mac's password (`MacLocalAuthentication`: LocalAuthentication's `LAContext` through the
Objective-C runtime, its reply in a global Objective-C block), else the session's password in a popup, as cMUD asks.
**Folders** (cMUD's "Using folders"; `SessionsViewModel.Folders.cs`): New Folder (also in
the list's right-click menu) makes a folder in the one shown; a session dragged onto a folder, or moved with its
right-click Move to Folder ▸, goes in it, and onto ".." out of it (saved at once: the folder is the profile's
`azmud.listFolder` option, `SessionListFolders`, not part of the draft); a double-click opens a folder; a folder's
right-click menu renames or deletes it (its sessions and folders move to the folder above; cMUD's help does not say
what its delete does); **Show All** lists every session wherever it is. The folder list and Show All are kept in the
preferences (`AppPreferences.SessionFolders`, `SessionsShowAll`), so an empty folder stays; a new session goes in the
folder shown, and selecting a session opens its folder. cMUD's own folders are not imported from `sessions.db`
(`FolderIndex` and `RecKind` are in its schema, but no sample has a folder). **File › Open Recent** and, on macOS, the
**Dock icon's menu** (`MainMenu.BuildDockMenu`, Avalonia's `NativeDock`) stand in for cMUD's desktop session icons:
the ten sessions connected last (cMUD's Last Connected), newest first, then Sessions…; choosing one opens it. Each session shows its **icon** (cMUD's Image file, `Profile.SessionIcon`: an image file,
absolute or in the session's folder, 32×32; Browse… picks one; cMUD's built-in image names such as `cmudicon` show the
session's initial, `SessionIcons`) and has **notes** (cMUD's Notes tab: `azmud.notes`, an imported session folder's
description until edited, `SessionNotes`), edited in the details and shown under the list when it is selected (a
double-click there edits them); both are part of the draft. **Open Offline** is next to Connect.

**Lookup and Ping** (cMUD's Edit Session buttons, `SessionsViewModel.Network.cs`, `Services/NetworkProbe.cs`) sit beside
the host and run only when clicked, against the host and port in the fields (the draft's, saved or not): Lookup lists the
host's addresses (the system resolver; an address is its own answer), Ping times a TCP connection to the host and port
and closes it at once ("mud.example.org:4000 (192.0.2.7) answered in 23 ms"). cMUD's Ping is ICMP, which needs
privileges on macOS and which its help says many MUDs and ISPs block, so azMUD's measures what connecting depends on; the
MUD sees a connection that closes straight away. Failures say why (unknown host, refused, timed out after 10 s). The
window's status bar shows cMUD's **Last Connected** and **Total Time** for the selected session (`SessionPlayTime`:
`azmud.lastConnected`, UTC, and `azmud.totalSeconds` in the profile): the session tab records the time its connection
opens and, when it ends or the tab closes, adds its length (`SessionViewModel.PlayTime.cs`, on `Shell.Time`); offline
time does not count, and a connection still open is counted when it ends. Importing cMUD's `sessions.db` brings each
session's `LastTime` (cMUD's local time) and `Secs` over.

**Auto-reconnect** (cMUD's, `SessionViewModel.Reconnect.cs` over AzMud.Client's `AutoReconnect`; Preferences › Network ›
Connection: `AutoConnect`, on by default, `ConnTime`, `ConnTime2`, and azMUD's `ConnRetries` and `QuitCommands`, per session
with an All sessions default) — when the MUD closes the connection or the network fails, the output shows "Reconnecting
in 10 s (try 1 of 20). Cancel · Reconnect now" under the "--- Disconnected ---" line, one line updated every second;
the try reconnects to the last address (`ClientSession.ReconnectAsync`, so onConnect's ReconnectFlag is 1). A failed try
schedules the next: 20 at most, the first 10 `ConnTime` seconds apart and the rest `ConnTime2` apart, then "gave up".
Nothing starts after Disconnect or #DISCONNECT (they close the connection locally), nor when the last command sent within
the last minute starts with one of the `QuitCommands` (quit, logout, logoff). Cancel, Disconnect (enabled during the
countdown) and File › Reconnect stop the countdown; closing the tab does too. A session that reconnected on its own has
a yellow dot on its tab (cMUD's) until its next disconnect. The timers run on `MainWindowViewModel.Time` (tests use a
manual clock).

**Import** — File › Import from zMUD or cMUD… reads packages, XML and text exports, zMUD `.MUD` settings files and
session folders into the active session (or a new one); a `.MUD` is always converted from zMUD, with its report. For a zScript text export it asks whether to convert zMUD syntax to cMUD's (AzMud.Import's
zMUD-source mode, as cMUD converts zMUD settings); the conversion is the default when `ZMudSourceDetector` finds
zMUD-only syntax, and the question names what it found. After a conversion whose Compatibility Report has entries, the
report (`CompatibilityReport.ToText()`) opens in `ReportWindow`: selectable text, Copy and Save… (`ReportViewModel`).

**Export** — File › Export Settings… (`ExportSettingsViewModel`, `ExportSettingsWindow`) writes the active session's own
settings and/or its loaded packages, as checked, as a cMUD 3 package (`.pkg`, SQLite 3) or cMUD XML, with AzMud.Import's
lossless writers (`PackageExport.BuildExport` → `CmudPackageWriter` / `CmudXmlWriter`), so settings can go back to cMUD.
A package exported on its own is written as that package: `PackageLoader` remembers the cMUD data of the file it read
(`PackageExport.RememberSource`: the original rows, the `desc` row with the name and version, `config`, `views` and rows
of unknown kinds), so an unchanged package is written back row for row (every sample package in `references/Packages`
round trips through a session). The session with packages, or several packages, go into one file with each package as
a module (its own window row when it came from a cMUD file), in the order listed (▲/▼). The package editor's Export…
and Save of a loaded package use the same data.

**Syntax and Compatibility Report** — Tools › Check Scripts… (`ScriptCheck`, `ScriptCheckViewModel`,
`ScriptCheckWindow`, a window that stays open beside the editor) is cMUD's Compatibility Report over the session and its
packages: every script and pattern (aliases, triggers and their states, buttons and their off scripts, classes'
OnEnable/OnDisable, events, functions, macros, alarms, menu items) parsed with AzMud.ZScript's parser (errors and
warnings with line and column; Lua through the Lua compiler; trigger patterns through the pattern compiler) and checked for
zMUD-only syntax with AzMud.Import's zMUD-source detection (`ZMudSourceDetector.DetectScript`: `@var = value`, `[expr]`,
`<@var>`, `%%1`, single `|`/`&`, `#GALIAS`, `#MENU` paths) and zMUD's special aliases (`atconnect`… → the events). A
double-click (or Open in Editor) shows the setting in the package editor with the caret on the problem; Check Again,
Show warnings, Copy and Save….

**Background saving** — scripts change the profile all the time (variables, `#ALIAS`/`#TRIGGER` at run time, the
mapper's location marker). A session's `ClientSession.SettingsChanged` and the mapper's `LocationChanged` call
`ProfileLibrary.MarkDirty`: the profile is saved 2 s after the last change, and at most 10 s after the first unsaved one
while changes keep coming, so a crash loses a few seconds at most. The JSON snapshot is taken on the UI thread
(`IProfileStore.PrepareSave`); the file is written on a worker thread, one write at a time, atomically (temp file,
flush, rename). A disconnect saves what is pending, and quitting (`MainWindowViewModel.Dispose` → `ProfileLibrary.Flush`)
saves it and waits. Transient settings (loaded packages) are never written; passwords never are.

**Passwords** — `Profile.Password` never reaches a profile file. `CredentialProfileStore` wraps the profile store:
with "save password" on, the password goes to the platform's `ICredentialStore` under a stable id
(`Profile.Options["azmud.credentialId"]`) and comes back when profiles load; turning it off deletes it. The stores are
the macOS login keychain (service `azMUD`, `MacCredentialStore`: by default through Apple's `/usr/bin/security` tool,
`SecurityToolCredentialStore`, or per app through Security.framework, `KeychainCredentialStore`, as
`%pref(KeychainAccess)` chooses; the password is never on a command line), the Windows Credential Manager (`advapi32` Cred*), and on Linux `secret-tool` (the secret goes through
stdin); without one, passwords are kept only while azMUD runs. A password found in an older profile file is moved to
the store and the file rewritten without it.

**AutoLog** (`Session/AutoLog`, `Session/AutoLogDetector`) — cMUD's auto-login: triggers in a class folder called
`AutoLog` (any folder, any case: cMUD packages have `autolog`), typically a name prompt pattern running `#CH` and a
password prompt pattern running `#PW`. #CH sends `Profile.Character`, #PW sends `Profile.Password` raw (not echoed,
not logged). The character and password are kept with the session (the password in the credential store, see
*Passwords*), never in the settings, packages or profile file.

* **Running.** On connect the class is enabled when the session's "Log in automatically" is on
  (`Profile.Options["azmud.autoLogin"]`: `"0"` off, `"1"` or missing on, as in cMUD, so an imported package with an
  AutoLog class logs in without further setup), and disabled once five command lines have been typed, so the password
  is never sent into the game; the next connect enables it again. Turning the option off disables the class at once;
  turning it on enables it at the next connect. While the character and password are both blank, a class whose triggers
  use them stays off (they would send empty lines).
* **Detection** (cMUD's first-run wizard). While the character and password are blank, `AutoLogDetector` watches the
  prompts and the typed commands. A line typed at a prompt-like line (a GA/EOR or timed-out prompt, or a line ending
  with `:` or `?`) is a name candidate; the line typed next at a password prompt (the server turned echo off with
  IAC WILL ECHO, or the prompt says "pass") is the password. The login counts as done after five more lines from the MUD
  or at a prompt that is not a question (the game prompt, a MOTD "[ Press Return to continue ]"); a "Reconnect?" question
  or Enter at the MOTD in between is fine, and another password prompt first (retyped or wrong password) replaces the
  password. Detection offers the result from the **second** connection on (the first is usually character creation;
  `azmud.autolog.connections` counts them). On the first one the output says "azMUD saw you log in as Zugg… or *set it up
  now*": the link, Options › Set Up Auto-Login… and the sessions dialog's Detect My Next Login detect on the first
  connection too.
* **The wizard** (`AutoLogWizardViewModel`, `AutoLogWindow`): the name prompt pattern, character, password prompt pattern
  and password (masked, with Show), each editable, and Create / Not now / Never for this session. The patterns are the
  prompt text as a zMUD pattern, anchored and escaped (`What be thy name, adventurer? ` → `^What be thy name,
  adventurer~?`, `Password: ` → `^Password:`), firing on prompts and lines. **Create** fills in the character and password
  (saved in the credential store), creates (or updates) the AutoLog class with the two triggers, disabled until the next
  connect since this login is done, and saves the profile. **Not now** asks again at the next login; **Never** stores
  `azmud.autolog.never`.
* **Migration.** A profile with a character and password but no AutoLog class (the old heuristic auto-login's
  profiles, credentials typed into the dialog, sessions imported from cMUD's `sessions.db`) gets a default class on
  connect: regex triggers for the usual name prompts ("By what name…", "What be thy name…", "Login:", "Name:"…) and
  password prompts. MXP `<USER>`/`<PASSWORD>` are still answered by the Client.

**Sounds** (`Sound/`) — `SoundManager` plays a session's MSP `!!SOUND`/`!!MUSIC`, MXP `<SOUND>`/`<MUSIC>`, #PLAY,
#BEEP, #MEDIA and the telnet bell through an `ISoundPlayer` (per OS, see *Layout*; process-based players are started
with an argument list, never a shell; pause/resume use SIGSTOP/SIGCONT). MSP rules: one sound channel (a request plays
when nothing plays or its priority P is higher, otherwise it is ignored), one music channel (the same file with C=1
keeps playing), L repeats (-1 loops until Off), V volume, T sub-folder, `*`/`?` pick a random file, a name without an
extension gets `.wav`/`.mid`. Files are looked up in the profile's `sounds/` folder; a missing file is downloaded from
U (or the default URL set by `Off U=`) + T + name into that folder, so it is cached (http/https, 20 MB at most, never
outside the folder). #PLAY files play alongside; `#PLAY off` stops them. View › Sounds mutes a session (kept in the
profile, `azmud.sounds`). The desktop app uses `SoundPlayers.CreateDefault()`; tests and headless use a null player.
**Options › MSP Sounds…** (`SoundList`, `SoundListViewModel`, `SoundListWindow`) is cMUD's MSP Sounds page: every sound
the MUD asks for is recorded (name, class `T`, URL, the last trigger, how often, whether it was found), filtered by class;
a sound or a whole class can be switched off, and the URL and a file of the user's (anywhere on disk) replace the MUD's;
Save and Cancel. It is kept in the profile (`azmud.msp.sounds`, tab-separated lines, and `azmud.msp.classesOff`).

**Logs** — #LOG and File › Log write text, ANSI or HTML (see the `SessionUi` table); Preferences › Session › Logging has cMUD's
Log Commands, Log ANSI, Save scrollback, timestamps, gagged lines and "Log after triggers are executed" (`LogAfterTrig`:
off, the client logs each line as the MUD sent it, before the triggers change it). **File › View Log…**
(`LogViewerViewModel`, `LogViewerWindow`) opens a `.log`, `.txt`, `.ans` or `.htm(l)` log read-only with its colours
(AzMud.Client's `LogReader`: ANSI codes in the active session's palette; azMUD's `<span style>` HTML and the `<font color>`
HTML of older clients), links that open in the browser, and Find (⌘F).

**MCP simpleedit** (`SessionViewModel.Features.cs`) — when a MOO sends `dns-org-mud-moo-simpleedit-content`, the
session opens `McpEditorWindow` (`McpEditorViewModel`, not modal, titled with the name and the session): the text in a
monospace editor (one line for a `string`), the server's reference under it, Save (sends `simpleedit-set` on that
session's connection and closes) and Cancel (closes; nothing is sent). `SessionViewModel.McpEditors` lists the open ones.

**MXP** (`SessionViewModel.More.cs`) — besides the tags in the `SessionUi` table: `<FRAME>` opens a frame as a named
window, its attributes read as #MAKEWINDOW's options (`MakeWindowOptions.ParseFrame`; a negative Left or Top counts from
the right or bottom edge): Title is the tool's title; Internal frames dock at the right for Align left/right, above the
output for top, else below (`SessionLayout.DockAt`), their dock taking the frame's Width (beside the output) or Height
(above or below) as a share of the tab (`SessionLayout.SizeDocked`, `MainArea`); the others float, at Left/Top with
Width × Height when given (`ApplyWindowOptions`); Scrolling=no hides the scroll bar. Action=Close closes it, and Action=Redirect (handled by the MXP processor)
sends the text that follows there until `_top` or `_previous`. `<RELOCATE host port>` asks Connect / Stay (cMUD's
`ReportRelocate`; off, it moves at once) and connects there. The MXP page of the preferences: `MXPUnderline`,
`MXPCommandMenu` (off: a link's command is sent as it is), `ExpandMXP` (a typed line starting with a tag is shown as #MXP
shows it), `DownloadImage`, `MXPDebug`, and azMUD's `MXPTags` (cMUD's Tags page: `20 gag`, `21 fore=red back=navy`,
`22 window=Chat`, `23 off`) and `MXPDisabledElements`; they reach the client's `ClientSessionOptions.Mxp`
(`MxpDisplayOptions`), shared by its MXP interpreters.
Pueblo: `DoPueblo` (Session › Emulation), `PuebloDetect` and `PuebloPopup` (the MXP page's Pueblo emulation group)
set `ClientSessionOptions.EnablePueblo`, `DetectPueblo` and `PuebloPopups`; a Pueblo `<xch_pane>` arrives as a `FRAME`
tag, so it opens frames as MXP's does.

`LooseMxp` (Session › Emulation, "Loose MXP (no handshake)", off by default) sets
`ClientSessionOptions.LooseMxp` → `MxpOptions.Loose`: the MXP interpreter is mounted on connect without waiting for a
Telnet handshake, and secure elements (`<SEND>`, `<H2>`, `<A>`, …) are allowed in open mode. It is for servers — notably
Chinese MUDs — that emit raw MXP markup but neither negotiate MXP (option 91) nor send `ESC[1z` to enter secure mode;
with it off those tags stay literal text. As with any MXP parsing, a server that intends `<...>` as plain text may be
affected while it is on.

`BypassPkuxkxMxpImage` (Session › Emulation, "BYPASS PKUXKX MXP IMAGE Show", off by default) sets
`ClientSessionOptions.BypassPkuxkxMxpImage` → `MxpOptions.BypassPkuxkxImage`. When it is on, an MXP `<IMAGE>` tag
whose `url` contains both `fullme` and `zmud` (the PKUXKX fullme captcha pictures, e.g.
`http://fullme.pkuxkx.net/zmud/`) is skipped: no placeholder is inserted into the output, so nothing is downloaded or
drawn. Other images and `#PKU_FULLME` are unaffected. Applies to the next connection.

**Packages** (`PackageLoader`) — a profile can list extra `.pkg` (or XML/text export) files or library packages
(`Profile.Options["azmud.packages"]`, managed in the package editor; the sessions dialog only lists them): each is read with AzMud.Import when the session
opens and added as a module class named after the file, marked not-saved (so it never goes into the profile file,
and edits to it are not written back to the package). #LOAD loads one and adds it to the list, #UNLOAD removes it,
%packages lists the enabled package modules and %packages(window, list) enables exactly the listed ones.

**Script debugger** (`DebuggerViewModel`, `DebuggerView`, a dock tool that opens in its own window; #DEBUG, Window ›
Script Debugger ⌥⌘D) — per session, cMUD's categories (help, "Script Debugger"), each ticked on or off in the Show list at
the left: session text, #DEBUG messages, #WATCH values, script errors, thread start (every script run: `command line
started`, `trigger "x" started`; and #THREAD), thread end (ended, stopped, suspended, or `waiting` in #WAIT/#WAITFOR),
thread resume, triggers with their `%1..` captures, output line changes (`"orig" → "new"`, gags), ANSI codes (each line's
codes as colour triggers see them), raw input/output (the bytes received and sent as #DEBUGFILE writes them, telnet
commands and options by name, `telnet: GMCP (201) on, done by the MUD`), text sent, variable changes (`@hp: 100 → 95`;
other settings that change) and compiles. #DEBUG, #WATCH and errors are recorded always, the others while Enabled (on
once it has been shown). The sources are `ZScriptEngine.Trace` and the client's `RawData`, `TelnetNegotiation`,
`CommandSent`, `LineChanged`, `LineAdded` and `SettingsChanged` (`SessionViewModel.Debugger.cs`); a category is only
subscribed to while it is recorded. Passwords never appear (the client hides them, and nothing is compiled into the
debugger while the MUD's echo is off). Under the Show list, cMUD's class tree: unticking a class (or window, module,
package) hides its messages and its sub-classes' (triggers, scripts and variables know their class); Refresh reads the
classes again, as cMUD's "Refresh Class Tree". The search box above the messages shows only the entries containing its
text ("12 of 340"). Add Separator (also added for each command line), Clear, Save… (the entries shown); 5000 entries. Its **GMCP** tab is an inspector: the packages received on the
connection (message count, time of the last one, invalid JSON in red), the selected package's stored (merged) data
indented, what the server was told in Core.Supports and the last Core.Ping time; it follows new messages while shown.
See [docs/reference/gmcp.md](../../docs/reference/gmcp.md). Its **MXP** tab (`MxpTablesViewModel`) is cMUD's MXP Elements and
Entities pages: the elements the MUD defined, the ones #MXP defined (User) and the built-in ones (open or secure, empty,
attributes, definition, line tag, flag), each with cMUD's checkbox (off: its tags are ignored and its text shown plainly;
kept in the session's `MXPDisabledElements`), and the entities (a PRIVATE one's value hidden), filtered by origin; it
reads them again when it is shown and on Refresh.

**Help** (`HelpLibrary`, `HelpViewModel`, `HelpWindow`; #HELP [topic], the Help menu, F1 / ⇧⌘?) — azMUD's user guide
(`docs/guide/azmud-user-guide.md`: Welcome, Getting started, the sessions list, importing from cMUD and zMUD, the command
line, the mapper, packages, preferences, the differences from cMUD and where the data is) and `docs/reference`
(commands, functions, language, mapper) are embedded and split into topics at their headings; Help › Contents opens
the guide's Welcome, and Help › Getting Started, Importing from cMUD and zMUD and Differences from cMUD its topics.
#HELP finds a topic as cMUD finds commands (`#al` and `alias` both find #ALIAS; `len` finds %len), else searches the
text. The window has a search box, the topic list and the topic rendered from its Markdown (headings, lists, tables,
code, bold, italics). **Links**: a Markdown link `[text](topic title)` and a `#command` or `%function` in backticks
that has a topic (`HelpLibrary.FindExact`) are drawn as links (the theme's link colour, underlined); a click opens the
topic, clearing a search that hides it. **Back and Forward** (the buttons over the topic; ⌘[ and ⌘] on macOS,
Alt+Left and Alt+Right elsewhere) go through the topics read, as a browser does (a new topic drops the ones after
it; the search's first match is not a step). "Search the online cMUD help" opens zuggsoft's knowledge base
(`https://www.zuggsoft.com/kb/cmud?search=…`), which is also used when the reference is missing.

**Package editor** (`SettingsEditorView`, `SettingsEditorViewModel`; View › All Settings, ⇧⌘E, #EDITOR) —
modelled on cMUD's Package Editor (its layout and workflow, restyled to the azMUD theme, dark or light):

* **A dock tool** (`EditorTool`, Layout › Panels › Package Editor): the editor is a pane of the session's layout like the
  map or the Claude pane. The first time it opens in a window of its own (1180×780, cMUD's editor size; its tool header
  is the title bar on macOS); it docks in the session's window (dragged onto a dock target, or the header's ▾ › Dock
  At), tabs with other tools, auto-hides, floats again, and other tools dock into its window (the Claude pane beside it,
  for one). Where it is goes with the session's layout (`layout.json`; a saved layout with the editor open opens it
  again there, the editor made then). Opening it (the menus, the toolbar, ⇧⌘E, #EDITOR, a setting's Open in Editor, a
  syntax problem, Claude's Apply) shows it where it was, in front, with the keyboard in its tree
  (`SettingsEditorViewModel.RequestFocus`). Closing the tool keeps the editor (`SessionViewModel.PrepareSettingsEditor`:
  one per session, kept while it is open, brought up to date with `Sync` as it opens again) and its view (the pane is
  made once per tool and moves into each new place: `DockViewLocator.EditorShell`), so it opens again at once; the
  session closing closes it with its other floating windows. Closing it with unsaved edits (its ×, its menu's Close,
  its window's close button, File › Close) asks Save / Discard / Cancel first (`EditorTool.ConfirmClose`,
  `SessionDockFactory.OnWindowClosing`); Cancel keeps it open. Its dialogs (questions, prompts, pickers, Package
  Properties, the colour picker) open over the window it is in.
* **Keys**: the editor's shortcuts are its own while the keyboard is in it, wherever it is docked
  (`SettingsEditorView.HandleKey`, tunnelling down to the focused control inside the pane): the session's macros and
  command line do not get them (`MainWindow.IsKeyOwningPaneFocused`; typing in the tree is not sent to the command
  line), and with the keyboard in the command line the editor gets none. Every menu item's shortcut works from the pane
  too, whether its menus are a menu bar or its own row (a text box or script keeps its own Cut, Copy, Paste, Select All,
  Undo and Redo).
* **Icons** (`Styles/EditorIcons.axaml`, `Views/SettingKindIcons.cs`): every setting kind has a silhouette drawn as the
  main toolbar's (24×24, one colour, `PathIcon`): a folder for a class, `>_` for an alias, a lightning bolt for a
  trigger, `@` for a variable, a clock for an alarm, a key cap for a macro, a push button, a bell for an event, two
  footprints for a path, a dial for a gauge, a window's status strip for a status bar item, an italic f for a function,
  a dropping menu for a menu item, the Tab key's arrow for a tab word, a compass for a direction and a map pin for a
  location. Kinds that have a main-toolbar button use its geometry (`ToolbarIcons.axaml`: Sessions' folder, Triggers,
  Macros, Buttons, Paths), so each shape has one source. `KindIcon` draws a kind's icon in the kind's colour (the
  theme's `Kind{Kind}Brush`, following the theme) in the tree rows, the editor header and the New ▾ menu; down the
  filter bar the icons are the toolbar's single grey at rest and take the kind's colour (with the checked background)
  when the filter is on — sixteen colours in a column read as noise, one lit icon shows the filter at a glance. The
  letter badges (`SettingNodeViewModel.Badge`) stay for plain-text uses. The toolbar's actions have icons of the same
  kind (a plus for New, a check for Save changes, a turning-back arrow for Revert, a bin, arrows for the moves, a
  checked circle for Check Syntax, arrows for the package ▲/▼); the package strip's other buttons keep their captions.

* **Editor help** (cMUD's code completion and code hints; `ScriptAssistance` for every script editor of the window, the
  inherited `ScriptEditor.Assistance`): typing `#` and a letter opens a completion list of the commands (in the case
  typed, with their minimum abbreviation), `%` the functions and predefined variables, `@` the session's variables with
  their values, `$` the script's locals and named parameters, and in Lua `zs.`, `zs.cmd.`, `zs.func.`, `zs.sys.`,
  `zs.var.` and the keywords; Ctrl+Space opens it anywhere; Enter or Tab inserts. Each item shows its syntax and summary
  from the command reference. A hint line under the script shows the syntax of the function whose parentheses hold the
  caret, else of the statement's command, with the argument the caret is in. Multi-line `{}` blocks fold (and Lua's
  `function`/`if`/`do`/`repeat` blocks); the bracket at the caret and its partner are highlighted (red without one);
  strings and comments are left out of all of it. **F1** opens the command reference at the command or function under
  the caret. The colours are cMUD's editor colour preferences (Preferences › Styles › Syntax Editor: `stxBackground`,
  `stxText`, `stxComment`, `stxCommand`, `stxVariable`, `stxFunction`, `stxOperator`, `stxLogical`, `stxDelim`; empty
  keeps azMUD's), applied by `ScriptHighlighting.Apply`, which loads the `.xshd` definitions again with them.
  **Links** (cMUD's variable and alias links; `ScriptAssistance.LinkAt` in `Scripting/ScriptLinks.cs`): hovering over a
  name that is one of the session's settings shows a tooltip with its value — `@hp = 42` and its class for a variable,
  the parameters and start of the script for a function (`@name(`), an alias (the first word of a statement), an event
  (`#RAISE name`) or a class (`#T+ name`); a bare name where a command takes a variable (`#ADD hp 1`) counts too, and in
  Lua `zs.var.name`. Holding ⌘ (Ctrl on Windows and Linux) underlines the name under a hand cursor, and ⌘-click (or
  **F12** at the caret) opens that setting (`SettingsEditorViewModel.OpenLink`). **Back** and **Forward** (View ›
  Back ⌘[ / Forward ⌘], and the arrows at the left of the editor's header) go through the settings the links left and
  reached, as a browser's history; settings deleted meanwhile are skipped.

* **Menu bar** (`PackageEditorMenu`), laid out as cMUD's Package Editor menus. On macOS it is the menu bar of the editor's
  floating window (`ToolHostWindow.UpdateMenuBar`, the mapper's mechanism: one menu bar per window, the pane's items
  shown and the session's hidden; with the Claude pane beside the editor the pane with the keyboard decides, so the
  session's menus come back while typing to Claude), and of a session window while the editor docked in it has the
  keyboard (`FocusedPaneMenuBar`, which also keeps the session's ⌘S, ⌘W, ⌘K… off the editor). Docked, and on Windows
  and Linux, it is also a row at the top of the pane (`PaneMenuItems`: the same items, the shortcuts shown). Switches are check items and choices radio items,
  refreshed as a menu opens and as the editor changes. **File**: New Package…, Open… (⌘O; Load Package…), Save (⌘S),
  Save Package As… (the package tab's settings as a `.pkg`, cMUD XML or `.json`; a loaded package then uses the new
  file, as in cMUD: the session's package list names it and Save writes there, `PackageLoader.ReplaceEntry`; the
  session's own settings are written out), Remove Package (Unload), Import XML… (a cMUD
  XML file's settings added after the selection as new settings; windows and modules at the top level), Export XML
  (All)… (the tab as one XML file), Compatibility Report (the Syntax and Compatibility Report, as Tools › Check
  Scripts…), Close (⌘W). **Edit**: Undo, Redo (⌘Z/⇧⌘Z; see *Undo* below), Cut, Copy, Paste (⌘X/⌘C/⌘V: the focused text box's or script's text; with the tree
  focused the selected setting as cMUD XML — Cut deletes it, Paste adds the clipboard's XML as new settings), Enabled,
  Export Selection to XML… (the setting as edited; a class as saved, with its contents), New ▸ (New class, the cMUD
  kinds, azMUD's Macro, Alarm, Gauge, Tab Word and Location, then New Window, New Module, New Map Module: a top-level
  object in a package tab of its own), Delete Setting (asks; no shortcut, the Delete key is the tree's), Package
  Properties… (`PackagePropertiesWindow`: the package's name, version and description to edit — its cMUD `desc` row —
  with Save Changes and Cancel, and its file, load order and contents; the changes are unsaved edits until Save, which
  writes them with the package, or with the session for the session's own; the tab shows the package's name, the
  modules inside keep theirs).
  **View**: Find (⌘F, the search box), Back (⌘[) and Forward (⌘]) through the settings reached by the script editor's
  links (see Editor help), Group by class (the class folders; off, the flat list), Toolbars ▸ (Filter,
  Main Toolbar, Search, Packages, Save Change), Panels ▸ (Tree panel, Editor panel), Show ▸ (All, Show only this class
  — the tree rooted at the selected setting's class, as the class selector —, then one kind: Classes, Aliases,
  Variables, Functions, Paths, Triggers, Alarms, Events, Macros, Buttons, Menus, Status Lines, Gauges, Directions,
  Locations, Tab Words), Sort by Name / Sort by Priority (the tree only: classes first then by name, or lowest priority
  first; the settings keep their order; the checked one again goes back to it), Use script wizard (the Hide wizard by
  default preference, reversed), Show hidden classes, Show default packages (the `DefPackages` preference's packages:
  off, as in cMUD, they have no tab and are left out of All), Show options panels (More/Less), Show advanced tabs (Compiled Code
  and XML; on by default), Auto Update (on by default: outside changes are followed live; off, they wait for Refresh or
  Save), Restore default layout (every toolbar and panel, the options panel, the tree's width), Refresh (takes in
  outside changes now; drafts stay). **Editor** (the selected setting's script): Load script from file… (a `.lua` file
  makes it Lua), Save script to file…, Reformat script (Ctrl+M on Windows and Linux; `ScriptFormatter`, see below),
  Check syntax (⌘K / Ctrl+K), Check spelling… (⌘L / Ctrl+L, as cMUD's Ctrl-L: each misspelled word of the quoted text and comments with the
  dictionary's suggestions, or Ignore), Execute script (the script as edited, run in the session), Find… (⇧⌘F),
  Find Again (⌘G), Replace… (⌥⌘F; Ctrl+H elsewhere) — AvaloniaEdit's find bar in the focused script editor —, Auto
  spell checking (the `SpellCheckEditor` preference), Syntax Highlighting, Show code completion (off: Ctrl+Space
  only), Show syntax tips, Show line numbers, Show folding, Word wrap (`ScriptEditorSettings`, the inherited
  `ScriptEditor.Settings`; per session, while azMUD runs). **Help**: Contents (the command reference), Getting Started
  and Package Editor (cMUD's online help on the topic). No item has an F-key: cMUD's F3–F11 are the window's (F3
  classes, F4 all, F5 aliases, F6 variables, F7 paths, F8 triggers, F9 macros, F10 buttons, F11 menus, as View › Show),
  not menu key equivalents, which macOS would take from a macro's key box (the box keeps them, and F3 in a script is
  its Find Next). Every change
  made from the menus is a draft until Save, like any other edit. cMUD items azMUD does not have are left out rather
  than shown disabled: Edit › Options ▸ (Apply filter to tree panel, Apply filter to class panel, Only show folders
  in tree panel: they are about cMUD's class panel, which azMUD does not have), View › Toolbars › Customize, View ›
  Panels › Show dock panels and Class panel (the editor's panels do not dock) and View › Show › Styles (no style
  settings). Four are left out because what cMUD
  does with them is not documented (to be revisited): File › View Package (perhaps a package file shown without
  adding it to the session), Edit › New › New child setting, Edit › Reset Priorities (perhaps the class's priorities
  renumbered in tree order) and Editor › Refresh Script. Auto Update and Show advanced tabs are azMUD's reading of
  cMUD's names (cMUD's help does not describe them either).
* **The tree's right-click menu** (`PackageEditorTreeMenu`, on the tree's host panel; `SettingsEditorViewModel.TreeMenu.cs`),
  cMUD's, the same on every row, classes included: ✓ Enabled | Open in new tab, Show only this Class | Cut, Copy,
  Paste (⌘X/⌘C/⌘V on macOS, Ctrl elsewhere, as the menu bar's), Delete Setting | Copy to… ▸, Move to… ▸, Export
  Selection to XML | Execute script, with silhouette icons (`Styles/EditorIcons.axaml`). A right-click selects the row
  and the items work on it; with nothing selected only Paste can be enabled. Enabled is checked as the setting is (a
  draft, as the row's checkbox); Show only this Class needs a class (the row's, or the row itself) and roots the tree
  there, as the class selector; Paste is enabled while the clipboard holds cMUD XML (read as the menu opens, and known
  after Copy and Cut); Execute script only for the kinds with a script (`ScriptedNodeViewModel`). **Open in new tab**
  opens the row's class (a class itself) in a package tab of its own (`PackageTabKind.Class`), rooted at it, with a ✕
  that closes it; a setting directly in a package goes to the package's tab, one at the session's top level to the
  session's. cMUD's help does not say what its tab holds, so this is azMUD's reading. **Copy to…** and **Move to…** hold
  a picker in their submenu (`SettingDestinationPicker`, `DestinationPickerViewModel`): the session (its top level) with
  its classes, then each window, module, map object and loaded package with theirs, each with its icon, and ✓ OK /
  ✕ Cancel (a double-click or Enter is OK, Esc Cancel). OK copies the setting there (as edited, a class with its
  contents; `CopyTo`) or moves it (`MoveTo`; a class and what is inside it are not offered for itself), at the end of
  the place picked, and selects it (the All tab when it left this one); each is one Undo step and nothing is saved
  before Save. Export Selection to XML asks where to save (as Edit's); Execute script runs the script as edited.
* **Reformat script** (`ScriptFormatter`, cMUD's Ctrl-M): a zScript script laid out as indented lines — each statement
  on a line of its own, and the `{}` blocks of commands that run script (`#IF` and its `#ELSE`/`#ELSEIF`, `#LOOP`,
  `#FORALL`, the script of `#TRIGGER` or `#ALIAS`...) opened at the end of the line, their statements indented,
  closed on a line of their own. cMUD's pretty-printing preferences (Preferences › Styles › Syntax Editor › Pretty
  printing; `ScriptFormatOptions.From`) say how: `ppSpaceBefore` (`%f( a, b)`, else `%f(a,b)`; on), `ppCapCom`
  (`#IF`), `ppExpandCom` (`#tr` → `#trigger`), `ppLowerFunc` (`%upper`), `ppAlignBlock` (the `}` under its command;
  off, indented with the block), `ppSingleBlock` (a one-command block stays on its line) and `ppIndent` (2). The names
  are respelled by AzMud.ZScript's `ScriptStyle` (an abbreviation is only expanded to a name that is the same command;
  quoted text, escapes and the arguments a function takes as a pattern are left). Patterns, strings, string lists
  (`#VAR x {a|b}`), expressions and alias arguments are kept as written, and comments stay. The parser's syntax tree
  says which braces hold script, and the result is parsed again and compared with the original (the functions'
  spelling aside), so a script with syntax errors (or one the layout would change) is left alone. Lua is not
  reformatted.
* **Toolbar**: New ▾ (⌘N; every kind), **Save changes** (⌘S), Revert, Delete (Delete / ⌘⌫, asks first), **Check Syntax**
  (cMUD's Ctrl-K: the selected setting's scripts and patterns, its unsaved draft included, are checked with
  `ScriptCheck`; the status bar shows the first problem and the caret goes to it in the script editor), move up/down
  (⌘↑/⌘↓), the search box (⌘F; Esc clears it; name, pattern, script and value, any case, or with its **Names** switch
  the names only: a trigger's pattern, a macro's key): the tree shows the matches, the box the match selected and the
  count ("2 of 5"), and **Enter** / **⇧Enter** or its ▴▾ select the next or previous match in tree order, wrapping and
  opening its classes), Show hidden and the Package selector.
* **Package tabs**: All, the session's own settings, and one tab per package — each loaded package (#LOAD, the session's
  package list) and each top-level window, module or map object. Beside them the package management that used to be in
  the sessions dialog: **Load Package…** (copies the file into the shared library, `PackageLibrary`, loads it and adds it
  to the session's list), **New Package…** (a library package whose first module has its name, as cMUD's: the tab is that
  module; loaded), **Library ▾** (the library's packages,
  Load), **Unload** (#UNLOAD, off the list), **▲/▼** (cMUD's Up/Down: the selected package moves in the session's package
  list, the order packages load in when the session opens, and its module moves in the session, which decides between
  settings of the same name) and **Export…** (the selected class, or the tab's settings, as a cMUD `.pkg`, cMUD XML or
  native `.json`; `PackageExport`; a loaded package keeps its cMUD rows, see *Export*). A loaded package's tab and settings say that it is shared: Save
  writes an edited package back to the library (`PackageLibrary.Save`, native format; an imported `package.pkg` stays
  beside it) or to the file it was loaded from, and other sessions get the change when they load it again. Before azMUD
  first overwrites a package file in a run it copies the file beside it under cMUD's backup name, `<name>_bak<ext>`
  (`PackageExport.BackUp`; dated, `<name>-yyyyMMdd-HHmmss_bak<ext>`, when a backup exists, so none is replaced); the
  status bar names it. cMUD's default packages (`DefPackages`) have no tab until View › Show default packages.
* **Kind filter bar** (the icons on the left): show class folders (the class tree; off: a flat list of the settings),
  All (lit while no kind filter is on), and one button per kind with its name as the tooltip; a click shows that kind
  only (its icon lit in the kind's colour), ⌘-click combines kinds; cMUD's F3–F11 do the same (see the menu bar).
  Above the tree the class selector ("(root)") roots the tree at a class.
* **Tree**: classes as folders, each setting's kind icon in its colour, enable checkboxes, a detail (script preview, variable value), ● for unsaved
  edits, disabled settings and the contents of disabled classes greyed; hidden classes only with Show hidden. Drag a
  setting onto a class (or next to a setting) to move it there, with Shift (or ⌥) to copy it (as edited; a class with
  its contents; `CopyTo`); the context menu has Delete and the moves. The tree is a virtualizing list of rows
  (`SettingTreeRows`: the visible nodes depth first, an expanded class followed by its contents, each row indented by
  its depth with an expander for a class with something to show), so only the rows on screen are built and an editor
  with thousands of settings opens as quickly as one with a few; it looks and works as a tree: ▸/▾ and a double-click
  expand and collapse, → expands or goes into a class, ← collapses or goes up to the class, Enter, + and − toggle, * expands
  everything inside; a selection made elsewhere (search, a link, #EDITOR, Claude) is scrolled to, and a class collapsed
  over the selection keeps it in the editor. The rows follow expanding, filters, the package tab, the class selector,
  sorting and settings added, deleted or moved, worked out once per change on the UI thread. The Pattern, Wizard and
  Test Pattern tabs are built the first time they are shown.
* **Editor panel**: the header (`Alias: eb`, the class path, ● Modified, Enabled), a "changed outside the editor"
  notice with **Reload** / **Keep mine**, the kind's Name/Language row, the bottom tabs and the **More/Less** options
  panel (it stays open while other settings are selected; on the wizard tabs it is closed until More is pressed, as
  cMUD warns the wizard may not fit). The status bar shows the summary, messages and the script editor's Line/Col.
  Per kind (`Views/SettingEditorTemplates.axaml`: `NodeTemplateSelector`s pick a template per node type for the Name
  row, the Script Text tab and the options):
  * **Alias** — name, language; params, Auto append, Parse arguments, regex name.
  * **Trigger** — pattern, language; pattern type, state-0 type (`TriggerConditionType`; CommandInput also ticks On
    input) and parameter, ID, line colour, the options (newline, prompt, input, case, ANSI colour, repeat, stop,
    temporary, verbatim, trigger on trigger) and the multi-state list (each state with its type, parameter, pattern
    type, language, line colour, pattern and script).
  * **Variable** — name, type (every `VariableType`); the value as text, or for a String list or Database record
    cMUD's table editor (`VariableRowViewModel`): a numbered row per item, or a key and its value per row, + inserts
    a row before the one typed in, − deletes it, ↑/↓ move it, and the blank last row adds to the end (the value is
    written back in cMUD's format, quoting items with `|`; Edit as text shows the text); default, use default,
    sorted, #VARFUNC params.
  * **Macro** — key capture (`KeyCaptureBox`), language; Send / Append / Daisy chain. **Alarm** — time pattern; ID,
    temporary. **Button** — caption; type, caption when on, state variable, tooltip, off script. **Event** — event
    name; handler ID, params. **Function** — name; params. **Menu item** — caption; ID, sub-menu class. **Class** —
    name, type (class/window/module/map); the OnEnable/OnDisable scripts; the class options. **Path** — name; the
    speedwalk with cMUD's path editor: direction buttons (N… NW, U, D: the session's direction characters, added at
    the caret), the trashcan (one step off before the caret, `3n` → `2n`), Reverse, Expand (`3n` → `nnn`), Collapse
    (`nnn` → `3n`), each an Undo step, and Enable keypad (off by default; the keypad's directions go in at the caret;
    `DirectionTable.ExpandCounts`, `CollapseCounts`, `DeleteStepBefore`, `StepFor`). **Gauge**, **Status bar item**,
    **Tab word**, **Direction** (character, reverse, map direction, commands) and **Location marker** have their fields
    on the main tab.
  * Every kind: Notes, Priority and **Not saved** in the options panel.
* **Bottom tabs**: **Script Text** (`ScriptEditor`: AvaloniaEdit with zScript/Lua highlighting, line numbers, wavy
  underlines under syntax errors and the editor help above), **Pattern** (triggers), **Wizard** (scripted kinds), **Compiled Code**,
  **XML** and **Test Pattern** (triggers); ⌘1–⌘6 switch them. The trigger panel's Pattern box has a wand button (the
  Pattern wizard) and a flask button (Test Pattern), and its script box a wand button in the corner (the Script wizard).
  * **Compiled Code** (`ScriptAnalysis`, `AstPrinter`): AzMud.ZScript's `ScriptParser.Parse` — a summary, every error and
    warning with its line and column, and the syntax tree as an outline (commands with their arguments and parsed
    expressions, nested blocks, assignments, sends); Lua is checked by loading the chunk into a bare Lua state; a
    trigger also shows its pattern compiled to the .NET regex by the `PatternCompiler`.
  * **XML**: the setting as cMUD XML (`CmudXmlWriter`, XML highlighting). Edit it and **Apply XML**, or just Save: it is
    read back with `CmudXmlReader` into the draft (one setting of the same kind). Pending XML edits count as unsaved;
    XML that is not such a setting shows the error and Save saves nothing (`TrySave` is false, and closing stays open);
    selecting another setting takes valid edits into the draft. A class shows its contents too and is read-only.
  * **Pattern wizard** (`PatternWizardViewModel`, cMUD's help topic "Pattern Wizard"): a Text field (typed, or one of
    the last 30 lines from the MUD) — Enter or ↑ makes it the pattern; highlight a part that changes and choose the
    match (exact text, `%d`, `%n`, `%w`, `%a`, `%s`, `%p`, `%x`, `*`, a `{a|b}` list), *Save captured subpattern*
    (`(...)`) and a Name (`($name:%d)` as cMUD's wizard writes it, or `&%d{name}` into a variable). As in cMUD these
    apply as they are chosen when the wizard made the pattern (all the changes to one highlight are one Undo step; a
    pattern typed by hand changes on **Merge**). The pattern's parts are coloured chips, each wildcard over the text it
    stands for; clicking one highlights it again to change its match or add a capture. Merge without a highlight
    merges another sample line into the pattern with the least greedy wildcards (`You get 120 coins` + `You get 9999
    gold` → `You get %d %w`). Undo/Redo, force match at the start/end (`^`/`$`), a live **PATTERN MATCHES!** / does not
    match banner, the **captured subpatterns** (`%1: 120`, `%1 ($coins): 120`, `%1 (@gold): 120`), the **matching recent
    lines** with their captures (click one to make it the sample), the regex (Copy), tips for regex and alarm patterns,
    and **Next: Add Actions →**.
  * **Test Pattern** (`TriggerTesterViewModel`, cMUD's "Trigger Tester"): Sample text (typed, or one of the last 30
    lines from the MUD), **Test Trigger**, whether the trigger matches, the named patterns and `%1..%99` it captures
    (each match's with Repeat within line), every recent line marked as matching or not with its captures, and the
    regex. The Pattern wizard and the tester match with AzMud.Client's `TriggerTester`: the session's own pattern
    compiler (its `@variables`, `%t` directions) and the trigger's Case sensitive, Verbatim and Repeat within line
    options, as `TriggerProcessor` matches, so the captures are the script's `%1..`, `$name` and `&var`. Only the first
    state is tested, and an ANSI colour trigger is tested on the plain text (the tab says so).
  * **Script wizard** (`ScriptWizardViewModel`, cMUD's "Script Wizard"): Overview and the numbered steps, "Select an
    action from this list" + **Add new step**, **Convert step** (any step into a Custom script; a command, send, print
    or substitute step into another of them; a Custom script into the step its code is), Delete, ↑/↓, a small form per
    step (colour the line or the matched words with a preview, capture the line to a window, run an alias/command, send,
    print or #SAY, gag, set a variable to a captured value, play a sound or beep, highlight, substitute, raise an event,
    custom script), an optional `// description` per step, the Overview's lines as links to their steps, the **Current
    script summary** (the zScript to review before Save), and **Hide wizard by default** (`AppPreferences.HideScriptWizard`: new triggers then
    open on Script Text rather than the Pattern wizard). The generated zScript is the setting's script; the script is
    parsed back into steps with the zScript parser (abbreviations such as `#co` work); anything else becomes Custom
    script steps and the wizard says the script was edited by hand.

**Drafts and Save.** Nothing an edit does reaches the live settings until Save: a node's first edit makes a draft (a
shallow copy, `SettingFactory.ShallowCopy`), every field reads the draft, and a draft changed back to what it started
from goes away (`SettingSnapshot` compares the settings' native JSON). New, deleted and moved settings are kept in the
tree only. **Save** first takes in anything scripts changed meanwhile, copies each draft into its live setting with
Core's `SettingItem.CopyFrom` (the engines keep their objects), applies the added, deleted and moved settings, calls
`IMudSession.NotifySettingsChanged` (per setting, or once with null for structural changes), saves the profile and
writes back edited packages. **Revert** throws everything away. The title and the status bar show the unsaved changes;
closing the window with unsaved changes asks Save / Discard / Cancel (it no longer saves silently).

**Undo** (`SettingsEditorViewModel.Undo.cs`; Edit › Undo ⌘Z and Redo ⇧⌘Z, Ctrl+Z / Ctrl+Shift+Z or cMUD's Ctrl+Y on
Windows and Linux) goes through the unsaved edits only, so Save still commits and Revert still discards. Each step is
the editor as it was before one edit: the tree (every class's children, the new, moved and deleted settings, the
classes whose order changed) and each node's draft (`SettingNodeViewModel.CaptureDraft`/`RestoreDraft`). Steps: New (a
setting, class, window or module), Delete, Cut, Move Up/Down, a drag (move, or copy with Shift/⌥), Paste and Import XML
(all their settings one step), and each change of a field (`SettingNodeViewModel.BeforeEdit`, called before the draft
changes); typing into one text field is one step until another field, another setting, another edit or leaving the box
(its LostFocus) comes, and each click of a switch is a step. Undo selects the setting it changes, so it works across
selection changes; undoing everything leaves nothing unsaved. After each Undo and Redo the tree is reconciled with the
live settings (`Sync`), so what scripts changed meanwhile stays. A focused text box or script editor keeps its own
⌘Z (the window's tunnel handler leaves the key to it; the menu item asks it first). Save, Revert and the package
operations that act at once (Load, Unload, reordering packages) clear both stacks — cMUD's help documents no undo for
settings, only a text box's Ctrl-Z, so nothing past a commit is kept. At most 200 steps.

**Live changes.** The editor follows changes made outside it: `ClientSession.SettingsChanged` goes to
`QueueExternalChange`, which coalesces them and applies them at most every 50 ms. A changed setting refreshes only its
node (so a variable set by every prompt stays cheap with thousands of settings): without a draft every field and the
tree's label and detail follow the live value (the Value box of the selected variable updates as a prompt trigger sets
`@hp`); with a draft the edits stay and, when the live setting really changed, the notice offers Reload or Keep mine
(Save then overwrites the outside change). A new, deleted or moved setting, or a null change, reconciles the tree
(`Sync`), keeping expansion, selection, drafts and the editor's own added, deleted and moved settings; a setting deleted
outside while it has a draft is kept and added again on Save.

**Mapper** — see *Mapper* above.

**Status bar** (cMUD's status bar and status window; `StatusStripViewModel`, `SessionViewModel.StatusBar.cs`) — the
strip under the output shows the gauges and the #STATUS items. Items keep their `%ansi` colours and MXP styles
(`StyledTextBlock`), and a click on an MXP `<send>`/`<a>` link in an item runs it (`MXPStatus` off shows tags as text).
Gauges come from `#GAUGE` settings and from gauge buttons (`#BUTTON … Gauge|colour|low colour|max|low`, the value in
the Value argument, the background in Off-color); a click runs a gauge button's command (cMUD's XML keeps it in
`<value>` and the gauge's value in `<expr>`: `gauge.command`). A gauge whose Toolbar option names a bar is drawn on that
button bar instead. MXP `<GAUGE entity Max=… Caption=… Color=…>` and `<STAT entity Max=… Caption=…>` add gauges and
items (ids `mxp:<entity>`) that follow `<!EN>` changes, per `MXPGauges` and `MXPStatbar` (on by default); they last for
the connection. #STWIN items (and items with Show in status window) go to the **status window** tool, one line per
`%cr`, coloured by `StatusColor`/`StatusBackColor` when they are set (cMUD's scheme's silver window with black text),
else in the theme's status colours (the azMUD Dark scheme; `StatusWindowView` sets a colour only when there is one, so the
theme's style applies otherwise); it shows while it has lines. The window's bottom bar shows the
status line's plain text, the tick timer ("Tick 23", cMUD's "Show tick timer": azMUD's `ShowTickTimer`) and the
connection timer (`ConnTimer`, on by default; h:mm:ss since the connection opened).

**Button bars** (cMUD's four button bars; `ButtonBarViewModel`, `ButtonBarItemViewModel`, `ButtonAppearance`) — every
enabled button goes on the bar its Toolbar option names (`button.panel` from #BUTTON's PanelNum, `button.toolbar` from
the XML), bar 1 when none; "Show on session toolbar" off keeps it off the bars. Each bar is on the edge `Toolbar1`–
`Toolbar4` name (defaults top, bottom, left, right; none hides it), as a dock strip or, with `ButtonBarStyle` fixed,
fixed on the output's edge. The imported options are drawn: button and text colours (HTML names, `#rrggbb`, zMUD colour
numbers, Delphi TColor numbers; Transparent ignores the colour), the size when Auto Size is off (else
`DefButtonWidth`/`DefButtonHeight`, 0 = fit), an image (a file in the session folder or its `images` folder, with or
without its extension) left of or above the caption with Image Margin, Toolbar Style (borders on hover), Inset,
Stacked (under the previous button) and Align Right, and the tooltip. Push and toggle buttons (off and on colours and
captions), multi-state buttons as cMUD numbers them — 0 the master state, 1.. the states of the "on caption",
"off command" and on-colour string lists; the button shows the current state's caption and colour, its menu picks a
state and runs its command, `#BUTTON n` moves to the next, the number goes to the state variable and a script changing
the variable changes the state; cMUD's **Value** expression (#BUTTON's Value-expression, Lua's `boolval`, the XML's
`<expr>`; `ButtonAppearance.ValueExpression`, the package editor's Value field) sets a toggle's (0 off, non-zero on) or a
multi-state button's state each time the session's values change (with the status bar's refresh) — separators, menu buttons listing the class's `MenuItem`s with sub-menus; captions,
tooltips and menu captions are expanded with zScript. Auto Position off (`button.autoPos` false: #BUTTON's AutoPos
"if blank, then the AutoPosition option is selected", the XML's `autopos`) puts a button at its Left and Top
(`button.left`, `button.top`) on its bar (`ButtonBarViewModel.Positioned`, laid out by `Controls/ButtonCanvas`, which
asks for the room they reach). **Floating buttons** (cMUD 3.06: "Set the Toolbar number to zero to place buttons over
the main MUD window"): a Toolbar of 0 puts the button on `SessionViewModel.FloatingButtons`, a bar without a background
laid over the output in `OutputDocumentView`, so the text takes the mouse between buttons. **Layout › Lock Buttons**
(cMUD 3.07's drag/drop "toggle the Lock Buttons option in Layout menu"; `MainWindowViewModel.AreButtonsLocked`, every
tab; locked whenever azMUD starts, since cMUD's help does not say whether it is kept): off, the buttons get an accent
outline and a move cursor and `ButtonBarView` drags them instead of clicking — a picture of the button (a `VisualBrush`
on the window's overlay layer) follows the mouse; a drop on one of the session's bars in the window, or over the text,
calls `SessionViewModel.MoveButton`, which sets Toolbar (the key the button came with: #BUTTON's `button.panel`, the
XML's `button.toolbar`), Auto Position off, Left and Top and saves at once (the drop is the explicit action; a button
in a loaded package is written back to the package with `PackageExport.SaveModule`; an open package editor shows the
change as made outside it). Esc, or a drop anywhere else, leaves the button. The package editor's button options have
Toolbar (0–4), Auto position, Left and Top as drafts.

**Colours** — Preferences › Styles › Schemes and ANSI Colors: colour schemes (`Scheme`: azMUD Dark, cMUD default = its ANSI scheme, VT100,
Windows, and schemes saved with "Save as Scheme", which are application-wide `Values["ColorScheme:<name>"]`); choosing
one sets the default text and background, messages, echo, selection, status window and the 24 ANSI colours in the scope
shown (`PreferenceService` expands a `Scheme` edit, so `%pref(Scheme, VT100)` works too). The ANSI attributes
(`ANSIBold`, `ANSIUnderline`, `ANSIBlink`, `ANSIReverse`, `ANSIStrike`) map to cMUD's actions (disabled, highlight,
toggle bright/dim, bold, underline, blink, reverse, italic, strikeout) in the client's parser (`AnsiAttributeMap`).
`HighlightColor` is the colour behind selected text in the output and the named windows. An imported package's
`config` rows 350 (the session window) and 376 (each capture window) are `#STYLE`-form specs
(`fore:clSilver,back:clBlack,…`): the first time the session opens their colours become its `DefColor`/`DefBackColor`
and the named windows' colours (`CmudConfigColors`); the fonts in them are not applied. Named windows show timestamps
as the main output does, or always or never (`ShowTimeWindows`).

**Theming** — `RequestedThemeVariant="Default"` follows the OS. All colours are resources in `Styles/Theme.axaml`
under `ThemeDictionaries`; a macOS-look or classic-zMUD theme is a new dictionary, no code changes.

## Preferences

cMUD's Preferences, as a registry (`Preferences/`) and a window (`PreferencesWindow`).

**The registry.** `PreferenceCatalog` defines every preference azMUD implements (267 after the sessions, logging and MXP
pass, whose 72 are in `PreferenceCatalog.More.cs`): its id (cMUD's `%pref` ID where cMUD has one, 100 of them; azMUD's own ids are marked "azMUD" in the window), older aliases (`scrollback`, `historysize`...),
the category and page of the window, the label and help, the kind (bool, integer with a range, text, lines, choice,
colour, font, character) and default, an optional validation (the mapper's regular expressions, the special
characters), its scope, where it is stored, which consumers apply it (`PreferenceTarget`) and when a change is seen
(`PreferenceTiming`: at once, for new text, from the next connection, at the next use).

**Scopes and storage.** `App` preferences are application-wide (cMUD's global INI ones), `ProfileWithAppDefault` ones
are per session with an application-wide default (cMUD's inherited local ones), `Profile` ones are per session only (the
mapper, the special characters, the GMCP details). A session's value falls back to the "All sessions" value, then to
the built-in default (`PreferenceService.Resolve`). Application values are in `azMUD.json`: the typed properties of
`AppPreferences` for the preferences azMUD had before (same names, so older files load unchanged) and `Values` (by id)
for the others. Session values are in the profile: the keys that existed before (`azmud.mapper.*`, `azmud.gmcp.*`,
`azmud.sounds`, `pref.zMUDCompat`, `Profile.Syntax`, `Profile.UseTls`) and `Profile.Options["pref.<id>"]` for the
others, which is where `%pref` always kept its values, so what scripts set before is applied now.

**Change notification.** `PreferenceService.Set`/`Apply` store, save (`azMUD.json` at once, the profile through the
background save) and raise `Changed` once per level, with the definitions and the profile (null = the application's
values). `MainWindowViewModel` applies the theme and the shared `DisplaySettings`; every `SessionViewModel` whose profile
is concerned applies the change (`SessionViewModel.Preferences.cs`): the output (scrollback, named-window scrollback,
font, wrapping, default and message colours), the client session's options (the ANSI palette and its encoder for
colour triggers, telnet switches read at the next connection, local echo and its style, MSP, prompt detection,
logging), the command line (history, auto-clear, completion), the engine (zMUD compatibility, the undefined-variable
hint, the history/focus/map-direction characters, the tick timer), GMCP (`ClientSession.ReloadGmcpSettings`), the
mapper (`SessionMapper.ReloadSettings`) and the sounds. A connecting session applies everything before it connects.
Values a script changes for the session only (#WRAP, #STYLE, #TSET, #DEFAULT) hold until that preference changes.

**%pref.** `%pref(name[, value])` asks the registry first (`IClientUi.Preference` → `PreferenceService.Script`): it
returns the effective value, and a new value is stored as cMUD does: an application-wide preference's for the
application, any other for the session (cMUD's current window). An invalid value changes nothing. Names the registry
does not know go to the engine (`DoParse`, `TickOn`) or are kept as `pref.<id>` (they read back but do nothing).

**Migration.** `azMUD.json` version 3 turns version 2's `WrapColumn` into `AutoWrap` off and `WrapCol` (0 stays "wrap at
the window width"). A profile opened for the first time since the registry (`azmud.prefs.version` missing) loses the
`pref.*` copies `%pref` left of the preferences the UI then applied application-wide (`OutputFontSize`, `scrollback`...),
since those keys now hold per-session values; everything else is read where it is.

**The window** (`PreferencesWindow`, `PreferencesViewModel`) is laid out as cMUD 3.34's, which
[`docs/reference/cmud-preferences-ui.md`](../../docs/reference/cmud-preferences-ui.md) transcribes tab by tab (with
what azMUD does not have): the categories in a list on the left, each category's pages as tabs across the top, and Set
as Default, Reset, OK, Apply, Cancel (azMUD's) and Help at the bottom. `PreferenceCatalog.Layout` holds cMUD's
categories and tabs in cMUD's order: User Interface (Command line, Spelling, Window options, Buttons, and azMUD's
Package editor), Session (Emulation, Keyboard, Scrollback, Logging, Word wrap, Prompt, Anti spam), Scripting (General
Scripting, Special Characters, Slow walking, and azMUD's Tick timer), Network (Proxy server, Connection), Styles (General,
Session, Syntax Editor: the folders of cMUD's style tree, Syntax Editor with cMUD's `pp…` options in a Pretty printing
group after the colours, and azMUD's Schemes), ANSI Colors (Attributes, Foreground
Colors, Background Colors, Color Syntax), Sounds (one page, no tabs), MSP (Sound Protocol (MSP) Options), MXP (MXP/HTML
Options, MXP Elements, MXP Tags), Protocols (GMCP, and azMUD's GMCP room data), then azMUD's Mapper. GMCP room data and the Mapper
category's one page only say where their options went and open Map Preferences there (`PreferenceCatalog.LinkPages`). cMUD's tabs without any azMUD preference are not shown (Backups, DNS Lookup, MSP
Sounds, MXP Entities, the GSL tabs, the SSH category); `PreferenceCatalog.AzMudPages` marks azMUD's own (their tab's hint
says so). The options of a tab are in cMUD's order, azMUD's own after them (`PreferenceCatalog.PageOrder`; the catalog's
`Definitions` are in the window's order), with cMUD's labels where azMUD has the same option.

It opens from Preferences… (⌘, in the macOS application menu: All sessions), `#CMD Pref…`, and the session window's
Options › General… (User Interface), Colours… (ANSI Colors), Fonts… (Styles › Session, the output font) and Sounds…
(Sounds), which open with the session's own values as cMUD's "Preferences for Module: name" does (All sessions without a
session); Options › Session Properties… opens Network › Connection, Actions › Tick Timer… Scripting › Tick timer, all for the session. A page is named
"Category" (its first tab) or "Category/Page"; the names the window had before it followed cMUD ("Display/Fonts",
"Colours/Foreground", "Telnet and protocols/GMCP", "Session/Proxy"...) still open the right tab
(`PreferenceCatalog.ResolvePage`). The title is "Preferences for <session>" in the session scope, "Preferences for All
sessions" otherwise.

**The look** is azMUD's own (not cMUD's Office XP one), in the app theme (dark by default, light too), with its colours
and styles scoped to the window (`PreferencesWindow.axaml`). On macOS there is no separate title bar, as in the main
window: the client area extends under it (`ExtendClientAreaToDecorationsHint`), the traffic lights sit over the top of
the list, and the page's header is the title bar (dragging its empty parts moves the window, a double click zooms it);
Windows and Linux keep the system's title bar, since an extended client area there would need azMUD's own caption
buttons. The list on the left has the search box at its top and a single-colour silhouette icon per category
(`Styles/PreferenceIcons.axaml`, drawn as the toolbar's are; `PreferenceIconConverter`); the page's header has the
category's name and the scope as a segmented control; the tabs are an underlined tab strip. A page's options are in
blocks, split where cMUD leaves a gap or has a group box (`PreferenceCatalog.PageGroups`: Proxy server's SOCKS and
Telnet...), one row per option: the label with its `%pref` ID in small faint type after it, the help in smaller
secondary type under it, and the editor at the right, where every row's editor lines up (a switch for on/off, compact
drop-downs, number boxes with their unit inside and a stepper, a colour's swatch that opens the palette). In a window
narrower than 900 pixels the larger editors go under their label. A row's marks: a blue dot (and the bold label) when
the value is changed, an amber dot while it has an edit OK or Apply has not stored, a globe (in a session's scope) when
it applies to all sessions, a clock when a change is seen later (the tooltip says when), ↺ at the end to reset it; a
line under the help says where an inherited value other than the default comes from, or why the row is read-only. The
button bar says how many changes OK or Apply will store, next to OK.

The search box (azMUD's) filters the labels, help texts, `%pref` IDs, categories and pages of every tab. The scope switch
at the top edits "All sessions" or "This session: <name>": in the session scope a row says whether the value is the
session's own or inherited (and from where), its label is bold when it is the session's own (cMUD's "bold changed
options"), and ↺ Reset goes back to the inherited value; under All sessions, bold means changed from the default and
Reset restores it. Session-only preferences are read-only under All sessions. Edits are drafts, per scope, until **OK** or **Apply**; **Cancel** (or closing the window)
discards them; an invalid value shows its error and disables OK and Apply. **Reset** resets the rows shown (the tab, or
the search results) to what they inherit. **Set as Default** (session scope only) makes the session's own values of the
preferences with both levels the All sessions values and removes the session's own, so it inherits them; like every
edit it is stored by OK or Apply. **Help** opens cMUD's knowledge base page for the tab shown
(`PreferenceCatalog.HelpTopic`, `HelpLibrary.KnowledgeBaseUri`).

**Connection options.** Network › Connection has cMUD's connect timeout (`ConnTimeout`, 30 s, covering the proxy and
the TLS handshake too). Network › **Proxy server** is cMUD's page, All sessions with a per-session override:
`ProxyType` (none, SOCKS4, SOCKS5 or a telnet proxy), the SOCKS proxy's `ProxyHost`, `ProxyPort` (1080), `ProxyUser` and
`ProxyPassword`, and the telnet proxy's `TelnetHost`, `TelnetPort`, `TelnetUser`, `TelnetPassword` and `ProxyCommand`
(`telnet %host %port`); `ConnectionPreferences.ProxyFor` turns them into the client's `ProxySettings` for the next
connection (AzMud.Client's transport, see its README). The two passwords are secret preferences (`IsSecret`, masked):
they are kept in the credential store, as session passwords are (`PreferenceSecrets`; a session's under its
`azmud.secretId`), never in `azMUD.json` or a profile. Session › **Emulation** (cMUD's tab) has cMUD's "VT102 emulation"
(`DoVT100`, at once: the VT100 screen and its status panes, see Features › Output), the telnet switches, the
terminal type, cMUD's "Telnet options" (`TelnetOptions`: off, no negotiation at all) and azMUD's `TelnetExtraOptions`
(option numbers the MUD may use for its own protocols, so Telnet triggers get their data; an enabled Telnet trigger's
option is accepted without being listed).

## App icon

`Services/AppIcons` lists the icons to choose from, in the picker's order: Classic Refined; Soft Terminal (the default
and the installed icon); [az]; Prompt az; azMUD Wave; Terminal Z. Their files are `Assets/AppIcons/<id>.ico` (16-256 px, each size drawn for
itself, with the small drawing under 64 px: the window icon on Windows) and `<id>.png` (512 px: the Dock, the window
icon elsewhere, the picker). `build/icon/IconRender` draws them all, along with the packaging icons. The `AppIcon`
preference (User Interface › Window options) holds the choice. `AppIcons.Apply` sets the `AppWindowIcon` resource, which
App.axaml's `:is(Window)` style gives every window, so open windows change at once. The main window's `%iconstate`
badges are drawn on the current icon and redrawn when it changes. Through `AppIcons.Host` (`MacAppIconHost`, set in
`Program.cs` for the real app only) the icon also goes to the Dock (`[NSApp setApplicationIconImage:]`) and onto the
installed bundle as a custom icon (`[NSWorkspace setIcon:forFile:options:]`, the same as Finder's Get Info). That adds
an `Icon\r` file and a Finder flag to the bundle but leaves its signed contents alone: `codesign --verify` still
passes, and only `--strict` objects to the flag. Picking the default removes the custom icon. At start-up, a picked
icon goes back only on a bundle that has none (after an update). The Dock keeps the icon it read when azMUD started:
after quitting, it shows that icon until azMUD next starts from Finder, the Dock or Spotlight. None of these
changed that: a `noteFileSystemChanged:`/`LSRegisterURL` refresh, a hidden background start after quitting, and a
restart prompt that relaunched azMUD with `open -n`. The Dock only took the new icon when someone started azMUD
themselves. So azMUD does none of them. Windows and Linux keep the installed icon
(`azMUD.exe`'s embedded icon, the .desktop entry).

The Preferences window shows `AppIcon` as `AppIconPreferenceItem`: the icon and its name, and **Choose Icon…**, which
opens the same picker through `PreferencesContext.PickAppIcon` (`IWindowService.PickAppIconAsync`,
`AppIconPickerWindow.ChooseAsync`). In that mode the picker stores nothing. It returns the icon picked, or null for
Cancel, and puts the icon in use back. The row takes the pick as its draft, which OK applies.

The first launch asks once (`AppIconPickerWindow`, after the splash). Clicking a tile applies it straight away. **Use
This Icon** stores `AppIcon`. **Not Now**, or closing the window, goes back to the icon in use before. Both answers set
the hidden `AppIconChosen`, so the picker is not shown again.

## Updates (`Updates/`)

`AppUpdater` checks GitHub's latest release (`GitHubReleases.LatestAsync`: `GET /repos/peter-dolkens/azMUD/releases/latest`,
anonymous, 20 s limit) 30 s after start-up and every 12 h (`Start`), from a thread-pool timer, while `AutoUpdate` is
not `off`. Help › Check for Updates… (`MainWindowViewModel.CheckForUpdatesCommand`) checks whatever the setting.
Nothing escapes a check: no network, a private repository (404), a missing package or a bad download sets `State` /
`StatusText` and waits for the next one. A newer, non-pre-release version downloads the package for this install
(`InstallTarget.AssetName`: `azMUD-<v>-macos-<universal|arm64|x64>.zip`, `-win-<arch>.zip`, `-linux-<arch>.tar.gz`, so
the release workflow attaches a .zip for each macOS layout). The package is streamed into `InstallTarget.Staging`,
checked against the asset's GitHub `digest` (SHA-256) and unpacked there. That is a hidden folder beside the install
(`.azMUD.app.update`): on the same volume, and not named `.app`, so Launch Services does not register a second azMUD.
macOS unpacks with `ditto`, which keeps the signature's extended attributes; Windows uses `ZipFile`; Linux uses
`TarFile`, which keeps the executable bit. `ready.txt` marks a complete unpack, so a download survives a crash and
installs at the next exit.

`App` raises `ReadyToInstall`. For `notify` it shows `UpdateReadyWindow` (Restart Now / When I Quit); for `now` it
restarts. A restart sets `RelaunchAfterInstall` and quits the normal way, so the unsaved-edits question comes first,
and cancelling it clears the flag. `desktop.Exit` calls `InstallOnExit`. On macOS and Linux that is two renames in the
exiting process (the install into `Staging/previous`, `Staging/ready` into its place), then `Staging` is deleted and,
for a restart, the new copy started (`open -n`, with `--env AZMUD_HOME` when set). Windows cannot rename a running
program's folder, so a .cmd in the temp folder waits for the process to end, does the same moves and deletes itself.
Nothing else stays running. A development build (`-alpha` version) or a run from `bin/` reports Unavailable, and so
does an install whose folder cannot be written (`CannotInstallReason`), with a link to download by hand.

## Where azMUD keeps your data

Everything is in one folder, `~/.azMUD` (`%USERPROFILE%\.azMUD` on Windows). The `AZMUD_HOME` environment variable moves
it elsewhere (tests, portable installs). `AppPaths` is the single source of truth for these paths:

```
~/.azMUD/
  azMUD.json                    app preferences
  dictionary.txt               words added to the spell checker (Hunspell, off macOS)
  sessions/<session>/          one folder per session
    session.azmud.json          the profile: connection and settings (native format), never a password
    map.dbm                    the session's map (New Map), or an imported copy under its own name
    scripts/                   Lua modules (require, dofile)
    logs/                      session logs
    sounds/                    sounds (#PLAY, MSP)
    data/                      zScript's files: #FILE, #SQLDB and record databases, %getglobal, #LOAD packages
    layout.json                the docking layout (AppPaths.SessionLayoutFile)
    layouts/<name>.json        layouts saved with Layout › Save Layout As…
    history.txt                the command history, when saved (AppPaths.SessionHistoryFile)
  layouts/default.json         Layout › Save Layout as Default: the layout sessions without their own start with
  packages/<package>/          the shared package library
    package.pkg | package.azmud.json, plus any assets
  common/                      Lua modules shared by all sessions (require, dofile, after their own scripts/)
  crash/                       crash and error logs
```

* **Session folders** are named after the session (`AppPaths.SafeName`: characters that are invalid on any platform
  become `_`, Windows device names get a suffix). When two names map to the same folder, the second gets `Name (2)`.
  Renaming a session renames its folder on the next save, unless the session is open (`SessionFolders.InUse`): then
  the folder moves after it closes. `SessionFolders` records which folder each profile uses, so the store, the script
  engines, the mapper and the importers always agree. Paths inside the folder are saved relative to it, so a session
  folder can be copied or moved as a unit. Deleting a session deletes `session.azmud.json`, `layout.json` and
  `history.txt`; its maps, logs and data files are kept.
* **Maps**: see *Mapper* (New Map in the session folder, Open Map in place, imports copied by default).
* **Package library** (`PackageLibrary`, for the package editor): `List()`, `Find(name)`, `Import(source, name?)` (a
  `.pkg` is copied as `package.pkg`, a native `.azmud.json` as `package.azmud.json`, XML/text exports converted to
  native with the original kept, a folder copied with its assets; importing again updates the package and keeps its
  assets), `Load(name)` (a `SettingsImportResult`), `Save(name, profile)` (writes `package.azmud.json`, which then wins
  over an imported `package.pkg`), `Rename`, `Delete`, `DirectoryFor(name)`; `LibraryPackage` has `Name`, `Directory`,
  `File`, `IsNative`, `Modified`, `Size`, `Assets`. A session lists a library package by name in its package list
  (`PackageLoader.AddLibraryPackage`/`RemoveLibraryPackage`/`GetLibraryPackages`; an entry without a folder or package
  extension is a library name), and it is loaded as a module when the session opens. `#LOAD name` loads a library
  package when there is no such file in `data/`. `CmudImportService.ImportLibraryPackageAsync` imports and references
  one in a step.
* **Passwords** stay in the macOS Keychain, the Windows Credential Manager or the Secret Service. They are read when a
  session connects or its details are shown (`CredentialProfileStore.EnsurePassword`), never at startup, and written only
  when they change. Per app, the Keychain asks the user before a build it does not trust reads an item: each
  ad-hoc-signed build is a new identity, and even builds signed with `build/macos-signing.sh`'s one local identity are a
  new *partition* each (without an Apple Team ID the partition is the build's own `cdhash:`), so each new build asked
  once. So by default (`KeychainAccess` = `tool`, Preferences › Network › Connection) azMUD goes through the security
  tool, whose items every build reads without a prompt (any program running as the user can read them with the tool
  too: the user's choice while builds have no Developer ID). The tool's items hold `azmud1:` + base64 (the tool prints a
  password with non-ASCII bytes as hex); an item an earlier build saved per app is read once (the Keychain asks for the
  tool that once) and saved again the tool's way. With a Developer ID-signed build, `KeychainAccess` = `app` keeps
  passwords to azMUD alone; both modes read the other's items. when that prompt is denied (`ICredentialStore.LastReadDenied`), the store asks no more that run,
  the password stays unknown rather than empty (so no save deletes it), the sessions list says so under the password,
  and a password typed again is saved as a new entry, which this build created and may read (the old entry is left
  alone, since changing or deleting it would ask again; Keychain Access can remove it).
* **Migration.** Versions before this layout kept their data in `ApplicationData/azMUD`
  (`~/Library/Application Support/azMUD` on macOS). On the first launch, `AppDataMigration` copies it into `~/.azMUD`:
  `preferences.json` → `azMUD.json`, `profiles/<name>.azmud.json` → `sessions/<name>/session.azmud.json` with the old
  `sessions/<name>/` data folder (loose zScript files into `data/`), maps that were in the old folder (the `--loopback`
  map) into the session folder with the profile pointing at the copy (maps elsewhere keep their path), crash logs into
  `crash/`, anything else into `legacy/`. Every copy is verified (length and SHA-256), nothing in the new folder is
  overwritten, and a profile already migrated is skipped. When everything verified, `README-MOVED.txt` is written into
  the old folder, which is otherwise left as it was (delete it yourself once your sessions work); until then each launch
  tries again. Passwords found in old files go to the credential store. The migration is skipped when `AZMUD_HOME` is set.

## Dock layout (panels and floating windows)

Each session tab is a dock layout (`Docking/SessionLayout`, on [Dock.Avalonia](https://github.com/wieslawsoltes/Dock)
12.1 with `Dock.Model.Mvvm` and its Fluent theme). The **output document** (the output with the find bar, #MESSAGE and
#IMAGE, and the command line) is always in the middle; it cannot be closed, floated or moved. The **tools** around it:

| Tool | Opens | Notes |
|---|---|---|
| Map | docked at the right | open by default when the profile has a map (or the map was last shown); Tools › AutoMapper (⇧⌘M) opens and closes it, Tools › Map › Mapper Window (⌥⌘M) floats it |
| Named windows (#WIN, #CAPTURE, MXP `<DEST>`) | docked below the output, tabbed together | created by the first text; the ×, #CLOSE or Layout › Panels closes the window (a later #WIN makes it again) |
| Status bar (#GAUGE, #STATUS, MXP `<GAUGE>`/`<STAT>`) | a thin strip under the output | shows while it has gauges or items; closed with Layout › Panels it stays closed until opened there |
| Status window (#STWIN) | a column at the right | shows while it has lines; closed, it stays closed until opened again |
| Button bars 1–4 (#BUTTON) | thin strips on the edges `Toolbar1`–`Toolbar4` name (top, bottom, left, right) | each shows while it has buttons; a bar whose edge changes moves there (if it is still in its home dock); none when `ButtonBarStyle` is fixed (the bars are then on the output's edges) |
| Script debugger (#DEBUG) | its own window | docks at the bottom when docked |

Every tool can be dragged by its header onto a dock target (any edge of the window or of another dock, or into a dock
as a tab), floated into its own window (the header's ▾ › Float, Layout › Float Panel ▸), docked back (▾ › Dock, View ›
Float Panel ▸, Layout › Dock Floating Panels, or by dragging the window's tool header onto the main window), pinned to its
edge as an auto-hide tab (▾ › Auto Hide, the pin button), and closed (×, ▾ › Close, Layout › Panels ▸) and opened again
from Layout › Panels ▸ — where it was: a tool closed while floating opens floating at the same place. A tool docked as a
document next to the output shows the document tabs; otherwise they are hidden. Layout › Reset Layout puts the open tools
back at their homes.

The header's ▾ menu also has **Dock At ▸ Top / Right / Bottom** (`SessionLayout.DockAt(tool, dockId)`): the tool goes to
that home dock of the main window (`dock.top` above the output, `dock.right`, `dock.bottom`) from wherever it is; a
floating tool's window bounds are kept for when it floats again.

**Floating windows** (`Views/ToolHostWindow`, Dock's `HostWindow`) are OS windows owned by the main window, so they stay
in front of it and close with it. They are titled after the tool and the session ("Map — Aardwolf"), have the app's menu
(macOS shows the key window's menu; a window showing the map has the mapper's menus instead, see *Mapper*), and a saved position that is on no screen any more moves onto the main window's
screen. A tab's floating windows hide while another tab is active and come back with it. On macOS, as the main window's
unified title bar, the client area extends under the title bar (`ExtendClientAreaToDecorationsHint`, a 28-point title
bar) and the tool's header *is* the title bar: the traffic lights sit at its left (`ToolHostWindow.MarkTitleBars` marks
the headers along the window's top edge, `windowTitleBar` and `trafficLights` in `Styles/Dock.axaml`), dragging it moves
the window (Dock's `HostWindow` begins the move drag and docks the window when it is dropped on a dock target), and a
double-click on it zooms the window; so a floated panel looks like the docked one lifted out. Windows and Linux keep the
system title bar (the platform's move, resize and double-click behaviour), with the same header under it.

**Stay on Top** (cMUD's window Stay on Top, and #MAKEWINDOW's `floating`): the pin before the ▾ in a floating window's
header (`Views/StayOnTopButton`, added to every tool header and shown only while it floats; leaning while off, upright in
the accent colour while on) keeps the window above azMUD's own windows — the main window, the package editor,
Preferences, other floating panels — but not above other applications': the window is pinned
(`ToolHostWindow.IsStayOnTop`, following the layout's `IDockWindow.Topmost`; `SessionLayout.SetStayOnTop`) and is
`Window.Topmost` only while azMUD is the active application (`Views/AppActivation`: one of its windows is active; a
deactivation counts after 200 ms without another azMUD window becoming active, so moving between azMUD's windows does not
drop it). While azMUD is in the background other applications cover it as usual; when azMUD comes back it is above azMUD's
windows again. It works for any floating tool (the map, named windows, the status
window, the debugger); the map also has it in its View menu and in Tools › Map, where choosing it on a docked map floats
the map first, on top (the check mark shows only while the map floats on top). It is stored with the window's bounds
(`WindowBounds.StayOnTop`, `"stayOnTop": true` in the layout file, left out while off), so a pinned tool floats on top
again when it is floated after docking, reopened after it was closed while floating, or restored with the layout.
Checked on macOS against Avalonia 12.1.3's native windows (a throwaway probe reading the `NSWindow` levels and occlusion
with a second process in front): an owned window is not an AppKit child window (Avalonia keeps it in front of its owner
itself); Topmost puts it at the floating window level (`NSFloatingWindowLevel`), and a window owned by it (a mapper
dialog, `WindowService.MapperOwner`) at the same level, so the map's dialogs stay above it; left topmost it would stay
above other applications too, which is why it is turned off while azMUD is in the background (then it is at the normal
level, behind the application in front). Windows and Linux follow the same rule but were not checked: Win32's "not
topmost" may leave the window above the application that was just activated until that application's window is
clicked. Windows azMUD opens that are not owned by the pinned window (Preferences, the package editor, a dialog of the
main window) open under it where they overlap. (Dock's own pin button in a docked header is Auto Hide, which is
different: the tool collapses to a tab at its edge.)

**Stay on Top and Transparency** for the main window and each floating window (cMUD's system menu). The main window's
are in the Window menu: **Stay on Top** (azMUD's `StayOnTop` preference) makes it topmost while azMUD is the active
application, as a pinned floating panel is, so it stays above azMUD's windows it does not own (the reference, the log
viewers); the windows it owns (floating panels, dialogs) are in front of it anyway, and other applications cover it as
usual. **Transparency ▸ Opaque, 10 %…50 %** sets `%pref(Alpha)` (0–255 as Delphi's AlphaBlendValue, 255 opaque; cMUD's
help gives no range; at least 51, so the window cannot vanish), which Preferences › User Interface › Window options has
too. A floating panel's header ▾ › Transparency sets that window's own (`SessionDockWindow.Opacity`, saved with its
bounds as `"opacity"`, left out while opaque; on a docked panel it floats it first). On macOS it is the window's
`alphaValue` (`Views/MacWindows`, `Views/WindowOpacity`), title bar included (checked on a live window: 180 gives an
alpha of 0.706); on Windows and Linux the window's content is drawn at that opacity over a transparent window (not
checked there). cMUD's **Rollup** (collapse to the caption) and **Minimize to Tray** are not provided: macOS has no
system tray for applications (the menu bar extras are a different thing) and its windows have no rollup; the Dock's
minimise is the platform's equivalent. cMUD's **Task bar icon** toggle is the Dock's on macOS.

**AutoFront** (Preferences › User Interface › Window options, "Automatically bring to front window with activity", off
by default as in cMUD): a named window (#WIN, #CAPTURE, MXP `<DEST>`) that receives text comes to the front without
taking the keyboard (`SessionLayout.BringToFront`): a tab behind another in its dock is selected, an Auto Hide tool flies
out (cMUD: "Autohide windows are also made visible"), and a floating window is raised (`ToolHostWindow.RaiseWithoutFocus`,
macOS's `orderFront:`, at most every quarter second), so the command line keeps the keyboard. A window closed, or hidden
by %autohide, stays so; the session tabs themselves are not switched (that would take the command line away).

**Printing** (File › Print ▸, cMUD's #CMD Print/PrintScreen, PrintSelected, PrintBuffer/PrintScrollback and PrintColor;
`SessionViewModel.Print.cs`, `Output/OutputPrinter.cs`): Screen prints the lines the output shows (both panes when the
scrollback is split), Selection the selected text, Scrollback the whole buffer and the prompt; Colour (on by default)
prints the output's colours and background, off black text on white. The page is the HTML export (File › Save Buffer's)
in a 9-point monospaced font. On macOS it goes to the system print dialog, a sheet on the main window (`NSPrintOperation`
over a text view AppKit lays the HTML out in, the width of the paper's printable area; `MacWindows.PrintHtml`), with
the dialog's own preview, page setup and Save as PDF (checked on a live window: the sheet opens; its preview was not
inspected). Elsewhere, or when AppKit cannot lay the page out, the page is written to a temporary file and opened in the
default browser, which prints it (Avalonia has no printing). cMUD's PrintBuffer is taken as the scrollback; Print Setup
is in the print dialog, so it is not a menu item.

**Saving.** A session's layout is saved to its layout file (`AppPaths.SessionLayoutFile`, `sessions/<session>/layout.json`)
when the tab closes, when another session is opened in it and when the main window closes (before the floating windows
close), and restored when the session connects; the welcome tab and sessions not in the sessions list are not saved.
The file (`LayoutState`, source-generated JSON) names tools and docks by id (`map`, `status`, `statuswindow`, `buttons`, `buttons2`–`buttons4`, `debugger`,
`window:<name>`; `dock.right`, `dock.bottom`, `dock.top`, `dock.status`, `dock.statuswindow`, `dock.buttons`, `dock.buttons2`–`dock.buttons4`), so it does not depend on Dock's types:
the main dock tree (splits with orientation and proportions, tool docks with their edge, tabs, selected tab and pinned
tools, the document dock), the floating windows (position in screen pixels, size, Stay on Top, maximized, their own tree), the
strips closed on purpose and where closed floating tools were. Named windows in a saved layout are created (empty) on
connect, in their places, as cMUD does. An unreadable or foreign file is ignored (the default layout is used).

**Named layouts and the default layout** (cMUD's Load Layout and Save Layout; `SessionViewModel.Layouts.cs`). View ›
Save Layout As… asks for a name and keeps the tab's layout for the session in `sessions/<session>/layouts/<name>.json`
(`ILayoutStore.SaveNamed`); Layout › Load Layout… lists the session's layouts, the default layout and azMUD's built-in one,
applies the one picked and keeps it as the session's layout. Layout › Save Layout as Default keeps the tab's layout in
`~/.azMUD/layouts/default.json`: a session without a `layout.json` of its own starts with it rather than azMUD's built-in
layout (its named windows are created, empty, in their places, as a saved layout's are).

**#MAKEWINDOW** (cMUD's options, `MakeWindowOptions`, `SessionLayout.ApplyWindowOptions`): `internal` docks the window
in the tab at the edge `align` names (`right`, and `left`, which cMUD's help says "functions the same as Right"; `top`
docks it above the output in `dock.top`; `bottom`, the default), ignoring the position and size; `left`, `top`, `width`
and `height` (pixels, `xx%` of the screen's working area, or `xxC` characters of the output font) or `floating` float it
in its own window there (floating windows always stay in front of the main window; `floating` also turns on the
window's Stay on Top, cMUD's "floating sets the window to be stay on top"); `title` names
its tab and window; `scrolling=no` hides its scroll bar; `persistant` keeps the place the window had, from the saved
layout or where it was when it closed (a script's #CLOSE remembers a floating window's place too), unless `force` is
given. A window opened without options goes to its home, as #WIN's do.

**A capture window's Window Options** (cMUD's: "by default, the new window will not have a command line or status
bar. You can change these options … by right-clicking the window and selecting Window Options"). A named window's
right-click menu has Show/Hide Command Line and Show/Hide Status Bar: the command line (a `CommandTextBox` with its own
history) runs what is typed in the session, as the main command line does; the status bar is the session's status strip
(its #STATUS items and gauges). Its Window Options… (`WindowOptionsViewModel`, `Views/WindowOptionsWindow`; Save or Cancel)
also sets how many lines it keeps (else the session's `MemChild`), word wrap and timestamps (as the session's windows,
always or never). All are kept per window name in the profile (`azmud.window.<name>.commandline`, `.statusbar`,
`.scrollback`, `.wordwrap`, `.timestamps`) and come back when the window opens again.
Typing in it stays in it (the main window only moves the focus to its own command line when no other command line has
it).

**Session windows** (cMUD's session windows float and dock: "Each window has a caption bar … To undock a docked window,
simply double-click the caption bar"). A session tab can be **torn off** into a window of its own
(`Views/SessionWindow`): drag it off the tab strip (more than 24 points above or below it, or out of the window), double-click
it, or choose Move to New Window on its right-click menu or the Window menu. The window shows the session's own view — the
same `SessionView`, moved (`MainWindow.SessionWindows.cs` makes one view per session and puts it in the main window's
`SessionsHost` panel or in the session's window) — with its dock layout and floating panels (their `ToolHostWindow`s are
then owned by the session window: `ToolHostWindow.MainOwner` changes while they are hidden), its command line, its status
bar (`Views/SessionStatusBar`, which the main window also uses for the tab it shows) and its caption (the session's tab:
the connection dot, the name, Merge into Main Window and ×), in the unified title bar on macOS beside the traffic lights
(the caption bar's empty part moves the window, a double-click zooms it). Dock builds the output document again when its
view changes window: the new `OutputDocumentView` takes the command line's text, caret and selection over
(`OutputDocumentView.TakeOver`); the output scrolls to its end, and a docked panel's view is built again too. It goes
**back** into the main window as a tab when its caption is dragged onto the main window's tab strip (the strip shows an
accent line while it would), double-clicked, or with Merge into Main Window (the caption's button, its right-click menu,
the Window menu). Its close button closes the session, as a tab's × does; it is not owned by the main window (either can be
in front) and closes with it.

The **menus act on the active session**: `MainWindowViewModel.Active` follows window activation — a session window
activated makes its session the active one, the main window activated makes the tab it shows (`MainTab`, one of
`MainTabs`, the sessions not torn off) the active one, and a floating panel activated makes its session the active one
(only while the session is shown). So the macOS global menu bar (`MainMenu`, built against `Active`; each window has its
own copy) and keys typed in a window reach that window's session (`MainWindow.RouteSessionKey`: macros, the command line,
character mode). Choosing another session (a tab, Ctrl+Tab, Next Window, the Window menu's list, `name:command`) brings its
window forward. Dialogs (Preferences, pickers, #PROMPT) are owned by the active session's window
(`WindowService.Owner`); windows that stay open (Help, the Syntax and Compatibility Report) are the main window's, and the package editor is a tool of its session's layout (its dialogs over the window it is in). The main window
always has a tab: tearing its last one off leaves an empty tab there, which merging a session back removes. Where the
window is (`SessionViewModel.OwnWindowBounds`, and whether it is maximised) is saved with the session's layout
(`LayoutState.SessionWindow`, in `layout.json`; not in a default layout) and the session opens in its own window there
again when it is opened (or reconnected) with that layout. Stay on Top and Transparency (Window menu) are the main
window's only.

**cMUD layouts.** `CmudLayoutImport` reads cMUD's `<mud>.xly` (the Developer Express docking layout, see
`docs/formats/cmud-other-files.md` §3): the session's window becomes the output, a caption with "map" the map,
"Status Window" the status window, "Status" the status strip, other captions named windows; tab containers become tabs, containers side-by-side or
stacked splits (by their screen rectangles, sized in proportion), floating sites floating windows; cMUD's editor,
reference, Room Properties, package-editor panels and closed windows are left out, and a layout with nothing docked in
the main form (every window floating, as the user's 2021 layout) gives the output alone plus the floating windows. File › Import cMUD Layout… applies one to the active tab, and File › Import
cMUD/zMUD Settings… brings the `.xly` next to the imported package along.

**Theme.** The dock chrome uses the `Dock*` brushes of `Styles/Theme.axaml` (dark and light) and `Styles/Dock.axaml`
(the tool menu, hidden document tabs, platform title bars for floating windows, splitters; tool docks draw their header
only while they show a tool, so a pinned dock has no header bound to a missing tool). Dock's overlay layers are off.
`DockSetup` makes deferred content appear at once (no fade-in).

**Trimming.** Dock.Avalonia's splitter data templates bind by name (`new Binding("CanResize")`), so `SessionDockFactory`
keeps the splitter models' properties (`DynamicDependency`); Dock's theme also has reflection bindings in its MDI window
and overlay layers, which azMUD does not use (the overlays are replaced by an empty collection). The trimmed publish
reports these as IL2104 ("Dock.Avalonia and Dock.Avalonia.Themes.Fluent produced trim warnings"); the trimmed app runs
without binding errors (`--smoke-test`, the screenshot tour).

## The Claude assistant (`Claude/`)

azMUD's own (cMUD has nothing like it): when the Claude Code CLI (`claude`) is installed, a chat pane lets the user
describe what they want ("when I'm hungry, eat bread from my bag") and Claude writes the aliases, triggers, macros,
variables, event handlers, functions, buttons or alarms, checks them with azMUD's own compilers, tests them in a sandbox
and proposes them. Proposals become **unsaved drafts** in the package editor only when the user clicks Add to package,
and only Save keeps them. Without `claude` none of it is shown: no button, no menu item, no Agents page (and `#CLAUDE`
says so).

### Finding `claude`

`ClaudeLocator` looks in order: the process's PATH (PATHEXT on Windows); the user's login shell,
`$SHELL -lc 'command -v claude'` with a 3-second timeout (a GUI app started from the Dock gets
`/usr/bin:/bin:/usr/sbin:/sbin`, not the shell's PATH); `where claude` on Windows; the installers' folders
(`~/.local/bin`, `~/.claude/local`, `/opt/homebrew/bin`, `/usr/local/bin`, npm's); last the same shell interactive
(`-ilc`, for a PATH set only in `.zshrc`). `ClaudeIntegration` searches once at startup in the background and caches the path; opening the
package editor checks again (the cached file, cheaply; a full search at most every 30 s while it was not found), off the UI
thread. `IsAvailable` shows and hides everything (`MainWindowViewModel.IsClaudeAvailable`,
`SettingsEditorViewModel.IsClaudeAvailable`).

### The command line

Built from the flags `claude --help` lists (Claude Code 2.1.280; `ClaudeArguments`), the prompt on stdin:

```
claude -p --output-format stream-json --verbose
  --mcp-config <private folder>/mcp.json --strict-mcp-config
  --tools "" --allowedTools mcp__azmud__get_reference,…,mcp__azmud__propose_settings
  --disallowedTools Bash,BashOutput,KillShell,Edit,MultiEdit,Write,Read,NotebookEdit,NotebookRead,Glob,Grep,LS,WebFetch,WebSearch,Task,Agent,TodoWrite,PowerShell,REPL,Skill,SlashCommand
  --permission-mode dontAsk --permission-prompts none --disable-slash-commands
  --append-system-prompt <azMUD's instructions>
  --session-id <uuid>            (the first message; later ones: --resume <uuid>)
  [--model <ClaudeModel>] [--effort <ClaudeEffort>]
```

`--tools ""` takes away every built-in tool (no shell, no files, no web), `--strict-mcp-config` the user's own MCP
servers, and `--allowedTools` lets azMUD's tools run without a prompt; `--permission-prompts none` refuses whatever would
ask. The CLI has no `--max-turns`: a turn is stopped after `ClaudeTimeout` minutes without a sign of life (the time the
user takes over Allow/Deny does not count) and the server answers at most 60 tool calls. `--json-schema` is not used: the
answer is the `propose_settings` tool call, whose errors go back to Claude in the same turn. Claude runs in `~/.azMUD/claude`
(empty, azMUD's), so no project's files or `CLAUDE.md` are picked up; the conversation is kept by Claude Code as any
session (`--resume` needs it), and New chat starts another. The environment gets `MCP_TOOL_TIMEOUT=600000`, so a tool
call can wait for the user's answer.

### The MCP transport

Claude Code starts MCP servers as child processes on stdio; the tools need the running app. So the server in
`mcp.json` is azMUD itself in relay mode, `azMUD --mcp-bridge <socket>` (`Program.Main`, before anything else starts:
no window, no crash reporter): it connects to a **Unix domain socket** the app listens on, sends a one-time token, and
copies stdin and stdout to and from the socket (`McpBridge.RunRelay`). Unix domain sockets work the same on macOS, Linux
and Windows 10 1803+, need no port, and are files: each turn gets a folder of its own in the temp folder (0700 on macOS
and Linux), holding the socket and `mcp.json`. The token (32 random bytes) is passed to the relay in its environment
through `mcp.json`, never on a command line; the app accepts one connection and only with the token
(`McpBridgeHost`), and deletes the folder when the turn ends. A development build run by `dotnet` gets `DOTNET_ROOT` (and
the assembly) passed on; the packaged app is self-contained.

### The tools and the permission model

`AzMudMcpServer` (JSON-RPC 2.0, one message per line: `initialize`, `tools/list`, `tools/call`, `ping`):

| Tool | What it does | Permission |
|---|---|---|
| `get_reference(topic?, search?)` | the overview of writing settings, a topic (`#TRIGGER`, `%left`, "9.1 Pattern syntax") or a search, from #HELP's reference (`HelpLibrary`) and the Lua API (AzMud.Lua's README, embedded); a topic is cut at 16 000 characters, a search lists 40 | reads |
| `get_session_info` | the session, the MUD's host, GMCP (the packages received, with a sample), the mapper, the special characters, zMUD compatibility, the classes | reads |
| `get_scrollback(lines, colors, filter)` | the recent output, oldest first, at most 1000 lines and 60 000 characters, colours as `[red]text[/]`; masked (below); nothing when the session's `ClaudeScrollback` is off | reads |
| `get_variables(filter, search, package, limit, offset)` | names and values: `filter` matches names, `search` names and values, `package` a loaded package or module (`session`: the session's own); 100 a time by default (at most 500, 40 000 characters), values cut at 400; a name with pass/pwd/secret/token shows `(hidden)` | reads |
| `search_settings(query, regex, kind, class, package, limit, offset)` | finds text (any case; or a regex) in names, patterns, keys, captions, scripts, variable values and class paths; each result: id, kind, name, class, package and up to 3 matching lines (cut at 160 characters, with the script line number); 50 by default, at most 200 | reads |
| `list_settings(kind, class, package, full, limit, offset)`, `get_setting(id or name, kind)` | the settings as edited in the package editor (drafts included), each with its id (the start of `SettingItem.Id`, long enough to be unique) and, for a loaded package's or module's settings, the package; 300 rows by default (at most 2000); `full` lists each setting in full (a whole class or package at once) | reads |
| `check_script(script, language)`, `check_pattern(pattern, regex, case_sensitive, verbatim, test_lines)` | azMUD's zScript parser or Lua compiler (`ScriptCheck`), its pattern compiler (`ScriptAnalysis.CompilePattern`), and which test lines match with what captures | runs azMUD's compilers |
| `simulate(settings?, steps, mud_lines, typed_input, variables, watch)` | the sandbox, below; `watch` runs a probe's watchers over the MUD lines given | free: nothing reaches the session |
| `send_to_mud(commands, reason)` | sends lines to the MUD as they are (no aliases, no #commands, no input triggers) | **asks the user, every time** |
| `run_in_session(actions, reason)` | a typed command, an alias, a macro, a button, a menu item, an event, a function or a script, in the live session | **asks the user, every time** |
| `probe(commands, typed, watch, until, timeout_ms, max_lines, include_lines, colors, reason)` | an investigation: sends the commands (as `send_to_mud`, or as typed with `typed`) and reads the reply with temporary watchers (below); waits for it and returns each watcher's matches and captures | **asks the user, every time** (one Allow for the whole probe) |
| `get_probe_results(id, watcher, include_lines, colors, limit, offset)` | a probe's results again, from this conversation, without sending anything | reads |
| `propose_settings(settings, summary)` | the answer: each entry adds a setting, **updates** one (by its id; only the fields given change, the rest, the language included, stay) or **deletes** one; checked (`ClaudeProposals`: an unknown id, a different kind or a change that changes nothing is an error too); errors go back to Claude, the last valid proposal is a card in the pane | nothing changes until Apply and Save |

The **sandbox** (`ClaudeSimulator`) is a new, throwaway `ClientSession` per simulation: a deep copy of the session's
settings as edited (drafts included; without the saved password or the character, so no auto-login runs) plus the
settings being tested, its own zScript and Lua engines on a thread of their own, and an `InMemoryTransport` instead of
the network. The steps feed it lines "from the MUD" and lines "typed"; the result is what it showed (after the triggers:
substitutions, gags, colours, `#ECHO`, named windows) and every command it would have sent (the transport's bytes,
telnet negotiation left out). Its data folder is a temporary one, deleted afterwards; the zScript engine's HTTP is
refused; it has no user interface (no dialogs, no programs, no sounds) and no map. The pane shows each simulation.

The **live session** is reached only through `ClaudeLiveSession`: `send_to_mud` and `run_in_session` resolve their
actions against the live settings (an alias shows its script, a macro its key and script, an event its handlers),
refuse at once when the session is not connected or the MUD is asking for a password, and otherwise put an Allow /
Deny card in the pane showing exactly what will run and Claude's reason. The tool call waits for the click (the pane
comes to the front); there is no "always allow". Allow runs exactly the actions shown, in order, echoes them in the output
(`✦ Claude, allowed by you: …`) and returns what the session showed in the next 1.5 s (at most 5 s, 100 lines); Deny, New
chat, Cancel or the run ending refuses and nothing runs. Scripts cannot answer for the user: `#CLAUDE` only posts a
message, and the answer comes only from the card's buttons.

**Finding settings in a large profile.** Every listing is capped so Claude's context stays small, and no cap hides
anything for good: a capped answer says how many there are, the `offset` of the next page and the highest `limit`, and
how to narrow the request. The system prompt makes `search_settings` then `get_setting` the default, and tells Claude to
widen (a broader query, more results, `list_settings` unfiltered or `full` for a whole class or package) when the task
needs it: a refactoring, settings that work together, a search that finds nothing. A setting's *package* is the
top-level class that holds it when that is a loaded package (`PackageLoader.PackageExtension`) or a cMUD module
(`ClaudeContextSnapshot.PackageOf`); everything else is the session's own (`session`).

**Probes** (`probe`; `ClaudeProbe`, `ClaudeLiveSession.ProbeAsync`) are how Claude finds things out from the MUD ("what
is my gear?") without making settings. The arguments are checked first (the watchers' patterns compiled with the
trigger pattern compiler, as `check_pattern`: `%w`, `%d`, `*`, `%1..%n`, `&name` and `($name:…)` captures, or a regex).
Then one Allow / Deny card shows the commands, each watcher's pattern and what it keeps (`lines`: every matching line;
`first`; `values`: the captures), when it stops and its longest wait, and says the watchers are temporary and removed
afterwards. Denied, nothing is sent and nothing installed. Allowed:

- A watcher is **not a setting**: nothing is added to the profile or the package tree, nothing is saved, scripts and the
  package editor cannot see it, it fires no event and cannot gag or change a line. The probe puts one passive observer on
  the client session (`ClientSession.ObserveLines`, through `ILiveSessionHost.Tap`), which is given a copy of **each line
  as the MUD sent it** (taken before the user's triggers ran, so a line their `#GAG` hides or `#SUB` rewrites is still
  read as received: Claude is investigating the MUD's output) **after** the user's triggers ran on it (their gags,
  substitutions and commands are untouched). Prompts (IAC GA / EOR, or the prompt timeout) are reported once; local lines
  (`#SHOW`, `#ECHO`, the echo) and MCP out-of-band lines are not.
- The commands are sent; lines are collected until `until`: `prompt` (default: as many prompts as commands were sent),
  `quiet:<ms>` (the MUD sent nothing for that long) or a pattern (zScript; `regex:…` for a regex) that ends the output;
  or `timeout_ms` (default 10 s, at most 30 s), `max_lines` (default 500, at most 2000), a disconnect, or the run's
  cancellation (Cancel, New chat, the tab closing). The observer is removed in a `finally`, always.
- Threading: the observer runs on the session's thread and only appends to the `ProbeCollector` (one lock) and completes
  its stop (a `TaskCompletionSource`); the tool's thread waits for that, its own clock and the token. Installing, sending
  and removing run on the UI thread (the session's thread), in that order, so the observer is on before any reply.
- The lines are then masked as `get_scrollback` masks (password mode, the saved password), and each watcher is matched
  off the UI thread. The result (the outcome, the lines seen and prompts, each watcher's matches with `%n` and named
  captures, a page at a time) goes back to Claude and is kept in the conversation's `ClaudeProbeStore` (in memory, never
  saved, its own per conversation, cleared when the conversation is deleted) for `get_probe_results`.

**Masking** (`ScrollbackMasker`): lines shown while the MUD had input hidden (telnet echo off, the session's password
mode, remembered per line as they are appended) are replaced by a note; the text after `Password:` on a line, a line of the
user's own input right after a password prompt, and the session's saved password anywhere are masked; the same password
is masked in simulations.

### The pane (`ClaudeChatViewModel`, `Views/ClaudeChatView.axaml`)

A session dock tool (`ClaudeTool`, Tools › Claude Assistant, Layout › Panels; docked at the right by default, it floats,
auto-hides and is saved with the layout like the others): one pane, one conversation list, per session. Ask Claude… in
the package editor (the toolbar's ✦ button, Edit › Ask Claude…, the tree's menu) opens it about the selected class and
setting; closed, it opens beside the editor (`SessionLayout.PresentBeside`: split off to the right in the editor's
floating window, or beside the editor where it is docked in the pane's home dock, rather than as a tab behind it), and
it stays where the user puts it (dragged out, docked in the main window, tabbed). `#CLAUDE [text]` and Tools › Claude
Assistant open it where it is (at its home when closed). Either way the pane comes to the front (an Auto Hide pane flies out, a floating one becomes the key
window) with the keyboard in the message box. Enter sends, ⇧Enter is a new line. A conversation goes on across messages
(`--resume`) until New chat; Cancel kills the CLI. Claude's text and a line of what it is doing come in as it works;
proposals, simulations and confirmations are cards. Claude's text is Markdown, rendered by `Controls/MarkdownView`
(`MarkdownParser`: headings, lists, quotes, tables, fenced code with its language and a Copy button, inline `code`, bold,
italic, links), every part selectable (Edit › Select All and Copy act on the text that has the keyboard).

A proposal card lists each setting with its action: **New** (its script; the class Claude chose, which can be changed on
the card: Claude picks an existing class that fits, the one the user named, or a new one), **Change** (the fields before
→ after and the script line by line, `ClaudeDiff`) or **Delete**. **Apply changes** (Add to package when it only adds)
puts the ticked ones in the package editor as one Undo step (`SettingsEditorViewModel.ApplyClaudeChanges`): new settings
as new drafts, changes as the setting's draft (and a move when the class changed), deletions as unsaved deletions; Save
keeps them, Undo or Revert takes them back. Nothing changes before the click.

The header is the current **conversation**'s title: its menu lists the session's conversations (the most recent first,
each with when it was used) to go back to one (the next message continues it with `--resume`), New conversation and
Delete this conversation; the bubble button starts a new one, keeping the others. Conversations are kept in the session
folder (`claude-conversations.json`: titles, CLI ids and the messages; the cards of an earlier run come back as notes),
at most 30. **⋯** holds the model and effort for this chat (radio items; a new conversation starts with the preferences'),
and the caption under the message box names the model in use and the effort. The package editor's selection when Ask
Claude was chosen is shown above the message box ("About: alias eb (Food)") and sent as context with the next message.

**Preferences › Agents › Claude** (azMUD's own page, listed only while `claude` is installed; `PreferenceDefinition.Feature`
with `PreferencesContext.FeatureAvailable`), each with an All sessions value and a session's own, read and written by
`%pref`: `ClaudeModel` (Default, or the aliases `claude --help` names: opus, sonnet, fable, or Other: `ClaudeModelOther`,
any model id), `ClaudeEffort` (Default, low, medium, high, xhigh, max: `--effort`), `ClaudeLanguage` (the language of new
settings: zScript, the default, or Lua; passed in the appended system prompt and the default of `propose_settings`;
changes keep a setting's own language unless the user asks to convert it, and a request may ask for the other),
`ClaudeScrollback` (Let Claude see the scrollback, on by default) and `ClaudeTimeout` (minutes without a sign of life, 3).

### The UI thread

Nothing of Claude's work waits on the UI thread except copies: the turn runs in `Task.Run` (the process, the bridge's
socket and files, reading the stream); the snapshot copies the lines, variables and settings, and the masking and
formatting happen on the bridge's thread when Claude asks; the sandbox's copy of the settings is made (on the UI thread,
briefly) only when the first simulation of a turn needs it; the tools run on the bridge's thread; progress reaches the
pane in batches of at most about 30 a second. `ClaudeChatViewModel.LongestUiThreadMs` keeps the longest UI-thread part:
with 2000 settings and 1000 lines of output it is under 15 ms on an M-series Mac (the snapshot about 9 ms), and every
reading tool answers while the UI thread is blocked (`ClaudePaneTests`).

## Crash reports and abnormal exits

`CrashReporter` (`Services/`) is installed first thing in `Program.Main`, before Avalonia starts. It writes to
`AppPaths.CrashDirectory`, `~/.azMUD/crash/` (the 20 newest logs are kept):

* **Unhandled exceptions** (`AppDomain.UnhandledException`) write `crash-<time>.log`: the exception with its stack, the
  version, OS, runtime, thread and memory use.
* **Exceptions nothing handled on the UI thread** (`Dispatcher.UIThread.UnhandledException`) would end the app. They
  are appended to this run's `errors-<time>.log` and marked handled, so azMUD keeps running. The active tab shows a red
  line with the log's path. `TaskScheduler.UnobservedTaskException` goes to the same log without the line. The log is
  capped at 200 entries per run, and `CrashReporter.Report` is there for `async void` handlers, which must catch
  everything: an exception escaping one would end the app.
* **Exits that leave no exception behind**: a stack overflow, a native crash, the process being killed (`kill -9`, out
  of memory, a tool that launched it timing out). Each run keeps `running-<pid>.txt` with its start time. Every 30 s a
  heartbeat records the last time it was seen running and its memory use, and a received SIGTERM, SIGHUP, SIGINT or
  SIGQUIT is noted (the signal still ends the process). A normal quit deletes the file. At the next launch a file left
  by a process that no longer runs is reported in the active tab, and as a popup, as "azMUD did not shut down normally
  the last time it ran…". The notice gives what is known: the crash log's path, the signal, or when the run was last
  seen and how much memory it used. Another azMUD that is still running is left alone.

The session engine protects itself as well (see the Client README): scripts that keep starting themselves stop with
"Script nesting too deep", zScript checks the remaining stack before recursing, and network event handlers can never
fault the connection loops.

## App Nap (macOS)

macOS throttles a background app ("App Nap"): its timers and dispatcher work are delayed by seconds, so triggers,
alarms, `#WAIT`, prompt timeouts and the mapper fall behind while azMUD is not in front. `BackgroundActivity` holds an
`NSProcessInfo` activity (`NSActivityUserInitiatedAllowingIdleSystemSleep`, through `objc_msgSend`) while at least one
session is connected. `SessionViewModel.IsConnected` reports to `MainWindowViewModel.Activity`, and closing a tab
releases its share. `pmset -g assertions` lists it as "azMUD: a MUD session is connected". The bundle's `Info.plist`
also sets `NSAppSleepDisabled`. Other platforms have nothing to hold.

## DevControl (recorded demos)

`AZMUD_DEVCONTROL_DIR=/dir` makes the app scriptable from outside, for recorded demos and manual checks
(`Views/DevControl.cs`). It creates:

| Path | What |
| --- | --- |
| `inbox/*.cmd` | command files, executed one at a time in name order and then moved to `done/` (write a `.tmp` and rename it, so a half-written file is never read) |
| `transcript.log` | one line per event: `HH:mm:ss.fff kind text`. `C` is a DevControl command (`> text` for typed text), `L` a line from the MUD, `P` a prompt, `D` a disconnect, `E` an error in a command file or password mode, `X` an exception or process event |
| `frames/<unix-ms>.png` | the window recording (`@record on`) |
| `shots/<name>.png` | `@shot` screenshots at the screen's scale |

Each line of a command file is one of these:

| Line | Effect |
| --- | --- |
| any text | typed into the command line a character at a time (so the recording shows it), then sent |
| `@enter` | a bare Enter (an empty line is ignored, so "press return" prompts need this) |
| `@@text` | types `@text`, a line that starts with `@` (a variable) |
| `@password` | types dots and sends `AZMUD_DEV_PASSWORD` (never logged) |
| `@connect name host port [mapfile]` | opens a session |
| `@mapper on\|off` | the map panel (Tools › AutoMapper) |
| `@record on [fps]\|off` | window recording, 4 frames per second by default |
| `@shot name` | a screenshot |
| `@wait ms`, `@size w h`, `@log text` | a pause, the window size, a note in the transcript |
| `@quit` | finishes writing the frames and quits |
| `// comment` | ignored |

A line that fails (an unknown directive, a missing argument) is logged as `E` and the rest of the file still runs. The
loop itself never ends silently. DevControl holds the App Nap activity while it runs, so a window that is not in front
keeps its pace.

**Recording.** The window renders itself (`RenderTargetBitmap`), so no screen-recording permission is needed. A frame
identical to the previous one is not saved, so an idle window costs nothing. The carets of the text boxes do not blink
while recording, so an idle window really is identical from frame to frame. Frames are encoded to PNG on a worker
thread. If the encoder falls behind, frames are dropped rather than slowing the UI. Frame names are the capture time in
Unix milliseconds, so each frame lasts until the next one. To make a video with ffmpeg's concat demuxer:

```sh
cd /dir/frames
python3 -c 'import glob; f=sorted(glob.glob("*.png"))
for a, b in zip(f, f[1:]): print(f"file {a!r}\nduration {(int(b[:-4]) - int(a[:-4])) / 1000}")
print(f"file {f[-1]!r}")' > frames.txt
ffmpeg -f concat -safe 0 -i frames.txt -fps_mode vfr -pix_fmt yuv420p -vf "pad=ceil(iw/2)*2:ceil(ih/2)*2" demo.mp4
```

A driver script only has to write a file and wait for it to reach `done/`:

```sh
send() { f=$(date +%s%N); printf '%s\n' "$@" > "$DIR/inbox/$f.tmp"; mv "$DIR/inbox/$f.tmp" "$DIR/inbox/$f.cmd"
         while [ -e "$DIR/inbox/$f.cmd" ]; do sleep 0.2; done; }
send '@size 1280 800' '@mapper on' '@record on' '@connect Demo loopback.azmud.invalid 4000'
send 'look' '@wait 2000' '@enter' '@record off' '@quit'
```

Use the in-process loopback MUD (`loopback.azmud.invalid`) or a local test server for anything automated. The
transcript is how you check what happened.

## Tests

`tests/AzMud.App.Tests` (xunit v3 + Avalonia.Headless.XUnit, which runs the real `App` styles headless with Skia):

* the dispatcher;
* the Claude assistant, with a fake runner (the real `claude` is never run): finding `claude` with a fake shell and file
  system and the command line (`ClaudeDetectionTests`); the MCP server fed JSON-RPC, with its caps and masking
  (`ClaudeMcpServerTests`); proposals into settings (`ClaudeProposalTests`); the sandbox, which never touches the live
  transport or profile, and the live gate, through which every live tool goes (Deny sends nothing, Allow exactly what
  was shown; `ClaudeSandboxTests`); the pane, Ask Claude, `#CLAUDE`, drafts with Save and Revert, Allow/Deny, a script
  that cannot approve, the Agents page (`ClaudeAssistantUiTests`); the work kept off the UI thread (`ClaudePaneTests`); changes and deletions of existing settings by id, the language preference and the
  diff (`ClaudeEditTests`); the Markdown parser and view (`MarkdownTests`);
* output batching and ordering, from worker threads and from the UI thread;
* the flood measurement;
* `SessionMapper` with a real `ClientSession`: GMCP through `LoopbackMud`, MXP tags through `ReceiveData`, Map mode,
  saving, directions and locations;
* walking: double-click on the `MapView`, the context menu, speedwalk with a command processor;
* Room Properties;
* the mapper UI (`MapperEditingTests`, `MapperCaptureWalkTests`, `MapperRenderTests`): edit mode in the mapper window
  (drag a room and a multi-selection, Cmd+Z/Shift+Cmd+Z, link by dragging from a room edge, the link menu's one way / two
  way / locked door / door name / delete, the room menu's colour and kind pickers, delete and undo), link bends (Add
  Bend Here, dragging a bend, Straighten Link, Remove Bend, the bend saved to the `.dbm`), dragging a link's end to
  another room and dropping it on empty space, the Move dialog (one room, the selection, cancel, invalid input), the
  Room and Text tools, label drag and edit, zone properties, Move to New Zone, the zone path, zone list and zone overview, the
  mapper preferences (⋯ › Map Preferences… opens Map Preferences for the session; applied, stored per profile, an
  invalid pattern blocks OK); the plain-text capture on the loopback MUD without
  GMCP (name colour, `look`, "Alas, you cannot go that way." cancelling a move in Map mode, a `#NOMAP` trigger), Slow walks
  (one step in flight, queue indicator, pause on a failed step, resume, clear), Safe and Fast walks, the search (by name
  and vnum, Show, Walk) and the theme / cMUD colour selection; headless renders of the mapper in the light and dark
  themes, with cMUD colours, in edit mode, with search results, the zone list and a slow walk, and the mapper dialogs
  (the Move dialog without binding errors);
* the map panel's toolbars (`MapperToolbarTests`): the main toolbar's buttons in the order of cMUD's `mapper.tbz`
  with cMUD's hints, icons, one row at 400 pixels and wrapping by groups when narrower; the mode, speedwalk and Edit
  map buttons pressed as the view model says and setting it (real clicks); Search map for room (the room search), Refresh
  (`#LOOK`), Up zone, Room properties (disabled without a room); the Zoom Out sizes with the current one checked and a
  zoom that is none of them slotted in (3243%), Zoom In/Out stepping through them; the zone row's ▲ ▼ and "Lvl";
  the trackers (this session first, another session on the shared map, a marker) and Set current location moving each;
  the status bar's hover hint and "Dir: <none>" / the queue; the nearby pane's tabs, Nearby list and ‹; no binding
  errors in either theme; renders docked (narrow) and floating in both themes;
* the map panel's menu bar (`MapperMenuTests`): cMUD's seven menus and their items in order, every item with a command
  or a submenu, the Help topics present in the reference, the menu in the docked panel of the main window, the check and
  radio marks following the view model (mode, speedwalk mode, toolbars, grid, Show Panels); Save As, Exit, Move Rooms to
  Zone (a listed zone and New Zone), Merge, Add Link, Add Room, Move, Room Properties, Find Room (the search box),
  Portals (rename, disable, remove, add, type and cost, one undo step, invalid input, Cancel), No Portal / No Recall (room menu and Room Properties: live, undo, the selection, locked map, bracketed forms), Map Properties (Map Preferences: the changed keys in the
  `.ini`, the zone's grid spacing, invalid input, Cancel), the toolbars kept per session, Grid, Snap to Grid, Drag to
  Select, Normal Size, Centre on Selected Room, the spreadsheet view (sort, filter, all zones, Show, Room Properties),
  New/Rename/Delete Zone (asked, undoable), Keyboard Creation (a new linked room, following links, the keypad, nothing
  sent), Recall and the recall and start locations (a session opening the map starts there until it is cleared), Look
  and Find (the map's look command sent, the location corrected), the configuration exported and imported through a text
  file and the clipboard, a blank binary `.zfg` refused, the 2021 layout's prompt pattern imported and a text one
  applied, Configuration Settings and Help;
* the floating map's menu bar on macOS (`FloatingMapMenuTests`): the mapper's menus (and Window) as the window's
  NativeMenu, item for item as the panel's, whose own row hides there and shows again docked; native items running the
  panel's commands (File › Map, View › Toolbars › Draw), their radio and check marks, enabled state and tooltip following
  the view model (Edit › Move… with Edit map off and on); `#MENU {mapper|view|grid|grid}` with the panel's row hidden;
  another tool in front of the map in its window giving it the session's menu bar;
* Map Preferences (`MapPreferencesTests`): cMUD's categories and tabs in cMUD's order, the entry points (Edit › Map
  Properties at Appearance, Config › Configuration Settings at Room Name, the Preferences window's Mapper and GMCP
  room data pages), every former Map Properties and Preferences › Mapper option there exactly once with cMUD's labels
  and azMUD's own marked, each tab's line saying where it is saved, OK and Apply writing the map's options to its `.ini`
  and the zone and the session's to the profile (`%pref` included), Cancel discarding, and the window in both themes,
  narrow, with the macOS title bar and no binding errors;
* the preferences (`PreferencesTests`, `PreferenceConsumerTests`): the registry (every definition placed, typed,
  stored, its default canonical; cMUD's IDs and the older aliases), normalisation (cMUD's `-1`, Delphi `TColor`
  numbers, choice indexes, ranges), the session → All sessions → default fallback, change notification per level and
  the saves, `%pref` through a real session (per-session and application-wide values, reads in any case, unknown IDs
  kept by the engine) and the values applied again at the next start, the migration of a version 2 `azMUD.json` and of
  existing profile options (mapper, GMCP, zMUDCompat, sounds, `pref.*`, `Profile.Syntax`), and the window: cMUD's
  categories and tabs in cMUD's order with azMUD's pages last, every preference on exactly one tab in cMUD's order and
  with cMUD's labels, the category list and tabs, the older page names, search across categories, the scope switch
  (inherited values, a session's own value, resets in both scopes), Set as Default, Reset, OK / Apply / Cancel and
  invalid values, Help's knowledge base page, the title, no session, cMUD's groups of options, a render of every page
  and one in both themes, wide and narrow, without binding errors (the bold labels, the category icons, the segmented
  scope, the macOS title bar; screenshots with `AZMUD_PREFS_SHOTS=<folder>`). `SessionMenuTests` checks that Options › General, Colours, Fonts and
  Sounds open their tab for the session. One test per group shows the consumers react: output (scrollback,
  named windows, fonts, wrap and #WRAP, default/message/echo colours), colours (palette, background, bold, lock
  background, the trigger encoder), the command line (history, auto-clear, completion, keypad), scripting (zMUDCompat,
  the hint, special characters, the tick timer), telnet (WONT NAWS / DONT GMCP negotiated, MXP, MCP, prompt timeout),
  GMCP (settings read again), sounds (connect sound, inline and echoed MSP, the beep file from the sound folder, mute,
  View › Sounds, downloads), logging (ANSI, timestamps, commands, scrollback) and the mapper (`%pref(WalkTimeout)`,
  capture method, failure messages);
* the sessions, logging, MXP and display pass: Open Offline (no connection, onLoad and the scripts), icons and notes in
  the sessions dialog, composite sessions and reopening the tabs and the window bounds (`SessionsOfflineRestoreTests`);
  the MSP sound list (`SoundListTests`); FRAME (with its sizes and positions), RELOCATE, the MXP preferences and the debugger's MXP tab against a real
  session (`MxpUiTests`); the fonts (the editor font in a script editor too), line spacing and wrap indent (a render with the rows' positions), LogAfterTrig,
  the anti-spam, colour syntax on paste, the special-character switches and the log viewer (`DisplayPreferencesTests`);
  Hunspell with the bundled dictionary, the macOS checker, the command-line rules, the underlines and suggestions in
  `CommandTextBox`, and the editor's rules (`SpellingTests`);
* the import merge;
* `NativeProfileStore`;
* where data lives (`StorageLayoutTests`, `PackageLibraryTests`, `MapStorageTests`, `ProfilePersistenceTests`; the
  test assembly sets `AZMUD_HOME` to a temp folder before any test runs, `Support/TestHome`, so no test touches the real
  `~/.azMUD` or the old app-data folder): `AppPaths` and `AZMUD_HOME`, session folders (layout, rename and case-only
  rename, collisions, rename while open, delete, relative paths when the folder is copied elsewhere), credentials never
  in any file, the package library (import, list, load, save, rename, delete, folders with assets, sessions referring to
  library packages by name), maps (copy on import by default and in place on request, a cMUD session folder's map
  copied and the original untouched, Open Map in place, New Map in the session folder, two sessions on one map sharing
  it with their own rooms, edits visible in both, saved once by the last close, read-only when another azMUD holds it),
  the remembered location across reconnects and restarts with a MUD that sends no room data, GMCP overriding it, and
  its fallbacks, background saving (debounce, the 10 s ceiling, atomic writes without transient settings, flush on
  quit, a trigger's variable surviving a "crash"), and the migration of a synthetic old layout (idempotent, a second
  and an interrupted run);
* `CommandHistory`, `WordCompletionIndex` and `KeyNames`;
* the package editor (`SettingsEditorTests`, `SettingsEditorWorkflowTests`, `EditorWizardTests`,
  `SettingsEditorRenderTests`, `SettingsEditorSamplePackagesTests`): every node view model's fields as drafts that Save
  applies and reports; Save, Revert, changing a field back, add/delete (with its question)/move applied on Save, the
  Save / Discard / Cancel question (the command and the window's close button); `Sync` with outside changes (added,
  changed, deleted while edited) without clobbering drafts, Reload and Keep mine; the live queue (one node refreshed,
  1 000 changes a second coalesced into a bounded number of refreshes, a new setting reconciling once); a prompt
  trigger updating the selected variable's Value box and a draft getting the notice instead, an alarm updating the
  tree; the kind filter, ⌘-combining, search by pattern/script/speedwalk and the flat list; package tabs, the class
  selector and adding into a package; creating, editing (written back to the library), exporting (.xml, .pkg),
  unloading and loading library packages; Compiled Code (tree, errors, Lua errors, the pattern's regex, underlines);
  the XML tab's round trip for each kind and its errors; ⌘S, ⌘F, Esc, ⌘N and Delete in the window; moving a setting
  with its draft; the Pattern wizard (`You get 120 coins` → `You get (%d) coins` with `%1: 120`, anchors, word, list,
  named captures, merging sample lines, escaping, regex triggers, Next) and the Script wizard (generating, reordering,
  parsing back incl. abbreviations, hand-edited scripts, the preference); `TriggerWizardTests`: the Pattern wizard
  applying the match and capture as they are chosen (one Undo step), a clicked part changed, `%s`/`%p` and merged lines,
  a hand-typed pattern kept until Merge, the matching recent lines; the tester's `%1..`, `$name` and `&var` against the
  session's trigger firing on the same line (with an `@variable` list in the pattern); the tester and the trigger's
  options; Convert step and the Overview links; the colour, capture, substitute, gag, send, print and sound steps; the
  trigger panel's wizard and tester buttons; a trigger made with the wizards from Actions › Simple Trigger Wizard that
  needs Save (Revert throws it away; saved, it fires); headless renders in both themes (an alias, the Pattern wizard,
  the Script wizard, Test Pattern, Compiled Code, XML, a filtered tree) with no binding errors; the kind icons
  (`SettingsEditorIconTests`: a geometry resource for every kind, the shared toolbar keys, and renders of a profile with
  one setting of every kind — the tree, a checked filter, the New ▾ menu, the title in a wide window — in both themes
  with no binding errors); `PackageEditorGapTests`: the search's next and previous (tree order, wrapping, Names only, a
  collapsed class opened, Enter and ⇧Enter in the box), F3–F11 (and a macro's key box keeping them), the XML tab read
  back on Save (broken XML not saved, the close question staying open, edits taken into the draft on selecting another
  setting), default packages hidden until Show default packages (by library name and by file), a package file and a
  library package backed up before the first write-back (and an existing backup never replaced), and copying a
  setting, a class and a loaded package by Shift-dragging; and cMUD's
  sample packages from `references/` (skipped when absent) imported through `CmudImportService` and opened in the
  editor: every panel renders, every script compiles without errors, and renders of each kind are written;
* the package editor as a dock tool (`PackageEditorToolTests`): floating by default at cMUD's size with the keyboard in
  its tree, closing and opening again with the same editor and view (brought up to date), docked in the session's
  window with its own menu row (shortcuts shown, not hot keys) and floating again, its place saved and restored with the
  layout (floating with its bounds, docked, an old layout without it), Ask Claude opening the session's one Claude pane
  beside it (in its window; beside it rather than behind it in the right dock; staying where it was moved), the macOS
  menu bar (the editor's while it floats, the session's while Claude beside it has the keyboard, the session window's
  while the docked editor has it), Save / Discard / Cancel on closing its tool and its window, its shortcuts from the
  pane and none from the command line, and renders floating, with Claude and docked in both themes;
* the package editor's menu bar (`PackageEditorMenuTests`): cMUD's menus and items by name, no item without a command
  or submenu, the left-out items absent, no F-keys and no shortcut on Delete Setting; switches as check items and
  choices as radio items whose marks follow the editor; Enabled, copy/cut/paste as XML (the focused text box keeps its
  own copy), Import XML, Export Selection to XML, Export XML (All) and Save Package As, New Window/Module/Map Module in
  tabs of their own, Package Properties, hiding toolbars and panels and Restore default layout, Show only this class,
  Sort by Name/Priority (the tree only, a setting added while sorted, the selection kept), Use script wizard, Show
  advanced tabs, Auto Update off until Refresh, load and save the script, Reformat script (the formatter's cases:
  statements, nested blocks, `#ELSE`, comments, string lists and patterns kept, errors left alone; each `pp…` option,
  and the preferences reaching it), Check spelling with
  the suggestions, Execute script, the Editor switches on the script editors and the find bar, Auto spell checking as
  the preference, and in a session the report, the online help and Execute script reaching the MUD;
* the package editor's tree (`SettingsEditorTreeTests`): the rows depth first following expanding, a search, hidden
  classes, the class folders switch and settings added and deleted; a few thousand settings building only the rows on
  screen, and a selection made in code selected and scrolled to; a class collapsed over the selection keeping it; a
  click, the expander and a double-click; →, ←, ↓ and Enter as a tree's;
* the package editor tree's right-click menu (`PackageEditorTreeMenuTests`): cMUD's items in cMUD's order with their
  icons and the menu bar's shortcuts, a right-click selecting the row and opening it, the items enabled for an alias, a
  disabled trigger, a variable, a location, a class, a top-level setting and nothing selected (Paste with settings on the
  clipboard only), and each item's effect: Enabled, Open in new tab (class tabs, the package's and the session's tab, ✕,
  a deleted class losing its tab), Show only this Class, Cut/Copy/Paste/Delete, the Copy to / Move to picker's places
  and icons, OK and Cancel, a move undone and redone, Export Selection to XML and Execute script; and the menu and its
  picker rendered in both themes without binding errors;
* the package editor's own editors (`PackageEditorEditorsTests`): the path editor's buttons at the caret, each an Undo
  step, the trashcan, Reverse, Expand and Collapse, and Enable keypad typing directions; the variable editor's table for
  string lists and records (the blank last row, insert, delete, move, quoting, Edit as text, Undo, the panel); the
  package properties (renamed, versioned and described, saved with the file; Cancel and Revert; the session's own; the
  window) and Save Package As switching a loaded package to the new file;
* smoke tests of `MainWindow` with the docked map panel, the map panel on its own (`Support/MapHostWindow`) and
  `RoomPropertiesWindow`; `RoomPropertiesTests`: every page's fields (rendered in dark and light), changes written as they
  are made (typed fields after the pause, picks at once, one undo step per write, an invalid field writes nothing), changes
  made elsewhere shown and the room deleted closing the window, MUD Room Number, the Exits page's edits, the compass
  writing what was typed first, Contents, the Script page's Edit Scripts, and the window, not modal, showing the room
  selected on the map;
* `DockLayoutTests`: the default layout (output in the middle, the map at the right when the profile has a map, the
  strips only with content, above and below the output, no document tabs), the welcome tab, floating the map (an owned
  window titled "Map — session", the same view model) and docking it back, the tool header menu (Float, Dock, Auto
  Hide, Close), a #WIN making a docked tool (%autohide, the tool's ×), a floating capture window saved when the tab
  closes and restored at its position after reconnecting, the layout saved before the main window's floating windows
  close, the saved layout's round trip (pinned and selected tools) and bad files, Reset Layout, per-tab layouts (a tab's
  floating windows hidden while another tab is active), Layout › Panels closing and reopening tools (a floating one where
  it was; the status bar staying closed), and no binding errors in either theme;
* `CmudLayoutImportTests`: a cMUD `.xly` (the shape of Aardwolf's) as a layout: tabs, splits and proportions, a
  floating map, closed windows left out, applied to a session, a layout with every window floating, and the real
  `references/aardwolf/aardwolf.xly` and the 2021 `references/new-cmud/CMUD/Aardwolf/Aardwolf.xly` (skipped when absent);
* scripting (`ScriptingTests`, real engines on a real `ClientSession` against `LoopbackMud`): aliases, #commands,
  speedwalks, zScript triggers (gag, #SUB, #ECHO, captures), Lua triggers, the zs bridge (`zs.cmd`/`func`/`sys`/
  `execfunc`/`eval`, Lua `#FUNCTION`s called from zScript), onLoad/onConnect handlers in both languages, editor edits
  reaching the engines, #WIN and MXP `<DEST>` windows, #PROMPT/%pick/%yesno with a fake dialog service, #GAUGE/#STATUS in
  the strip (variable-triggered and timer refresh), #MESSAGE/#INPUT/#URL/#CMD, #LOG/#WRITELOG and File › Log, macro
  Send/Append/Daisy chain, keypad walking, one `NotifyMove` per sent command, ESC aborting a `#WHILE` loop (with waits,
  and a busy loop from another thread), engine disposal, and `references/Packages/Mapper.pkg` and
  `references/aardwolf/aardwolf.pkg` imported, connected and exercised without script errors (skipped when absent);
* `SessionsPaneTests`: the sessions list at startup (not with `--demo` or the preference off), closed by connecting,
  opened when the last session tab is closed (⌘W, ×) but not while others remain, not on a remote disconnect (the tab
  stays), the real `SessionsWindow` through `WindowService` (closes on Connect, reopens after the tab's ×, not twice), the
  real `AutoLogWindow` (fields, masked password and Show, Create, closing = Not now) and the dialog's AutoLog section,
  without binding errors;
* `SessionsDialogTests`: the draft (nothing saved until Save, Save enabled only with changes, changing back, Revert),
  Save / Discard / Cancel when switching sessions, closing and connecting, New and Duplicate as drafts until saved,
  Delete's confirmation, and the real window (Save enabled by an edit, the list keeping the edited session on Cancel, the
  close button's question, Discard);
* `AutoLogTests` (real sessions against `Support/LoginMud`, an Aardwolf-style login: "What be thy name, adventurer? " and
  IAC WILL ECHO + "Password: " as GA prompts, MOTD, game prompt): nothing offered on the first connection (only the
  "set it up now" link), the wizard on the second with the detected patterns, Create filling in the credentials and the
  class, the third connection logged in by the triggers, the class off after five commands, Not now / Never, detect now
  (the link, the menu), a wrong password, the password never in the output, history, log, debugger or profile JSON, the
  old option's migration, "Log in automatically" off, an imported cMUD package with an `autolog` class, the real
  `aardwolf.pkg`'s class (skipped when absent), blank credentials, `ToPattern` against the zMUD pattern compiler, the
  default patterns and the detector's state machine;
* `SessionWindowTests`: tearing a tab off (the tab's Move to New Window, dragging it off the strip, a double-click) into
  a window with the session's view and command line and its own status bar, the main window keeping and showing the
  other tab; typing and a macro there going to that session only; the active session and the menus following window
  activation (the Window menu's Move to New Window / Merge into Main Window, a menu command acting on the session window's
  session, choosing a session bringing its window forward); merging back by dropping the caption on the tab strip, with
  the floating map owned by the session window and then the main window again; tearing off the last tab and merging it
  back; the window's close button closing the session; the window saved with the layout and reopened where it was; the
  command line docked at the top and the bottom (its menu, its grip, Layout › Command Line at Top, kept per session) and
  its history, parse and trigger buttons;
* `MultiSessionTests`: tabs (the welcome tab reused, closing disconnects, the last tab), #ALL, `name:cmd`/`:name:cmd`/`::cmd`,
  #EXECWIN, #NAME, %sessionnum/%curwin/%window, #SESSION, and the tab strip and per-tab views in `MainWindow` (Ctrl+Tab);
  `TransportHarness` runs real sessions on `InMemoryTransport`s;
* `AutoReconnectTests` (on `InMemoryTransport`s with a manual clock): the countdown line updated in place with its Cancel
  link, the try and the yellow dot, no reconnect after Disconnect, #DISCONNECT or quit, Cancel and Reconnect now, failed
  tries up to the limit, the preference off, and closing the tab;
* `TimestampAndLinkTests`: the `%time` format and delta stamps, the column moving the text (NAWS columns, right-click
  still finding the word) and Copy with Timestamps, 20 000 lines laying out only the visible stamps, `%pref(ShowTime)`,
  View › Timestamps and #STYLE 3, the format in logs, web addresses found in plain text (punctuation, brackets, MXP
  links left alone) and opened, and link tooltips;
* `OutputMenuTests`: #MENU items with `%selword`, expanded captions, separators and sub-menu classes; an MXP link's menu
  with its hints replacing the standard menu, its left click and a prompt link; the real context menu with the owner's
  entries;
* `ScriptMenuBarTests`: the menu bar's Scripts menu, absent without menu items, before Window with the expanded
  captions, running an item (and %caption), a menu class as a named sub-menu and one an item already shows left out,
  a disabled class and deleted items taking it away, and following the active session;
* `ScriptLinkTests`: what the script editor's links point at (`@var`, `@func(`, an alias at a statement's start, `#ADD`'s
  variable, `#T+`'s class, `#RAISE`'s event, Lua's `zs.var`; not sent words, unknown names or commands) and their
  tooltips; in the package editor, the mouse over `@target` giving its value, ⌘ underlining it, nothing past the end of
  the line, ⌘-click opening the variable, Back and Forward; F12 at the caret, View › Back and the header's Forward;
* `CompiledCodeViewTests`: the Compiled Code tab in the window showing the summary and the syntax tree, and leaving
  with View › Show advanced tabs;
* `ImportUiTests`: a zMUD export converted (the question and its default, the report shown, Copy and Save), imported as
  cMUD, cancelled, a cMUD export and an XML export, and `ReportWindow` without binding errors;
* `ExportSettingsTests`: File › Export Settings: a sample-shaped package (every kind of setting, classes, a multi-state
  trigger, lists) loaded into a session and exported on its own is the same package row for row (`settings`, `config`,
  `desc`, `views`) and reimports to the same settings; the cMUD XML export reimports equal; the session and two packages in
  one file, each package a module, in the order chosen; nothing checked; the menu command and its file picker; the dialog
  without binding errors; the package editor's ▲/▼ reordering the package list (kept when the packages load again); and
  every sample package of `references/Packages` round-tripped through a session (skipped when absent);
* `CommandLineParityTests`: Up recalling by the typed prefix (and walking the whole history on an empty line, or with
  the option off), Down and Alt+Down keeping a typed line unsent, passwords never kept, the help topic at the caret and F1
  in the window (a macro on F1 wins), Ctrl+R toggling parsing with the badges and the watermark and following the engine
  (`#VERBATIM`), the clock's formats and preferences and the column number in the status bar, the bell column, `!k` + Tab
  and `name:` + Tab on real sessions;
* `ScriptCheckTests`: the report over a profile (a parse error with its line, zMUD syntax, a zMUD special alias, a bad
  regex pattern, a Lua error, clean settings not listed), Ctrl+K in the package editor (the caret on the error, a clean
  setting, an unsaved draft) and on the command line, Tools › Check Scripts (no session, warnings hidden, Open in Editor
  selecting the setting, Check Again, Copy) and the report window without binding errors;
* `ConnectionOptionsTests`: a session connecting through a SOCKS5 server run by the test with the proxy preferences (the
  name sent for the proxy to resolve, the login, the timeout), the password in no file, a session's own proxy (a telnet
  proxy) or none, the connect timeout and the Emulation switches reaching the client, an extra telnet option accepted on
  the wire, and the Proxy page's definitions;
* `MapperFeaturesTests`: `#LOCATION` markers drawn in their colours (not the session's own, not the `#TRACK`ed one), Merge
  Rooms (stacked rooms, undo, the room menu), favourites (add, show, walk, rename, a folder, the Favorites tab's menus, remove and undo,
  saved in the `.dbm`), Room Properties' pages (description, the room script run on entry, reload and Force Entry, label,
  a door name on both halves, one undo step, every page rendered without binding errors), zone scripts (Zone Script… in
  the editor, OnEnable/OnDisable on entering and leaving, `onZoneEnter` with both names), Edit and Execute Room Script,
  and Tools › Map › Export Map Image… writing a PNG;
* `UnsavedEditsTests`: closing a tab with unsaved editor edits (Cancel keeps it, Save and Discard close it), no question
  without edits, quitting with several tabs, and the main window's close button;
* `FloatingKeysTests`: typing and Enter in a floating capture window reaching the command line, a macro and Backspace;
* `OutputRenderingTests`: an inline image drawn in its line at its size once loaded (its pixels in the frame), MXP's
  `W`/`H` and a wrapped line shrinking it, the files found on disk first and downloaded only with `DownloadImage` (the
  `T` subfolder, escaping, `..` refused), the cache downloading once through a fake HTTP handler, remembering a failure
  and dropping the least recently used, a MUD's `<IMAGE>` inline in a session's output, the sideways scrolling with word
  wrap off (the scroll bar, the clamp, back to none with wrap on) and blinking text (the timer, the hidden phase's pixels,
  stopped when no blinking line is shown);
* `ActivityIndicatorTests`: new text in a tab not shown (or with azMUD in the background) until it is shown, local lines
  not counting, the Dock badge's count and `Activity` off; the bolt while reconnecting and the red dot when the
  connection is lost, %iconstate winning; the tab strip's classes and the Dock badge host in the main window;
* `OutputFeatureTests`: `OutputBuffer.Replace`/`Remove`, #PSUB on a displayed line and #GAG -1 through a trigger, #FREEZE
  and #WRAP in the window, find (incremental, next/previous, wrap, case, regex, invalid patterns) and its highlight and
  reveal in the window, text/ANSI/HTML formatting and CF_HTML, Save Scrollback, styled selection, `ImageLoader` (local
  file, limits, URLs with a fake handler) and #IMAGE;
* `SoundTests`: `SoundManager` with a fake player (volume, type folders, default extensions, wildcards, priorities,
  repeats and loops, Off, music continue, downloads and the cache, path escapes, #PLAY, #MEDIA, mute), MSP/#PLAY/#BEEP
  through a session, and the real macOS player on `/System/Library/Sounds/Ping.aiff` (skipped elsewhere);
* `CredentialTests`: `CredentialProfileStore` (no password in the file, load, delete, legacy migration, no store), a real
  Keychain round trip on macOS that deletes its item (skipped elsewhere), the sessions dialog fields, and `sessions.db` import from a
  synthetic SQLite file;
* `EditorAssistanceTests`: completion of commands (in the case typed, with syntax and summary), functions, predefined
  variables, `@variables` (with values, in classes too), `$locals` and Lua's `zs` API, nothing in strings or comments;
  the hint for the command or function at the caret and its argument; F1's topic; `{}` and Lua blocks folding, brace
  matching in and outside strings; the editor in a window (typing `#al` opens the list, Enter inserts, the hint line,
  Ctrl+Space, folds, the matched brace, F1), the package editor's script editors getting the help (F1 opens the reference
  window, `@h` completes the profile's variables), and the `stx` colour preferences reaching the definitions and the
  editor's background;
* `DebuggerCategoriesTests` (real sessions): every category recorded while ticked (sent text, raw bytes both ways and the
  GMCP negotiation, a #SUB line change, ANSI codes, a variable's old and new value, thread start/end/waiting/resume from
  a #WAIT, compiles), nothing without Enabled or with a category off, the class tree hiding a class's messages (and new
  ones) and Refresh, the search and its count, the view with the Show list and class tree without binding errors, and no
  password (#PW, typed with the echo off) in any category;
* `WindowGapsTests`: Save Layout As…, Load Layout… (the pick list, a named layout, azMUD's), Save Layout as Default for a
  new session, the file store's named and default layouts; #MAKEWINDOW's options parsed as the help describes, the help's
  example floating at the upper right, internal windows at the right and the top, the title, `scrolling=no`, persistant
  places kept and `force`; a capture window's command line and status bar (the menu, sending, kept in the profile) in the
  main window; its Window Options (Cancel changing nothing, Save giving it its own scrollback, word wrap and timestamps,
  kept in the profile and back with the window, the dialog rendered); the status window dark with light text in azMUD Dark, silver with black text in cMUD's scheme, and dark
  again;
* `QuickCreateTests`: Create Trigger from Selection (the Pattern Wizard filled in, saved only by Save), from This Line,
  Create Alias from Selection and Actions › Make Alias, Define Macro (a new key, an existing key's command changed, Cancel)
  and its window taking a key, and Record Path (recording, the status text, the name asked, the #PATH setting, cancelling
  and nothing walked);
* `ScriptUiFeatureTests`: the Lua command line (Ctrl+`), the debugger (#DEBUG, #WATCH, errors, trigger trace, window),
  #HELP and the help window, %clip, #LAUNCH (documents yes, programs no), %selline/%selword/%selpos/%selected/%caption,
  the right-click in `MudTextView`, #STYLE, %iconstate, %autohide, %pref, #EDITOR, #LOAD/#UNLOAD/%packages with a
  package written by `CmudPackageWriter`, multi-state/toggle buttons and caption expansion, gauge captions, and the main
  window (two tabs, find, named windows, the mapper), the sessions dialog, debugger and help windows with no binding errors;
* `StatusBarTests`: coloured status items and their MXP links (clicked in the view), clickable gauges (gauge buttons and
  settings), MXP `<GAUGE>`/`<STAT>` from a real client session and the `MXPGauges`/`MXPStatbar` switches, the #STWIN
  status window tool (open, closed, floated, `#STW off`) and its colours, the connection and tick timers;
  `StatusBarScreenshotTests` renders all of it with two button bars and a colour scheme;
* `ButtonBarTests`: button options from cMUD's XML exports (colour, size, Toolbar, a gauge on bar 3 with `<expr>`), text
  colour, image, Toolbar Style, Inset, Stacked, Align Right, Transparent, multi-state states (captions, colours, menu,
  variable), and the four bars on their edges as dock strips (moved when `Toolbar2` changes) or fixed bars;
* `FloatingButtonTests`: Toolbar 0 and Auto Position off from cMUD XML (a floating button at its Left and Top over the
  output, a positioned one on bar 2), keeping the Toolbar key a button came with, Layout › Lock Buttons (locked: a
  click runs the button, a drag does nothing; unlocked: every bar follows, a click does not run it, Esc cancels a drag,
  a drag over the text makes it a floating button at the drop point and saves the profile, a drag onto bar 1 puts it
  there at the drop point; the menu item's check mark), and the package editor's Toolbar, Auto position, Left and Top;
* `PackageEditorUndoTests`: Undo and Redo of field edits (typing one step, switches a step each, across selection
  changes, back to nothing unsaved), of New, Delete, Move Up/Down, a drag to another class, a Shift-drag copy and Paste,
  mixed field and structure steps in order, Save and Revert clearing the stacks (an undone delete not applied), outside
  changes kept, and ⌘Z in the window (the text box's own in a text box, the editor's in the tree, ⇧⌘Z, the menu item);
* `Vt100Tests`: a fake MUD's status bar under a scroll region in the bottom and top panes (rows, colours, height, the
  NAWS size unchanged, updates, the region reset), a full-screen program over the output, character mode's keys in the
  cursor-key and keypad modes, and `DoVT100` off and on again;
* `ColourSchemeTests`: the built-in and saved colour schemes (registry, `%pref(Scheme)`, the Preferences window), the
  ANSI attribute mapping reaching the parser, the selection colour, timestamps in named windows, and the `config` row
  colours (a synthetic package and the sample `aardwolf.pkg`);
* `ScriptingUiTests`: the named windows (docked tools tabbed below the output) and the status strip rendered in `MainWindow`, ESC through the window, the real
  dialogs of `WindowService`, hidden classes in the editor tree, and the button bar's separator/menu/multi-state buttons;
* `SoakTests`: ten minutes of an Aardwolf-like session in about 15 s. It runs the real `MainWindow` with the docked
  mapper and both engines against `LoopbackMud` with Aardwolf prompts (GA, GMCP `char.vitals`), channel, info and
  Global Quest lines, moves with `room.info`, and `look` through an alias. It sets up the recorded session's prompt
  trigger and three `#GAUGE`s defined before their variables exist, plus a `#CAPTURE` trigger. Frames are rendered
  through DevControl's recorder while the window resizes. It asserts no dispatcher, unobserved or script errors, the
  variables and gauges (with the low colour), the captured window and the mapper following, and that managed memory
  stays flat once the 2 000-line scrollback is full;
* `OutputFloodBenchmarkTests`: 30 000 Aardwolf-like lines (colour every few words, long wrapped lines, prompts with
  GA) through the in-memory transport in 16 KB reads into the real `MainWindow` with gagging, capturing, recolouring and
  substituting triggers, two named windows, a `#STATUS` item and a gauge, rendered at ~60 frames a second; it reports
  the lines per second, how long input-priority work waited (an Input job posted ~2 ms after the last ran), the longest
  session job and output flush, render time, layout passes, bytes allocated per line, collections and the live memory
  afterwards, and asserts generous budgets. A second test keeps 100 000 lines and reports the bytes a scrollback line
  takes (what clearing the scrollback frees);
* `GmcpIntegrationTests` (against `LoopbackMud`): the standard handshake with nothing MUD-specific sent, a zScript GMCP
  trigger reading `%gmcp` (case-insensitive, merged deltas, `%gmcp.module/.message/.olddata`), Lua's `gmcp` table,
  and the debugger's GMCP tab;
* `RobustnessTests`:
  * `CrashReporter`: an abnormal exit with its last heartbeat, a signal, a crash log named at the next launch, another
    running instance left alone, the bounded error log, and UI-thread exceptions logged while the app keeps running;
  * the App Nap activity with a fake host (one for all sessions, released by the last disconnect, a remote close, a
    reconnect, closing the tab), and the real macOS call;
  * DevControl's `@enter`, `@@`, bad directives and `@quit`, and the recorder (identical frames skipped, a steady caret
    that is restored);
  * real TCP sessions against a local `TcpListener`: quitting with three tabs connected, then disconnecting, the server
    closing and reconnecting, all with no exceptions.

Set `AZMUD_TEST_SHOTS=/dir` to choose where the headless renders go (the mapper renders default to
`<temp>/azmud-mapper-shots`). The AardMap integration test skips when
`references/AardMap.dbm` is absent. The screenshot tour also connects to the loopback MUD. It writes
`06-main-docked-mapper.png` (the docked map during a walk), `07-mapper-window.png` (the map floated into its own
window), `07b-main-map-floating-windows-docked.png` (the main window meanwhile, with docked capture windows),
`07c-floating-capture-window.png` (a capture window floated), `08-room-properties.png`,
`11-named-windows-gauges.png` (#WIN windows docked under the output and the gauge/status strip, fed by zScript and Lua), `12-script-prompt.png`
(a #PROMPT dialog), `13-multi-session-tabs.png` (the demo and loopback sessions in tabs, #ALL, #NAME), `14-find.png`
(find in scrollback), `15-debugger.png` (the debugger's window: #DEBUG, #WATCH, an error and a trigger trace) and `16-help.png` (#HELP alias),
and appends the flood measurements to `flood-timing.txt`.

## Known gaps / next steps

* Dock layout: a floating window's dock targets appear only when it is dragged by its tool header (the platform title bar just
  moves it); `%autohide` leaves floating windows alone; closed windows' contents are not kept (a restored named window
  starts empty, as in cMUD). cMUD layouts are imported from `.xly` files; cMUD's toolbar layout (`.tbz`) is not.

* Buttons: cMUD's built-in images are not available (a button naming one shows no image). A Value expression sets the
  state shown but does not write the button's variable (cMUD's help does not say whether it does).
  Gauges without a Toolbar option are drawn in the status strip rather than on bar 1.
* Scripting UI: #IMAGE shows one image at a time in a pane (cMUD's popup). MXP images (and `ISMAP` image maps) are inline,
  but Pueblo's `<IMG>` is not read. %iconstate cannot change the macOS Dock icon (the tab shows it). #AFK uses the default password
  prompt loop. What scripts change in a loaded package (`#VAR` in its class) is not saved to its file (the package
  editor's Save writes its edits back). MSP pause/resume is not
  available with Windows MIDI.
* A busy script loop (no `#WAIT`) yields to the UI thread every 50 ms (`ZScriptOptions.YieldInterval`), so the window
  stays responsive and ESC interrupts it. MUD text that arrives meanwhile is held until the script ends or waits, as in
  cMUD; typed commands, alarms and timers still run during a yield.
* Package editor: Undo does not go past Save or Revert; wizard steps cannot be dragged
  (Move up/down are); the Pattern wizard's highlight is made in the Text field only (cMUD also takes one in the Pattern
  field) and its chip colours are fixed (not the Syntax Editor's `stxTrig*` colours); cMUD's Compiled Pattern tab is not
  there (Compiled Code shows the pattern's regex); the Compiled Code tab shows the parsed tree, not cMUD's byte code;
  drag and drop works within the tree only (not between editor windows); the links' Back and Forward return to a
  setting, not to the caret's place in its script, and in Lua only `zs.var.name` is a link. Its menu bar leaves out View Package, New
  child setting, Reset Priorities and Refresh Script (what cMUD does with them is not documented) and the items about
  cMUD's class panel, docking panels, toolbar customising, styles and default packages; the Editor menu's switches and
  the toolbars and panels shown are not saved between runs (only Auto spell checking is, as a preference).
* Output: selection highlight covers
  text runs only (not the trailing end-of-line area). Scroll bar is in logical-line units (wrapped lines count as
  one). The view is redrawn whole while a blinking line is on screen (Avalonia invalidates a control, not rows). The
  sideways scroll position is not kept (cMUD's `HorzPos`). A capture window's settings (triggers, aliases) are not its
  own: the window-owned settings of a cMUD package run for the whole session.
* Session windows: a torn-off session is a window of its own, not a pane that docks beside the main window's output as
  cMUD's MDI windows can (side by side in one window: tiling, `AutoTile`); a session window's view is built again by Dock
  when it moves (the output returns to its end, a docked panel's view is new; the command line's text carries over);
  Window › Stay on Top and Transparency apply to the main window only; a session reopens in its own window only
  through its own layout (composite sessions and `RestoreSessions` included), and one that is the only session then leaves
  an empty tab in the main window.
  The script editor's spelling underlines offer no suggestions (Editor › Check spelling… does). Pueblo is not supported. `sessions.db` is read heuristically (its schema is not documented); the Windows and Linux sound
  players and credential stores are written against the platform APIs but only the macOS ones were run.
* Mapper:
  * bends do not move with rooms that are dragged; the zone list and the favourites
    are flat lists, not cMUD's drag-and-drop trees (favourites can be moved between folders by scripts only,
    `MapEditor.MoveFavorite`); Room
    Properties' Exits page edits a link's command and door name (its directions, one-way and door kind are in the link's
    menu);
  * the configuration wizard cannot propose Multiline Exits, Exit in Prompt or Exit in Room Name (set them in Map
    Preferences); of cMUD's binary `.zfg` configuration files only the prompt pattern is read; the wizard's live capture
    sends the move without aliases;
  * the map menu has no Customize or Lock Toolbars; Relink Link (undocumented in cMUD) is azMUD's reading of it; Keyboard Creation has no up/down
    keys; how cMUD's room menu copies and pastes rooms is not documented (azMUD copies the rooms and the links between
    them, without their vnums);
  * the map's Overall Hue (its colour schemes are not known) and the Pause room symbol are not there; links are always
    centred on the room edge.
* Network backpressure: a server that sends faster than the UI thread can parse builds up a queue (memory, output
  latency). The UI stays responsive, but the queue is unbounded.
* Preferences: the registry has the preferences azMUD implements; the others of cMUD's `%pref` list only read back what
  a script set (see §19 of [the gap analysis](../../docs/status/cmud-features-gap.md)). The imported package's cMUD
  `config` rows are kept for export; only the window styles 350 and 376 are applied, as colours (`CmudConfigColors`; the
other numeric IDs are not documented). Colours
  apply to text received from now on (the lines already shown keep theirs). There is one level of inheritance (a
  session inherits All sessions), not cMUD's per-module chain.
