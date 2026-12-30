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

## Next Up: Phase 4 — Customization & Extensibility
- Module visibility/ordering toggles and layout presets inside Customization Studio.
- Community JSON theme loader and live theme editor.
- Global keyboard shortcuts (`RegisterHotKey`).
- Full module settings UI in Customization Studio + Reset to Default.
