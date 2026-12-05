# SideGrip-X handover

SideGrip-X is SideGrip for Mac rebuilt for Windows and Linux in C# with .NET 10 and Avalonia 12. It does the same things and saves the same settings files, so a file exported on one system imports on the others.

## How it works

| Part | Where | What it does |
|---|---|---|
| Actions and keys | `src/Core/Actions.cs`, `Keys.cs` | Every button action. The IDs are SideGrip's and are saved in settings. Keys are stored as Mac key codes, so recordings move between systems. |
| Settings | `src/Core/Config.cs` | The same JSON as SideGrip, including the older 2.0 and 2.1 formats. Damaged files are refused. |
| Button logic | `src/Core/ButtonProcessor.cs` | A line-by-line port of SideGrip's. Decides what each press means, with no system calls. |
| Engine | `src/Core/Engine.cs` | Turns those decisions into clicks, keys, scrolling and speed. The same on both systems. |
| Auto click, smart scrolling | `src/Core/AutoClicker.cs` | When auto click should click, and how much further a quick wheel click scrolls. No system calls. |
| Linux | `src/App/Platform/Linux` | Finds the Evoluent mouse in `/dev/input`, takes it over with `EVIOCGRAB`, and sends what apps should see through a virtual mouse and keyboard made with `/dev/uinput`. Works on X11 and Wayland. The app in front comes from X11. |
| Windows | `src/App/Platform/Windows` | A low-level mouse hook sees all mouse input. Raw input says which device each event came from, so only the Evoluent mouse is changed. Clicks and keys are sent with `SendInput`. |
| Window | `src/App/SettingsWindow.cs` | The five pages, built in code. Styles are in `App.axaml`, copied from KeeForge-X. |
| Tray | `src/App/App.axaml.cs` | The tray menu: Settings, Diagnostics, About, Pause, Quit. Opening the app again shows the window of the copy already running. |

Button numbers count from 0 as the mouse reports them: 0 left, 1 right, 2 middle, 3 and 4 the side buttons, 5 the sixth. `ButtonProcessor.Label` turns them into the numbers printed in Evoluent's diagrams.

Speed levels 0 to 9 multiply movement by `Config.Levels`. Level 5 changes nothing. Change Pointer Speed steps through levels 2, 5 and 8 (`Config.SpeedSteps`). The Mac uses the same level numbers for its own speed setting.

## Things to know

- **Windows button 6:** Windows' own mouse driver reports only five buttons. Evoluent's signed driver is needed for the sixth. The app watches raw input for it in case a driver reports it, and the Buttons and Diagnostics pages say so.
- **Windows hook:** Windows quietly removes a hook that answers too slowly. Every 2 seconds the app checks whether the pointer moved without the hook hearing it, puts the hook back, and counts it under Response on the Diagnostics page. Slow work (opening apps, typing text, commands) runs off the hook thread.
- **Linux access:** reading the mouse and using `/dev/uinput` need a udev rule (`packaging/linux/70-sidegrip-x.rules`). `install.sh` adds it, and so does **Allow…** through `pkexec`.
- **Linux typing:** saved text uses `wtype`, `xdotool` or `ydotool` when present, because they know the keyboard layout. Otherwise plain US-keyboard text is typed through the virtual keyboard.
- **Paused or switched off:** the speed still applies, as on the Mac, where speed is a setting of the mouse itself.
- **Show in the taskbar:** on the Mac this keeps a Dock icon. Here closing the window minimizes it to the taskbar instead.

## Build and test

`env.sh` points at the .NET SDK kept in `~/Documents/KeeForge-X/.dotnet`. Any .NET 10 SDK works.

```bash
. ./env.sh && dotnet test tests
```

```bash
SGX_SHOTS=$PWD/shots dotnet test tests
```

The second keeps screenshots of every page in light and dark.

`SideGrip-X --self-test` checks the real system parts. On Linux it needs `sudo`: it makes a pretend Evoluent mouse and checks the clicks and keys that come out of the virtual devices. On Windows it checks the hook and raw input. GitHub runs both on every push (`.github/workflows/build.yml`).

## Release a new version

1. Raise `Version` in `Directory.Build.props` and the version in `app.manifest`.
2. Add the changes to `CHANGELOG.md` and write `RELEASE-NOTES.md`.
3. Commit, then tag and push: `git tag v3.0.2 && git push origin main v3.0.2`.

GitHub tests on Linux and Windows, builds the four downloads with `packaging/package.sh`, and publishes the release.

## Decisions

- Same stack as KeeForge-X, so both projects share tools and styles.
- One program for both systems. It picks its Windows or Linux part when it starts.
- Mac-only actions have the nearest match: Mission Control is Task View or the Activities overview, Spotlight is Search, Apple Shortcuts became Run commands.
- Actions added in 3.1 that differ by system: Close Window is Alt+F4 here and Quit App (Cmd+Q) on a Mac. Maximize is Win/Super+Up here and Fill Screen on a Mac. Run (id 148) is Win+R or Alt+F2; a Mac has no Run box, so SideGrip turns 148 into Spotlight when it loads the settings.
- No licence file, like SideGrip.
