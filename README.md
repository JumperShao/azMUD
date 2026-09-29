# aMUD

A cross-platform successor to the zMUD and cMUD MUD clients. It runs on macOS first, then Windows and Linux, and
possibly iPad later. The aim is that cMUD users can bring their existing packages, scripts and maps over unchanged:

- **Scripts** – the cMUD scripting language (cScript/zScript) and Lua, including cMUD's `zs` Lua API.
- **Maps** – cMUD `.dbm` map databases open directly and save back in cMUD's own schema.
- **Settings** – cMUD `.pkg` packages, XML and text exports, and session folders import without loss and can be
  exported back to `.pkg`.
- **Protocols** – telnet with MCCP v1/v2, GMCP, MSDP, MSSP, MXP, MSP, NAWS, TTYPE/MTTS, CHARSET, EOR/GA and TLS.

Built with C# / .NET 10 and Avalonia 12.

## Running

```sh
dotnet run --project src/AMud.App                 # sessions list
dotnet run --project src/AMud.App -- --demo       # built-in fake MUD, no network
dotnet run --project src/AMud.App -- --loopback   # in-process MUD with GMCP, a map and the script engines
dotnet test AMud.slnx                             # all tests
```

## Layout

| Project | What it is |
|---|---|
| [`src/AMud.Core`](src/AMud.Core) | Shared contracts: settings model, profile, styled text, script host and map service interfaces |
| [`src/AMud.Client`](src/AMud.Client/README.md) | Session engine: connection, telnet, ANSI, MXP, triggers, alarms, logging |
| [`src/AMud.ZScript`](src/AMud.ZScript/README.md) | cMUD scripting language: parser, interpreter, command processor, trigger patterns |
| [`src/AMud.Lua`](src/AMud.Lua/README.md) | Lua 5.4 engine with cMUD's `zs` API and the native `amud` API |
| [`src/AMud.Mapper`](src/AMud.Mapper/README.md) | Map model, `.dbm` storage, pathfinding, speedwalks, room tracking and automapper |
| `src/AMud.Mapper.UI` | Avalonia map view (described in the Mapper README) |
| [`src/AMud.Import`](src/AMud.Import/README.md) | cMUD package/XML/text import and export, and the native `.amud.json` profile format |
| [`src/AMud.App`](src/AMud.App/README.md) | Desktop UI; attaches the zScript and Lua engines to every session and implements their UI (`IClientUi`) |
| `tests/*` | xUnit tests for each project |

Everything except `AMud.App` and `AMud.Mapper.UI` is UI-free and platform-neutral, so a future iPad front-end can
reuse it. Scripts, the mapper and the UI share one thread, as in cMUD. Network I/O runs in the background.

## Documentation

- [`docs/formats`](docs/formats) – cMUD file formats (`.dbm` maps, `.pkg` packages, session files), worked out
  from real files.
- [`docs/reference`](docs/reference) – cMUD language, commands, functions and mapper behaviour.
- [`docs/status/zscript-coverage.md`](docs/status/zscript-coverage.md) – which cMUD commands and functions are
  implemented.

`references/` is git-ignored. It holds local sample maps and packages and the extracted cMUD help. Integration
tests use these files when they are present and skip otherwise.
