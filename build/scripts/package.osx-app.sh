#!/usr/bin/env bash

set -e
set -o
set -u
set pipefail

cd build

case "$RUNTIME" in
    osx-arm64) arch=arm64;;
    osx-x64) arch=x86_64;;
    *) echo "Unknown runtime $RUNTIME"; exit 1;;
esac

# Check both slices before packaging, including the one this Mac cannot run.
# NativeAOT embeds the resource manifest names as UTF-8 in the executable.
for resource in Assets.app_icon.png Assets.app_icon_macos.png Styles.Desktop.css Styles.Strings.en.txt Styles.Strings.zh.txt; do
    if ! LC_ALL=C grep -aFq "VoxlClient.$resource" VoxlClient/VoxlClient; then
        echo "Missing embedded resource VoxlClient.$resource in $RUNTIME" >&2
        exit 1
    fi
done

rm -rf VoxlClient.app
mkdir -p VoxlClient.app/Contents/MacOS
mkdir -p VoxlClient.app/Contents/Resources
cp -R VoxlClient/ VoxlClient.app/Contents/MacOS/
rm -rf VoxlClient

if [[ -d VoxlClient.app/Contents/MacOS/resources ]]; then
    cp -R VoxlClient.app/Contents/MacOS/resources/ VoxlClient.app/Contents/Resources/
    rm -rf VoxlClient.app/Contents/MacOS/resources
fi
rm -rf VoxlClient.app/Contents/MacOS/*.dSYM VoxlClient.app/Contents/MacOS/*.dsym VoxlClient.app/Contents/MacOS/*.pdb VoxlClient.app/Contents/MacOS/*.dbg

for lib in VoxlClient.app/Contents/MacOS/*.dylib; do
    if [[ -f "$lib" ]] && [[ "$(lipo -archs "$lib")" == *" "* ]]; then
        lipo -thin "$arch" "$lib" -output "$lib.thin" && mv "$lib.thin" "$lib"
    fi
done

ICON_SOURCE="../src/VoxlClient/Assets/app_icon_macos.png"
if [[ -f "$ICON_SOURCE" ]]; then
    ICONSET_DIR="App.iconset"
    rm -rf "$ICONSET_DIR"
    mkdir -p "$ICONSET_DIR"
    sips -z 16 16     "$ICON_SOURCE" --out "$ICONSET_DIR/icon_16x16.png" >/dev/null
    sips -z 32 32     "$ICON_SOURCE" --out "$ICONSET_DIR/icon_16x16@2x.png" >/dev/null
    sips -z 32 32     "$ICON_SOURCE" --out "$ICONSET_DIR/icon_32x32.png" >/dev/null
    sips -z 64 64     "$ICON_SOURCE" --out "$ICONSET_DIR/icon_32x32@2x.png" >/dev/null
    sips -z 128 128   "$ICON_SOURCE" --out "$ICONSET_DIR/icon_128x128.png" >/dev/null
    sips -z 256 256   "$ICON_SOURCE" --out "$ICONSET_DIR/icon_128x128@2x.png" >/dev/null
    sips -z 256 256   "$ICON_SOURCE" --out "$ICONSET_DIR/icon_256x256.png" >/dev/null
    sips -z 512 512   "$ICON_SOURCE" --out "$ICONSET_DIR/icon_256x256@2x.png" >/dev/null
    sips -z 512 512   "$ICON_SOURCE" --out "$ICONSET_DIR/icon_512x512.png" >/dev/null
    sips -z 1024 1024 "$ICON_SOURCE" --out "$ICONSET_DIR/icon_512x512@2x.png" >/dev/null
    iconutil -c icns "$ICONSET_DIR" -o VoxlClient.app/Contents/Resources/App.icns
    rm -rf "$ICONSET_DIR"
fi

sed "s/VoxlClient_VERSION/$VERSION/g" resources/app/App.plist > VoxlClient.app/Contents/Info.plist
find resources/app -maxdepth 1 -type d -name "*.lproj" -exec cp -R {} VoxlClient.app/Contents/Resources/ \;

sign_args=(--force --sign "${CODESIGN_IDENTITY:--}")
if [[ -n "${CODESIGN_IDENTITY:-}" ]]; then
    sign_args+=(--options runtime --timestamp)
fi
while IFS= read -r file; do
    if [[ "$file" != "VoxlClient.app/Contents/MacOS/VoxlClient" ]] && file -b "$file" | grep -q '^Mach-O'; then
        codesign "${sign_args[@]}" "$file"
    fi
done < <(find VoxlClient.app/Contents -type f | awk '{ print gsub("/", "/"), $0 }' | sort -rn | cut -d' ' -f2-)
codesign "${sign_args[@]}" VoxlClient.app
codesign --verify --deep --strict VoxlClient.app

ditto -c -k --sequesterRsrc --keepParent VoxlClient.app "VoxlClient_$VERSION.$RUNTIME.zip"

DMG_NAME="VoxlClient_$VERSION.$RUNTIME.dmg"
rm -f "$DMG_NAME"
DMG_SOURCE="$(mktemp -d "${TMPDIR:-/tmp}/voxlclient-dmg-source.XXXXXX")"
cleanup() { rm -rf "$DMG_SOURCE"; }
trap cleanup EXIT

cp -R "VoxlClient.app" "$DMG_SOURCE/"
ln -s /Applications "$DMG_SOURCE/Applications"

create_dmg() {
    hdiutil create -volname "VoxlClient" -srcfolder "$DMG_SOURCE" -ov -format ULMO "$DMG_NAME"
}

attempt=1
max_attempts=3
until create_dmg; do
    if [ "$attempt" -ge "$max_attempts" ]; then
        echo "Failed to create DMG after $attempt attempts."
        exit 1
    fi
    sleep 5
    attempt=$((attempt + 1))
done

if [[ -n "${CODESIGN_IDENTITY:-}" ]]; then
    codesign --force --timestamp --sign "$CODESIGN_IDENTITY" "$DMG_NAME"
fi

echo "Done packaging for $RUNTIME. Zip and DMG created."
