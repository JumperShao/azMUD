# GMCP in azMUD

GMCP (Generic MUD Communication Protocol, telnet option 201) carries JSON messages between the MUD and the client,
outside the text. This page separates three things that are easy to mix up:

1. **The standard**, from mudstandards.org. azMUD implements it natively.
2. **cMUD's client-side conventions**: how cMUD 3.x exposes GMCP to scripts. cMUD packages rely on these, so azMUD
   emulates them.
3. **MUD-specific extensions** (Aardwolf, IRE). azMUD does not special-case any MUD. Users handle these with their own
   triggers, and the last section shows how.

It ends with the azMUD implementation, the gap analysis and the remaining gaps.

Sources (September 2026):

- https://mudstandards.org/mud/gmcp/ and its package pages under https://mudstandards.org/category/gmcp (27 pages).
- IRE's GMCP document, https://nexus.ironrealms.com/GMCP. mudstandards copied most of its package pages from it and
  from Aardwolf's wiki.
- Aardwolf: https://www.aardwolf.com/wiki/index.php/Clients/GMCP, `Clients/GMCPMapper` and `Clients/CmudGMCP`.
- Zugg's design notes, https://forums.zuggsoft.com/forums/viewtopic.php?p=158455, the zuggsoft KB pages "GMCP
  Support" (k=3047), "GMCP Protocol" (k=3049) and "#SENDGMCP" (k=3027), the cMUD version history, and several forum
  threads (t=35695, 35773, 38639, p=179885).
- The local cMUD 3.34 help: `references/extracted/cmud-help/gmcp.txt`, `cmud_#sendgmcp.txt`, `v3mapper.txt`, and the
  version history in `references/extracted/forum-xml/vh_9cf474.txt`.
- For comparison only, Mudlet's source (`TLuaInterpreter.cpp`, `ctelnet.cpp`).

Where a source is unclear, this page says so.

## 1. The standard

### Framing and negotiation

- The server sends `IAC WILL GMCP` (201). The client answers `IAC DO GMCP` (accept) or `IAC DONT GMCP` (refuse). Once
  the server has `DO`, either side may send messages. "The client should never initiate a negotiation."
- A server sends `IAC WONT GMCP` before a copyover, and the client then disables GMCP fully. After the copyover the
  server sends `IAC WILL GMCP` again, and both sides start over as on a fresh connection.
- One message per subnegotiation: `IAC SB GMCP <Package.SubPackage.Message> <data> IAC SE`. The data is optional and
  follows one space; without data there is no space. The data is JSON in UTF-8. No spaces after `IAC SB GMCP` or before
  `IAC SE`.
- **Case.** "The package name can be case insensitive", and IRE says "Module and message names are not case sensitive.
  JSON key names are case sensitive." Aardwolf sends `char.vitals`; IRE sends `Char.Vitals`. The same message.
- Any JSON value is allowed as data, including bare strings (`Core.Goodbye "Goodbye, adventurer"`) and numbers.
- MSDP over GMCP (`MSDP {"LIST":"COMMANDS"}`) is the one exception to the case rule: its name is case-sensitive.
- "Each MUD server is expected to define and document its own packages." The package pages below are what is common.

### Core (every client supports it)

| Message | Direction | Meaning |
|---|---|---|
| `Core.Hello {"client":"...","version":"..."}` | client | The first message the client sends. Both keys are required. The example on the page capitalises them, but the schema page and real clients (Mudlet, cMUD) use lowercase. |
| `Core.Supports.Set ["Char 1","Char.Skills 1"]` | client | The packages the client supports, each `"Name version"` (a positive integer). Replaces any list sent before. Most clients send it once. |
| `Core.Supports.Add [...]` | client | Adds to the list (same as Set if none was sent). A package already listed takes the new version, even a lower one. |
| `Core.Supports.Remove ["Char.Skills"]` | client | Removes packages. "No version numbers included" (IRE: ignored if given). |
| `Core.KeepAlive` | client | Resets the server's idle timeout. No body. |
| `Core.Ping [rtt]` | client, then server | The client sends Core.Ping and notes the time; the server replies with an empty Core.Ping; the client measures the round trip and repeats at intervals, sending the last round trip (IRE: the average) in milliseconds as the body. |
| `Core.Goodbye "reason"` | server | Sent just before the server closes the connection. The body is shown to the user. |

