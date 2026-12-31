#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
out="$(mktemp -d outputs/mac-build/profile.XXXXXXXX)"
base=0b95c1e49e5a254aa549941df88524fb664e1955
git archive "$base" mac | tar -xf - -C "$out"
for revision in before after; do
  src=mac
  if [[ "$revision" == before ]]; then src="$out/mac"; fi
  files=("$src"/{Animator,Meter,Motion,PetView}.swift)
  if [[ -f "$src/Overlay.swift" ]]; then files+=("$src/Overlay.swift"); fi
  xcrun swiftc -swift-version 5 -target "$(uname -m)-apple-macosx13.0" -O \
    -parse-as-library -import-objc-header "$src/Inflate.h" "${files[@]}" \
    mac/Benchmark.swift -framework AppKit -lsqlite3 -lz -o "$out/$revision"
  echo "Measuring $revision"
  "$out/$revision" | tee "$out/$revision.txt"
done
awk '/^median / { if (!old) old=$2; else printf "Nap CPU per frame before %.1f us, after %.1f us, change %.1f%%\n",old,$2,($2/old-1)*100 }' \
  "$out/before.txt" "$out/after.txt"
