# Contributing to ISLAND

Thank you for helping improve **ISLAND** (*A smarter space on your desktop*). We welcome bug reports, accessibility improvements, performance patches, community themes, and modular features.

## Prerequisites

- Windows 10 (19041+) or Windows 11
- [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (with Windows Desktop workload)
- Git

## Getting Started

1. Fork the repository and clone your fork:
   ```powershell
   git clone https://github.com/<your-username>/Island.git
   cd Island
   ```
2. Restore, build, and run tests:
   ```powershell
   dotnet restore
   dotnet build -c Release
   dotnet test -c Release --no-build
   ```
3. Launch locally:
   ```powershell
   dotnet run --project src/Island.App/Island.App.csproj
   ```

## Architecture & Engineering Rules

Please adhere to the following project principles when submitting pull requests:

1. **Strict Layer Separation**: Keep Win32 P/Invoke, Registry, COM, and file-system logic inside `Island.Infrastructure` or module services—never directly inside WPF Views or ViewModels.
2. **Real Native Implementations Only**: Never ship placeholder controls or fabricated metrics. If a Windows API or hardware sensor is unsupported on a device (or requires elevation), display a clear `"Unavailable"` state gracefully without crashing.
3. **Privacy by Default**: Never add telemetry, analytics, or unrequested network calls. Clipboard history persistence and geolocation must remain strictly opt-in.
4. **Low Idle Footprint**: Prefer event-driven Windows notifications (`WM_CLIPBOARDUPDATE`, `RegisterHotKey`, WinRT events) over tight polling loops, and pause/back off background work when collapsed.
5. **Non-Focus-Stealing Overlay**: Do not pull foreground OS focus when the island opens or expands unless the user explicitly interacts with a text input.
6. **Clean Code & Tests**: Target zero warnings across `Debug` and `Release` builds, preserve existing documentation comments, and include xUnit tests for new logic in `tests/`.
7. **Zero Sensitive Data**: Never commit personal paths, API secrets, logs, clipboard data, or `bin/` / `obj/` outputs.

## Adding a Feature Module

See [docs/MODULE_DEVELOPMENT.md](docs/MODULE_DEVELOPMENT.md) for the complete guide to implementing `IIslandModule`, `IModulePanelContributor`, and registering views and services.

## Pull Request Checklist

- [ ] Solution builds cleanly with 0 warnings and 0 errors (`dotnet build -c Release`).
- [ ] All xUnit tests pass (`dotnet test -c Release --no-build`).
- [ ] Documentation ([docs/ARCHITECTURE.md](docs/ARCHITECTURE.md), [CHANGELOG.md](CHANGELOG.md), or module docs) updated when behavior changes.
- [ ] Changes tested manually on Windows 10 or Windows 11 with single/multi-monitor scaling verified where applicable.
