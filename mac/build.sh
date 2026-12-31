#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ ! -f outputs/mac-build/Kalton.icns || ! -f outputs/mac-build/motion.dat || ! -f outputs/mac-build/stars.dat ]]; then
  bash mac/prepare.sh
fi
stage="$(mktemp -d outputs/mac-build/stage.XXXXXXXX)"
app="$stage/Kalton.app"
contents="$app/Contents"
mkdir -p "$contents"/{Resources,MacOS,Library/LaunchAgents}
plutil -lint mac/*.plist
cp mac/Info.plist "$contents/"
cp mac/*.watch.plist "$contents/Library/LaunchAgents/"
cp outputs/mac-build/{Kalton.icns,motion.dat,stars.dat} LICENSE "$contents/Resources/"
for arch in arm64 x86_64; do
  xcrun swiftc -swift-version 5 -O -parse-as-library -target "$arch-apple-macosx13.0" \
    -import-objc-header mac/Inflate.h mac/{Animator,Follow,Meter,Motion,Overlay,PetView,App}.swift \
    -framework AppKit -framework QuartzCore -framework ServiceManagement -lz -lsqlite3 \
    -o "$stage/Kalton-$arch"
done
xcrun lipo -create "$stage/Kalton-arm64" "$stage/Kalton-x86_64" -output "$contents/MacOS/Kalton"
codesign --force --sign - --timestamp=none "$app"
codesign --verify --strict --deep --all-architectures --verbose "$app"
package=Kalton-macOS-Universal.zip
ditto -c -k --keepParent --norsrc "$app" "$stage/$package"
mv "$stage/$package" "outputs/$package"
(cd outputs && shasum -a 256 "$package" > "$package.sha256")
