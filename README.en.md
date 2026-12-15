# Sweeply

**Windows cleanup and optimization in one lightweight app. No ads, no telemetry.**

> Polska wersja: [README.md](README.md)

**VirusTotal:** https://www.virustotal.com/gui/file/939fe46afc739df23cd5a6c5e2847af03398574ca353417b498ef41065da76e3?nocache=1

## Features

- **Disk analysis**: see what takes up space, right-click menu, Recycle Bin or permanent delete, extra confirmation for large deletions
- **Cleaner**: temp files, caches, leftovers
- **Duplicate finder**: sorted by wasted space
- **Startup manager**: live view, one-click toggle
- **Programs**: regular apps plus Steam, Epic and Microsoft Store games, uninstall with forced leftover removal
- **Program updates**: checks installed programs and updates them in one click. When administrator rights are needed, Sweeply asks for them itself and finishes the update
- **Drivers**: list, newer versions lookup (Windows Update, Microsoft catalog, vendors) and updates with a restore point
- **Device batteries**: battery level of mice, keyboards, headsets and gamepads, with estimated remaining time
- **Game mode**, **registry optimizer** (also automatic), **PC health report** and disk management (optimize, chkdsk, TRIM)
- **Self-update**: a new version shows up on the home page, and one click downloads it from GitHub, verifies it and replaces the app. Automatic updates can be enabled in Settings
- **Lower RAM usage**: the app trims its memory after startup and in the background

## Download

Get the ready `.exe` from [Releases](../../releases). No build needed.

Windows SmartScreen may warn about a new unsigned app. Choose "More info", then "Run anyway". The source is public and you can scan the file on VirusTotal. Every release lists the file's SHA-256 in its description.

## Update security

Self-update downloads the file only from GitHub over HTTPS and verifies its SHA-256. Since version 1.4.2 releases are also signed with the publisher's key (file `Sweeply.exe.sig`), and the app rejects a file without a valid signature.

## Build from source

Requires Windows and the .NET 8 SDK.

```bat
build.bat
```

## Privacy

No accounts, no ads, no telemetry. Everything runs locally.

## License

[PolyForm Noncommercial 1.0.0](LICENSE): you may read, run, modify and fork the code for non-commercial use. This is a *source-available* license, not OSI open source.

## Bugs

Use Issues. Include your Windows version and what happened.

Copyright © 2026 Fryzmek
