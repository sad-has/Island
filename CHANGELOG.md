# Changelog

All notable changes to **ISLAND** are documented in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and [Semantic Versioning](https://semver.org/).

## [1.0.0] - 2026-12-30

### Added — Open-Source Release & Personalization Suite
- **Windows Start Menu Integration (`StartMenuShortcutService`)**: Automatically registers a user-scoped `ISLAND.lnk` shortcut in Windows Start Menu → Programs with the app icon (zero elevation required) and exposes a **Show in Windows Start Menu** toggle in Customization Studio (`Behavior & Hotkeys`).
- **Built-In GitHub Releases Self-Updater (`GitHubReleaseUpdateService`)**: Added an on-demand **Software Updates** card in Customization Studio (`About & Credits`) supporting 1-click checking against GitHub Releases, matching archive selection (`portable` vs `framework-dependent`), strict HTTPS GitHub host filtering, SHA-256 verification against `checksums.txt`, Zip-Slip traversal protection, and clean in-place restarts without overwriting `%LocalAppData%\ISLAND\`.
- **Material & Depth Themes (`Glassmorphism`, `Neumorphism`, `Claymorphism`)**: Added three signature built-in surface aesthetics and corresponding editable JSON theme packs in `assets/themes/` and `%LocalAppData%\ISLAND\Themes\` (`Glassmorphism.json`, `Neumorphism.json`, `Claymorphism.json`), selectable from both Customization Studio's **Color Theme** and **Community Theme Pack** dropdowns (and Onboarding Step 1) with `WidgetCard` bevel borders, tactile `IsPressed` depth, and `ThemeDefinition.BaseTheme` gradient preservation.
- **Official Brand Identity (`island.ico`, `island-logo.png`, `island-mark.svg`)**: Vectorized the custom interlocking `"i"` emblem into scalable dark/light SVGs, baked a `512×512` dark Graphite squircle badge and multi-resolution Windows `.ico` (`16×16` through `256×256`), upgraded the `Win32TrayIconService` system tray icon, integrated `IslandBrandMarkTemplate` across `IslandWindow`, `SettingsWindow`, and `OnboardingWindow`, and added an adaptive GitHub dark/light hero emblem in `README.md`.
- **Collapsed Live Audio Waveform (`WasapiAudioMonitorService`)**: Renders 5 animated vertical equalizer bars inside the collapsed pill/notch in real time whenever system audio plays via Windows Core Audio (`IAudioMeterInformation`), automatically adapting cadence between idle (`250ms`) and active playback (`60ms`) and retracting smoothly when muted or silent.
- **Collapsed Spotify Synchronized Lyrics (`WindowsMediaPlaybackService` + `LrclibLyricsService` + `LrcLyricsParser`)**: Tracks Spotify via Windows SMTC and displays time-synced LRC lyrics inside the collapsed pill/notch via keyless `lrclib.net` lookup, with automatic track/artist fallback, caching, and Studio switches (`EnableCollapsedAudioVisualizer`, `EnableSpotifyLyrics`).
- **MS Paint-Style Custom Color Picker (`ColorPickerWindow`)**: Interactive 2D Saturation/Brightness spectrum canvas, Hue bar, Basic Colors swatch grid, Red/Green/Blue inputs, and live Hex editor launched from Customization Studio's `Custom...` button.
- **Island Shape Presets (`IslandStyleMode`)**: Selectable `Dynamic Pill (Floating)`, `Apple Notch (Flush Top)` (top bezel fusion, flat top edge corners `(0,0,R,R)`, subtle camera lens indicator), `Architectural HUD`, and `Compact Capsule` styles with live Studio preview.
- **First Community Theme Pack — Seasonal Climate (`Seasonal Climate.json`)**: Dark-first climate- and hemisphere-aware theme engine resolving `Winter Snowfall` (sculpted top snow drift cap, dendritic corner frost overlay, and expanded falling snow particles), `Summer Solstice Sun` (warm sunlit rim, diagonal volumetric sunbeams, golden halo/bokeh, and upward-drifting sun motes), `Spring Verdant Bloom` (blossom corner mist and drifting petals), `Autumn Maple Harvest` (warm foliage haze and falling autumn leaves), and `Storm & Rain Mist` (condensation beads and rain streaks) via `SeasonalOverlayRenderer` from date, latitude, and live Weather telemetry (`IClimateStateProvider`), plus configurable **Pill / Notch Border Width** (`0.0–4.0 px`).
- **Customization Studio Quick Controls**: Moved compact quick bar (`Hover`, `Dark`/`Light`, `Center`/`Left`/`Right`, `Display`, and `Exit ISLAND`) cleanly into Customization Studio's left sidebar.
- **Packaging & CI/CD**: GitHub Actions CI/Release workflows, issue/PR templates, `package-portable.ps1` with SHA-256 verification, showcase screenshots, and community docs (`CONTRIBUTING.md`, `CODE_OF_CONDUCT.md`, `SECURITY.md`, `docs/MODULE_DEVELOPMENT.md`).

## [0.5.0] - 2026-12-30

### Changed & Improved — Quality, Performance & Compatibility (Phase 5)
- Added `UserNotificationListener.NotificationChanged` event subscription with `15s` fallback interval and backed off idle `SystemMonitor` background polling to `>= 15s`, cutting collapsed idle CPU usage to `< 0.1%`.
- Separated runtime module `Stop()` / `StopListening()` lifecycle calls from DI singleton `Dispose()` so modules can be enabled/disabled cleanly at runtime without `ObjectDisposedException`.
- Added custom keyboard focus visuals (`IsKeyboardFocused`), expanded keyboard shortcuts (`Escape`, `Ctrl+Tab`, `Alt+Left`/`Alt+Right`, `Alt+1`–`Alt+9`), and explicit `AutomationProperties` UIA labels across all windows and modules while preserving non-focus-stealing mouse clicks.
- Clamped host window geometry to compact/high-DPI monitor work areas in `IslandPlacementCalculator` and expanded xUnit tests (`36/36` passing).

## [0.4.0] - 2026-12-30

### Added — Customization & Extensibility (Phase 4)
- Native Win32 `RegisterHotKey` global shortcuts (`Ctrl+Alt+Space`, `Ctrl+Alt+V`, `Ctrl+Alt+A`) with live conflict detection.
- Local community JSON theme pack loader/exporter (`%LocalAppData%\ISLAND\Themes\*.json`), custom font family picker, and dynamic icon sizing.
- Selectable Overview layouts (`Standard Overview + Chips` vs. `2-Column Dashboard Grid`) and HKCU `Run` Windows startup integration.
- Runtime module ordering (`↑`/`↓`), enable/disable toggles, notification duration slider, Dispatcher-safe updates, and Reset to Defaults in Customization Studio.

## [0.3.0] - 2026-12-30

### Added — Functional Modules (Phase 3)
- **Clipboard**: Event-driven `WM_CLIPBOARDUPDATE` monitor with text/image previews, search, pin, pause toggle, privacy filters, and opt-in SQLite history.
- **Weather**: Keyless Open-Meteo forecasts, 15-minute local cache, throttling, offline fallback, °C/°F unit selection, and opt-in geolocation.
- **System Monitor**: Low-overhead Win32 CPU/RAM/disk/battery/network/uptime monitoring with CPU sparkline and optional LibreHardwareMonitor sensors.
- **Quick Actions**: Native Core Audio volume/mute, WMI/DDC brightness, PNG screenshot capture, launchers, and `SendInput` shortcuts.
- **Notifications**: Deduplicated feed service and Windows `UserNotificationListener` integration with configurable duration.

## [0.2.0] - 2026-12-30

### Added — Visual Experience (Phase 2)
- Graphite Dark & Alabaster Light design token system, `WidgetCard`, `EmptyStateView`, and `ErrorStateView` controls.
- Navigation tab bar in `IslandWindow`, multi-section Customization Studio (`SettingsWindow`), 3-step onboarding wizard (`OnboardingWindow`), and multi-resolution icon asset.

## [0.1.0] - 2026-12-30

### Added — Foundation (Phase 1)
- Modular solution architecture (`Island.Core`, `Island.Infrastructure`, `Island.Themes`, `Island.UI`, `Island.App`).
- Transparent, non-activating `HWND_TOPMOST` floating shell with collapsed, activity, and expanded states, `CornerRadiusAnimation`, `PerMonitorV2` DPI positioning, native tray icon, and atomic JSON settings.
