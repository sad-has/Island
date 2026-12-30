# Development Progress Log

## Phase 1 — Foundation (Completed)
- Layered solution architecture (`Island.Core`, `Island.Infrastructure`, `Island.Themes`, `Island.UI`, `Island.App`), non-focus-stealing Win32 window (`WS_EX_NOACTIVATE`, `WS_EX_TOOLWINDOW`, `HWND_TOPMOST`), per-monitor DPI positioning, `CornerRadiusAnimation`, native tray icon, and atomic JSON settings.

## Phase 2 — Visual Experience (Completed)
- Expanded Graphite & Alabaster design system tokens, `WidgetCard`, `EmptyStateView`, `ErrorStateView`, `IslandWindow` module navigation bar, multi-section **Customization Studio** (`SettingsWindow`), 3-step first-launch welcome wizard (`OnboardingWindow`), and multi-resolution `assets/island.ico`.

---

## Phase 3 — Functional Modules (Completed)

### Completed Phase 3 Deliverables
- **Extensible Module UI & Input Plumbing (`Island.Core`, `Island.UI`, `Island.App`)**:
  - Added `IModulePanelContributor` so independent modules contribute navigation tabs, overview status chips, `DataTemplate` ResourceDictionaries, and panel visibility callbacks without coupling `Island.UI` to module implementations.
  - Added on-demand `TextBox` window activation in `IslandWindow` so Clipboard and Weather search inputs accept keyboard typing while keeping hover/button interactions non-focus-stealing.
  - Updated startup sequencing so `IslandWindow` renders immediately before async module initialization.
- **Module 1 — Clipboard (`Island.Modules.Clipboard`)**:
  - Message-only `HwndSource` + `AddClipboardFormatListener` (`WM_CLIPBOARDUPDATE`) capturing text and bounded PNG image previews.
  - Respects `ExcludeClipboardContentFromMonitorProcessing`, `Clipboard Viewer Ignore`, and `CanIncludeInClipboardHistory = 0`.
  - Live search, pin, copy-back, delete, clear unpinned, Pause Monitoring toggle, and opt-in SQLite storage (`PersistClipboardHistory = false` by default).
- **Module 2 — Weather (`Island.Modules.Weather`)**:
  - Open-Meteo geocoding search and 7-day / hourly forecast + sunrise/sunset + °C/°F unit toggle with zero API key required.
  - 15-minute local JSON cache (`weather-cache.json`), 15-second manual refresh throttling, offline fallback banner, and strict opt-in `Geolocator` detection.
- **Module 3 — System Monitor (`Island.Modules.SystemMonitor`)**:
  - Native Win32 `GetSystemTimes`, `GlobalMemoryStatusEx`, `DriveInfo`, `GetSystemPowerStatus`, `NetworkInterface` throughput, and `Environment.TickCount64` uptime with CPU sparkline and adaptive polling rate (`2s` active / throttled background).
  - Opt-in `LibreHardwareMonitorLib` GPU/temperature sensors that honestly display `"Unavailable"` when disabled or inaccessible without admin privileges.
- **Module 4 — Quick Actions (`Island.Modules.QuickActions`)**:
  - Native Core Audio COM master volume/mute (`IAudioEndpointVolume`), WMI + `dxva2` DDC/CI brightness (or `"Unavailable on this display"`), GDI PNG screenshot capture (clipboard + `Pictures\ISLAND Screenshots\`), app/folder/`ms-settings:` launchers, Win32 `SendInput` keyboard shortcuts, and inline Add/Remove shortcut management.
- **Module 5 — Notifications (`Island.Modules.Notifications`)**:
  - Shared deduplicating `NotificationFeedService` + Windows `UserNotificationListener` bridge with graceful fallback if denied or unpackaged, configurable duration, and card dismissal.
- **Verification**:
  - `dotnet build Island.sln --no-restore`: 0 warnings, 0 errors across all 13 projects.
  - `dotnet test Island.sln --no-build`: 20/20 xUnit tests passed (`Island.Core.Tests`: 12, `Island.Infrastructure.Tests`: 3, `Island.Modules.Tests`: 5).
  - Live Windows 11 verification across all 5 module panels confirmed live clipboard capture, live Open-Meteo London forecast, live CPU/RAM/disk/network metrics, real audio/brightness/screenshot capture, and live Windows Notification Center connection.

## Phase 4 — Customization & Extensibility (Completed)

### Completed Phase 4 Deliverables
- **Global Keyboard Shortcuts (`HotkeyChordParser` & `Win32GlobalHotkeyService`)**:
  - Added chord validation requiring modifier + primary key tokens and native Win32 `RegisterHotKey` / `WM_HOTKEY` dispatch with conflict detection (error `1409` / clear per-action diagnostics) for Toggle Island (`Ctrl+Alt+Space`), Open Clipboard (`Ctrl+Alt+V`), and Open Quick Actions (`Ctrl+Alt+A`).
- **Community JSON Themes & Typography (`CommunityThemeService` & `ThemeService`)**:
  - Added local community theme discovery, import, export, and folder browsing under `%LocalAppData%\ISLAND\Themes\*.json`, plus font family selection, dynamic icon sizing (`IslandIconSize`), font scaling, opacity, corner radius, and accent color customization.
- **Multi-Layout Expanded Overview & Windows Startup (`ExpandedLayoutMode` & `RegistryStartupService`)**:
  - Added `Standard` (chip strip) and `CompactGrid` (`2-Column Dashboard Grid`) overview layouts in `IslandWindow`.
  - Added user-scoped `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` startup registration without requiring elevation.
- **Runtime Module Ordering & Lifecycle Toggles (`ModuleRegistry` & Customization Studio)**:
  - Added persisted `ModuleOrder` and `DisabledModuleIds` support with runtime `SetModuleEnabledAsync`, UI ordering controls (`↑`/`↓`), enable/disable toggles, notification duration tuning, Dispatcher-safe settings updates, and full Reset to Defaults.
- **Verification**:
  - `dotnet build Island.sln --no-restore`: 0 warnings, 0 errors across all 13 projects (`v0.4.0`).
  - `dotnet test Island.sln --no-build`: 32/32 xUnit tests passed (`Island.Core.Tests`: 22, `Island.Infrastructure.Tests`: 5, `Island.Modules.Tests`: 5).
  - Live Windows 11 UIAutomation verification confirmed `3 global shortcut(s) active`, community theme JSON export, `2-Column Dashboard Grid` overview layout rendering, live module reordering and enable/disable toggling, and clean Reset to Defaults with zero save errors.

## Next Up: Phase 5 — Quality, Performance & Compatibility
- Comprehensive unit and integration test suites & multi-monitor mixed-DPI verification.
- Idle CPU & memory profiling across long-running sessions.
- Keyboard navigation, screen reader (`AutomationProperties`), reduced-motion accessibility, and Windows 10/11 compatibility checks.
