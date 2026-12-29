#!/bin/bash
# Builds DashX360 for Apple Silicon. Needs the .NET 10 SDK.
#   ./build-mac.sh         installs it in ~/Applications and opens it
#   ./build-mac.sh --dmg   makes a disk image to share, in dist/
set -euo pipefail
cd "$(dirname "$0")"
case "${1:-}" in
  ""|--dmg) ;;
  *) echo "Usage: ./build-mac.sh [--dmg]" >&2; exit 2 ;;
esac

if ! dotnet --list-sdks | grep -q '^10\.'; then
  echo "The .NET 10 SDK is missing. Get it from https://dotnet.microsoft.com/download/dotnet/10.0" >&2
  exit 1
fi

# NuGet's default cache is in ~/.local/share, which is not writable on every Mac.
export NUGET_HTTP_CACHE_PATH="$HOME/Library/Caches/DashX360-build/nuget"
mkdir -p "$NUGET_HTTP_CACHE_PATH"

# The bundle is put together on the Mac's own disk: signing can fail on external drives that are not APFS.
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
app="$work/DashX360.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources" "$HOME/Applications"

dotnet publish src/DashX360.App -c Release -r osx-arm64 --self-contained -p:DebugType=none -o "$app/Contents/MacOS"
cp packaging/Info.plist "$app/Contents/Info.plist"
if [ "${1:-}" != "--dmg" ]; then
  # The app writes its logs next to this script, in logs/. From a disk image it uses ~/Library/Logs/DashX360.
  plutil -insert LSEnvironment -xml "<dict/>" "$app/Contents/Info.plist"
  plutil -insert LSEnvironment.DASHX360_LOG_DIR -string "$PWD/logs" "$app/Contents/Info.plist"
fi
cp packaging/AppIcon.icns "$app/Contents/Resources/AppIcon.icns"
cp LICENSE NOTICE.md src/DashX360.App/Assets/Fonts/OFL.txt "$app/Contents/Resources/"
xattr -cr "$app"
codesign --force --deep --sign - "$app"

if [ "${1:-}" = "--dmg" ]; then
  version="$(plutil -extract CFBundleShortVersionString raw "$app/Contents/Info.plist")"
  image="DashX360MacOS-$version-arm64.dmg"
  python="$(for name in python3 python3.14 python3.13 python3.12 python3.11 python3.10; do
    command -v "$name" >/dev/null && "$name" -c 'import sys; sys.exit(sys.version_info < (3, 10))' && echo "$name" && break
  done || true)"
  if [ -n "$python" ]; then
    # A window with a picture, the app and Applications side by side.
    "$python" -m venv "$work/venv"
    "$work/venv/bin/pip" install --quiet --disable-pip-version-check dmgbuild==1.6.7 ds_store==1.3.4 mac_alias==2.2.4
    "$work/venv/bin/python" -m dmgbuild --detach-retries 15 -s packaging/dmg.py -D app="$app" DashX360 "$work/$image"
  else
    echo "Python 3.10 or later is missing, so the disk image gets no install window."
    mkdir "$work/image"
    ditto "$app" "$work/image/DashX360.app"
    ln -s /Applications "$work/image/Applications"
    hdiutil create -volname DashX360 -srcfolder "$work/image" -format UDZO "$work/$image"
  fi
  mkdir -p dist
  cp -f "$work/$image" "dist/$image"
  echo "Disk image: $PWD/dist/$image"
  exit 0
fi

installed="$HOME/Applications/DashX360.app"
rm -rf "$installed"
ditto "$app" "$installed"
echo "Installed: $installed"
echo "Logs: $PWD/logs"
# Your own pictures for GTA V Radio (tools/prepare_radio_files.py). They stay on this Mac and are never in the disk image.
if [ -d "Local/GTA V Radio" ]; then
  pictures="$HOME/Library/Application Support/DashX360/GTA V Radio"
  mkdir -p "$pictures"
  ditto "Local/GTA V Radio" "$pictures"
  echo "GTA V Radio pictures: $pictures"
fi
open "$installed"
