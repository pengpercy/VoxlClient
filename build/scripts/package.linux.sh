#!/usr/bin/env bash

set -e
set -o
set -u
set pipefail

arch=
appimage_arch=
target=
case "$RUNTIME" in
    linux-x64)
        arch=amd64
        appimage_arch=x86_64
        target=x86_64;;
    linux-arm64)
        arch=arm64
        appimage_arch=aarch64
        target=aarch64;;
    *)
        echo "Unknown runtime $RUNTIME"; exit 1;;
esac

host_arch=$(uname -m)
case "$host_arch" in
    x86_64|aarch64) ;;
    *) echo "Unsupported packaging host architecture: $host_arch"; exit 1;;
esac
APPIMAGETOOL_URL="https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-$host_arch.AppImage"

cd build

ICON_SOURCE="../src/VoxlClient/Assets/app_icon.png"
ICON_OUT="resources/_common/icons/VoxlClient.png"
mkdir -p "resources/_common/icons"

if [[ -f "$ICON_SOURCE" ]]; then
    if command -v ffmpeg >/dev/null 2>&1; then
        ffmpeg -y -hide_banner -loglevel error -i "$ICON_SOURCE" -vf "scale=256:256:flags=lanczos" -frames:v 1 "$ICON_OUT"
    else
        cp "$ICON_SOURCE" "$ICON_OUT"
    fi
fi

if [[ ! -f "appimagetool" ]]; then
    curl -fL -o appimagetool "$APPIMAGETOOL_URL"
    chmod +x appimagetool
fi

rm -f VoxlClient/*.dbg
chmod +x VoxlClient/VoxlClient

rm -rf VoxlClient.AppDir
mkdir -p VoxlClient.AppDir/opt
mkdir -p VoxlClient.AppDir/usr/share/metainfo
mkdir -p VoxlClient.AppDir/usr/share/applications

cp -r VoxlClient VoxlClient.AppDir/opt/VoxlClient
desktop-file-install resources/_common/applications/VoxlClient.desktop --dir VoxlClient.AppDir/usr/share/applications \
    --set-icon com.VoxlClient.app --set-key=Exec --set-value=AppRun
mv VoxlClient.AppDir/usr/share/applications/{VoxlClient,com.VoxlClient.app}.desktop
if [[ -f resources/_common/icons/VoxlClient.png ]]; then
    cp resources/_common/icons/VoxlClient.png VoxlClient.AppDir/com.VoxlClient.app.png
fi
ln -rsf VoxlClient.AppDir/opt/VoxlClient/VoxlClient VoxlClient.AppDir/AppRun
ln -rsf VoxlClient.AppDir/usr/share/applications/com.VoxlClient.app.desktop VoxlClient.AppDir
cp resources/appimage/VoxlClient.appdata.xml VoxlClient.AppDir/usr/share/metainfo/com.VoxlClient.app.appdata.xml

chmod -R a+rX VoxlClient.AppDir
ARCH="$appimage_arch" ./appimagetool -v VoxlClient.AppDir "VoxlClient-$VERSION.linux.$appimage_arch.AppImage"

rm -rf resources/deb/opt resources/deb/usr
mkdir -p resources/deb/opt/VoxlClient/
mkdir -p resources/deb/usr/bin
mkdir -p resources/deb/usr/share/applications
mkdir -p resources/deb/usr/share/icons
cp -a VoxlClient/. resources/deb/opt/VoxlClient/
ln -rsf resources/deb/opt/VoxlClient/VoxlClient resources/deb/usr/bin
cp -r resources/_common/applications resources/deb/usr/share
cp -r resources/_common/icons resources/deb/usr/share

installed_size=$(du -sk resources/deb | cut -f1)
sed -i -e "s/^Version:.*/Version: $VERSION/" \
    -e "s/^Architecture:.*/Architecture: $arch/" \
    -e "s/^Installed-Size:.*/Installed-Size: $installed_size/" \
    resources/deb/DEBIAN/control

dpkg-deb -Zxz --root-owner-group --build resources/deb "VoxlClient_$VERSION-1_$arch.deb"

rpmbuild -bb --target="$target" resources/rpm/SPECS/build.spec --define "_topdir $(pwd)/resources/rpm" --define "_version $VERSION"
mv "resources/rpm/RPMS/$target/VoxlClient-$VERSION-1.$target.rpm" ./
