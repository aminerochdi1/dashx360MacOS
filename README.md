# DashX360 for Mac

Xbox 360 Blades dashboard for Apple Silicon Macs: a launcher for Steam games and Mac apps, with Xbox profile,
achievements and friends.

Port of [DashX360](https://github.com/ZivvoZ/dashx360) by zivvoz, inspired by Microsoft's Xbox 360 dashboards. The
graphics and sounds come from that project and belong to Microsoft; do not redistribute them. Open Sans is under the OFL.

## Install

Needs the .NET 10 SDK and macOS 14 or later.

    ./build-mac.sh

This builds the app, puts it in ~/Applications and opens it.

## Controls

| | Controller | Keyboard |
|---|---|---|
| Move | D-pad, left stick | Arrows |
| Change blade or tab | LB, RB, left, right | Left, Right, Page Up, Page Down |
| Select | A | Return |
| Back | B | Esc |
| Xbox Accounts, paste, remove | X | X |
| Move between Games and Apps | Y | Y |
| Open xbl.io, in the API key window | Y | Command O |
| Full screen | | Command F |

## Xbox data

Comes from OpenXBL (https://xbl.io), an unofficial service. Each Xbox user is one API key, kept in the macOS Keychain.
Settings and saved data are in ~/Library/Application Support/DashX360.

## Logs

One file per start in `logs/` next to build-mac.sh, or ~/Library/Logs/DashX360 if that folder is not available. API keys
are never logged.

## Startup films

Choose one under System, Startup Video. To add another (needs ffmpeg and Python), then build again:

    tools/add_startup_film.py my-film "My film" video.mp4 --end 10

## Development

    dotnet run --project tests/DashX360.Tests                  # core tests
    dotnet run --project tests/DashX360.Screens -- /tmp/screens  # draws every screen with sample data
    dotnet run --project src/DashX360.Cli -- scan              # library and Xbox commands in Terminal
    tools/prepare_assets.py <dashx360 clone>                   # rebuilds src/DashX360.App/Assets
