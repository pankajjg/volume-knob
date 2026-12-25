#!/bin/zsh
# Builds Volume Knob on this Mac and puts it in the Applications folder of your home folder.
# Usage: ./install.sh [other folder]
set -euo pipefail
cd "${0:A:h}"
[[ $(uname -m) == arm64 ]] || { echo "Volume Knob needs a Mac with an M-series chip."; exit 1; }
[[ $(sw_vers -productVersion | cut -d. -f1) -ge 26 ]] || { echo "Volume Knob needs macOS 26 or newer."; exit 1; }
xcode-select -p >/dev/null 2>&1 || { echo "First install Apple's Command Line Tools with this command, then try again: xcode-select --install"; exit 1; }

to="${1:-$HOME/Applications}"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
app="$work/Volume Knob.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources" "$to"
cp Sounds/*.wav "$app/Contents/Resources/"
echo "Building..."
swiftc -O -swift-version 5 -target arm64-apple-macos26 -parse-as-library -module-name VolumeKnob Sources/*.swift -o "$app/Contents/MacOS/VolumeKnob"
cat > "$app/Contents/Info.plist" <<'P'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleExecutable</key><string>VolumeKnob</string>
<key>CFBundleIdentifier</key><string>local.volumeknob</string>
<key>CFBundleName</key><string>Volume Knob</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleShortVersionString</key><string>1.0</string>
<key>CFBundleVersion</key><string>1</string>
<key>LSMinimumSystemVersion</key><string>26.0</string>
<key>LSUIElement</key><true/>
</dict></plist>
P
codesign --force --options runtime --sign - "$app"
rm -rf "$to/Volume Knob.app"
mv "$app" "$to/"
echo "Done: $to/Volume Knob.app"
