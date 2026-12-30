# ISLAND

**A smarter space on your desktop.**

ISLAND is a lightweight, modular Dynamic Island control center for Windows 10 and Windows 11, built natively with C#, .NET 10, and WPF.

## Current Milestone: Phase 5 — Quality, Performance & Compatibility

Phases 1–5 deliver the production shell, design system, all five native Windows modules, deep customization, and hardened quality/performance:
- Floating top-centered pill (`Collapsed`, `CompactActivity`, and `Expanded` states) with smooth `CornerRadiusAnimation` and `< 0.1%` idle CPU footprint
- Non-focus-stealing Win32 window behavior (`WS_EX_NOACTIVATE`, `WS_EX_TOOLWINDOW`, `HWND_TOPMOST`), on-demand search focus, full Studio keyboard navigation + `AutomationProperties` screen-reader metadata, and system reduced-motion support
- Per-monitor `PerMonitorV2` DPI-aware placement with work-area clamping, multi-display switching, and configurable Overview layouts (`Standard` and `2-Column Dashboard Grid`)
- **Clipboard**: Event-driven `WM_CLIPBOARDUPDATE` history with text/image previews, pin, search, pause toggle, sensitive-content filtering, and opt-in SQLite storage
- **Weather**: Keyless Open-Meteo geocoding + hourly & 7-day forecasts, caching, throttling, offline fallback, and opt-in geolocation
- **System Monitor**: Native CPU/RAM/disk/battery/network/uptime telemetry with adaptive polling and opt-in hardware sensors
- **Quick Actions**: Native Core Audio volume/mute, WMI/DDC brightness, PNG screenshot capture, app/folder/`ms-settings:` launchers, and `SendInput` shortcuts
- **Notifications**: Deduplicated temporary notification cards with Windows `UserNotificationListener` integration
- Dedicated **Customization Studio** (`SettingsWindow`): runtime module ordering & enable/disable toggles, community JSON themes (`%LocalAppData%\ISLAND\Themes`), font/icon sizing, native `RegisterHotKey` global shortcuts, HKCU Windows startup registration, and Reset to Defaults
- 3-step first-launch welcome wizard (`OnboardingWindow`)

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md), [docs/ROADMAP.md](docs/ROADMAP.md), and [docs/PROGRESS.md](docs/PROGRESS.md) for detailed architecture and roadmap status.

## Repository Structure

```text
ISLAND/
├── src/
│   ├── Island.App/             # Composition root & app lifecycle
│   ├── Island.Core/            # Domain models, interfaces, module registry, geometry math
│   ├── Island.Infrastructure/  # Win32 display/DPI, hotkeys, startup, window interop, settings, tray
│   ├── Island.Themes/          # Design tokens, community JSON themes, Dark/Light resource dictionaries
│   ├── Island.UI/              # WPF shell window, animations, controls, Studio, ViewModels
│   └── Island.Modules/         # Feature modules (Clipboard, Weather, SystemMonitor, QuickActions, Notifications)
├── tests/
│   ├── Island.Core.Tests/
│   ├── Island.Infrastructure.Tests/
│   └── Island.Modules.Tests/
├── docs/
├── assets/
└── scripts/
```

## Build & Run

Prerequisites:
- Windows 10 or Windows 11
- [.NET 10.0 SDK](https://dotnet.microsoft.com/)

```powershell
dotnet restore
dotnet build
dotnet test
dotnet run --project src/Island.App/Island.App.csproj
```

## License

MIT — see [LICENSE](LICENSE).
