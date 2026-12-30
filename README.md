# ISLAND

**A smarter space on your desktop.**

ISLAND is a lightweight, modular Dynamic Island control center for Windows 10 and Windows 11, built natively with C#, .NET 10, and WPF.

## Current Milestone: Phase 2 — Visual Experience

Phases 1 and 2 deliver the core floating shell and visual experience:
- Floating top-centered pill (`Collapsed`, `CompactActivity`, and `Expanded` states) with smooth `CornerRadiusAnimation`
- Non-focus-stealing Win32 window behavior (`WS_EX_NOACTIVATE`, `WS_EX_TOOLWINDOW`, `HWND_TOPMOST`)
- Per-monitor `PerMonitorV2` DPI-aware placement and multi-display switching
- Expanded module navigation (`Overview` / `Modules`), reusable `WidgetCard`, `EmptyStateView`, and `ErrorStateView` containers
- Dedicated **Customization Studio** (`SettingsWindow`) with live Dark/Light/System theme switching, accent presets + hex validation, opacity/corner-radius/font-scale/dimension sliders, behavior controls, and About & Credits
- 3-step first-launch welcome and quick personalization flow (`OnboardingWindow`)
- Native Win32 system tray icon with styled context menu and atomic JSON settings persistence (`%LocalAppData%\ISLAND\settings.json`)

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md), [docs/ROADMAP.md](docs/ROADMAP.md), and [docs/PROGRESS.md](docs/PROGRESS.md) for detailed architecture and roadmap status.

## Repository Structure

```text
ISLAND/
├── src/
│   ├── Island.App/             # Composition root & app lifecycle
│   ├── Island.Core/            # Domain models, interfaces, module registry, geometry math
│   ├── Island.Infrastructure/  # Win32 display/DPI, window interop, settings, tray icon
│   ├── Island.Themes/          # Design tokens & Dark/Light resource dictionaries
│   ├── Island.UI/              # WPF shell window, animations, controls, ViewModel
│   └── Island.Modules/         # Feature modules (Phase 3+)
├── tests/
│   ├── Island.Core.Tests/
│   └── Island.Infrastructure.Tests/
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