Each dotted package is negotiated on its own: no source says that `Char` implies `Char.Items` or `Char.Skills`, and all
examples list them separately. `Core` is always on and cannot be disabled.

### Standard packages

These are the packages listed on mudstandards.org that are not tied to one game's mechanics. The keys are often
server-specific (the Char page repeats "The keys used in this command highly depend on the individual server").

| Package | Messages (direction) | Notes |
|---|---|---|
| `Char` | `Char.Name {name, fullname}` (s), `Char.Vitals {...}` (s), `Char.Stats`, `Char.StatusVars {var: label}` (s), `Char.Status {...}` (s), `Char.Base`, `Char.Worth`, `Char.MaxStats` (s) | Vitals: "no common ground for a minimum set". IRE sends `"hp":"350","maxhp":"350",...,"string":"H:350/350 ..."` (numbers as strings); Aardwolf sends `{"hp":100000,"mana":90000,"moves":41599}` with maxima in `char.maxstats`. `Char.Status` is a delta: "messages only contain changed values". |
| `Char.Items` | `Contents <id>`, `Inv`, `Room` (c); `List {location, items[]}`, `Add {location, item}`, `Remove {location, item}`, `Update {location, item}` (s) | Items have `id`, `name`, `icon` and `attrib` (w, W, l, g, c, t, m, d, x). Remove's `item` is an object or a bare id; accept both. |
| `Char.Skills` | `Get {group, name}` (c); `Groups [{name, rank}]`, `List {group, list, descs}`, `Info {group, skill, info}` (s) | |
| `Char.Afflictions`, `Char.Defences` | `List`, `Add`, `Remove` (s) | From IRE. |
| `Char.Login` | IRE: `Char.Login {name, password}` (c). Mudlet draft: `Char.Login.Default {type}` (s), `Char.Login.Credentials {account, password}` (c), `Char.Login.Result {success, message}` (s) | |
| `Comm` | `comm.channel {chan, msg, player}`, `comm.tick {}` (s) | Aardwolf's, copied to mudstandards. |
| `Comm.Channel` | `Players`, `Enable "name"` (c); `Players`, `List`, `Start`, `End`, `Text {channel, talker, text}` (s) | IRE's. `text` may contain ANSI escapes. |
| `Room` | `Room.Info {...}`, `Room.WrongDir "ne"`, `Room.Players [...]`, `Room.AddPlayer`, `Room.RemovePlayer "name"` (s) | See below. WrongDir: "the specified direction does not lead anywhere at this time". AddPlayer is an object (IRE) or a one-element array (mudstandards); accept both. |
| `Group` | `group {groupname, leader, members[...]}` (s) | Aardwolf's. Replace the data on each message: "members who have left the group" must not remain. |
| `Client` | `Client.GUI {version, url}`, `Client.Map {url}` (s) | From Mudlet. |
| `Client.Media` | `Default {url}`, `Load {name, url}`, `Play {...}`, `Stop {...}` (s) | MSP over GMCP, from Mudlet. See below. |
| `External.Discord` | `Hello {user, private}`, `Get` (c); `Info {inviteurl, applicationid}`, `Status {...}` (s) | Enabled with `Core.Supports.Add ["External.Discord 1"]`. |
| `MSDP` | `MSDP {...}` both ways | MSDP inside GMCP. |
| `mudstd.*`, `beip.*`, `loci.*`, `webview.*`, `gmcp.overland.*` | | Proposals and single-client packages. |

**Room.Info.** `name` is required and `exits` is required but may be empty; the rest is optional.

