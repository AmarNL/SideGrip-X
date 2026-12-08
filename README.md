# SideGrip-X

> **Guide & Preview:** [amarnl.github.io/guides/sidegrip.html](https://amarnl.github.io/guides/sidegrip.html) · **Hub:** [amarnl.github.io](https://amarnl.github.io/)

A Windows and Linux app that lets you choose what the buttons on an Evoluent VerticalMouse do. It's the same app as [SideGrip](https://github.com/AmarNL/SideGrip) for Mac, with the same pages, functions and settings files.

![The Buttons page](docs/buttons.png)

## A good mouse needs a good app

There was nothing wrong with my mouse. The problem was its app. It was made in 2018 for Intel Macs, and my Mac can't run its driver.

A good mouse shouldn't end up in a drawer because of old software. So the app was rebuilt from scratch, with all six buttons and new functions the old one never had. SideGrip-X brings it to Windows and Linux.

The mouse was always good. Now its app is too.

*Amar Rassam*

## What it does

- Set each of the six buttons to a click, a shortcut, a media key, F1 to F12, an app and more
- Hold one button to give four others a second action
- Set pointer and wheel speed for this mouse only. Other mice and touchpads aren't changed.
- See every button press on the Diagnostics page, and copy a report
- Export settings and import them on another computer, including a Mac running SideGrip

These functions are off until you turn them on:

![The Functions page](docs/functions.png)

- Tap or hold, drag lock, gestures, hold to scroll and slow pointer
- Click lock (hold the left button for a second to keep it held) and auto click (clicks when the pointer stops)
- Run commands and type saved text
- Different buttons for each app
- Smooth, smart (further when rolled quickly), reversed or sideways scrolling, or use the wheel for volume or zoom
- Ignore accidental repeat clicks
- Pause in chosen apps

## What you need

- Windows 10 or 11, or Linux with a desktop (X11 or Wayland), on x64 or ARM64
- An Evoluent VerticalMouse with six buttons (USB product ID 401, 402, 405, 406 or 407: VerticalMouse 4, VerticalMouse 5 and VerticalMouse D). The five-button VerticalMouse C isn't supported.

## Install on Windows

1. Download `SideGrip-X-…-win-x64.zip` (or `win-arm64`) from **Releases** and unzip it.
2. Open `SideGrip-X.exe`. Windows may warn that the app isn't signed: click **More info → Run anyway**.
3. Turn on **Open at login** on the General page.

No driver and no administrator rights are needed.

**Button 6 on Windows:** Windows only reports a mouse's sixth button with the maker's own driver. If button 6 does nothing, set another button to **Secondary Functions**. The Diagnostics page shows whether Windows reports button 6.

## Install on Linux

1. Download `SideGrip-X-…-linux-x64.tar.gz` (or `linux-arm64`) from **Releases**.
2. Unpack it and run the installer. It asks for your password once:

   ```bash
   tar -xzf SideGrip-X-*-linux-x64.tar.gz && ./SideGrip-X/install.sh
   ```

3. Open **SideGrip-X** from your apps and turn on **Open at login** on the General page.

The installer adds a udev rule so the person at the computer can read the Evoluent mouse and make clicks and key presses. Without it, the app shows **Allow…**, which installs the same rule. To type saved text in any keyboard layout, install `xdotool` (X11) or `wtype` (Wayland). Without them, plain US-keyboard text is typed.

On GNOME, the tray icon needs the AppIndicator extension, which Ubuntu includes. Without it, open SideGrip-X from your apps to see the settings.

Different buttons for each app and pausing in chosen apps need to know which app is in front. That works on X11, and for X11 apps on Wayland.

## Uninstall

- **Windows:** turn off **Open at login**, choose **Quit** from the tray icon, then delete the folder. Settings are in `%APPDATA%\SideGrip-X`.
- **Linux:** run `./SideGrip-X/uninstall.sh`. Settings are in `~/.config/sidegrip-x`.

## Build it yourself

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet test tests
```

```bash
packaging/package.sh 3.1.0
```

The first runs the tests. The second puts the four downloads in `releases`.

[HANDOVER.md](HANDOVER.md) explains how the app works, how to release a new version, and what was decided along the way.

## Good to know

- Nothing you do is sent anywhere. Settings stay on your computer.
- Saved text isn't protected, so don't use it for passwords.
- Some games read the mouse directly and still see its normal buttons. Add them under **Pause in chosen apps** if that gets in the way.

## Based on

SideGrip-X follows how Evoluent VerticalMouse Device Controller 1.4.1 worked, like SideGrip for Mac. That software belongs to Evoluent, so it isn't included here.

## Versions

See the [changelog](CHANGELOG.md).

SideGrip-X isn't made or supported by Evoluent. Evoluent and VerticalMouse are names that belong to Evoluent.
