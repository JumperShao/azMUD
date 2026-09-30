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

## Building and packaging

The version is set once, as `<Version>` in [`Directory.Build.props`](Directory.Build.props). It ends up in the
assemblies, the About box (`0.1.0 (1a2b3c4)`: the version and the commit), the macOS `Info.plist`, the Windows file
version and the package names. Any build can override it with `-p:Version=1.2.3`, and CI does this for release tags
(`v1.2.3` → `1.2.3`).

The packages are self-contained: users don't need .NET. Everything goes to the git-ignored `artifacts/` folder.

| Script | Produces | Runs on |
|---|---|---|
| `build/package-macos.sh` | `aMUD.app` and `aMUD-<v>-macos-universal.dmg` (Apple Silicon + Intel); `--per-arch` builds `-arm64.dmg` and `-x64.dmg` instead, `--zip` adds a zip | macOS (needs `codesign`, `lipo`, `hdiutil`) |
| `pwsh build/package-windows.ps1` | `aMUD-<v>-win-x64.zip`, `aMUD-<v>-win-arm64.zip` (a folder with `aMUD.exe`) | Windows, or PowerShell 7 on macOS/Linux |
| `build/package-linux.sh` | `aMUD-<v>-linux-x64.tar.gz`, `aMUD-<v>-linux-arm64.tar.gz` (`app/amud`, `amud.desktop`, icons and `install.sh`); `--appimage` also builds an AppImage when `appimagetool` is installed | Linux or macOS |

Every script takes `--version`/`-Version` and `--no-r2r`/`-NoReadyToRun`. Each checks that the Lua, Skia, HarfBuzz,
SQLite and .NET runtime native libraries are in the output for the right architecture. The macOS script also takes
`--smoke-test [seconds]`. It starts the finished app with `--loopback` (both slices of a universal app; the Intel
one under Rosetta) and checks three things: the app stays up, `liblua54`, `libSkiaSharp`, `libHarfBuzzSharp`,
`libAvaloniaNative` and `libcoreclr` are loaded from inside the bundle, and stderr has no exceptions.

Sizes for 0.1.0 (with ReadyToRun):

| Package | Download | Installed |
|---|---|---|
| macOS universal `.dmg` | 118 MB | 271 MB |
| macOS arm64 / x64 `.dmg` | 57 / 63 MB | 139 / 132 MB |
| Windows x64 / arm64 `.zip` | 57 / 54 MB | 132 / 145 MB |
| Linux x64 / arm64 `.tar.gz` | 56 / 52 MB | 129 / 139 MB |

**The macOS universal app.** `lipo` only merges Mach-O binaries. A self-contained .NET app also has managed files
that are specific to one architecture: `System.Private.CoreLib.dll` and every ReadyToRun-compiled assembly. So
`aMUD.app` holds one complete app per architecture, in `Contents/MacOS/arm64/` and `Contents/MacOS/x64/`. The bundle's
executable `Contents/MacOS/aMUD` is a lipo'd .NET app host. Its arm64 slice starts `arm64/AMud.App.dll` and its x86_64
slice starts `x64/AMud.App.dll`, so macOS picks the architecture and the bundle identity (menu, Dock icon) stays
aMUD's. This doubles the size, so `--per-arch` is there for smaller downloads. `Info.plist` comes from
[`build/macos/Info.plist`](build/macos/Info.plist): bundle id `com.amud.client`, category role-playing games,
`NSHighResolutionCapable`, and `LSMinimumSystemVersion` 15.0, because KeraLua 1.4.9's `liblua54.dylib` needs
macOS 15 (see [`src/AMud.Lua/README.md`](src/AMud.Lua/README.md)).

**Icon.** [`build/icon/make-icon.py`](build/icon/make-icon.py) draws the placeholder icon with the Python standard
library. It writes `png/` (the Linux sizes and the 1024 px master) and `aMUD.ico` (embedded in `aMUD.exe` via
`ApplicationIcon`), plus an iconset that `iconutil -c icns` turns into `aMUD.icns`. The generated files are checked
in. To change the icon, edit the script and run it again.

### Signing and notarization (macOS)