| Field | IRE | Aardwolf |
|---|---|---|
| room number | `num` | `num` (-1 for a room that cannot be mapped) |
| name | `name` | `name` |
| area | `area` | `zone` |
| terrain | `environment` | `terrain` |
| flags | `details` (an array: `["shop","bank"]`) | `details` (a string) |
| coordinates | `coords` (a string: `"area,x,y,building"`) | `coord {id, x, y, cont}` (`id` is the continent) |
| exits | `exits {"n": 12344}` | `exits {"e": 5920}` (maze rooms: directions only, custom exits not shown) |
| map | `map` (a URL, then x y) | |

A third form on mudstandards uses string ids (`"id":"tutorial zone#4"`, `idexits`) and upper-case exit keys (`"N"`).
IRE's old copy says room numbers above 0x70000000 cannot be mapped.

**Client.Media.** The client announces `Client.Media 1`; all messages come from the server.

- `Default {"url"}` sets the base URL (it ends with `/`).
- `Load {"name","url"}` preloads a file; `name` may contain folders (`weather/rain.mp3`).
- `Play` takes `name` (required), `url`, `type` (`sound` by default, `music`, `video`), `tag`, `volume` (1-100,
  default 50), `fadein`/`fadeout`/`start`/`finish` (ms), `loops` (-1 = forever, default 1), `priority` (1-100),
  `continue` (default true: the same music keeps playing), `key` (a new file with the same key replaces the old one)
  and `caption`.
- `Stop` with an empty body stops everything; `name`, `type`, `tag` and `key` stop what matches; `priority` stops media
  at or below it; `fadeaway` and `fadeout` fade.

## 2. cMUD's client-side conventions

These are what cMUD 3.22 to 3.34 did, as documented in the help and the KB and as reported on the forums. Packages
written for cMUD depend on them.

### Enabling and the handshake

- GMCP is on by default ("GMCP Emulation" on Preferences › Protocols › GMCP). GMCP and ATCP are mutually exclusive
  (3.23).
- The list of packages is one `Package.Subpackage version` per line. The default was `core 1`, `char 1`, `room 1`,
  `comm 1` in 3.22, and `Core 1`, `Char 1`, `Room 1`, `Comm 1`, `IRE.Composer 1` from 3.24/3.26. Aardwolf's wiki
  suggests adding `Debug 1`.
