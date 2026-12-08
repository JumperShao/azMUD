# Installing

azMUD is a self-contained download. You do not need to install .NET or anything else first.

Packages are published on the project's GitHub releases page, one set per version (`vX.Y.Z`). Each file name contains the version, for example `azMUD-0.2.6-macos-universal.dmg`.

| System | Download |
|---|---|
| macOS (Apple Silicon and Intel) | `azMUD-<version>-macos-universal.dmg`, or the `.zip` of the same app |
| macOS, smaller download | `azMUD-<version>-macos-arm64.dmg` (Apple Silicon) or `-macos-x64.dmg` (Intel) |
| Windows | `azMUD-<version>-win-x64.zip`, or `-win-arm64.zip` for ARM machines |
| Linux | `azMUD-<version>-linux-x64.tar.gz`, or `-linux-arm64.tar.gz` |

The universal macOS app is about twice the size of a single-architecture one because it holds both. If you know which Mac you have, the smaller download does the same job.

## macOS

azMUD needs macOS 15 or later.

1. Open the `.dmg` and drag **azMUD** to your Applications folder. If you downloaded the `.zip`, unzip it and move `azMUD.app` there.
2. Open azMUD from Applications.

!!! warning "Gatekeeper and unsigned builds"
    The packages are not yet signed with an Apple Developer ID, so macOS treats the app as coming from an unidentified developer and may refuse to open it with a double-click.

    The first time, right-click (or Control-click) **azMUD** and choose **Open**, then confirm. If that is not offered, open **System Settings › Privacy & Security** and choose **Open Anyway** next to the message about azMUD.

    You can also clear the quarantine flag from a terminal:

    ```sh
    xattr -dr com.apple.quarantine /Applications/azMUD.app
    ```

azMUD keeps your saved passwords in the macOS Keychain. By default it reaches the Keychain through Apple's `security` tool, so a new version of azMUD can read the passwords an older one saved without asking you again. See [Passwords](first-session.md#passwords-and-the-keychain).

## Windows

1. Unzip `azMUD-<version>-win-x64.zip` to a folder you want to keep, for example `C:\Programs\azMUD`.
2. Run `azMUD.exe`. You can pin it to the taskbar or make a shortcut.

There is no installer, and nothing is written outside the folder you unzipped to and your settings folder. The Windows build is not code-signed, so SmartScreen may warn you the first time. Choose **More info**, then **Run anyway**.

To remove azMUD, delete the folder. Your settings stay in `%USERPROFILE%\.azMUD` until you delete that too.

## Linux

1. Extract the archive:

    ```sh
    tar xzf azMUD-<version>-linux-x64.tar.gz
    cd azMUD-<version>-linux-x64
    ```

2. Run the installer script:

    ```sh
    ./install.sh
    ```

    As a normal user it installs to `~/.local/opt/azmud`, puts an `azmud` launcher in `~/.local/bin`, and adds a menu entry and icons under `~/.local/share`. Run as root, it installs to `/opt/azmud` with the launcher in `/usr/local/bin`. `--prefix DIR` picks another folder.

3. Start azMUD from your application menu, or run `azmud`. If the command is not found, add `~/.local/bin` to your `PATH`.

To run it without installing, start `app/azmud` from the extracted folder.

To remove it, run `./install.sh --uninstall` from the extracted folder.

## First launch

On the first launch azMUD creates its settings folder and opens the **sessions list**. Create a session there, or try the in-process loopback world. Continue with [Your first session](first-session.md).

If a previous run ended abnormally (a crash, or the process was killed), azMUD says so on the next launch and tells you where the crash log is. See the [FAQ](faq.md#where-are-the-logs-and-crash-reports).

## Where your settings live

On macOS and Windows everything azMUD saves is in one folder:

| System | Folder |
|---|---|
| macOS | `~/.azMUD` |
| Windows | `%USERPROFILE%\.azMUD` |
| Linux | `~/.local/share/azmud` for sessions and packages, `~/.config/azmud` for `azMUD.json` and `layouts/`, `~/.local/state/azmud` for `crash/` |

On Linux azMUD follows the XDG folders (`XDG_DATA_HOME`, `XDG_CONFIG_HOME`, `XDG_STATE_HOME` when they are set). If a `~/.azMUD` folder already exists from an earlier version, azMUD keeps using it, all in one folder.

| Path | What is in it |
|---|---|
| `azMUD.json` | Application preferences |
| `sessions/<session>/` | One folder per session: `session.azmud.json` (the connection and settings), the map, logs, sounds, scripts, layouts and command history |
| `packages/<package>/` | Shared packages that any session can load |
| `layouts/default.json` | The default window layout for sessions that have none of their own |
| `crash/` | Crash and error logs |

Passwords are never in these files. They are in the macOS Keychain, the Windows Credential Manager, or the Secret Service on Linux.

A session folder is self-contained, so you can back it up, copy it or move it to another computer as a unit.

!!! tip "A portable install"
    Set the `AZMUD_HOME` environment variable to keep everything in one folder of your choice, for example on a USB stick.
    You can also pick the folder in the app: **Preferences › Application › Data directory** offers a `data` folder
    inside the application's install folder (the default on a fresh install), your home directory, or a folder you
    choose. An existing `~/.azMUD` (or the XDG folders on Linux) is always kept: upgrades do not move. Switching copies
    your current data into the new folder (files already there are kept) and takes effect the next time you start
    azMUD. The choice is saved in a small `.azmud-data-location` file in your home directory, outside any data folder;
    an `AZMUD_HOME` variable always wins over it.

Versions of azMUD before this layout kept their data in `~/Library/Application Support/azMUD` (`%APPDATA%\azMUD`, `~/.config/azMUD`). The first launch of a newer version copies it across and leaves a `README-MOVED.txt` behind. Your old folder is left alone; delete it yourself once everything works.

## Updating

azMUD does not check for new versions yet. To update:

1. Download the newer package from the releases page.
2. Replace the old app: drag the new `azMUD.app` over the old one on macOS, unzip over (or beside) the old folder on Windows, or run `./install.sh` again on Linux.

Your settings are in your settings folder, not in the app, so an update leaves them alone.