By default the app is signed ad hoc (`codesign -s -`). That is enough to run it on the Mac that built it. A copy
downloaded from the internet is quarantined, and Gatekeeper refuses to open it. For testing, you can clear the
quarantine with `xattr -dr com.apple.quarantine /Applications/aMUD.app`. A public release needs a Developer ID
signature and notarization. These steps have not been run yet:

1. Join the Apple Developer Program. Create a **Developer ID Application** certificate and install it in the login
   keychain. In CI, import the `.p12` into a temporary keychain.
2. Sign with the hardened runtime:
   `build/package-macos.sh --sign "Developer ID Application: <Name> (<TEAMID>)"`. This signs every nested Mach-O file
   (dylibs, `createdump`, the app hosts) first, with `--options runtime --timestamp` and
   [`build/macos/aMUD.entitlements`](build/macos/aMUD.entitlements) (JIT, unsigned executable memory, library
   validation off). It then signs the bundle and the `.dmg`.
3. Store the notary credentials once, with an app-specific password or an App Store Connect API key:
   `xcrun notarytool store-credentials amud-notary --apple-id <id> --team-id <TEAMID> --password <app-specific-password>`
4. Submit and wait: `xcrun notarytool submit artifacts/macos/aMUD-<v>-macos-universal.dmg --keychain-profile amud-notary --wait`.
   If it fails, `xcrun notarytool log <submission-id> --keychain-profile amud-notary` lists each file it rejected.
5. Staple the ticket: `xcrun stapler staple artifacts/macos/aMUD-<v>-macos-universal.dmg`. For a zip release, notarize
   the zip, run `stapler staple` on the `.app`, and zip it again.
6. Check: `spctl -a -vvv -t install <dmg>` and `spctl -a -vv /Applications/aMUD.app`.

### ReadyToRun and trimming

Measured on an Apple Silicon Mac (osx-arm64) with `--loopback`. The time runs from launch until the window is on
screen, and is the median of 8 runs:

| Publish option | Size | Startup | Status |
|---|---|---|---|
| JIT only | 115 MB | 2.65 s | works |
| **ReadyToRun (default)** | 138 MB | 1.46 s | works |
| Trimmed | 57 MB | crash | `JsonPreferencesStore.Load` throws "Reflection-based serialization has been disabled" |
| Trimmed + ReadyToRun | 90 MB | crash | same |
| Trimmed + ReadyToRun + `JsonSerializerIsReflectionEnabledByDefault=true` | 90 MB | 1.39 s | the screenshot tour and `--loopback` run, but reflection is unsupported when trimmed |

ReadyToRun is on (`PublishReadyToRun` in `AMud.App.csproj`, publish only). Trimming is off. It saves about 50 MB,
but these places rely on reflection and the trimmer reports them (26 × IL2026, 2 × IL2075):

- reflection-based System.Text.Json in `AppPreferences` (App), `LoopbackMud` (App), `ZFormat`, `RecordDatabase` and
  `#SENDGMCP` (ZScript), and `JsonArray.Add<T>` in the profile migration (Import);
- `PropertyEdit`, which uses `GetType().GetProperty` (Mapper undo).

Avalonia (compiled bindings), CommunityToolkit.Mvvm, the native `.amud.json` profile format (a source-generated
`JsonSerializerContext`) and KeraLua (one static `[MonoPInvokeCallback]` entry point, no delegate marshalling by
reflection) produce no trim warnings. To turn trimming on, move the JSON above to source-generated contexts,
annotate `PropertyEdit` with `[DynamicallyAccessedMembers]`, and check that the trim warnings are gone. Until then,
`build/package-macos.sh --trim` builds an experimental trimmed app.

### Continuous integration

[`.github/workflows/ci.yml`](.github/workflows/ci.yml) builds the solution with warnings as errors and runs all tests
on macOS, Windows and Ubuntu. It uploads the `.trx` results. The Avalonia tests are headless, so Linux needs no
display or xvfb; `libSkiaSharp.so` needs only `libfontconfig1`. Tests that need `references/` skip themselves. For a
`v*` tag, CI also runs the three package scripts with the tag's version and uploads the packages as artifacts.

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