- On `IAC WILL GMCP`, cMUD sends `core.hello {"client":"CMUD","version":"3.22"}` and then `core.supports.set` with the
  list. (Aardwolf's packet log shows the version sent as a JSON number.)
- **Overriding the handshake.** "Create a GMCP trigger with the 'Trigger on Prompt' option set for the core.hello
  message. Within this trigger you can use the #SENDGMCP command to send whatever data you want." cMUD then does not
  send its own.
- cMUD has no command for Core.Supports.Add/Remove; scripts send them with #SENDGMCP.

### The %gmcp table

- Every message is stored in one table, read as `%gmcp.package.message.key`: `#SHOW %gmcp.Room.Info.name`. It is a
  normal database variable, so it can be copied (`inv = %gmcp.char.items.list`) and walked
  (`#forall %gmcp.char.items.list.items {#print {%i.id}}`). JSON objects become database variables and arrays become
  string lists.
- **Case.** Zugg's examples use `%gmcp.Room.Info.name`, Aardwolf's use `%gmcp.room.info...`, and users mix them
  (`%gmcp.Char.vitals.hp`). Lookup is case-insensitive in practice (inferred from these; the docs do not say).
- **Merging.** From 3.23, "GMCP data is now 'merged' with previous data so the server only needs to send data that
  changes". A first version merged recursively and kept old exits; 3.23a fixed "GMCP data not overwriting existing key
  values". Reported behaviour since then: keys in the new message replace the old values, and keys missing from it are
  kept (a room.info without `exits` kept the previous room's exits, which is why Aardwolf always sends `"exits": {}`).
  The 2015 reports of arrays and nested objects accumulating contradict the 3.23a note; the safe summary is that
  omission never deletes.
- `%gmcp` belongs to the window (session), and a reconnect starts it empty.
- JSON that does not parse goes to `%gmcp_errors.package.subpackage.message` as raw text.

### GMCP triggers

- A trigger of type GMCP (Package Editor type "GMCP", parameter 201 which can be ignored; XML `type="GMCP"`). Its
  pattern is tested against the `Package.SubPackage.Message` name with the usual pattern rules, so `char*` or an
  unanchored `objects` also match longer names. "Case Sensitive" is off by default.
- Inside the trigger: `%gmcp.module` (the main package), `%gmcp.package` ("actually the subpackage"),
  `%gmcp.message`, `%gmcp.data` (the data, shown after the merge in the 2015 dumps) and `%gmcp.olddata` (the previous
  data), plus `%0`, the raw JSON. For `room.info` the module is `room`, the package is empty and the message is `info`.
  No `%1` is documented; pattern captures would be it.
- **Phases** (3.26). "Trigger on Prompt" fires before cMUD does anything with the message, for example before the
  mapper sees Room.Info. "Trigger on Newline" fires after, when the mapper has already moved or created the room, so
  the trigger can set the new room's properties with the %room functions.
- cMUD has **no GMCP events** and no documented Lua access to GMCP. The predefined events are OnConnect (window, host,
  reconnect flag), OnDisconnect, OnExit, OnLoad, OnRoomEnter, OnWalkEnd, OnRoomWalk, OnRoomCreate, OnTickWarning and
  OnTick.

### #SENDGMCP

`#SENDGMCP Module.Message Data` sends a string list as a JSON array and a database variable as a JSON object:
`#SENDGMCP Char.Skills.Get {group=elemancy|name=firelash}`, `#SENDGMCP "core.supports.set" {core 1|char 1}`,
`#SENDGMCP Char.Items.Inv` (no data). `#SENDSB 201 text` sends raw bytes.

### The mapper

- The mapper uses Room.Info's `Name`, `Exits`, `Desc` and `Num` and nothing else (3.26: Desc rather than Brief; 3.27
  removed the use of `details`). It supports Room.WrongDir (3.26).
- A room whose vnum came from the server has the RealNum flag (`%roomload` bit 4). "Use vNum to match rooms" locates the
  player by it, and Map mode updates the vnums of old maps as you walk.
- Room.Info is ignored while the mapper or the location is off (3.34).

## 3. MUD-specific extensions (not special-cased by azMUD)

### Aardwolf

- Lowercase names throughout (`char.vitals`, `room.info`, `comm.channel`); it accepts either case.
- The number in `Core.Supports.Set` is an on/off flag (0 or 1), not a version. Its modules are `char`, `comm`, `room`,
  `group` and the pseudo-modules `debug`, `debug.json` and `debug.packets`. Unknown names produce "unsupported keyword"
  debug errors and are otherwise harmless.
- `char.base`, `char.vitals {hp, mana, moves}`, `char.stats`, `char.maxstats {maxhp, maxmana, maxmoves, ...}`,
  `char.status {level, tnl, hunger, thirst, align, state, pos, enemy, enemypct}` (state 3 = active, 8 = fighting...),
  `char.worth`.
- `comm.channel {chan, msg, player}`, `comm.tick {}`, `comm.quest {action, ...}`, `comm.repop {zone}`.
- `room.info` as above, `group {...}` (only when enabled with `group on` or `Group 1`).
- Plain-text "commands" over GMCP (not JSON messages): `request room`, `request char`, `request quest`, `request area`,
  `request sectors`, `request group`, `group on|off`, `rawcolor on|off`, `gmcpchannels on|off`, `config <option>
  [on|off]`, `debug ...`.
- It does not resend room.info when a link-dead character reconnects; `request room` asks for it.
- The old telnet option 102 ("tags") is deprecated.

### IRE (Achaea, Aetolia, Imperian, Lusternia, Starmourn)

- Capitalised names; `Char.Vitals` values are strings and include `string` and `charstats`.
- `Comm.Channel.*`, `Char.Login {name, password}`, `Char.Afflictions`, `Char.Defences`, `Redirect.Window "map"`,
  and the `IRE.*` packages: `IRE.Composer.Edit {title, text}` / `IRE.Composer.SetBuffer`, `IRE.Display`, `IRE.Misc`,
  `IRE.Rift`, `IRE.Sound`, `IRE.Target`, `IRE.Tasks`, `IRE.Time`.
- `Room.Info` uses `area`, `environment`, `coords` (a string) and `details` (an array).

## 4. azMUD's implementation

| Topic | azMUD | Where |
|---|---|---|
| Negotiation | Accepts `WILL GMCP` unless the profile turns GMCP off (`azmud.gmcp.enabled=0`, then `DONT`). `WONT` disables it. | `TelnetSession`, `ClientSession.TelnetOptionsFor` |
| Core.Hello | `{"client":"azMUD","version":"<assembly version>"}` (lowercase keys, strings; the version comes from `Directory.Build.props`). TTYPE still reports `AZMUD` in upper case, as MTTS expects. | `TelnetSessionOptions.DefaultClientVersion`, `TelnetSession.GmcpHelloJson` |
| Core.Supports.Set | Sent after Core.Hello. The list is `GmcpModules.Standard`: `Char 1`, `Char.Items 1`, `Char.Skills 1`, `Comm 1`, `Comm.Channel 1`, `Room 1`, `Group 1`, `Client.Media 1`, with the profile's additions (`azmud.gmcp.modules.add`, which can also change a version) and removals (`azmud.gmcp.modules.remove`). No `IRE.*`: add `IRE.Composer 1` for cMUD's full default. | `GmcpModules`, `GmcpSettings` |
| Handshake override | As cMUD: a GMCP trigger with "Trigger on Prompt" whose pattern matches `Core.Hello` fires instead of the default handshake. Other `core.hello` triggers fire right after the handshake. | `ClientSession.OverrideGmcpHandshake`, `OnGmcpHandshakeSent` |
| Supports at runtime | `#SENDGMCP Core.Supports.Add {IRE.Rift 1}` (a single name is sent as a one-element array), `#SENDGMCP Core.Supports.Remove {Group}`, Lua `azmud.gmcp.add(...)`, `azmud.gmcp.remove(...)`, `azmud.gmcp.supports()`. The session tracks every Set/Add/Remove sent (`ClientSession.GmcpSupports`). | `ClientSession.SendGmcp`, `TelnetSession.TrackGmcpSupports` |
| Core.Ping | With `azmud.gmcp.ping=<seconds>` the client pings on a timer after the handshake and sends the average of the last ten round trips in the next ping. `ClientSession.GmcpPingMs` is the last one. A Core.Ping from the server is not answered: the server answers client pings, so replying could loop. Off by default. | `ClientSession.Gmcp.cs` |
| Core.Goodbye | The reason is shown as a local line. | |
| Case | Package names and data keys match case-insensitively everywhere (store, `%gmcp`, Lua `gmcp`, trigger patterns without Case Sensitive, event names, the Room.Info mapping). Names keep the casing the server used first, for display. | `GmcpNames`, `GmcpStore` |
| Data | One tree per connection, cleared on connect. Each message is merged into the stored package as cMUD 3.23a does: the keys sent replace the stored ones, other keys stay; a non-object replaces the value. `azmud.gmcp.merge=0` replaces instead (Mudlet's behaviour). Invalid JSON goes to `%gmcp_errors` and leaves the data alone. | `GmcpStore` |
| %gmcp | `%gmcp.Char.Vitals.hp`, case-insensitive, a missing key is empty; walkable with `#forall`/`%i.key`. Only the packages on the literal key path are decoded. There is no `@gmcp` variable (cMUD had none either). | `PredefinedVariables.Gmcp`, `Evaluator` |
| GMCP triggers | `#TRIGGER {^Room\.Info$} {...} "" {gmcp|regex}` (add `prompt|nocr` for "Trigger on Prompt"). `%gmcp.module`, `.package`, `.message`, `.data` (after the merge), `.olddata`, `%0` = raw JSON. | `TriggerProcessor.ProcessGmcp`, `GmcpTriggerPhase` |
| Order for one message | store; "Trigger on Prompt" GMCP triggers; the client's own handling (standard packages, then `GmcpReceived`, which the mapper uses); the `onGMCP` and `gmcp.<Package>` events; the other GMCP triggers. | `ClientSession.OnGmcp` |
| Events | `onGMCP` (package, json) and `gmcp.<Package>` (package, json). These are azMUD extensions (cMUD has none; the second is Mudlet-style). | |
| Lua | The `gmcp` table mirrors the merged data; package tables find keys in any case (`gmcp.char.vitals` and `gmcp.Char.Vitals`). `azmud.ongmcp("Char", fn)` for a package and its sub-packages, `azmud.gmcp.get("room.info")`, `azmud.sendgmcp(package, data)`. cMUD's own Lua had no GMCP access. | `LuaScriptEngine.Services.cs`, `Prelude/05_azmud.lua` |
| Mapper | `GmcpRoomMapping`: the message (`Room.Info`) and, per field, the paths tried in order. Defaults: `num|vnum|id`, `name`, `area|zone`, `environment|terrain`, `desc|description`, `exits`, no flags, `coord.x|coords.x|coords#1`, `coord.y|coords.y|coords#2` (`#n` = the n-th comma-separated part of a string). This reads both the IRE and the Aardwolf shape. A negative room number (Aardwolf's -1 for a room that cannot be mapped) counts as none, and `maxnum` sets an upper limit. A profile changes it with `azmud.gmcp.room.*` options. `Room.WrongDir` cancels the pending move like a failure message. | `src/AzMud.Mapper/Tracking/GmcpRoomMapping.cs`, `MapService.OnGmcp`, `SessionMapper.OnGmcp` |
| Client.Media | `Default`, `Load` and `Play` become the session's `MediaRequested`, which the App's sound system already plays and downloads (the URL is the base, the name the relative path). `type: music` uses the music channel; `volume`, `loops`, `priority` and `continue` map to MSP's V, L, P and C. `Stop` stops the channel its `type` names, or both. Fades, start/finish, `key`, `tag` and `caption` are ignored, and video is not played. `azmud.gmcp.media=0` turns it off. | `GmcpMedia` |
| Comm.Channel.Text | Opt-in: `azmud.gmcp.channels.window=<window>` shows the `text` (ANSI and the profile's colour codes decoded) in a named window; `{channel}` in the name gives one window per channel. | `ClientSession.RouteChannelText` |
| Char.Vitals gauges | Opt-in: `azmud.gmcp.vitals.gauges=1` shows a gauge for every `x`/`maxx` pair of `Char.Vitals` (IRE's `hp`/`maxhp`, `mp`/`maxmp`...); `azmud.gmcp.vitals.package` picks another package. `azmud.gmcp.gauges` binds gauges to any paths, one per line: `HP = char.vitals.hp / char.maxstats.maxhp`. Gauge settings (#GAUGE) can also use `%gmcp` expressions. | `GmcpSettings`, `GmcpGaugeBinding` |
| Inspector | Window › Script Debugger, GMCP tab: the packages with their message counts and last time (invalid JSON in red), the selected one's merged data, what Core.Supports told the server, the ping. | `DebuggerViewModel`, `DebuggerWindow` |

### Profile options

All live in `Profile.Options` and are written only when they differ from the default. They are on the Preferences
window's Protocols › GMCP page and, for the room data, Map Preferences › Configuration › Room data (per session; GMCP on
or off also has an All sessions default), and `%pref` sets them under the ids shown there (`%pref(GmcpMerge, 0)`).

| Key | Default | Meaning |
|---|---|---|
| `azmud.gmcp.enabled` | `1` | `0` refuses GMCP for this profile. |
| `azmud.gmcp.modules.add` | | Packages to announce, one per line (`IRE.Composer 1`). |
| `azmud.gmcp.modules.remove` | | Standard packages not to announce (`Group`). |
| `azmud.gmcp.merge` | `1` | `0` replaces each package's data instead of merging. |
| `azmud.gmcp.channels.window` | | Window for Comm.Channel.Text (`{channel}` allowed). |
| `azmud.gmcp.vitals.gauges` | `0` | Gauges for the vitals package. |
| `azmud.gmcp.vitals.package` | `Char.Vitals` | The package those gauges read. |
| `azmud.gmcp.gauges` | | Gauge bindings, `Caption = value.path / max.path` per line. |
| `azmud.gmcp.media` | `1` | Play Client.Media. |
| `azmud.gmcp.ping` | `0` | Core.Ping interval in seconds. |
| `azmud.gmcp.room.package` | `Room.Info` | The message with room data. |
| `azmud.gmcp.room.maxnum` | | Room numbers above this are not rooms (IRE: `0x70000000`). Negative numbers (Aardwolf's -1) never are. |
| `azmud.gmcp.room.num`, `.name`, `.zone`, `.terrain`, `.desc`, `.exits`, `.flags`, `.x`, `.y` | see above | Paths for each field, separated by `|`. |

## 5. Gap analysis

Before this work (HEAD 3bfe55c), checked in the code:

| Area | State before | Now |
|---|---|---|
| Core.Hello | Sent `{"client":"AZMUD","version":"0.1"}`: a hard-coded version. | The build's version, `azMUD`. |
| Core.Supports.Set | A fixed list in `TelnetSessionOptions`, the same for every profile. | Standard default plus per-profile additions and removals. |
| Supports at runtime | #SENDGMCP could send Add/Remove, but a single name went out as a JSON string, and nothing tracked what the server had been told. | Normalised to arrays and tracked; Lua API. |
| Handshake override | Missing: the client always sent its own handshake. | cMUD's "Trigger on Prompt" on core.hello. |
| Merging | Each message replaced the package's data. cMUD merges. | Merged (switchable). |
| Case | The data dictionary was case-insensitive, but the Lua table was not (`gmcp.Char` missed Aardwolf's `char`), and the key of a package stayed whatever came first without a tree. | Case-insensitive in the store, zScript, Lua and the mapper. |
| %gmcp trigger variables | Missing: no `%gmcp.module/.package/.message/.data/.olddata`. | Implemented. |
| Trigger phases | Every GMCP trigger fired after the events and the mapper. "Trigger on Prompt" meant nothing. | cMUD's two phases. |
| `%gmcp` performance | Every read parsed every package's JSON. | Only the packages on the path. |
| Missing keys | `%gmcp.Room.Info` without data returned the text `.Room.Info`. | Empty. |
| `%i.key` | Not a key lookup, so Zugg's `#forall %gmcp...items {#print {%i.id}}` printed the record. | A key lookup, as in cMUD 3.x. |
| Core.Ping, Core.Goodbye | Not handled. | Handled as the standard says. |
| Client.Media | Not handled. | Routed to the sound system. |
| Room.Info | Parsed with hard-coded IRE/Aardwolf names. | Data-driven mapping with standard defaults; profile-configurable. |
| Room.WrongDir | Ignored. | Cancels the pending move. |
| Unmappable rooms | Aardwolf's `num: -1` was a vnum -1, so all such rooms matched each other. | Negative numbers are no vnum; `maxnum` for IRE's mazes. |
| Channel window, vitals gauges | None. | Generic opt-in hooks. |
| Inspector | None. | Debugger GMCP tab. |
| MUD-specific code | Already removed in 3bfe55c (the Aardwolf room request); leftover mentions in the App README, `MapperDialogs.cs` and `RobustnessTests` removed. | None. |

### Remaining gaps

- cMUD's "Trigger on Prompt" triggers could change `%gmcp.room.info.name` before the mapper used it. `%gmcp` is
  read-only in azMUD.
- Client.Media: `key`, `tag`, `priority` on Stop, fades, start/finish and captions are not implemented; video is not
  played. Stop with a `name` stops the whole channel.
- Char.Login (IRE and the Mudlet draft) is not implemented: the client never sends credentials over GMCP.
- External.Discord, Client.GUI and Client.Map are stored and scriptable but have no built-in behaviour. They are not in
  the default Core.Supports list.
- Mudlet raises `gmcp.Char` as well as `gmcp.Char.Vitals`; azMUD raises only the full name (plus `onGMCP`).

## 6. Doing the MUD-specific parts yourself

azMUD sends nothing a particular MUD needs beyond the standard. These go in your own triggers and events.

**Aardwolf: ask for the room after a reconnect.** Aardwolf does not resend `room.info` when a link-dead character
reconnects. Ask once the character's data starts to arrive. `onConnect` is too early: GMCP is not negotiated yet (a
#SENDGMCP then is dropped) and the character is not logged in.

```
#EVENT onConnect {#VAR roomAsked 0}
#TRIGGER {^char\.} {#IF (!@roomAsked and %gmcp.room.info.num = "") {#VAR roomAsked 1;#SENDGMCP {request room}}} "" {gmcp|regex}
```

`GmcpIntegrationTests.The_documented_aardwolf_room_request_recipe_works_as_a_user_trigger` runs this against the
loopback MUD.

**Aardwolf: the debug pseudo-module, the group monitor.** Add them to the announced list (profile option
`azmud.gmcp.modules.add` = `debug 1`), or at runtime after the handshake:

```
#TRIGGER {core.hello} {#SENDGMCP Core.Supports.Add {debug 1}} "" {gmcp}
#SENDGMCP {group on}
```

**Aardwolf: vitals gauges.** Aardwolf's maxima are in another package, so bind them:
`azmud.gmcp.gauges` = `HP = char.vitals.hp / char.maxstats.maxhp`, `Mana = char.vitals.mana / char.maxstats.maxmana`,
`Moves = char.vitals.moves / char.maxstats.maxmoves`. Or with #GAUGE and `%gmcp` expressions.

**Aardwolf: channels to a window.** `comm.channel` is not the standard `Comm.Channel.Text`, so use a trigger:

```
#TRIGGER {^comm\.channel$} {#WINDOW Chat %gmcp.comm.channel.msg} "" {gmcp|regex}
```

**IRE: the composer, rifts, a full cMUD default list.** `azmud.gmcp.modules.add` = `IRE.Composer 1`, `IRE.Rift 1`;
then handle `IRE.Composer.Edit` with a GMCP trigger and answer with `#SENDGMCP IRE.Composer.SetBuffer "text"`.

**A MUD with its own room message.** Point the mapper at it with the `azmud.gmcp.room.*` options, for example
`azmud.gmcp.room.package` = `Char.Room`, `azmud.gmcp.room.name` = `title|brief`, `azmud.gmcp.room.zone` = `region.name`.

**A different handshake.** A "Trigger on Prompt" GMCP trigger on `core.hello` replaces azMUD's:

```
#TRIGGER {^core\.hello$} {$r = "";#ADDKEY $r client "azMUD";#ADDKEY $r version "1.0";#SENDGMCP core.hello $r;#SENDGMCP core.supports.set {char 1|room 1|comm 1}} "" {gmcp|regex|prompt|nocr}
```

**Reading the raw JSON.** `%0` in a GMCP trigger is the message as received, before merging: `$v = %json(%0)`.
