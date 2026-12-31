#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
xcrun swiftc -swift-version 5 -target "$(uname -m)-apple-macosx13.0" \
  -parse-as-library -import-objc-header mac/Inflate.h \
  mac/{Animator,Follow,Meter,Motion,Overlay,Tests,AnimatorTests,FollowTests,MeterTests}.swift \
  -framework AppKit -framework ServiceManagement -lsqlite3 -lz -o outputs/mac-build/Tests
outputs/mac-build/Tests
