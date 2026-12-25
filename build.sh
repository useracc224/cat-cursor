#!/bin/sh
set -e
cd "$(dirname "$0")"
app="Cat Cursor.app/Contents"
version="${1:-1.0}"
mkdir -p "$app/MacOS" "$app/Resources"
cp black-cat.js faces.js cat.js "$app/Resources/"
cat > "$app/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleIdentifier</key><string>local.cat-cursor</string>
<key>CFBundleName</key><string>Cat Cursor</string>
<key>CFBundleExecutable</key><string>CatCursor</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleShortVersionString</key><string>$version</string>
<key>LSMinimumSystemVersion</key><string>14.0</string>
<key>LSUIElement</key><true/>
</dict></plist>
PLIST
tmp=$(mktemp -d)
for arch in arm64 x86_64; do swiftc -O -swift-version 5 -target $arch-apple-macos14.0 *.swift -o "$tmp/$arch"; done
lipo -create "$tmp/arm64" "$tmp/x86_64" -output "$app/MacOS/CatCursor"
rm -r "$tmp"
codesign --force --sign - --entitlements jit.plist "Cat Cursor.app" # without it cat.js runs about 20 times slower
"$app/MacOS/CatCursor" --selftest
