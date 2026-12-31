<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="assets/island-mark-light.svg" />
  <source media="(prefers-color-scheme: light)" srcset="assets/island-mark.svg" />
  <img src="assets/island-logo.png" width="76" alt="ISLAND Logo" />
</picture>

# ISLAND

**A smarter space on your desktop.**

[![Windows 10 / 11](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D4?style=flat-square&logo=windows)](#)
[![.NET 10 WPF](https://img.shields.io/badge/.NET-10.0%20WPF-5B8DEF?style=flat-square)](#)
[![License: MIT](https://img.shields.io/badge/License-MIT-22C55E?style=flat-square)](LICENSE)

</div>

ISLAND is a lightweight, modular Dynamic Island control center for **Windows 10** and **Windows 11**, built natively with C#, `.NET 10`, and WPF.

Sitting unobtrusively near the top center of your display as a floating pill, ISLAND expands smoothly on hover, click, or global hotkey into a modular workspace for clipboard history, live weather, system telemetry, quick hardware actions, and deduplicated notifications—without stealing focus from your active apps or games.

---

## Showcase

| Expanded Overview | System Monitor |
| :---: | :---: |
| ![ISLAND Expanded Overview](assets/screenshots/island-overview.png) | ![ISLAND System Monitor](assets/screenshots/island-system-monitor.png) |

| Customization Studio — Appearance & Themes | Seasonal Climate — Dark Winter Snowfall |
| :---: | :---: |
| ![Customization Studio Appearance](assets/screenshots/studio-appearance.png) | ![Winter Snowfall Expanded Island](assets/screenshots/apple-notch-winter.png) |

| MS Paint-Style Custom Color Picker | Customization Studio — Modules & Ordering |
| :---: | :---: |
| ![Edit Custom Accent Color](assets/screenshots/color-picker.png) | ![Customization Studio Modules](assets/screenshots/studio-modules.png) |

---

## Key Capabilities

### Floating Shell & Multi-Display Experience
- **Three Interaction States**: Compact idle pill (`Collapsed`), contextual live banner (`CompactActivity`), and modular expanded panel (`Expanded`) with synchronized `CornerRadiusAnimation`.
- **Collapsed Live Audio Equalizer & Spotify Lyrics**: Displays real-time animated vertical waveform bars (`IAudioMeterInformation` WASAPI peak monitoring) whenever computer audio plays, and expands horizontally inside the collapsed pill/notch to stream synchronized Spotify lyrics via Windows SMTC + keyless `LRCLIB` (`SyncedLyrics`).
- **Non-Focus-Stealing by Design**: Uses Win32 `WS_EX_NOACTIVATE`, `WS_EX_TOOLWINDOW`, and `WM_MOUSEACTIVATE` (`MA_NOACTIVATE`), acquiring keyboard focus only when you intentionally click a search box or open Customization Studio.
- **Per-Monitor Mixed-DPI Precision**: Supports single and multi-monitor `PerMonitorV2` setups, top-left / top-center / top-right alignment, work-area boundary clamping, and tray display switching.
- **Configurable Layouts & Low Idle Footprint**: Switch between `Standard Overview + Chips` and `2-Column Dashboard Grid` layouts; consumes `< 0.1%` idle CPU while collapsed.

### Modular Built-In Integrations

1. **Clipboard (`clipboard`)**
   - Event-driven `WM_CLIPBOARDUPDATE` listener supporting text entries and bounded PNG image previews.
   - Instant search, pin/unpin, copy-back, individual delete, clear unpinned, and one-click Pause Monitoring.
   - Respects Windows `ExcludeClipboardContentFromMonitorProcessing` and `Clipboard Viewer Ignore` privacy flags; stores history in memory only by default with strictly opt-in local SQLite persistence (`%LocalAppData%\ISLAND\clipboard.db`).
2. **Weather (`weather`)**
   - Powered by Open-Meteo with zero API keys required: current conditions, hourly strip, 7-day forecast, sunrise/sunset, and `°C` / `°F` toggle.
   - 15-minute local cache, manual refresh throttling, graceful offline state, and strict opt-in Windows geolocation.
3. **System Monitor (`system-monitor`)**
   - Native low-overhead Win32 telemetry for CPU utilization + sparkline history, RAM, system drive usage, battery status, network throughput (`↓`/`↑`), and uptime.
   - Optional `LibreHardwareMonitorLib` GPU and temperature sensors that clearly report `Unavailable` when disabled or inaccessible without administrator elevation.
4. **Quick Actions (`quick-actions`)**
   - Native Core Audio master volume & mute, WMI/DDC display brightness where supported (`Unavailable on this display` otherwise), PNG screenshot capture (clipboard + `Pictures\ISLAND Screenshots\`), app/folder/`ms-settings:` launchers, and `SendInput` keyboard shortcuts.
5. **Notifications (`notifications`)**
   - Shared deduplicating notification feed + Windows `UserNotificationListener` integration (with automatic fallback when unpackaged or permission is denied), dismissal, and configurable display duration.

### Customization Studio & Community Themes
- **Built-In Palettes & Material Themes**: Switch seamlessly between **Dark (Graphite)**, **Light (Matte)**, **Follow Windows**, **Glassmorphism (Frosted Dark)**, **Neumorphism (Soft Stone)**, and **Claymorphism (Sculpted Matte)**—available both as built-in palettes and editable JSON packs in [assets/themes](assets/themes) / `%LocalAppData%\ISLAND\Themes\`—complete with custom accent colors (including an interactive **MS Paint-style HSV `Custom...` Color Picker**), surface opacity, corner radii, inner bevel highlights, typography scale, and icon sizes.
- **Island Shape & Border Controls**: Choose `Dynamic Pill (Floating)`, `Apple Notch (Flush Top)`, `Architectural HUD`, or `Compact Capsule` styles and customize **Pill / Notch Border Width** (`0.0–4.0 px`) with live preview.
- **First Community Pack — Seasonal Climate**: Ships with `%LocalAppData%\ISLAND\Themes\Seasonal Climate.json` ([sample pack](assets/themes/Seasonal%20Climate.json)), keeping your dark Graphite shell intact while adapting seasonal accents and live expanded ambient effects: **Winter Snowfall** (sculpted top snowbank, frosted corner crystals, and falling snow when expanded), **Spring Verdant Bloom**, **Summer Solstice Sun**, **Autumn Maple Harvest**, and **Storm & Rain Mist** using current season, hemisphere latitude, and live Weather telemetry.
- **Quick Controls & Global Hotkeys**: Native Win32 `RegisterHotKey` global shortcuts (`Ctrl+Alt+Space`, `Ctrl+Alt+V`, `Ctrl+Alt+A`), sidebar Quick Controls (`Hover`, `Dark`/`Light`, `Center`/`Left`/`Right`, `Display`, `Exit`), non-elevated Windows startup (`HKCU\...\Run`), runtime module ordering (`↑`/`↓`) & toggles, and **Reset to Defaults**.

### Updating ISLAND
- **Packaged Releases (1-Click In-App Update)**: Open **Customization Studio → About & Credits → Software Updates** and click **Check for Updates**. When a new GitHub Release tag is available, ISLAND downloads only the matching package (`portable` or `framework-dependent`), verifies its SHA-256 checksum against `checksums.txt`, swaps the binaries cleanly, and preserves your settings and themes in `%LocalAppData%\ISLAND\`.
- **Source Clones (`git clone`)**: Pull new commits via `git pull origin main` and rebuild with `dotnet build Island.sln -c Release`.

---

## Installation

### Option 1: Portable Release (Recommended)
1. Download `ISLAND-v1.0.0-win-x64-portable.zip` from [GitHub Releases](https://github.com/sad-has/Island/releases).
2. Extract the archive to any folder (e.g., `Tools\ISLAND`).
3. Run `ISLAND.exe` — no installer or separate `.NET` runtime required. On first launch, ISLAND automatically adds itself to your Windows Start Menu (`Start Menu → Programs → ISLAND.lnk`, toggleable anytime in **Studio → Behavior & Hotkeys**).

### Option 2: Framework-Dependent Package
If you already have the **.NET 10.0 Desktop Runtime** installed, download `ISLAND-v1.0.0-win-x64-framework-dependent.zip` (~9.6 MB), extract, and run `ISLAND.exe`.

### Option 3: Build from Source

Prerequisites:
- Windows 10 (19041+) or Windows 11
- [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

```powershell
git clone https://github.com/sad-has/Island.git
cd Island
dotnet restore
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
dotnet run --project src/Island.App/Island.App.csproj
```

To build distributable Windows release ZIP archives and SHA-256 checksums locally into `artifacts/`:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/package-portable.ps1 -Version 1.0.0
```

---

## Keyboard Shortcuts

- `Ctrl+Alt+Space` — Toggle expanded Island anywhere (customizable in Studio)
- `Ctrl+Alt+V` — Jump straight to Clipboard tab (customizable)
- `Ctrl+Alt+A` — Jump straight to Quick Actions tab (customizable)
- `Ctrl+Tab` / `Ctrl+Shift+Tab` or `Alt+Left` / `Alt+Right` — Cycle module tabs while expanded
- `Alt+1`–`Alt+9` — Switch directly to Overview or module tab
- `Escape` — Release search input focus and collapse Island

---

## Privacy & Security

ISLAND never sends telemetry or clipboard data over the internet. Clipboard history persistence and automatic weather geolocation remain disabled until explicitly enabled in settings. Review [SECURITY.md](SECURITY.md) for full details and vulnerability reporting instructions.

---

## Repository Structure

```text
ISLAND/
├── .github/                  # CI/release workflows, issue forms, PR template
├── assets/                   # Application icon and showcase screenshots
├── docs/                     # Architecture, module guide, roadmap, progress log
├── scripts/                  # Portable & framework-dependent release packager
├── src/
│   ├── Island.App/           # Composition root, single-instance lock, lifecycle
│   ├── Island.Core/          # Contracts, models, module registry, geometry math
│   ├── Island.Infrastructure/# Win32 display/DPI, hotkeys, startup, JSON settings, tray
│   ├── Island.Themes/        # Design tokens, community JSON themes, Light/Dark resources
│   ├── Island.UI/            # Floating shell, Customization Studio, Onboarding, controls
│   └── Island.Modules/       # Clipboard, Weather, SystemMonitor, QuickActions, Notifications
└── tests/
    ├── Island.Core.Tests/
    ├── Island.Infrastructure.Tests/
    └── Island.Modules.Tests/
```

## Documentation & Community

- [Architecture Overview](docs/ARCHITECTURE.md)
- [Module Development Guide](docs/MODULE_DEVELOPMENT.md)
- [Development Roadmap](docs/ROADMAP.md) & [Progress Log](docs/PROGRESS.md)
- [Contributing Guidelines](CONTRIBUTING.md) • [Code of Conduct](CODE_OF_CONDUCT.md) • [Security Policy](SECURITY.md) • [Changelog](CHANGELOG.md)

## License

MIT License — see [LICENSE](LICENSE).
