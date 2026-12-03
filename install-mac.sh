#!/bin/bash
# Installs (or updates) ampm2 on macOS with one command, no unzipping, dragging or security prompts:
#
#   curl -fsSL https://raw.githubusercontent.com/AliMehraei/ampm2/main/install-mac.sh | bash
#
# What it does: picks the build for this Mac (Apple Silicon or Intel), downloads it from the latest GitHub release,
# checks it against SHA256SUMS.txt, closes a running ampm2, puts ampm2.app in /Applications (or ~/Applications when
# /Applications is not writable), and opens it. Files downloaded with curl are not quarantined, so the
# "Apple could not verify…" prompt does not appear. Your settings and the Saved list are kept.
#
# Options (after `bash -s --`):
#   --version 1.9.0    install that version instead of the latest
#   --no-open          do not open ampm2 afterwards
#   --uninstall        remove ampm2.app (settings stay in ~/Library/Application Support/ampm2)
#   --uninstall --purge   also remove the settings, the Saved list and the login item
# Example: curl -fsSL https://raw.githubusercontent.com/AliMehraei/ampm2/main/install-mac.sh | bash -s -- --version 1.9.0
set -euo pipefail

REPO="AliMehraei/ampm2"
APP_NAME="ampm2.app"
VERSION=""
OPEN_AFTER=1
UNINSTALL=0
PURGE=0

while [ $# -gt 0 ]; do
  case "$1" in
    --version) VERSION="${2#v}"; shift 2 ;;
    --version=*) VERSION="${1#--version=}"; VERSION="${VERSION#v}"; shift ;;
    --no-open) OPEN_AFTER=0; shift ;;
    --uninstall) UNINSTALL=1; shift ;;
    --purge) PURGE=1; shift ;;
    -h|--help) sed -n '2,19p' "$0" 2>/dev/null || true; exit 0 ;;
    *) echo "Unknown option: $1" >&2; exit 2 ;;
  esac
done

say()  { printf '\033[1;35m==>\033[0m %s\n' "$*"; }
fail() { printf '\033[1;31mError:\033[0m %s\n' "$*" >&2; exit 1; }

[ "$(uname -s)" = "Darwin" ] || fail "this installer is for macOS. On Windows, use ampm2-setup-<version>.exe from https://github.com/$REPO/releases/latest"

find_installed() {
  for d in "/Applications" "$HOME/Applications"; do
    [ -d "$d/$APP_NAME" ] && { echo "$d/$APP_NAME"; return; }
  done
  return 0
}

quit_running() {
  if pgrep -xq ampm2; then
    say "Closing the running ampm2…"
    osascript -e 'tell application id "com.alimehraei.ampm2" to quit' >/dev/null 2>&1 || osascript -e 'quit app "ampm2"' >/dev/null 2>&1 || true
    for _ in $(seq 1 20); do pgrep -xq ampm2 || return 0; sleep 0.5; done
    pkill -x ampm2 2>/dev/null || true
    sleep 1
  fi
}

if [ "$UNINSTALL" = 1 ]; then
  installed="$(find_installed)"
  quit_running
  if [ -n "$installed" ]; then rm -rf "$installed"; say "Removed $installed"; else say "ampm2.app is not installed."; fi
  if [ "$PURGE" = 1 ]; then
    rm -rf "$HOME/Library/Application Support/ampm2"
    rm -f "$HOME"/Library/LaunchAgents/com.alimehraei.ampm2*.plist
    say "Removed the settings, the Saved list and the login item."
  else
    say "Your settings and the Saved list are kept in ~/Library/Application Support/ampm2 (add --purge to remove them)."
  fi
  say "pm2 and your processes are not touched."
  exit 0
fi

# macOS 14 (Sonoma) or newer
major="$(sw_vers -productVersion | cut -d. -f1)"
[ "${major:-0}" -ge 14 ] || fail "ampm2 needs macOS 14 (Sonoma) or newer; this Mac has $(sw_vers -productVersion)."

# Apple Silicon also when this shell runs under Rosetta
arch="x64"
if [ "$(uname -m)" = "arm64" ] || [ "$(sysctl -in sysctl.proc_translated 2>/dev/null || echo 0)" = "1" ]; then arch="arm64"; fi

if [ -z "$VERSION" ]; then
  say "Looking up the latest release…"
  json="$(curl -fsSL -H 'Accept: application/vnd.github+json' "https://api.github.com/repos/$REPO/releases/latest")" \
    || fail "could not reach GitHub. Check the internet connection, or download the zip from https://github.com/$REPO/releases/latest"
  VERSION="$(printf '%s' "$json" | grep -m1 '"tag_name"' | sed -E 's/.*"tag_name"[[:space:]]*:[[:space:]]*"v?([^"]+)".*/\1/')"
  [ -n "$VERSION" ] || fail "could not read the latest version from GitHub."
fi

zip_name="ampm2-$VERSION-macos-$arch.zip"
base="https://github.com/$REPO/releases/download/v$VERSION"
tmp="$(mktemp -d -t ampm2-install)"
trap 'rm -rf "$tmp"' EXIT

say "Downloading ampm2 $VERSION for $([ "$arch" = arm64 ] && echo 'Apple Silicon' || echo 'Intel')…"
curl -fL --progress-bar -o "$tmp/$zip_name" "$base/$zip_name" || fail "download failed: $base/$zip_name"

if curl -fsSL -o "$tmp/SHA256SUMS.txt" "$base/SHA256SUMS.txt"; then
  want="$(tr -d '\r' < "$tmp/SHA256SUMS.txt" | grep -E "[[:space:]]\*?$zip_name\$" | awk '{print tolower($1)}' | head -n1)"
  got="$(shasum -a 256 "$tmp/$zip_name" | awk '{print tolower($1)}')"
  [ -n "$want" ] || fail "$zip_name is not listed in SHA256SUMS.txt."
  [ "$want" = "$got" ] || fail "checksum mismatch for $zip_name (expected $want, got $got). Nothing was installed."
  say "Checksum OK."
else
  fail "could not download SHA256SUMS.txt for v$VERSION, so the download cannot be verified. Nothing was installed."
fi

/usr/bin/ditto -x -k "$tmp/$zip_name" "$tmp/unpacked"
[ -d "$tmp/unpacked/$APP_NAME" ] || fail "the download does not contain $APP_NAME."

installed="$(find_installed)"
if [ -n "$installed" ]; then
  dest_dir="$(dirname "$installed")"
elif [ -w "/Applications" ]; then
  dest_dir="/Applications"
else
  dest_dir="$HOME/Applications"; mkdir -p "$dest_dir"
fi

quit_running
rm -rf "$dest_dir/$APP_NAME"
/usr/bin/ditto "$tmp/unpacked/$APP_NAME" "$dest_dir/$APP_NAME"
# not needed for curl downloads, but harmless: never let a quarantine flag block the first launch
xattr -dr com.apple.quarantine "$dest_dir/$APP_NAME" 2>/dev/null || true

say "Installed ampm2 $VERSION in $dest_dir/$APP_NAME"
if [ "$OPEN_AFTER" = 1 ]; then
  open "$dest_dir/$APP_NAME"
  say "ampm2 is open. It lives in the menu bar (the list icon) and in the Dock."
fi
if ! command -v pm2 >/dev/null 2>&1 && ! zsh -lic 'command -v pm2' >/dev/null 2>&1; then
  say "pm2 is not installed yet. ampm2 offers to install Node.js and pm2 for you."
fi
