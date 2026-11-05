#!/bin/sh
# Installs azMUD from the extracted tarball for the current user (or system-wide with --prefix /opt/azmud as root).
#   ./install.sh                 -> ~/.local/opt/azmud, launcher in ~/.local/bin, menu entry and icons in ~/.local/share
#   ./install.sh --prefix DIR    -> DIR (desktop entry and icons still go to $XDG_DATA_HOME or ~/.local/share,
#                                   or to /usr/local/share when run as root)
#   ./install.sh --uninstall
set -eu

HERE="$(cd "$(dirname "$0")" && pwd)"
if [ "$(id -u)" = 0 ]; then
  PREFIX="/opt/azmud"; BIN="/usr/local/bin"; SHARE="/usr/local/share"
else
  PREFIX="$HOME/.local/opt/azmud"; BIN="$HOME/.local/bin"; SHARE="${XDG_DATA_HOME:-$HOME/.local/share}"
fi
UNINSTALL=0
while [ $# -gt 0 ]; do
  case "$1" in
    --prefix) PREFIX="$2"; shift ;;
    --uninstall) UNINSTALL=1 ;;
    *) echo "usage: $0 [--prefix DIR] [--uninstall]" >&2; exit 2 ;;
  esac
  shift
done

remove() {
  # Only delete a folder that really is an azMUD installation (never a shared prefix such as /usr).
  if [ -f "$PREFIX/AzMud.App.dll" ]; then rm -rf "$PREFIX"; fi
  rm -f "$BIN/azmud" "$SHARE/applications/azmud.desktop"
  for s in 16 24 32 48 64 128 256 512; do rm -f "$SHARE/icons/hicolor/${s}x${s}/apps/azmud.png"; done
}

if [ $UNINSTALL = 1 ]; then remove; echo "azMUD removed."; exit 0; fi

remove
mkdir -p "$PREFIX" "$BIN" "$SHARE/applications"
cp -R "$HERE/app/." "$PREFIX/"
chmod +x "$PREFIX/azmud"
ln -sf "$PREFIX/azmud" "$BIN/azmud"
for s in 16 24 32 48 64 128 256 512; do
  mkdir -p "$SHARE/icons/hicolor/${s}x${s}/apps"
  cp "$HERE/icons/azmud-$s.png" "$SHARE/icons/hicolor/${s}x${s}/apps/azmud.png"
done
sed "s|^Exec=.*|Exec=\"$PREFIX/azmud\" %U|" "$HERE/azmud.desktop" > "$SHARE/applications/azmud.desktop"
command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database "$SHARE/applications" || true
command -v gtk-update-icon-cache >/dev/null 2>&1 && gtk-update-icon-cache -q "$SHARE/icons/hicolor" || true
echo "azMUD installed in $PREFIX (run: azmud)."
