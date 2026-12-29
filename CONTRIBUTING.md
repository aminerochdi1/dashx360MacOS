# Contributing

Pull requests are welcome: fixes, new pages, themes, controller support, translations.

For something large, open an [issue](https://github.com/aminerochdi1/dashx360MacOS/issues) first so we agree on it.

## Send a change

1. Press **Fork** on https://github.com/aminerochdi1/dashx360MacOS.
2. Clone your fork and make a branch:

       git clone https://github.com/YOUR-NAME/dashx360MacOS.git
       cd dashx360MacOS
       git checkout -b my-change

3. Make the change, then run the checks:

       dotnet run --project tests/DashX360.Tests
       dotnet run --project tests/DashX360.Screens -- /tmp/screens

   The second one draws every screen into /tmp/screens. Look at the ones you changed.
4. Try it on a Mac: `./build-mac.sh`
5. Commit, push and open a pull request:

       git add -A
       git commit -m "What the change does"
       git push -u origin my-change

   Say what you changed and why, and add a screenshot if it is visible.

## Rules

- One subject per pull request.
- The build must have no warnings. Warnings are errors in every project, and GitHub builds, tests and draws every screen for
  each pull request ([tests.yml](.github/workflows/tests.yml)).
- Never commit an API key, a log or other people's gamertags.
- Do not add games, ROMs, paid content or artwork copied from elsewhere. New artwork must be yours or free to use, with
  its source and license added to [NOTICE.md](NOTICE.md).
- Your code is published under the [MIT license](LICENSE). You keep your copyright.
- Changes to the Windows version go to [ZivvoZ/dashx360](https://github.com/ZivvoZ/dashx360).

## Where things are

| Folder | What it does |
|---|---|
| `src/DashX360.Core` | Steam and Mac app scan, launching, settings, Xbox and YouTube data. No interface. |
| `src/DashX360.App/Dashboard*.cs` | What the dashboard does: pages, dialogs, Metro tiles, Classic YouTube |
| `src/DashX360.App/DashboardView*.cs` | How it is drawn |
| `src/DashX360.App/Sdl.cs` | Controllers and sounds |
| `src/DashX360.App/YouTubePlayer.cs` | The web view that plays videos, with `Assets/YouTube/player.html` |
| `src/DashX360.Cli` | The library and Xbox parts as Terminal commands |
| `tests` | Core tests, and the program that draws every screen |
| `tools` | Scripts that prepare artwork and startup videos |
