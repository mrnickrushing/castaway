#!/usr/bin/env bash
# Builds the signed Google Play App Bundle (android/lasttide.aab) with Unity in batch mode, so no dialog can stall it
# (the dependency resolver the AdMob plugin runs before each Android build asks to resolve; batch mode takes the
# default). The project must not be open in an Editor: build from a second worktree so the main checkout stays on iOS:
#   git worktree add ../castaway-android feat/android && ../castaway-android/Tools/android-build.sh
# (copying ~/castaway/Library into it first saves the full import: rsync -a --exclude '*.lock' --exclude EditorInstance.json).
# The upload key stays outside the repo: ~/.android-keys/lasttide-upload.{jks,properties} (keystore=, alias=,
# password=; back them up: Play only accepts bundles signed with this key, though Play support can reset a lost one).
# The version code is the commit count, so it grows with every merge; override with ANDROID_VERSION_CODE.
# Set UNITY_LOCK to a lock file to wait for other batch Unity runs on this machine (flock).
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
KEYS="${ANDROID_KEY_PROPERTIES:-$HOME/.android-keys/lasttide-upload.properties}"
[ -r "$KEYS" ] || { echo "missing upload key properties: $KEYS"; exit 1; }
if command -v unity >/dev/null && unity status 2>/dev/null | awk -v r="$ROOT" '$3 == r' | grep -q .; then
  echo "close the Editor that has $ROOT open first (batch mode needs the project to itself)"; exit 1
fi
UNITY="${UNITY:-$HOME/Unity/Hub/Editor/$(sed -n 's/^m_EditorVersion: //p' "$ROOT/ProjectSettings/ProjectVersion.txt")/Editor/Unity}"
prop() { sed -n "s/^$1=//p" "$KEYS" | head -1; }
export ANDROID_KEYSTORE="$(prop keystore)" ANDROID_KEY_ALIAS="$(prop alias)" ANDROID_KEYSTORE_PASSWORD="$(prop password)"
export ANDROID_VERSION_CODE="${ANDROID_VERSION_CODE:-$(git -C "$ROOT" rev-list --count HEAD)}"
LOG="$ROOT/android/build.log"
mkdir -p "$ROOT/android"
rm -f "$ROOT/Temp/UnityLockfile"   # left by a killed Editor; the check above made sure none has the project open
LOCK=()
[ -n "${UNITY_LOCK:-}" ] && LOCK=(flock "$UNITY_LOCK")
start=$(date +%s)
set +e
"${LOCK[@]}" "$UNITY" -batchmode -quit -nographics -projectPath "$ROOT" -buildTarget Android \
  -executeMethod LastTide.EditorTools.BuildScript.BuildAndroid -logFile "$LOG"
code=$?
set -e
unset ANDROID_KEYSTORE_PASSWORD
echo "Unity exited $code after $(( $(date +%s) - start )) s, versionCode $ANDROID_VERSION_CODE"
grep "\[LastTide\] Android build" "$LOG" | tail -1 || true
grep -E "error CS|BUILD FAILED|What went wrong" -A3 "$LOG" | head -20 || true
[ $code -eq 0 ] || { echo "full log: $LOG"; exit $code; }
ls -lh "$ROOT/android/lasttide.aab"
