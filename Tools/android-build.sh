#!/usr/bin/env bash
# Builds the signed Google Play App Bundle (android/lasttide.aab) in a running Editor that has this project open.
# Building switches the Editor's target to Android (a long reimport), so use a second worktree and keep the main
# Editor on iOS:
#   git worktree add ../castaway-android && unity open ../castaway-android --until-ready && ../castaway-android/Tools/android-build.sh
# The upload key stays outside the repo: ~/.android-keys/lasttide-upload.{jks,properties} (keystore=, alias=,
# password=; back them up: Play only accepts bundles signed with this key, though Play support can reset a lost one).
# The version code is the commit count, so it grows with every merge; override with ANDROID_VERSION_CODE.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
KEYS="${ANDROID_KEY_PROPERTIES:-$HOME/.android-keys/lasttide-upload.properties}"
[ -r "$KEYS" ] || { echo "missing upload key properties: $KEYS"; exit 1; }
CODE="${ANDROID_VERSION_CODE:-$(git -C "$ROOT" rev-list --count HEAD)}"
LOG=~/.config/unity3d/Editor.log
# With a second Unity project open, Editor.log belongs to whichever Editor started last; read the log of the
# Editor that has this project open instead (its stdout).
PID=$(unity status 2>/dev/null | awk -v r="$ROOT" '$3 == r { print $5 }' | head -1)
[ -n "$PID" ] || { echo "no Editor has $ROOT open (unity open $ROOT --until-ready)"; exit 1; }
[ -r "/proc/$PID/fd/1" ] && LOG="/proc/$PID/fd/1"
unity command --project-path "$ROOT" editor.playmode stop >/dev/null 2>&1 || true
unity status --until-ready >/dev/null
# Synchronous: a delayCall would wait for an Editor tick that an unfocused Editor may never get.
unity command --project-path "$ROOT" script eval --timeout 5400 --code \
  "LastTide.EditorTools.BuildScript.BuildAndroid(\"$KEYS\", $CODE); return 0;" >/dev/null
grep "\[LastTide\] Android build" "$LOG" | tail -1
! tail -50 "$LOG" | grep -q "\[LastTide\] Android build failed"
ls -lh "$ROOT/android/lasttide.aab"
