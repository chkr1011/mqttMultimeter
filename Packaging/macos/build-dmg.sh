#!/usr/bin/env bash
# Wraps a published macOS build into mqttMultimeter.app and puts it in a .dmg.
# Usage: build-dmg.sh <publish directory> <version> <output.dmg>
# Must run on macOS: it needs sips, iconutil, codesign and hdiutil.
set -euo pipefail

publish_dir=$1
version=$2
output=$3

script_dir=$(cd "$(dirname "$0")" && pwd)
icons_dir="$script_dir/../../Images/Icons"
work_dir=$(mktemp -d)
trap 'rm -rf "$work_dir"' EXIT

image_dir="$work_dir/image"
app="$image_dir/mqttMultimeter.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"

cp -R "$publish_dir/." "$app/Contents/MacOS/"
chmod +x "$app/Contents/MacOS/mqttMultimeter"

plist="$app/Contents/Info.plist"
cp "$script_dir/Info.plist" "$plist"
# Apple allows at most three parts here, so 1.11.0.<run> becomes 1.11.<run>.
short_version=$(echo "$version" | awk -F. '{ print $1 "." $2 "." $4 }')
plutil -replace CFBundleVersion -string "$short_version" "$plist"
plutil -replace CFBundleShortVersionString -string "$short_version" "$plist"

iconset="$work_dir/App.iconset"
mkdir "$iconset"
for size in 16 32 128; do
    sips -z $size $size "$icons_dir/icon_det_256.png" --out "$iconset/icon_${size}x${size}.png" >/dev/null
    sips -z $((size * 2)) $((size * 2)) "$icons_dir/icon_det_256.png" --out "$iconset/icon_${size}x${size}@2x.png" >/dev/null
done
cp "$icons_dir/icon_det_256.png" "$iconset/icon_256x256.png"
iconutil -c icns "$iconset" -o "$app/Contents/Resources/App.icns"

# Ad-hoc signature: Apple Silicon refuses to run unsigned code. It does not replace
# notarization, so Gatekeeper still asks the user to allow the app once.
codesign --force --deep --sign - "$app"
codesign --verify --deep --strict "$app"

ln -s /Applications "$image_dir/Applications"
# The size that hdiutil picks on its own was too small on a GitHub runner ("No space left on
# device"), so set it: the size of the files plus some room for the file system. The unused
# space is compressed away.
image_bytes=$(find "$image_dir" -type f -exec stat -f %z {} + | awk '{ sum += $1 } END { print sum }')
image_mb=$((image_bytes / 1024 / 1024 * 12 / 10 + 20))
hdiutil create -volname "MQTT Multimeter" -srcfolder "$image_dir" -size "${image_mb}m" -format UDZO -ov "$output"
