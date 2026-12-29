# DashX360 for Mac

The Xbox 360 dashboards, Blades and Metro, as a launcher for Apple Silicon Macs: Steam games, Mac apps, and your Xbox
profile, achievements and friends.

**Mac version by [Mohammed Amine Rochdi](https://github.com/aminerochdi1), based on
[DashX360](https://github.com/ZivvoZ/dashx360) for Windows by [ZivvoZ](https://github.com/ZivvoZ).** Inspired by
Microsoft's Xbox 360 dashboards. Unofficial fan project, not affiliated with Microsoft.

| Metro | Blades |
|---|---|
| ![Metro home with the Halo 4 theme](docs/metro-theme.jpg) | ![Media blade](docs/blades-media.jpg) |
| ![Metro social tab](docs/metro-social.jpg) | ![System blade](docs/blades-system.jpg) |
| ![Startup videos](docs/startup-videos.jpg) | ![Achievements](docs/achievements.jpg) |

## What it does

- Two dashboards, Blades (2005) and Metro (2011). Switch under System, Dashboard Style, or with Command D.
- Finds your Steam games and Mac apps, starts them, and comes back when you quit them.
- Real gamertag, picture and Gamerscore, Xbox 360 and Xbox One achievements, friends and who is online. Several users.
- Four startup videos to choose from, original sounds, themes, pins, search.
- Controller, keyboard and mouse.
- Classic YouTube: the 2013 Xbox 360 app, with videos from that era.
- Spotify: a full-screen player for the Spotify app on your Mac, with recent songs, your playlists and genres, and the
  current song on the dashboard.
- GTA V Radio: the 25 stations of GTA V and GTA Online, with a radio wheel, song choice and an automatic DJ.
- Software Update: tells you when there is a newer version, under System.

Not there yet: the Guide.

## Install

You need an Apple Silicon Mac with macOS 14 or later.

### From the disk image

If there is a DMG on the [Releases page](https://github.com/aminerochdi1/dashx360MacOS/releases):

1. Open it and drag DashX360 to Applications.
2. Open DashX360. macOS blocks it the first time, because the app is not signed with a paid Apple developer account.
3. Open System Settings, Privacy & Security, scroll down and press **Open Anyway**
   ([Apple's explanation](https://support.apple.com/en-us/102445)).

### From the source

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (macOS, Arm64).
2. Open Terminal (Command Space, type Terminal, press Return).
3. Go to the folder where you want the project, for example your home folder:

       cd ~

4. Download the project and go into it:

       git clone https://github.com/aminerochdi1/dashx360MacOS.git
       cd dashx360MacOS

   If macOS asks to install the command line developer tools, accept, wait, then run these again.
5. Build it:

       ./build-mac.sh

This puts DashX360 in ~/Applications and opens it. To update later, from the same folder: `git pull`, then
`./build-mac.sh` again.

### Updates

System, Software Update shows your version and the latest one. DashX360 asks GitHub for it when it starts and sends
nothing about you. If there is a new version, Download opens the new disk image: quit DashX360, then drag the new app over
the old one.

### Make a disk image

    ./build-mac.sh --dmg

The DMG is written to `dist/`. Its window, with the arrow to Applications, needs Python 3.10 or later; without it the
script makes a plain DMG. The picture is `packaging/dmg-background.html`.

GitHub can build it too, with [dmg.yml](.github/workflows/dmg.yml):

- To try one: Actions, DMG, Run workflow. The DMG is attached to the run for 14 days.
- To publish a release: set the version in `packaging/Info.plist` and `src/DashX360.App/DashX360.App.csproj`, commit and
  push, then push a tag with the same version. The text comes from `packaging/RELEASE_NOTES.md`:

      git tag v1.2.0
      git push origin v1.2.0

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
| Pin or unpin, in the library | X | X |
| Switch between Blades and Metro | | Command D |
| Full screen | | Command F |
| YouTube player: back, menu, play or pause | B, A, X | Esc, Return, X, or the buttons under the video |
| YouTube player: 10 seconds, volume | Left and right, up and down | Arrows |
| Spotify: play or pause, previous, next | X, LB, RB | X, Page Up, Page Down |
| Spotify: buttons, volume, open the app | Left and right, up and down, Y | Arrows, Y |
| GTA V Radio: wheel | Hold LB, point with the stick, let go; or Y | Y, arrows, Return, or the mouse |
| GTA V Radio: pause, next song, volume | X, RB, up and down | X, Page Down, Arrows |

## Xbox data

Comes from OpenXBL (https://xbl.io), an unofficial service. Each Xbox user is one API key, kept in the macOS Keychain.
To get a key, sign in at xbl.io with the Xbox user's Microsoft account and create a personal API key, then paste it under
Xbox Accounts. Settings and saved data are in ~/Library/Application Support/DashX360.

## Classic YouTube

| Channels | Videos |
|---|---|
| ![Classic YouTube channels](docs/youtube-channels.jpg) | ![Classic YouTube videos of a channel](docs/youtube-videos.jpg) |

Open it with a YouTube tile in Metro, or in the Media blade. It shows only videos from before 22 November 2013. It needs
your own free key:

1. Create a project in the [Google Cloud console](https://console.cloud.google.com/), any name.
2. Enable [YouTube Data API v3](https://console.cloud.google.com/apis/library/youtube.googleapis.com) for it.
3. Create an [API key](https://console.cloud.google.com/apis/credentials) and restrict it to YouTube Data API v3.
4. Paste the key in DashX360. It is kept in the macOS Keychain.

Google allows 100 searches a day for a key, so answers are kept for a day. Videos play in YouTube's own player, with its
ads. Subscriptions and uploads need a Google sign-in, which the app does not have. Watch Later is saved on your Mac only.

## Spotify

| Player | Recent songs |
|---|---|
| ![Spotify player](docs/spotify-player.jpg) | ![Recent Spotify songs](docs/spotify-recent.jpg) |

Open it with the Spotify tile under music in Metro, or in the Media blade. The [Spotify app](https://www.spotify.com/download/mac/)
plays the music and DashX360 controls it, so no key and no change to Spotify is needed. The first time, macOS asks
whether DashX360 may control Spotify: press Allow. If you refused, turn it on in System Settings, Privacy & Security,
Automation. macOS may ask again after an update.

Under music in Metro, or with the clock button on the Spotify page, choose what to play without leaving the dashboard:

- **Recent**: the last 50 songs DashX360 saw playing. Spotify does not share its own history with other apps, so songs
  played while DashX360 was closed are missing.
- **Playlists**: those in your Spotify library, with Spotify 1.3 or later. You can also add any playlist or album with its link
  (in Spotify: Share, Copy link).
- **Genres**: 27 genres, from Spotify's "The Sound of" playlists.

The lists stay on your Mac. X removes a recent song or a playlist you added.

To search, use Spotify itself (Y on the Spotify page opens it). The song at the bottom of the dashboard can be turned off
under System, Now Playing. To give the Spotify app itself an Xbox look, there is the separate project
[XboxBlades](https://github.com/amauryca/Spotify-Xbox-Theme) by amauryca. DashX360 does not need or include it.

## GTA V Radio

| Wheel | Player |
|---|---|
| ![The radio wheel](docs/gta-radio-wheel.jpg) | ![The radio player](docs/gta-radio-player.jpg) |

![GTA V Radio in the apps tab of Metro](docs/gta-radio-tile.jpg)

The pictures show it with the author's own logos and background, which are not part of the download.

Open it with its tile under apps in Metro, or in the Media blade. It plays the stations of GTA V and GTA Online from
YouTube, so you need an internet connection but no key.

- **Wheel**: hold LB, point with the stick and let go. The background slows down while it is open.
- **Player**: the current song, previous, next, pause, a timeline and the list of songs of the station.
- **Radio or Auto DJ** (the first button): plays straight through like in the game, or picks the songs for you from this
  station or from all of them, without repeats.

Good to know:

- The video has to stay visible, that is a rule of YouTube. Leaving the page stops the radio.
- Changing the station takes a moment, and **YouTube may show an ad first**. The app says so, and the station starts right
  after. DashX360 does not skip, hide or silence ads.
- The videos belong to the people who uploaded them and can disappear. Then the radio says so and goes on with the next
  station.

The app draws simple badges and a plain background. To use your own logos and a video behind the wheel, see
`tools/prepare_radio_files.py`.

## Logs

One file per start in `logs/` next to build-mac.sh, or ~/Library/Logs/DashX360 if that folder is not available. API keys
are never logged.

## Startup films

Choose one under System, Startup Video. To add another (needs ffmpeg and Python), then build again:

    tools/add_startup_film.py my-film "My film" video.mp4 --end 10

## Themes

Metro only, under social, Themes. For your own, choose Add your own and put a 1920 x 1080 picture in the folder that
opens.

## Development

    dotnet run --project tests/DashX360.Tests                  # core tests
    dotnet run --project tests/DashX360.Screens -- /tmp/screens  # draws every screen with sample data
    dotnet run --project src/DashX360.Cli -- scan              # library and Xbox commands in Terminal
    tools/prepare_assets.py <dashx360 clone>                   # rebuilds src/DashX360.App/Assets

## Contributing

Pull requests are welcome. [CONTRIBUTING.md](CONTRIBUTING.md) explains how to send one.

## License

The code of the Mac version is under the [MIT license](LICENSE). The Xbox graphics, sounds and videos belong to Microsoft
and are not covered by it. [NOTICE.md](NOTICE.md) has the credits and what applies to what. If you reuse this project,
credit ZivvoZ's [DashX360](https://github.com/ZivvoZ/dashx360) and this version.
