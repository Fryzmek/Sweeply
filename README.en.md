<p align="center">
  <a href="https://github.com/Fryzmek/Sweeply/releases/latest"><img src="docs/banner.png" alt="Sweeply, Windows cleanup and diagnostics" width="100%"></a>
</p>

<p align="center"><b>A helper for Windows: it cleans, keeps things tidy and tells you what is worth fixing.</b><br>
quick cleanup · disk map · services · health report · device batteries</p>

<p align="center"><a href="https://sweeply-app.pages.dev"><b>🌐 Website: sweeply-app.pages.dev</b></a></p>

<p align="center">
  <a href="https://github.com/Fryzmek/Sweeply/releases/latest"><img src="https://img.shields.io/github/v/release/Fryzmek/Sweeply?style=flat-square&label=version&color=3b82f6" alt="Version"></a>
  <a href="https://github.com/Fryzmek/Sweeply/releases"><img src="https://img.shields.io/github/downloads/Fryzmek/Sweeply/total?style=flat-square&label=downloads&color=2dd4bf" alt="Downloads"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078d4?style=flat-square" alt="Windows 10 and 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-PolyForm%20Noncommercial-8b5cf6?style=flat-square" alt="License"></a>
  <a href="README.md"><img src="https://img.shields.io/badge/README-Polski-64748b?style=flat-square" alt="Polski"></a>
</p>

<p align="center">
  <a href="docs/SUPPORTED_DEVICES.en.md"><img src="https://img.shields.io/badge/%F0%9F%94%8B%20Supported%20devices-see%20the%20list-2dd4bf?style=for-the-badge" alt="Supported devices"></a>
</p>

<p align="center">
  <img src="docs/screenshots/przeglad.gif" alt="Sweeply overview" width="860">
</p>

> The app interface is available in Polish, English and German (switch in Settings).

## Get started

1. Download `Sweeply.exe` from the [Releases](https://github.com/Fryzmek/Sweeply/releases/latest) page.
2. Run it. The app asks for administrator rights because some tools change system settings.
3. Windows SmartScreen may warn about an unknown publisher because the file has no paid Authenticode certificate. Choose "More info" and "Run anyway". The SHA-256 checksum is in every release description.

Build from source: .NET 8 SDK, then `dotnet publish src/Sweeply.App -c Release -r win-x64`.

## Highlights

### 🗺 Disk map
Chart of the largest folders and files. Click to drill down, "Open in Explorer" jumps straight to the folder. Colors show file types, deletes go to the Recycle Bin. The last scan is remembered, so you see results right after launch, and the **What grew** button compares the two latest scans and points to the folders that grew the most. There is a name search box above the list. Scanning runs in parallel and is noticeably faster.

<p align="center"><img src="docs/screenshots/02-mapa-dysku.png" alt="Disk map" width="820"></p>

### 🛠 System tools and Windows services
RAM and process view, empty folders, large files, broken shortcuts, icon cache, Game profile. **Windows services** only change the startup type (Manual or Disabled), remember the previous value and have an **Undo** button. Critical services are locked.

<p align="center"><img src="docs/screenshots/04-uslugi-windows.png" alt="Windows services" width="820"></p>

### 🩺 PC health report
0–100 score, disks, memory and startup items, plus a **System startup** section showing how programs affect boot time. A trend of recent days sits below the score. The home page has a **Your week** card with recovered space and updates.

<p align="center"><img src="docs/screenshots/05-raport-zdrowia.png" alt="PC health report" width="820"></p>

### 🔋 Device batteries <sub>Plus</sub>
Mice, keyboards, headsets and gamepads. While charging you see a "Charging" label and an estimated time to full, computed from successive readings. Supports SteelSeries, Logitech, Razer, HyperX, Corsair and PlayStation controllers. The Logitech HID++ and Razer entries are new and only tested on synthetic frames.

👉 **[Full list of supported devices](docs/SUPPORTED_DEVICES.en.md)**

<p align="center"><img src="docs/screenshots/06-baterie-urzadzen.png" alt="Device batteries" width="820"></p>

### 🧹 Quick cleanup
One click on the home page or in the tray menu: Sweeply cleans temp files and caches and then shows how much space you got back. Results add up in the **Your week** card. You can also run it without a window, for example from Task Scheduler: `Sweeply.exe --quick-clean` (the result goes to `%LOCALAPPDATA%\Sweeply\quick-clean.log`). When disk space runs low or junk piles up, you get a background notification.

### ✨ And more
Cleanup with preview, a feature search (the Search box), keyboard shortcuts, browser caches without passwords or sessions, startup manager, programs and games, program and driver updates with a restore point, duplicate finder, registry optimizer with a backup, privacy report and settings backup on your account (Plus). The default theme is a calm gray with effects on, and "Simple look" turns effects off.

## Plus
Features marked Plus need a Sweeply Plus key. The public version from this repository has no accounts, ads or telemetry.

## Updates and security

| | |
|---|---|
| **Source** | Only `github.com` and `githubusercontent.com` over HTTPS, from this repository. |
| **Consent** | The app asks before replacing files, unless you enable automatic updates. |
| **Verification** | SHA-256 checksum and, since 1.4.2, the publisher's ECDSA signature (`Sweeply.exe.sig`). The signature protects updates but does not remove the SmartScreen warning. |

## Requirements
Windows 10 or 11 (x64). The release build is self-contained. Building from source needs the .NET 8 SDK.

---
[PolyForm Noncommercial 1.0.0](LICENSE) · source available for viewing and non-commercial use (not an OSI license) · [third-party components](src/Sweeply.App/THIRD_PARTY_NOTICES.txt) · © Fryzmek
