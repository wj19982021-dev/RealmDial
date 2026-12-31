#!/bin/bash
# Run with bash mac/build.sh from a macOS machine with Xcode Command Line Tools.
set -euo pipefail
cd "$(dirname "$0")/.."
[[ "$(uname -s)" == Darwin ]] || { echo "This build requires macOS." >&2; exit 1; }
test -f assets/cultivation.png
mkdir -p dist
work=$(mktemp -d "${TMPDIR:-/tmp}/realmdial.XXXXXXXX")
trap 'rm -rf -- "$work"' EXIT
app="$work/RealmDial.app"
exe="$app/Contents/MacOS/RealmDial"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp mac/Info.plist "$app/Contents/Info.plist"
cp assets/cultivation.png "$app/Contents/Resources/"
plutil -lint "$app/Contents/Info.plist"
xcrun --sdk macosx clang -arch arm64 -arch x86_64 -mmacosx-version-min=12.0 \
  -O2 -fobjc-arc -fblocks -Wall -Wextra -Wno-unused-parameter \
  -framework Cocoa -framework ApplicationServices -framework ImageIO -framework UniformTypeIdentifiers \
  mac/RealmDial.m -o "$exe"
xcrun lipo "$exe" -verify_arch arm64 x86_64
codesign --force --sign - --timestamp=none "$app"
codesign --verify --strict --verbose=2 "$app"
"$exe" --self-test
archive="$work/RealmDial-macOS-universal.zip"
ditto -c -k --keepParent "$app" "$archive"
ditto -x -k "$archive" "$work/check"
test -x "$work/check/RealmDial.app/Contents/MacOS/RealmDial"
codesign --verify --strict "$work/check/RealmDial.app"
"$work/check/RealmDial.app/Contents/MacOS/RealmDial" --self-test
cp "$archive" dist/
echo "Built dist/RealmDial-macOS-universal.zip"
