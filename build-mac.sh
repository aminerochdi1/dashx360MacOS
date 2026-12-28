#!/bin/bash
# Builds DashX360 for Apple Silicon, installs it in ~/Applications and opens it. Needs the .NET 10 SDK.
set -euo pipefail
cd "$(dirname "$0")"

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
# The app writes its logs next to this script, in logs/.
plutil -insert LSEnvironment -xml "<dict/>" "$app/Contents/Info.plist"
plutil -insert LSEnvironment.DASHX360_LOG_DIR -string "$PWD/logs" "$app/Contents/Info.plist"
cp packaging/AppIcon.icns "$app/Contents/Resources/AppIcon.icns"
xattr -cr "$app"
codesign --force --deep --sign - "$app"

installed="$HOME/Applications/DashX360.app"
rm -rf "$installed"
ditto "$app" "$installed"
echo "Installed: $installed"
echo "Logs: $PWD/logs"
open "$installed"
