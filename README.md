# Altar

A Windows launcher for running several Old School RuneScape accounts at once in
[RuneLite](https://runelite.net), without the Jagex Launcher.

## Features

- **Accounts**: store each account's Jagex session values, encrypted on your PC.
- **Launchers**: groups of slots (account + RuneLite profile + optional proxy + optional scale)
  that start one after another with a configurable delay. Launch, stop, close all, relaunch.
- **Quick launch**: a hotbar of one-click buttons for single clients, plus a list of every other
  RuneLite that's running.
- **Proxies**: each slot can go through its own local SOCKS5 relay. Relays are checked before
  every launch, and a slot whose relay is down is blocked rather than launched without it.
- **Windows**: clients open borderless and remember their position and size. Window presets let
  you set a size (and optionally a position) per slot, or apply one to a running client.
- **Ctrl + Alt + drag** moves a client window, Ctrl + Alt + right-drag resizes it, and holding
  Shift as well snaps to other windows and screen edges. Plain Alt + drag is left to RuneLite.
  Resizing shows an outline and resizes the client once you let go (live resizing can crash clients
  using the GPU plugin; it can be turned on in Settings).
- Clients start with RuneLite's Java 2D acceleration off (`--hw-accel=OFF`), which avoids freezes and
  crashes of RuneLite's sidebar and tooltips on some graphics drivers. It can be turned back on in Settings.
- **Crash and freeze detection**: frozen or crashed clients are marked, with a one-click relaunch.
- **Profile copies**: a launcher can give each slot its own copy of a RuneLite profile, kept in a
  separate folder so your RuneLite profile list stays clean.

## Requirements

- Windows 10 or 11
- [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (the .NET 8 SDK to build)
- RuneLite installed in its default location (or point Altar at it under Settings)

## Build and run

```
dotnet build
dotnet test
src\Altar\bin\Debug\net8.0-windows\Altar.exe
```

## Install

```
powershell -ExecutionPolicy Bypass -File tools\publish.ps1
```

This builds a single `Altar.exe` into `%LOCALAPPDATA%\Programs\Altar` and adds a Start menu
shortcut, which you can pin to the taskbar. Run it again to update; your data is kept.

## Your data

Everything is stored in `altar.json` next to `Altar.exe`. Session values are encrypted with
Windows DPAPI for your Windows user, so the file is useless on another account or PC. Altar never
contacts Jagex and never sends your session values anywhere: they are only passed to the RuneLite
processes it starts. Proxy logins live in your relays, not in Altar.

## Disclaimer

Altar is an unofficial, independent project. It is not affiliated with, endorsed by, or supported
by Jagex Ltd. or the RuneLite project. Old School RuneScape and Jagex are trademarks of Jagex Ltd.
Follow Jagex's rules for your accounts; you use Altar at your own risk.

## License

[MIT](LICENSE)
