#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
(cd outputs && shasum -a 256 -c Kalton-macOS-Universal.zip.sha256)
stage="$(mktemp -d "$TMPDIR/kalton-smoke.XXXXXXXX")"
app="$stage/Kalton.app"
binary="$app/Contents/MacOS/Kalton"
ditto -x -k outputs/Kalton-macOS-Universal.zip "$stage"
test -x "$binary"
xcrun lipo -info "$binary"
xcrun lipo "$binary" -verify_arch x86_64 arm64
codesign --verify --deep --strict --all-architectures --verbose "$app"
export CODEX_HOME="$stage/empty"
mkdir -p "$CODEX_HOME" outputs/preview
"$binary" --check "$PWD/outputs/preview"
"$binary" &
pid=$!
sleep 4
kill -0 "$pid"
kill -TERM "$pid"
wait "$pid" || true
echo "PASS: unpacked app launch on $(uname -m)"
