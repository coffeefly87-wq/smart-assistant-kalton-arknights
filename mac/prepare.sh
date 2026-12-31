#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p outputs/mac-build
if [[ -n "${KALTON_CACHE:-}" ]]; then
  python3 mac/resources.py outputs/mac-build --local "$KALTON_CACHE"
else
  package="${KALTON_ZIP:-outputs/mac-build/Kalton-Windows-x64.zip}"
  if [[ ! -f "$package" ]]; then
    curl -fLsS --proto '=https' --proto-redir '=https' --retry 3 \
      https://github.com/coffeefly87-wq/smart-assistant-kalton-arknights/releases/download/v1.0.0/Kalton-Windows-x64.zip \
      -o "$package.tmp"
    mv "$package.tmp" "$package"
  fi
  python3 mac/resources.py outputs/mac-build --archive "$package"
fi
cd outputs/mac-build
mkdir -p Kalton.iconset
for n in 16 32 128 256 512; do
  sips -z "$n" "$n" AppIcon.png --out "Kalton.iconset/icon_${n}x${n}.png" >/dev/null
  sips -z "$((n*2))" "$((n*2))" AppIcon.png --out "Kalton.iconset/icon_${n}x${n}@2x.png" >/dev/null
done
iconutil -c icns Kalton.iconset -o Kalton.icns
